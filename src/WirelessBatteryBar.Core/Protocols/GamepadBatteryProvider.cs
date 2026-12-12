using Windows.Devices.Power;
using Windows.Gaming.Input;
using Windows.System.Power;
using System.Runtime.InteropServices;
namespace WirelessBatteryBar.Core;
public static class GamepadBatteryProvider
{
    [StructLayout(LayoutKind.Sequential)] struct Battery {public byte Type,Level;}
    [DllImport("xinput1_4")] static extern uint XInputGetBatteryInformation(uint slot,byte dev,out Battery battery);
    internal static List<DeviceBatteryInfo> XInput()
    {
        var devices=new List<DeviceBatteryInfo>();
        for(uint slot=0;slot<4;slot++)
        {
            if(XInputGetBatteryInformation(slot,0,out var b)!=0 || b.Type==0 || b.Level>3) continue;
            devices.Add(new($"xinput/{slot}",$"Xbox 控制器 {slot+1}",DeviceCategory.Gamepad,b.Type==1?"USB":"2.4G","XInput 1.4",
                b.Type==1?null:new[]{10,35,70,100}[b.Level],IsApproximate:b.Type!=1));
        }
        return devices;
    }
    internal static DeviceBatteryInfo[] IdentifyFlydigi(Endpoint[] endpoints,DeviceBatteryInfo[] devices)
    {
        var pads=endpoints.Where(e=>e.Page==1 && e.Usage==5 && e.Path.Contains("&ig_",StringComparison.OrdinalIgnoreCase)).ToArray();
        var slots=devices.Where(d=>d.Protocol=="XInput 1.4").ToArray();
        if(pads.Length!=1 || slots.Length!=1 || pads[0].Hardware!="045E:028E" ||
            !pads[0].Product.Equals("Controller (Flydigi VADER3)",StringComparison.OrdinalIgnoreCase)) return devices;
        var e=pads[0];
        var pad=slots[0] with {Id=e.Group,Name="Flydigi 手柄",Hardware=e.Hardware,Connection="2.4G",
            State=slots[0].BatteryPercent.HasValue ? slots[0].State : "已识别 · 无电量数据"};
        return devices.Select(d=>d==slots[0]?pad:d).ToArray();
    }

    internal const string Wgi = "Windows.Gaming.Input";

    internal static int? Percent(string hardware, int? remaining, int? full)
    {
        if (full is not > 0 || remaining is not >= 0 || remaining > full) return null;
        // Common XInput placeholder capacities, including G7 Pro's fixed 10%.
        if (full == 1000 && (remaining == 1000 || (hardware == "3537:6701" && remaining == 100)))
            return null;
        return (int)Math.Round(100d * remaining.Value / full.Value);
    }

    internal static List<DeviceBatteryInfo> WindowsControllers()
    {
        var devices = new List<DeviceBatteryInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(RawGameController controller, Gamepad? pad)
        {
            try
            {
                var id = controller.NonRoamableId;
                if (string.IsNullOrWhiteSpace(id) || seen.Contains(id)) return;
                string hardware = $"{controller.HardwareVendorId:X4}:{controller.HardwareProductId:X4}";
                var report = pad?.TryGetBatteryReport();
                int? Level(BatteryReport? r) => r==null || r.Status==BatteryStatus.NotPresent ? null :
                    Percent(hardware, r.RemainingCapacityInMilliwattHours,r.FullChargeCapacityInMilliwattHours);
                if (Level(report) == null) report = controller.TryGetBatteryReport();
                var pct = Level(report);
                // Preserve identity even for placeholder reports, until the XInput/HID join.
                if (!pct.HasValue && pad == null) return;
                string state = report?.Status switch
                {
                    BatteryStatus.Charging => "充电中",
                    BatteryStatus.Discharging => "放电中",
                    BatteryStatus.Idle when pct == 100 => "已充满",
                    _ => "已连接"
                };
                seen.Add(id);
                devices.Add(new((pad == null ? "raw/" : "wgi/") + id, controller.DisplayName,
                    DeviceCategory.Gamepad, controller.IsWireless ? "无线" : "USB", Wgi, pct, hardware, state));
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
            { /* A controller may disappear between enumeration and report retrieval. */ }
        }
        try
        {
            foreach (var pad in Gamepad.Gamepads)
                if (RawGameController.FromGameController(pad) is {} raw) Add(raw, pad);
            foreach (var raw in RawGameController.RawGameControllers)
                Add(raw, Gamepad.FromGameController(raw));
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        { /* WinRT controller collection can reject access while devices are transitioning. */ }
        return devices;
    }

    internal static void Deduplicate(List<DeviceBatteryInfo> devices)
    {
        var pads = devices.Where(d => d.Category == DeviceCategory.Gamepad).ToArray();
        var slots = pads.Where(d => d.Protocol == "XInput 1.4").ToArray();
        var mapped = pads.Where(d => d.Protocol == Wgi && d.Id.StartsWith("wgi/")).ToArray();
        // XInput has no stable hardware ID. Never use enumeration order to pair multiple pads.
        foreach (var group in pads.Where(d => d.Hardware.Length > 0).GroupBy(d => d.Hardware))
        {
            var wgi = group.Where(d => d.Protocol == Wgi).ToArray();
            var hid = group.Where(d => d.Protocol != Wgi && d.Protocol != "XInput 1.4").ToArray();
            if (wgi.Length != 1 || hid.Length != 1) continue;
            var h = hid[0];
            if (!wgi[0].BatteryPercent.HasValue) continue;
            devices.Remove(wgi[0]);
            if (h.BatteryPercent == null || h.IsApproximate || h.State == DeviceBatteryInfo.Sleeping)
            {
                devices.Remove(h);
                devices.Add(wgi[0] with { Id = h.Id });
            }
        }
        devices.RemoveAll(d => d.Protocol == Wgi && !d.BatteryPercent.HasValue);
        if (slots.Length != 1 || mapped.Length != 1) return;
        var pad = mapped[0];
        // A placeholder identifies the slot but cannot replace its reading on its own.
        var hardwareMatches = pads.Where(d => d.Protocol != Wgi && d.Protocol != "XInput 1.4" &&
            d.Hardware == pad.Hardware && d.BatteryPercent.HasValue).ToArray();
        if (pad.BatteryPercent.HasValue || hardwareMatches.Length == 1)
            devices.Remove(slots[0]);
    }

    public static DeviceBatteryInfo? Parse(Endpoint e,byte[] r)
    {
        if(r.Length==0) return null;
        if(e.Vid==0x057e && e.Pid==0x2009 && r is [0x30,_,_,..])
        {
            int code=(r[2]>>4)&14;
            return code<=8 ? e.Device("Switch Pro",code*100/8,DeviceCategory.Gamepad,(r[2]&16)!=0?"充电中":"放电中") with {IsApproximate=true,Connection=e.Path.Contains("bth",StringComparison.OrdinalIgnoreCase)?"蓝牙":"USB"} : null;
        }
        bool dual=e.Pid is 0x0ce6 or 0x0df2;
        int pos=(dual,r[0]) switch {(true,1)=>53,(true,0x31)=>54,(false,1)=>30,(false,0x11)=>32,_=>int.MaxValue};
        if(r.Length<=pos || (r[pos]&15)>10) return null;
        int charge=r[pos]>>4;
        return e.Device(dual?"DualSense":"DualShock 4",Math.Min(100,(r[pos]&15)*10),DeviceCategory.Gamepad,
            charge==1?"充电中":charge==2?"已充满":"放电中") with {IsApproximate=true,Connection=r[0]==1?"USB":"蓝牙"};
    }
}
