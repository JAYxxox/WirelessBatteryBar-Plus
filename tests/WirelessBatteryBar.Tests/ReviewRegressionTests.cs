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
        Assert.True(rule.Matches(Endpoint));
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

    sealed class TemporaryFolder : IDisposable
    {
        public string Path {get;}=Directory.CreateTempSubdirectory("WBB test ").FullName;
        public void Dispose()=>Directory.Delete(Path,true);
    }
}
