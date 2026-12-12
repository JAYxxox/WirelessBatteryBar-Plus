using System.Runtime.InteropServices;
using WirelessBatteryBar.Core;
using Xunit;
using Caps = WirelessBatteryBar.Core.StandardHidBatteryProvider.ValueCaps;

namespace WirelessBatteryBar.Tests;

public class MatrixTests
{
    static Endpoint EndpointOf(Port p) => new($"hid#vid_{p.Vid:x4}&pid_{p.Pid:x4}&mi_{p.Mi:x2}&col01#unit",
        "group", "test", p.Vid, p.Pid, p.Page, p.Usage, p.Input, p.Output, p.Feature);

    static Endpoint For(int vid, int pid) => EndpointOf(ProtocolMatrix.Active.Keys.Single(p => p.Vid==vid && p.Pid==pid));

    [Fact]
    public void EveryWriteRouteRequiresAllDescriptorFields()
    {
        Assert.NotEmpty(ProtocolMatrix.Active);
        foreach (var (port, profile) in ProtocolMatrix.Active)
        {
            var e=EndpointOf(port);
            Assert.Equal(profile,ProtocolMatrix.Lookup(e));
            Assert.Null(ProtocolMatrix.Listener(e));
            foreach (var other in new[] { e with { Vid=0 }, e with { Pid=0xeeee },
                e with { Page=0xdead }, e with { Usage=0xbeef }, e with { Input=e.Input+1 },
                e with { Output=e.Output+1 }, e with { Feature=e.Feature+1 },
                e with { Path="mi_ff" }, e with { Path="missing" }, e with { Path="mi_010" },
                e with { Vid=0x0b05,Pid=0x1939 } })
                Assert.Null(ProtocolMatrix.Lookup(other));
            if (VendorHidProviders.Query(e) is {} bytes) Assert.InRange(bytes.Length,1,e.Output);
        }
    }

    [Fact]
    public void UnverifiedSapjoyLinksCanOnlyListen()
    {
        var port=For(0x3537,0x103e);
        foreach (int id in new[] {0x100e,0x1050})
        {
            var cable=port with {Pid=id};
            Assert.Equal(Family.Sapjoy,ProtocolMatrix.Listener(cable)?.Family);
            Assert.False(GameSirSapjoyHidProvider.Matches(cable));
            Assert.Null(ProtocolMatrix.Lookup(cable));
        }
        var malformed=new byte[64];
        Convert.FromHexString("06400A0103011100000000000064").CopyTo(malformed,0);
        Assert.Null(GameSirSapjoyHidProvider.Parse(malformed));
        malformed[1]=14;
        Assert.Null(GameSirSapjoyHidProvider.Parse(malformed[..15]));
    }

    [Fact]
    public void WindowsValueLayoutMatchesHidpi()
    {
        Assert.Equal(72, Marshal.SizeOf<Caps>());
        Assert.Equal(6, Marshal.OffsetOf<Caps>(nameof(Caps.LinkCollection)).ToInt32());
        Assert.Equal(12, Marshal.OffsetOf<Caps>(nameof(Caps.IsRange)).ToInt32());
        Assert.Equal(40, Marshal.OffsetOf<Caps>(nameof(Caps.LogicalMin)).ToInt32());
        Assert.Equal(56, Marshal.OffsetOf<Caps>(nameof(Caps.UsageMin)).ToInt32());
        Assert.Equal(58, Marshal.OffsetOf<Caps>(nameof(Caps.UsageMax)).ToInt32());
    }

    [Fact]
    public void CompxSplitRequiresUniqueSibling()
    {
        var ports=ProtocolMatrix.Active.Keys.Where(p=>p.Vid==0x25a7).Select(EndpointOf).ToArray();
        var tx=ports.Single(p=>p.Feature==17);
        var rx=ports.Single(p=>p.Input==17);
        Assert.Null(CompxAulaHidProvider.ReplyPort(tx,[tx,rx with { Group="other" }]));
        Assert.Null(CompxAulaHidProvider.ReplyPort(tx,[tx,rx,rx]));
        Assert.Equal(rx,CompxAulaHidProvider.ReplyPort(tx,ports));
        Assert.Equal((80,"放电中"),CompxAulaHidProvider.Parse(Convert.FromHexString("090400000002080000000000000000003E"),17));
        Assert.Equal(0x5e,CompxAulaHidProvider.Request(20,true)[19]);
        Assert.False(CompxAulaHidProvider.Matches(tx with { Pid=0xfa09 }));
    }

    [Theory]
    [InlineData(0x1f)]
    [InlineData(0x3f)]
    [InlineData(0xff)]
    [InlineData(0x9f)]
    public void RazerChecksMailboxAndXor(byte transaction)
    {
        var packet=VendorHidProviders.RazerQuery(transaction,0x80);
        Assert.Equal(0x85,packet[89]);
        Assert.Null(VendorHidProviders.RazerValue(packet,transaction,0x80));
        packet[1]=2; packet[10]=171; packet[89]^=171;
        Assert.Equal(171,VendorHidProviders.RazerValue(packet,transaction,0x80));
        Assert.Equal(171,VendorHidProviders.RazerValue(packet[1..],transaction,0x80));
        Assert.Null(VendorHidProviders.RazerValue(packet,transaction,0x84));
        Assert.Null(VendorHidProviders.RazerValue(packet,0,0x80));
        packet[88]^=1;
        Assert.Null(VendorHidProviders.RazerValue(packet,transaction,0x80));
    }

    static DeviceBatteryInfo? Parse(Endpoint e, byte[] data)
        => VendorHidProviders.Parse(e,VendorHidProviders.Match(e)!,data);

    [Theory]
    [InlineData(0x1b1c,0x0a55,"6400CEB102",78)]
    [InlineData(0x1038,0x1838,"00D284",15)]
    [InlineData(0x1038,0x1840,"00D215",100)]
    [InlineData(0x1038,0x1830,"00AA4C0001",76)]
    [InlineData(0x1038,0x22a1,"00B0033201",50)]
    [InlineData(0x1038,0x2232,"00B001004400",68)]
    [InlineData(0x1038,0x2244,"01B00000000064000000000000000202",100)]
    [InlineData(0x03f0,0x08be,"51024300000080",67)]
    [InlineData(0x03f0,0x028e,"00510000003C00",60)]
    [InlineData(0x0b05,0x1a07,"0012010000003B000001",59)]
    [InlineData(0x0b05,0x1c92,"B012040000450000000001",69)]
    [InlineData(0x37d7,0x2401,"005AA501000082020000000005",100)]
    public void RejectUnrelatedReports(int vid,int pid,string hex,int level)
    {
        var e=For(vid,pid);
        var r=Convert.FromHexString(hex);
        Assert.Equal(level,Parse(e,r)?.BatteryPercent);
        Assert.Null(Parse(e,[]));
        Assert.Null(Parse(e,new byte[r.Length]));
        Assert.Null(Parse(e with { Pid=0xffff },r));
        Assert.Null(Parse(e with { Path="mi_ff" },r));
    }

    [Fact]
    public void ControllerCrcAndIdentity()
    {
        var e=For(0x2dc8,0x2069);
        Assert.Equal("8185C0",Convert.ToHexString(VendorHidProviders.Query(e)!));
        var bytes=new byte[64];
        Convert.FromHexString("02050000C0002E0000002E000000000000006620006264").CopyTo(bytes,0);
        Assert.Equal(0x4b37,VendorHidProviders.ModbusCrc("123456789"u8));
        void Sign()=>BitConverter.GetBytes(VendorHidProviders.ModbusCrc(bytes.AsSpan(18))).CopyTo(bytes,8);
        Sign();
        Assert.Equal(98,Parse(e,bytes)?.BatteryPercent);
        bytes[60]^=1;
        Assert.Null(Parse(e,bytes));
        bytes[18]=0;
        Sign();
        Assert.Null(Parse(e,bytes));
        Assert.Null(Parse(e,bytes[..22]));
    }

    [Theory]
    [InlineData(0x1015,"4D0101140009000037382320030200000010020055000CE400D56A6C6D",85)]
    [InlineData(0x6013,"55AA01010300010B012C25",44)]
    public void McChecksCapturedFrames(int pid,string hex,int level)
    {
        var e=For(0x3837,pid);
        var packet=new byte[64];
        Convert.FromHexString(hex).CopyTo(packet,0);
        Assert.Equal(level,Parse(e,packet)?.BatteryPercent);
        packet[9]^=1;
        Assert.Null(Parse(e,packet));
    }

    [Fact]
    public void CorsairRejectsWrongChannelAndStatus()
    {
        var e=For(0x1b1c,0x0a40);
        var data=new byte[64];
        Convert.FromHexString("01010200C003").CopyTo(data,0);
        Assert.Equal(96,Parse(e,data)?.BatteryPercent);
        data[3]=5;
        Assert.Null(Parse(e,data));
        data[3]=data[1]=0;
        Assert.Null(Parse(e,data));
        Assert.Null(ProtocolMatrix.Lookup(e with {Usage=2}));
        var max=For(0x1b1c,0x0a97);
        Assert.Equal(96,Parse(max,[0,1,1,2,0,128,37,..new byte[58]])?.BatteryPercent);
    }

    [Fact]
    public void PassiveReadersNeverGrantWritePermission()
    {
        var pad=new Endpoint("mi_01","g","Pad",0x2dc8,0x6012,1,5,34,0,0);
        var packet=new byte[34];
        packet[0]=1; packet[14]=0xb2;
        Assert.Equal(50,Parse(pad,packet)?.BatteryPercent);
        Assert.Null(Parse(pad,packet[..15]));
        var rapoo=pad with { Vid=0x24ae,Pid=0x1413,Page=0xff00,Usage=2 };
        Assert.Equal(43,Parse(rapoo,[7,0,0,0,0,0,0,2,43])?.BatteryPercent);
        var gamesir=pad with { Vid=0x3537,Pid=0x10c6,Page=0xfff0,Usage=0x40,Input=64 };
        Assert.Equal(96,Parse(gamesir,[0x12,..new byte[34],1,96])?.BatteryPercent);
        var corsair=pad with {Vid=0x1b1c,Pid=0x0a51,Path="mi_03",Page=0xffc5,Usage=1};
        Assert.Equal(78,Parse(corsair,[0x64,0,0xce,0xb1,2])?.BatteryPercent);
        var telink=pad with {Vid=0x248a,Pid=0xff30,Page=0x8c,Usage=1,Feature=21};
        Assert.Equal(71,Parse(telink,[0x51,6,1,0,0x8a,0x24,0x12,0xff,0,0,9,71,0,..new byte[8]])?.BatteryPercent);
        foreach (var e in new[]{pad,rapoo,gamesir,corsair,telink})
        {
            Assert.Null(ProtocolMatrix.Lookup(e));
            Assert.Null(VendorHidProviders.Query(e));
        }
    }

    [Fact]
    public void FlydigiConnectionEncodingDependsOnArchitecture()
    {
        var e=For(0x37d7,0x2401);
        var packet=Convert.FromHexString("005AA501000082010000000015");
        Assert.Equal("USB",Parse(e,packet)?.Connection);
        Assert.Equal("2.4G",VendorHidProviders.Parse(e,VendorHidProviders.Match(e)!,packet,true)?.Connection);
        packet[6]=0;
        Assert.Null(Parse(e,packet));
        packet[6]=130; packet[12]=0x16;
        Assert.Null(Parse(e,packet));
    }

    [Fact]
    public void CloudCoreVoltageIsApproximateAndBounded()
    {
        var e=For(0x0951,0x173f);
        var bytes=new byte[64];
        bytes[0]=255; bytes[1]=18; bytes[9]=5;
        Assert.Null(Parse(e,bytes));
        BitConverter.GetBytes((ushort)3750).CopyTo(bytes,11);
        Assert.True(Parse(e,bytes) is { BatteryPercent:50, IsApproximate:true, Millivolts:3750 });
        bytes[9]=4;
        Assert.Null(Parse(e,bytes));
    }

    [Fact]
    public void PassiveMediaTekAndCloudRejectInvalidValues()
    {
        var razer=new Endpoint("mi_05","g","Headset",0x1532,0x0565,0xff14,1,64,64,0);
        var frame=new byte[64];
        frame[0]=2; frame[8]=128; frame[9]=128; frame[10]=0x21; frame[11]=1; frame[12]=1; frame[13]=67;
        frame[62]=0x02^0x21^67;
        Assert.Equal(67,Parse(razer,frame)?.BatteryPercent);
        frame[13]--;
        Assert.Null(Parse(razer,frame));
        Assert.Null(VendorHidProviders.Query(razer));
        var cloud=razer with {Vid=0x03f0,Pid=0x05b7,Page=0xff13,Input=62};
        Assert.Equal(33,Parse(cloud,[0x66,0x89,1,0,33,..new byte[57]])?.BatteryPercent);
        Assert.Null(Parse(cloud,[0x66,0x89,0,0,33,..new byte[57]]));
    }

    [Fact]
    public void WgiRejectsPlaceholdersAndInvalidCapacity()
    {
        Assert.Equal(33,GamepadBatteryProvider.Percent("x",1,3));
        Assert.Null(GamepadBatteryProvider.Percent("x",1,0));
        Assert.Null(GamepadBatteryProvider.Percent("x",4,3));
        Assert.Null(GamepadBatteryProvider.Percent("x",null,3));
        Assert.Null(GamepadBatteryProvider.Percent("3537:6701",100,1000));
        Assert.Null(GamepadBatteryProvider.Percent("37D7:2401",1000,1000));
    }

    [Fact]
    public void WgiDeduplicatesUnambiguousGamepadWithoutLosingHidId()
    {
        var hid=For(0x3537,0x103e).Device(GameSirSapjoyHidProvider.Protocol,72,DeviceCategory.Gamepad);
        var wgi=hid with { Id="wgi/1",Protocol=GamepadBatteryProvider.Wgi,BatteryPercent=75 };
        var slot=hid with { Id="xinput/0",Protocol="XInput 1.4",Hardware="",BatteryPercent=70 };
        Assert.Equal(hid,Assert.Single(BatteryMonitorService.Merge([slot,hid,wgi])));
        Assert.Equal(wgi,Assert.Single(BatteryMonitorService.Merge([slot,wgi])));
        var empty=wgi with {BatteryPercent=null};
        Assert.Equal(slot,Assert.Single(BatteryMonitorService.Merge([slot,empty])));
        Assert.Equal(hid,Assert.Single(BatteryMonitorService.Merge([slot,empty,hid])));
        Assert.Equal(2,BatteryMonitorService.Merge([slot,hid,empty with {Hardware="other"}]).Length);
        Assert.Equal(2,BatteryMonitorService.Merge([slot,wgi with {Id="raw/1"}]).Length);
        Assert.Equal(3,BatteryMonitorService.Merge([hid,wgi,hid with {Id="second"}]).Length);
        Assert.Equal(3,BatteryMonitorService.Merge([slot,wgi,slot with {Id="xinput/1"}]).Length);
    }

    [Fact]
    public void InterfaceOfAndNonCompositeFallbackHandleSingleInterfaceDevicesSafely()
    {
        Assert.Equal(2,ProtocolMatrix.InterfaceOf(@"\\?\hid#vid_046d&pid_c543&mi_02&col01#8&1#guid"));
        Assert.Equal(-1,ProtocolMatrix.InterfaceOf(@"\\?\hid#vid_046d&pid_c232#2&3f0fb3a&0&0000#{4d1e55b2}\kbd"));
        Assert.Equal(-1,ProtocolMatrix.InterfaceOf("mi_010"));
        Assert.Equal(-1,ProtocolMatrix.ActualInterfaceOf(@"\\?\hid#vid_046d&pid_c232#2&3f0fb3a&0&0000#{4d1e55b2}\kbd"));
        Assert.Equal(-2,ProtocolMatrix.ActualInterfaceOf("missing"));
        Assert.Equal(-2,ProtocolMatrix.ActualInterfaceOf("mi_010"));

        // Composite-only active rows MUST reject non-composite paths missing mi_XX.
        foreach(var (port,_) in ProtocolMatrix.Active.Where(kv=>kv.Key.Mi>=0))
        {
            var noMi=EndpointOf(port) with { Path = $@"\\?\hid#vid_{port.Vid:x4}&pid_{port.Pid:x4}#7&1234&0&0000#{{4d1e55b2}}" };
            Assert.Null(ProtocolMatrix.Lookup(noMi));
        }
        Assert.NotNull(ProtocolMatrix.Lookup(new Endpoint(@"\\?\hid#vid_046d&pid_c548&mi_02&col01#8&1#guid","g","Bolt",0x046d,0xc548,0xff00,2,20,20,0)));

        var singleCorsair=new Endpoint(@"\\?\hid#vid_1b1c&pid_0a51#7&1234&0&0000#{4d1e55b2}","g","VOID",0x1b1c,0x0a51,0xffc5,1,5,0,0);
        Assert.NotNull(ProtocolMatrix.Listener(singleCorsair));
        Assert.Null(ProtocolMatrix.Listener(singleCorsair with {Path=@"\\?\hid#vid_1b1c&pid_0a51&mi_01&col01#8&1#guid"}));
        Assert.Null(ProtocolMatrix.Listener(singleCorsair with {Path="missing"}));
        Assert.Null(ProtocolMatrix.Listener(singleCorsair with {Path="mi_010"}));
    }

    [Fact]
    public void CustomRuleWithNonEmptyCommandOrMalformedHexReportsBlockedReasonAndFallsBack()
    {
        var ep=new Endpoint("hid#vid_3554&pid_fa09&mi_01#1","g","Custom",0x3554,0xfa09,0xff02,2,20,20,0);
        var activeWithCmd=new HidRule(true,0x3554,0xfa09,0xff02,2,"13 4A","13 4A",5,"Test");
        Assert.False(activeWithCmd.Matches(ep));
        Assert.Contains("Command 非空",activeWithCmd.BlockedReason(ep));
        var badHex=activeWithCmd with {Command="ZZ"};
        Assert.False(badHex.Matches(ep));
        Assert.Contains("十六进制格式无效",badHex.BlockedReason(ep));
        Assert.Null((activeWithCmd with {Enabled=false}).BlockedReason(ep));
        Assert.Null((activeWithCmd with {Command=""}).BlockedReason(ep));
        // Built-in Aula provider must still match even when a blocked legacy rule exists for 3554:FA09.
        Assert.NotNull(ProtocolMatrix.Lookup(ep));
    }
}
