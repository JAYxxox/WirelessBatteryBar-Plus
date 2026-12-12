using System.Collections.Concurrent;
using System.Text.RegularExpressions;
namespace WirelessBatteryBar.Core;

public sealed class BatteryMonitorService
{
    readonly object sync = new();
    readonly ConcurrentDictionary<string,byte> activeProviders = new();
    readonly TimeSpan roundLimit;
    readonly Func<Endpoint[]> enumerate;
    readonly ReceiverCache cache = new(Path.Combine(SettingsStore.DirectoryPath, "cache.json"),
        Path.Combine(AppContext.BaseDirectory, "cache.json"));
    DeviceBatteryInfo[] lastRaw = [];
    Task<Snapshot>? round;
    public BatteryMonitorService() : this(Native.Enumerate,TimeSpan.FromSeconds(8)) { }
    internal BatteryMonitorService(Func<Endpoint[]> enumerate,TimeSpan roundLimit)
    { this.enumerate=enumerate; this.roundLimit=roundLimit; }
    public Snapshot Current { get; private set; }=new([],[]);
    public ScanPreview CreatePreview() => new(lastRaw);
    public Task<Snapshot> ScanAsync(IProgress<DeviceBatteryInfo>? progress = null)
    {
        lock(sync)
        {
            if(round==null || round.IsCompleted) round=Scan(progress);
            return round;
        }
    }
    internal static bool IsHidppReading(DeviceBatteryInfo d) =>
        d.Protocol.StartsWith("HID++",StringComparison.Ordinal) && d.BatteryPercent.HasValue;
    internal static bool IsDirectUsbSlot(DeviceBatteryInfo d) =>
        d.Id.EndsWith("/255",StringComparison.Ordinal);
    public static DeviceBatteryInfo[] Merge(IEnumerable<DeviceBatteryInfo> devices)
    {
        var unique=devices.GroupBy(d=>d.Id,StringComparer.OrdinalIgnoreCase)
            .Select(g=>g.OrderByDescending(d=>d.BatteryPercent.HasValue).ThenByDescending(d=>d.Protocol.StartsWith("BLE")).First()).ToList();
        GamepadBatteryProvider.Deduplicate(unique);
        // A PnP child may only have a container GUID, while GATT supplies an address.
        foreach(var group in unique.Where(d=>d.Connection=="蓝牙").GroupBy(d=>BluetoothBatteryProvider.Clean(d.Name),StringComparer.OrdinalIgnoreCase).ToArray())
        {
            var pnp=group.Where(d=>d.Protocol=="Windows PnP" && d.Id.StartsWith("bt:") && Guid.TryParse(d.Id[3..],out _)).ToArray();
            if(pnp.Length==1 && group.Count(d=>d.Protocol.StartsWith("BLE"))==1) unique.Remove(pnp[0]);
        }
        // Only merge an unambiguous 1:1 pair of direct-USB (*/255) and receiver slot for the same (Name, Category).
        // Ambiguous groups (2+ receivers or 2+ USB devices) stay distinct so no device is dropped.
        foreach(var group in unique.Where(IsHidppReading)
            .GroupBy(d=>(d.Name.Trim().ToUpperInvariant(),d.Category)).ToArray())
        {
            var usb=group.Where(d=>d.Connection=="USB" && IsDirectUsbSlot(d)).ToArray();
            var receiver=group.Where(d=>!IsDirectUsbSlot(d)).ToArray();
            if(usb.Length!=1 || receiver.Length!=1) continue;
            var wired=usb[0];
            var slot=receiver[0];
            var best=wired.State==DeviceBatteryInfo.Sleeping ? slot : wired;
            unique.Remove(wired);
            unique.Remove(slot);
            unique.Add(best with { Id = slot.Id });
        }
        return unique.OrderBy(d=>d.BatteryPercent==null).ThenBy(d=>d.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(d=>d.Id,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    internal static (DeviceBatteryInfo[] Display, DeviceBatteryInfo[] Raw) FinalizeRound(Endpoint[]? present,IEnumerable<DeviceBatteryInfo> devices,ReceiverCache cache)
    {
        // Update 2.4G receiver cache from raw wireless readings BEFORE collapsing wired USB + 2.4G display pairs.
        var raw=devices.ToArray();
        if(present!=null) raw=GamepadBatteryProvider.IdentifyFlydigi(present,raw);
        var cached=present!=null ? cache.Apply(present,raw) : raw;
        return (Merge(cached), cached);
    }
    async Task<Snapshot> Scan(IProgress<DeviceBatteryInfo>? progress)
    {
        var devices=new ConcurrentBag<DeviceBatteryInfo>();
        var diagnostics=new ConcurrentBag<Diagnostic>();
        using var deadline = new CancellationTokenSource(roundLimit);
        var token=deadline.Token;
        Task Worker(string key,Func<Task> work)
        {
            if(token.IsCancellationRequested) return Task.CompletedTask;
            if(!activeProviders.TryAdd(key,0))
            {
                diagnostics.Add(new(key,"","",0,0,0,key,"上次查询尚未完成",null));
                return Task.CompletedTask;
            }
            return Task.Run(async () =>
            {
                try { if(!token.IsCancellationRequested) await work(); }
                catch(Exception ex){ diagnostics.Add(new(key,"","",0,0,0,key,ex.Message,null)); }
                finally { activeProviders.TryRemove(key,out _); }
            });
        }
        async Task Other(string provider,Func<Task<List<DeviceBatteryInfo>>> read)
        {
            try
            {
                foreach(var d in await read())
                {
                    devices.Add(d);
                    diagnostics.Add(new(d.Name,d.Hardware,"",0,0,0,d.Protocol,d.BatteryPercent is int pct ? pct+"%" : d.State==DeviceBatteryInfo.Disconnected ? d.State : "系统未返回有效电量",null));
                }
            }
            catch(Exception ex){ diagnostics.Add(new(provider,"","",0,0,0,provider,ex.Message,null)); }
        }
        var other=Task.WhenAll(Worker("PnP",()=>Other("Bluetooth PnP",BluetoothBatteryProvider.Pnp)),
            Worker("GATT",()=>Other("BLE GATT",BluetoothBatteryProvider.Gatt)),
            Worker("WGI",()=>Other("WGI",()=>Task.FromResult(GamepadBatteryProvider.WindowsControllers()))),
            Worker("XInput",()=>Other("XInput",()=>Task.FromResult(GamepadBatteryProvider.XInput()))));
        Endpoint[]? present=null;
        async Task ScanHid()
        {
            Endpoint[] endpoints=[];
            HidRule[] rules=[];
            await Worker("HID enumeration",() =>
            {
                present=endpoints=enumerate();
                try {rules=HidRule.Load();} catch(Exception ex){ diagnostics.Add(new("protocols.json","","",0,0,0,"自定义 HID",ex.Message,null)); }
                return Task.CompletedTask;
            }).ConfigureAwait(false);
            await Task.WhenAll(endpoints.GroupBy(e=>e.Group).Select(group=>Worker(group.Key,()=>
            {
                var found=new List<DeviceBatteryInfo>();
                bool supported=false, hasLongReading=false;
                foreach(var e in group.OrderByDescending(e=>e.Page==12 || e.Output==20))
                {
                    if(token.IsCancellationRequested) break;
                    string provider="HID",status="已枚举";
                    try
                    {
                        DeviceBatteryInfo? d=null;
                        if ((e.Vid == 0x2dc8 && e.Pid is 0x310b or 0x2069 || e.Path.Contains("&ig_",StringComparison.OrdinalIgnoreCase)) && e.Page==1 && e.Usage==5) {status="由系统手柄接口管理";continue;}
                        if(e.Hardware=="0B05:1939") {status="已排除 AURA";continue;}
                        var rule=rules.FirstOrDefault(r=>r!=null && r.Matches(e));
                        if(rule!=null){provider="自定义 HID";d=rule.Read(e);}
                        else if(rules.Select(r=>r?.BlockedReason(e)).FirstOrDefault(reason=>reason!=null) is string ruleWarning)
                        {
                            diagnostics.Add(new(e.Product,e.Hardware,$"{e.Page:X4}:{e.Usage:X4}",e.Input,e.Output,e.Feature,"自定义 HID",ruleWarning,e));
                        }
                        if(d==null && LogitechHidppProvider.Matches(e))
                        {
                            provider="HID++";supported=true;
                            if(e.Output==7 && hasLongReading){status="已从长端点读取";continue;}
                            var slotReadings=LogitechHidppProvider.Read(e,progress,token);
                            hasLongReading |= e.Output==20 && slotReadings.Count>0;
                            found.AddRange(slotReadings.Where(slot=>found.All(existing=>existing.Id!=slot.Id)));
                            status=found.Count==0?"接收器已连接，子设备未返回电量":string.Join(", ",found.Select(x=>x.Name+" "+x.BatteryPercent+"%"));
                        }
                        else if(d==null && ProtocolMatrix.Lookup(e)?.Family == Family.Moon)
                        {
                            provider="MOONDROP";supported=true;
                            if(found.Count==0) d=MoondropHeadsetProvider.Read(e);
                        }
                        else if(d==null && ProtocolMatrix.Lookup(e)?.Family == Family.AresonInput)
                        {status="与 FF02 电量查询配对";continue;}
                        else if(d==null && CompxAulaHidProvider.Matches(e))
                        {
                            provider=CompxAulaHidProvider.Protocol;
                            d=CompxAulaHidProvider.Read(e,group);
                        }
                        else if(d==null && (GameSirSapjoyHidProvider.Matches(e) || ProtocolMatrix.Listener(e)?.Family==Family.Sapjoy))
                        {
                            provider=GameSirSapjoyHidProvider.Protocol;supported=true;
                            d=GameSirSapjoyHidProvider.Read(e);
                        }
                        else if(d==null && VendorHidProviders.Match(e) is string vendor)
                        {provider=vendor;d=VendorHidProviders.Read(e,vendor);}
                        else if(d==null && e.Page==1 && e.Usage==5 && ((e.Vid==0x054c && e.Pid is 0x0ce6 or 0x0df2 or 0x05c4 or 0x09cc) || (e.Vid,e.Pid)==(0x057e,0x2009)))
                        {
                            provider="Gamepad HID";
                            using var io=new HidSession(e,false);
                            d=GamepadBatteryProvider.Parse(e,io.Exchange(null,r=>GamepadBatteryProvider.Parse(e,r)!=null));
                        }
                        else if(d==null) d=StandardHidBatteryProvider.Read(e);
                        if(d!=null){found.Add(d);provider=d.Protocol;status=d.BatteryPercent is int pct?pct+"%":d.State;}
                    }
                    catch(Exception ex){status=ex is OperationCanceledException?"查询超时":ex.Message;}
                    finally {diagnostics.Add(new(e.Product,e.Hardware,$"{e.Page:X4}:{e.Usage:X4}",e.Input,e.Output,e.Feature,provider,status,e));}
                }
                // The receiver itself remains present even when every wireless child is asleep.
                if(found.Count==0 && group.FirstOrDefault(e=>LogitechHidppProvider.Matches(e) && e.Page==0xff00 && e.Usage==2) is {} lightspeed)
                    found.Add(lightspeed.Device("HID++ 接收器",null,DeviceCategory.Generic,"子设备未返回电量") with {Name=lightspeed.Hardware=="046D:C543"?"Logitech LIGHTSPEED 接收器":"Logitech HID++ 接收器"});
                if(found.Count==0 && group.FirstOrDefault(CompxAulaHidProvider.Matches) is {} compx)
                    found.Add(CompxAulaHidProvider.Describe(compx,group,null,"子设备未返回电量"));
                if(found.Count==0 && group.FirstOrDefault(GameSirSapjoyHidProvider.Matches) is {} gamesir)
                    found.Add(GameSirSapjoyHidProvider.Describe(gamesir,null,"子设备未返回电量"));
                if(found.Count==0 && !supported && Generic(group.ToArray()) is {} generic) found.Add(generic);
                foreach(var d in found) devices.Add(d);
                return Task.CompletedTask;
            })));
        }
        try { await Task.WhenAll(ScanHid(),other).WaitAsync(token).ConfigureAwait(false); }
        catch(OperationCanceledException) when(token.IsCancellationRequested)
        { diagnostics.Add(new("扫描","","",0,0,0,"轮询","本轮超时，已返回完成的读数",null)); }
        var (readings,raw)=FinalizeRound(present,devices,cache);
        lastRaw=raw;
        if(cache.Warning is string warning) diagnostics.Add(new("cache.json","","",0,0,0,"电量缓存",warning,null));
        return Current=new(readings,diagnostics.OrderBy(d=>d.Hardware).ThenBy(d=>d.Usage).ToArray());
    }
    public static DeviceBatteryInfo? Generic(Endpoint[] group)
    {
        var flydigi=group.FirstOrDefault(e=>ProtocolMatrix.Lookup(e)?.Family==Family.FlydigiDInput && e.Product.Equals("Flydigi VADER3",StringComparison.OrdinalIgnoreCase));
        if(flydigi!=null) return flydigi.Device("Flydigi DInput",null,DeviceCategory.Gamepad,"未返回电量") with { Name="飞智 手柄" };
        var headset=group.FirstOrDefault(e=>e.Hardware=="0D8C:0331" &&
            e.Product.Equals("XIBERIA S21GS PRO",StringComparison.OrdinalIgnoreCase) &&
            e.Page==0xff82 && e.Usage==1 && e.Input==64 && e.Output==64);
        if(headset!=null) return headset.Device("XIBERIA USB HID",null,DeviceCategory.Headset,"接收器已识别 · 无电量数据");
        var endpoint=group.FirstOrDefault(e=>e.Hardware!="0B05:1939" && (e.Hardware=="3554:FA09" || VendorHidProviders.Match(e)!=null ||
            Regex.IsMatch(e.Product,@"2[.]4\s*g|wireless receiver|dongle|无线接收器",RegexOptions.IgnoreCase)));
        if(endpoint==null) return null;
        var category=BluetoothBatteryProvider.Category(endpoint.Product);
        if(category==DeviceCategory.Generic)
        {
            category=group.Select(e=>(e.Page,e.Usage) switch {(1,6)=>DeviceCategory.Keyboard,(1,2)=>DeviceCategory.Mouse,(1,5)=>DeviceCategory.Gamepad,(11,_)=>DeviceCategory.Headset,_=>DeviceCategory.Generic})
                .FirstOrDefault(c=>c!=DeviceCategory.Generic);
        }
        return endpoint.Device("2.4G 接收器",null,category,"已连接（2.4G 协议待适配）") with {Name=string.IsNullOrWhiteSpace(endpoint.Product)?endpoint.Hardware:endpoint.Product};
    }
}

public sealed class ScanPreview
{
    readonly DeviceBatteryInfo[] baseline;
    readonly Dictionary<string,DeviceBatteryInfo> arrived=new(StringComparer.OrdinalIgnoreCase);

    public ScanPreview(IReadOnlyList<DeviceBatteryInfo>? baseline = null) =>
        this.baseline=baseline is null ? [] : [..baseline];

    public DeviceBatteryInfo[] Add(DeviceBatteryInfo reading)
    {
        arrived[reading.Id]=reading;
        var combined=new List<DeviceBatteryInfo>(baseline.Length+arrived.Count);
        foreach(var prior in baseline)
        {
            if(arrived.ContainsKey(prior.Id)) continue;
            if(prior.Protocol=="HID++ 接收器" &&
               arrived.Keys.Any(id=>id.StartsWith(prior.Id+"/",StringComparison.OrdinalIgnoreCase)))
                continue;
            // Distinguish prior-round direct USB readings from live current-round readings:
            // only in an unambiguous 1:1 baseline does a newly arrived live receiver supersede a stale prior USB entry.
            if(BatteryMonitorService.IsHidppReading(prior) && prior.Connection=="USB" &&
               BatteryMonitorService.IsDirectUsbSlot(prior))
            {
                bool SameGroup(DeviceBatteryInfo d)=>BatteryMonitorService.IsHidppReading(d) &&
                    d.Category==prior.Category &&
                    string.Equals(d.Name.Trim(),prior.Name.Trim(),StringComparison.OrdinalIgnoreCase);
                if(baseline.Count(d=>SameGroup(d) && BatteryMonitorService.IsDirectUsbSlot(d))==1 &&
                   baseline.Count(d=>SameGroup(d) && !BatteryMonitorService.IsDirectUsbSlot(d))<=1 &&
                   arrived.Values.Any(d=>SameGroup(d) && !BatteryMonitorService.IsDirectUsbSlot(d) && d.State!=DeviceBatteryInfo.Sleeping))
                    continue;
            }
            combined.Add(prior);
        }
        combined.AddRange(arrived.Values);
        return BatteryMonitorService.Merge(combined);
    }
}
