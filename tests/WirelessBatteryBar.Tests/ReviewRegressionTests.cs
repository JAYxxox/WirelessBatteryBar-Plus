using System.IO.Pipes;
using System.Runtime.InteropServices;
using Xunit;
using WirelessBatteryBar.Core;

namespace WirelessBatteryBar.Tests;

public class ReviewRegressionTests
{
    static Endpoint Endpoint => new("path","group","Mouse",0x046d,0xc543,0xff00,2,20,20,0);
    static HidRule Rule => HidRule.Template(Endpoint) with { Enabled=true, Prefix="11 0A", Offset=2 };

    [Theory]
    [InlineData("0x11:0x0a")]
    [InlineData("11-0A")]
    [InlineData("110A")]
    [InlineData("0X11  0A")]
    public void RuleAcceptsByteFormats(string hex)
    {
        var rule=Rule with { Command=hex, Prefix=hex };
        Assert.False(rule.Matches(Endpoint));
        Assert.True((rule with { Command="" }).Matches(Endpoint));
        Assert.Equal(33,rule.Parse([17,10,33]));
    }
    [Theory]
    [InlineData("G0")]
    [InlineData("0x")]
    [InlineData("0x1:1")]
    [InlineData("--")]
    [InlineData("0A 0x17q8")]
    public void InvalidBytesNeverReachHardware(string hex)
    {
        foreach(var rule in new[]{Rule with { Prefix=hex },Rule with { Command=hex }})
        {
            Assert.False(rule.Matches(Endpoint));
            Assert.Null(rule.Parse([17,10,33]));
        }
    }

    [Fact]
    public void SlotsAreSerialAndCaptureDecodesAsUnifiedBattery()
    {
        var slots=new List<byte>();
        byte[] Exchange(byte[] request,Func<byte[],bool> accepts)
        {
            byte index=request[1];
            byte[] response=[0x11,index,request[2],request[3],0,0,0];
            if(request[2]==0 && request[3]==0x1a)
            {
                slots.Add(index);
                if(index==3) throw new OperationCanceledException();
                if(index is 1 or 4){response[4]=2; response[6]=0xaa;}
                else response=[0x11,index,0x8f,0,0x1a,9,0];
            }
            else if(index is not (1 or 4)) throw new InvalidOperationException("Offline slot was queried twice");
            else if(request[2]==0 && request[4]==0x10 && request[5]==4) response[4]=7;
            else if(request[2]==7) response=[0x11,index,7,0x1a,0x33,4,0];
            Assert.True(accepts(response));
            var foreign=(byte[])response.Clone(); foreign[1]++;
            Assert.False(accepts(foreign));
            return response;
        }
        var devices=LogitechHidppProvider.ReadSlots(Endpoint,Exchange,token:TestContext.Current.CancellationToken);
        Assert.Equal(new byte[]{1,2,3,3,4,5,6,255},slots);
        Assert.Equal(new[]{"group/1","group/4"},devices.Select(d=>d.Id));
        Assert.All(devices,d=>{Assert.Equal(51,d.BatteryPercent);Assert.Equal("放电中",d.State);});
    }

    [Fact]
    public void StartupRequiresActualQuotedAppHost()
    {
        using var dir=new TemporaryFolder();
        File.WriteAllText(Path.Combine(dir.Path,"dotnet.exe"),"");
        Assert.Null(SettingsStore.StartupCommand(dir.Path));
        var exe=Path.Combine(dir.Path,"WirelessBatteryBar.App.exe");
        File.WriteAllText(exe,"");
        Assert.Equal("\""+exe+"\"",SettingsStore.StartupCommand(dir.Path));
    }

    [Fact]
    public void HidAndSetupApiLayoutsMatchWindowsHeaders()
    {
        Assert.Equal(64,Marshal.SizeOf<Native.HidpCaps>());
        Assert.Equal((IntPtr)2,Marshal.OffsetOf<Native.HidpCaps>("UsagePage"));
        Assert.Equal((IntPtr)4,Marshal.OffsetOf<Native.HidpCaps>("InputLength"));
        Assert.Equal((IntPtr)44,Marshal.OffsetOf<Native.HidpCaps>("LinkNodes"));
        Assert.Equal(IntPtr.Size==8?32:28,Marshal.SizeOf<Native.DeviceData>());
        Assert.Equal(6,Native.DetailHeaderSize(4));
        Assert.Equal(8,Native.DetailHeaderSize(8));
    }

    [Fact]
    public async Task PendingNativeReadTimesOutAndClosesSession()
    {
        string name="wbb-"+Guid.NewGuid().ToString("N");
        using var server=new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous,4096,4096);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(3));
        var connected=server.WaitForConnectionAsync(deadline.Token);
        using var session=new HidSession(Endpoint with {Path=@"\\.\pipe\"+name},true);
        await connected;
        var write=server.WriteAsync(new byte[]{17,9,51},deadline.Token);
        Assert.Equal(new byte[]{17,9,51},session.Exchange(null,_=>true));
        await write;
        Assert.Throws<OperationCanceledException>(()=>session.Exchange(null,_=>true,25));
        Assert.True(session.Handle.IsClosed);
        Assert.Throws<ObjectDisposedException>(()=>session.Exchange(null,_=>true,25));
    }

    [Fact]
    public async Task StalledEnumerationDoesNotQueueWorkersOrHoldNextPoll()
    {
        using var release=new ManualResetEventSlim();
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls=0;
        var monitor=new BatteryMonitorService(()=>
        {
            Interlocked.Increment(ref calls);started.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(5));return [];
        },TimeSpan.FromMilliseconds(250));
        var first=monitor.ScanAsync();
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(3),TestContext.Current.CancellationToken);
            Assert.Same(first,monitor.ScanAsync());
            var snapshot=await first.WaitAsync(TimeSpan.FromSeconds(3),TestContext.Current.CancellationToken);
            Assert.Contains(snapshot.Diagnostics,row=>row.Status.Contains("本轮超时"));
            await monitor.ScanAsync().WaitAsync(TimeSpan.FromSeconds(3),TestContext.Current.CancellationToken);
            Assert.Equal(1,calls);
        }
        finally { release.Set(); }
    }

    [Fact]
    public void StartupPrefersRunningExecutableAndSkipsDotnet()
    {
        using var dir=new TemporaryFolder();
        var single=Path.Combine(dir.Path,"WirelessBatteryBar.exe");
        var host=Path.Combine(dir.Path,"WirelessBatteryBar.App.exe");
        var dotnet=Path.Combine(dir.Path,"DOTNET.exe");
        foreach(var file in new[]{single,host,dotnet}) File.WriteAllText(file,"");
        Assert.Equal($"\"{single}\"",SettingsStore.StartupCommand(dir.Path,dotnet));
        Assert.Equal($"\"{host}\"",SettingsStore.StartupCommand(dir.Path,host));
        Assert.Equal($"\"{single}\"",SettingsStore.StartupCommand(dir.Path,single));
    }

    [Fact]
    public void SleepingSlotsSurviveRestartButNotRemoval()
    {
        using var dir=new TemporaryFolder();
        var path=Path.Combine(dir.Path,"cache.json");
        File.WriteAllText(path,"{");
        var cache=new ReceiverCache(path);
        var mouse=Endpoint.Device("HID++",51,DeviceCategory.Mouse) with {Id="group/1",Name="PRO 2 LIGHTSPEED"};
        var placeholder=Endpoint.Device("HID++ 接收器",null,DeviceCategory.Generic);
        cache.Apply([Endpoint],[mouse]);
        var sleeping=mouse with {State="休眠中 · 上次读数"};
        Assert.Equal(sleeping,Assert.Single(cache.Apply([Endpoint],[placeholder])));
        cache=new ReceiverCache(path);
        Assert.Equal(sleeping,Assert.Single(cache.Apply([Endpoint],[])));
        var other=mouse with {Id="group/2",BatteryPercent=92};
        Assert.Contains(sleeping,cache.Apply([Endpoint],[other]));
        var fresh=mouse with {BatteryPercent=49};
        Assert.Contains(fresh,cache.Apply([Endpoint],[fresh]));
        Assert.Empty(cache.Apply([Endpoint with { Group="another" }],[]));
        Assert.Empty(new ReceiverCache(path).Apply([Endpoint],[]));
        cache.Apply([Endpoint],[mouse]);
        Assert.Empty(cache.Apply([],[]));
        Assert.Empty(cache.Apply([Endpoint],[]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RetryOncePerSlot(bool timeout)
    {
        int calls=0;
        byte[] Exchange(byte[] request,Func<byte[],bool> accept)
        {
            if(request[1]==1)
            {
                calls++;
                if(timeout) throw new OperationCanceledException();
                throw new IOException();
            }
            return [17,request[1],0x8f,0,0x1a,9,0];
        }
        Assert.Empty(LogitechHidppProvider.ReadSlots(Endpoint,Exchange,token:TestContext.Current.CancellationToken));
        Assert.Equal(2,calls);
    }

    [Fact]
    public void ReadOnlyProfileFallsBackAcrossProcesses()
    {
        using var dir=new TemporaryFolder();
        var blocked=Path.Combine(dir.Path,"blocked");
        File.WriteAllText(blocked,"");
        string path=Path.Combine(blocked,"cache.json"), fallback=Path.Combine(dir.Path,"cache.json");
        var cache=new ReceiverCache(path,fallback);
        var mouse=Endpoint.Device("HID++",51,DeviceCategory.Mouse) with {Id="group/1"};
        cache.Apply([Endpoint],[mouse]);
        Assert.Contains(fallback,cache.Warning);
        var restarted=new ReceiverCache(path,fallback);
        Assert.Equal(mouse with {State=DeviceBatteryInfo.Sleeping},Assert.Single(restarted.Apply([Endpoint],[])));
        restarted.Apply([],[]);
        Assert.Empty(new ReceiverCache(path,fallback).Apply([Endpoint],[]));
    }

    [Fact]
    public void TimestampOnlyChangesRefreshMemoryWithoutRewritingTheCache()
    {
        using var dir=new TemporaryFolder();
        var path=Path.Combine(dir.Path,"cache.json");
        var cache=new ReceiverCache(path);
        var first=Endpoint.Device("HID++",51,DeviceCategory.Mouse);
        cache.Apply([Endpoint],[first]);
        var original=File.ReadAllText(path);
        var latest=first with {Updated=first.Updated.AddMinutes(5)};
        cache.Apply([Endpoint],[latest]);
        Assert.Equal(original,File.ReadAllText(path));
        var sleeping=Assert.Single(cache.Apply([Endpoint],[]));
        Assert.Equal(latest.Updated,sleeping.Updated);
        Assert.Equal(DeviceBatteryInfo.Sleeping,sleeping.State);
        cache.Apply([Endpoint],[latest with {BatteryPercent=50}]);
        Assert.Equal(50,Assert.Single(new ReceiverCache(path).Apply([Endpoint],[])).BatteryPercent);
    }

    [Fact]
    public void LogitechDirectUsbUsesFF43AndSingleSlot255()
    {
        var wired=new Endpoint("hid#c09a&mi_02","wired-group","PRO 2 MOUSE",0x046d,0xc09a,0xff43,0x0302,20,20,0);
        Assert.True(LogitechHidppProvider.Matches(wired));
        var queried=new List<byte>();
        var devices=LogitechHidppProvider.ReadSlots(wired,(frame,accept)=>
        {
            queried.Add(frame[1]);
            byte[] reply=frame switch
            {
                [0x11,255,0,0x1a,..]=>[0x11,255,0,0x1a,4,2,0xaa,0,0,0,0,0,0,0,0,0,0,0,0,0],
                [0x11,255,0,0x0a,0,5,..]=>[0x11,255,0,0x0a,3,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],
                [0x11,255,3,0x0a,..]=>[0x11,255,3,0x0a,16,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],
                [0x11,255,3,0x1a,0,..]=>[0x11,255,3,0x1a,.."PRO 2 LIGHTSPEED"u8],
                [0x11,255,3,0x2a,..]=>[0x11,255,3,0x2a,3,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],
                [0x11,255,0,0x0a,0x10,4,..]=>[0x11,255,0,0x0a,7,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],
                [0x11,255,7,0x1a,..]=>[0x11,255,7,0x1a,99,8,1,0,0,0,0,0,0,0,0,0,0,0,0,0],
                _=>[0x11,frame[1],0x8f,frame[2],frame[3],9,0,0,0,0,0,0,0,0,0,0,0,0,0,0]
            };
            Assert.True(accept(reply));
            return reply;
        },token:TestContext.Current.CancellationToken);
        Assert.All(queried,slot=>Assert.Equal((byte)255,slot));
        var d=Assert.Single(devices);
        Assert.Equal("PRO 2 LIGHTSPEED",d.Name);
        Assert.Equal("USB",d.Connection);
        Assert.Equal(99,d.BatteryPercent);
        Assert.Equal("充电中",d.State);
    }

    [Fact]
    public void MergePrefersLiveWiredHidppOverSleepingWirelessCounterpart()
    {
        var sleeping=new DeviceBatteryInfo("recv/1","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"2.4G","HID++ 2.0 / 1004",51,"046D:C543",DeviceBatteryInfo.Sleeping);
        var charging=new DeviceBatteryInfo("usb/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",99,"046D:C09A","充电中");
        var merged=Assert.Single(BatteryMonitorService.Merge([sleeping,charging]));
        Assert.Equal("recv/1",merged.Id);
        Assert.Equal("USB",merged.Connection);
        Assert.Equal(99,merged.BatteryPercent);
        Assert.Equal("充电中",merged.State);
        Assert.Equal("046D:C09A",merged.Hardware);
    }

    [Fact]
    public void ScanPreviewDoesNotDuplicateRawWiredHidppBaseline()
    {
        var sleeping=new DeviceBatteryInfo("recv/1","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"2.4G","HID++ 2.0 / 1004",51,"046D:C543",DeviceBatteryInfo.Sleeping);
        var priorWired=new DeviceBatteryInfo("usb/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",99,"046D:C09A","充电中");
        var incoming=new DeviceBatteryInfo("usb/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",100,"046D:C09A","已充满");
        var preview=new ScanPreview([sleeping,priorWired]).Add(incoming);
        var d=Assert.Single(preview);
        Assert.Equal("recv/1",d.Id);
        Assert.Equal("USB",d.Connection);
        Assert.Equal(100,d.BatteryPercent);
        Assert.Equal("已充满",d.State);
    }

    [Fact]
    public void ScanPreviewHandlesUsbTransitionsAndAllThreeDevicePermutationsWithHiddenFilter()
    {
        var a=new DeviceBatteryInfo("a/1","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"2.4G","HID++ 2.0 / 1004",11,"046D:C543","放电中");
        var u=new DeviceBatteryInfo("u/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",99,"046D:C09A","充电中");
        var v=new DeviceBatteryInfo("v/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",44,"046D:C09A","充电中");

        // Both A->U and U->A converge to final Merge([A, U]) = a/1 USB 99%.
        foreach(var order in new[]{new[]{a,u},new[]{u,a}})
        {
            var preview=new ScanPreview();
            DeviceBatteryInfo[] shown=[];
            foreach(var item in order) shown=preview.Add(item);
            var single=Assert.Single(shown);
            Assert.Equal("a/1",single.Id);
            Assert.Equal("USB",single.Connection);
            Assert.Equal(99,single.BatteryPercent);
        }

        // All 6 permutations of (A, U, V) converge to final Merge([A, U, V]) = 3 devices,
        // and hiding a/1 leaves the exact same 2 USB devices in every permutation.
        var expected=BatteryMonitorService.Merge([a,u,v]);
        Assert.Equal(3,expected.Length);
        var settings=new AppSettings{HiddenDevices=["a/1"]};
        var expectedVisible=settings.Visible(expected).Select(d=>d.Id).OrderBy(x=>x).ToArray();
        Assert.Equal(["u/255","v/255"],expectedVisible);

        DeviceBatteryInfo[][] permutations=[
            [a,u,v],[a,v,u],[u,a,v],[u,v,a],[v,a,u],[v,u,a]
        ];
        foreach(var perm in permutations)
        {
            var preview=new ScanPreview();
            DeviceBatteryInfo[] shown=[];
            foreach(var item in perm) shown=preview.Add(item);
            Assert.Equal(expected.Select(d=>(d.Id,d.Connection,d.BatteryPercent)),
                shown.Select(d=>(d.Id,d.Connection,d.BatteryPercent)));
            Assert.Equal(expectedVisible,settings.Visible(shown).Select(d=>d.Id).OrderBy(x=>x).ToArray());
        }

        // Unplugging USB in next round replaces stale prior USB with newly arrived live 2.4G reading.
        var unplugged=Assert.Single(new ScanPreview([a with {State=DeviceBatteryInfo.Sleeping},u]).Add(a with {BatteryPercent=99}));
        Assert.Equal("a/1",unplugged.Id);
        Assert.Equal("2.4G",unplugged.Connection);
        Assert.Equal(99,unplugged.BatteryPercent);
    }

    [Fact]
    public void LogitechDirectUsbRejectsUnverifiedFF43UsageAndLength()
    {
        Assert.True(LogitechHidppProvider.Matches(new Endpoint("mi_02","g1","PRO 2 MOUSE",0x046d,0xc09a,0xff43,0x0302,20,20,0)));
        Assert.True(LogitechHidppProvider.Matches(new Endpoint("mi_02","g2","G PRO X",0x046d,0xc094,0xff43,0x0202,20,20,0)));
        Assert.False(LogitechHidppProvider.Matches(new Endpoint("p3","g3","Unknown",0x046d,0xeeee,0xff43,0xdead,20,20,0)));
        Assert.False(LogitechHidppProvider.Matches(new Endpoint("p4","g4","Unknown",0x046d,0xeeee,0xff43,0xdead,7,7,0)));
        Assert.False(LogitechHidppProvider.Matches(new Endpoint("mi_02","g5","PRO 2 MOUSE",0x046d,0xc09a,0xff43,0x0301,7,7,0)));
        Assert.False(LogitechHidppProvider.Matches(new Endpoint("p6","g6","Other Vendor",0x1234,0xc09a,0xff43,0x0302,20,20,0)));
    }

    [Fact]
    public void LogitechDirectUsbHidpp10FallbackUsesUsbConnection()
    {
        var wired=new Endpoint("hid#c09a&mi_02","wired-group","PRO 2 MOUSE",0x046d,0xc09a,0xff43,0x0302,20,20,0);
        var devices=LogitechHidppProvider.ReadSlots(wired,(frame,accept)=>
        {
            byte[] reply=frame switch
            {
                [0x11,255,0,0x1a,..]=>[0x11,255,0x8f,0,0x1a,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0],
                [0x11,255,0x81,0x0d,..]=>[0x11,255,0x81,0x0d,85,0x30,0,0,0,0,0,0,0,0,0,0,0,0,0,0],
                _=>[0x11,frame[1],0x8f,frame[2],frame[3],9,0,0,0,0,0,0,0,0,0,0,0,0,0,0]
            };
            Assert.True(accept(reply));
            return reply;
        },token:TestContext.Current.CancellationToken);
        var d=Assert.Single(devices);
        Assert.Equal("USB",d.Connection);
        Assert.Equal(85,d.BatteryPercent);
        Assert.Equal("充电中",d.State);
    }

    [Fact]
    public void MergeAndPreviewKeepAmbiguousMultipleReceiversAndMultipleUsbDistinct()
    {
        var a=new DeviceBatteryInfo("a/1","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"2.4G","HID++ 2.0 / 1004",11,"046D:C543","放电中");
        var b=new DeviceBatteryInfo("b/1","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"2.4G","HID++ 2.0 / 1004",66,"046D:C543","放电中");
        var u1=new DeviceBatteryInfo("u1/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",99,"046D:C09A","充电中");
        var u2=new DeviceBatteryInfo("u2/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",80,"046D:C09A","充电中");

        var mergedAbU=BatteryMonitorService.Merge([a,b,u1]);
        var mergedBaU=BatteryMonitorService.Merge([b,a,u1]);
        Assert.Equal(3,mergedAbU.Length);
        Assert.Equal(3,mergedBaU.Length);
        Assert.Equal(mergedAbU.Select(d=>d.Id).OrderBy(x=>x),mergedBaU.Select(d=>d.Id).OrderBy(x=>x));

        Assert.Equal(3,new ScanPreview([a,b]).Add(u1).Length);
        Assert.Equal(2,BatteryMonitorService.Merge([u1,u2]).Length);
        Assert.Equal(2,new ScanPreview([u1]).Add(u2).Length);
        Assert.Equal(3,new ScanPreview([a,u1]).Add(u2).Length);
    }

    [Fact]
    public void ScanPreviewCollapsesReceiverReadingWithUsbWhenPlaceholderWasPresent()
    {
        var placeholder=new DeviceBatteryInfo("a","Logitech LIGHTSPEED 接收器",DeviceCategory.Generic,"2.4G","HID++ 接收器",null,"046D:C543","子设备未返回电量");
        var wired=new DeviceBatteryInfo("u/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",99,"046D:C09A","充电中");
        var receiverReading=new DeviceBatteryInfo("a/1","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"2.4G","HID++ 2.0 / 1004",99,"046D:C543","放电中");
        var preview=new ScanPreview([placeholder,wired]).Add(receiverReading);
        var d=Assert.Single(preview);
        Assert.Equal("a/1",d.Id);
        Assert.Equal("2.4G",d.Connection);
        Assert.Equal(99,d.BatteryPercent);
    }

    [Fact]
    public void FinalizeRoundCachesRawWirelessReadingBeforeMergingWithUsb()
    {
        using var temp=new TemporaryFolder();
        var cache=new ReceiverCache(Path.Combine(temp.Path,"cache.json"));
        var recvEp=new Endpoint("hid#c543","a","USB Receiver",0x046d,0xc543,0xff00,2,20,20,0);
        var usbEp=new Endpoint("hid#c09a&mi_02","u","PRO 2 MOUSE",0x046d,0xc09a,0xff43,0x0302,20,20,0);
        var wireless=new DeviceBatteryInfo("a/1","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"2.4G","HID++ 2.0 / 1004",11,"046D:C543","放电中");
        var wired=new DeviceBatteryInfo("u/255","PRO 2 LIGHTSPEED",DeviceCategory.Mouse,"USB","HID++ 2.0 / 1004",99,"046D:C09A","充电中");

        var (round1,raw1)=BatteryMonitorService.FinalizeRound([recvEp,usbEp],[wireless,wired],cache);
        var shown1=Assert.Single(round1);
        Assert.Equal("a/1",shown1.Id);
        Assert.Equal("USB",shown1.Connection);
        Assert.Equal(99,shown1.BatteryPercent);
        Assert.Equal(2,raw1.Length);

        var placeholder=new DeviceBatteryInfo("a","Logitech LIGHTSPEED 接收器",DeviceCategory.Generic,"2.4G","HID++ 接收器",null,"046D:C543","子设备未返回电量");
        var (round2,_)=BatteryMonitorService.FinalizeRound([recvEp],[placeholder],cache);
        var shown2=Assert.Single(round2);
        Assert.Equal("a/1",shown2.Id);
        Assert.Equal("2.4G",shown2.Connection);
        Assert.Equal(11,shown2.BatteryPercent);
        Assert.Equal(DeviceBatteryInfo.Sleeping,shown2.State);
    }

    [Fact]
    public void PollIntervalsSupportOneSecondRealtimeAndClampBounds()
    {
        Assert.Contains(1,AppSettings.PollIntervals);
        Assert.Contains(5,AppSettings.PollIntervals);
        Assert.Equal(1,AppSettings.ClampInterval(0));
        Assert.Equal(1,AppSettings.ClampInterval(1));
        Assert.Equal(5,AppSettings.ClampInterval(5));
        Assert.Equal(120,AppSettings.ClampInterval(999));

        using var temp=new TemporaryFolder();
        var primary=Path.Combine(temp.Path,"settings.json");
        var fallback=Path.Combine(temp.Path,"fallback.json");
        SettingsStore.Save(new AppSettings{Interval=1},primary,fallback);
        Assert.Equal(1,SettingsStore.Load(primary,fallback).Interval);
    }

    sealed class TemporaryFolder : IDisposable
    {
        public string Path {get;}=Directory.CreateTempSubdirectory("WBB test ").FullName;
        public void Dispose()=>Directory.Delete(Path,true);
    }
}
