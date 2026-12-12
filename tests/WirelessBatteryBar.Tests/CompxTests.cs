using WirelessBatteryBar.Core;
using Xunit;

namespace WirelessBatteryBar.Tests;

public class CompxTests
{
    static Endpoint Receiver => new("mi_01","group","2.4G Wireless Receiver",0x3554,0xfa09,0xff02,2,20,20,0);
    static byte[] Capture => Convert.FromHexString("134A0100026411000000000000000000000000D5");

    [Fact]
    public void F108CaptureAndCompositeKeyboard()
    {
        Assert.True(CompxAulaHidProvider.Matches(Receiver));
        Assert.False(CompxAulaHidProvider.Matches(Receiver with {Usage=1}));
        Assert.Equal("134A00000000000000000000000000000000005D",Convert.ToHexString(CompxAulaHidProvider.Request(20)));
        Assert.Equal((100,"已充满"),CompxAulaHidProvider.Parse(Capture,20));
        var mouse=Receiver with {Page=1};
        var keyboard=mouse with {Usage=6};
        var d=CompxAulaHidProvider.Describe(Receiver,[mouse,keyboard],100,"已充满");
        Assert.Equal(DeviceCategory.Keyboard,d.Category);
        Assert.Equal("2.4G 无线键盘",d.Name);
        Assert.Equal("2.4G 无线鼠标",CompxAulaHidProvider.Describe(Receiver,[mouse],60,"已连接").Name);
        var broken=Capture;
        broken[19]++;
        Assert.Null(CompxAulaHidProvider.Parse(broken,20));
        Assert.Null(CompxAulaHidProvider.Parse(Capture[..19],20));
    }

    [Theory]
    [InlineData(16,"充电中")]
    [InlineData(17,"充电中")]
    [InlineData(1,"放电中")]
    [InlineData(0,"已连接")]
    public void PowerFlags(byte flags,string state)
    {
        var r=Capture;
        r[1]=0xca;
        r[5]=73;
        r[6]=flags;
        r[19]=(byte)r.Take(19).Sum(b=>b);
        Assert.Equal((73,state),CompxAulaHidProvider.Parse(r,20));
        r[5]=101;
        r[19]+=28;
        Assert.Null(CompxAulaHidProvider.Parse(r,20));
    }

    [Fact]
    public void Atk8kReceiverUsesOnlyTheCompxPort()
    {
        var e = Receiver with { Vid=0x373b, Pid=0x1278, Input=17, Output=17 };
        Assert.True(CompxAulaHidProvider.Matches(e));
        var mouse = CompxAulaHidProvider.Describe(e,[e],42,"放电中");
        Assert.Equal(DeviceCategory.Mouse,mouse.Category);
        Assert.Equal("2.4G",mouse.Connection);
        Assert.False(CompxAulaHidProvider.Matches(e with { Page=0xff06, Input=49, Output=49 }));
        Assert.False(CompxAulaHidProvider.Matches(e with { Path="mi_02" }));
    }

    [Theory]
    [InlineData(8,7,1,70,"充电中")]
    [InlineData(9,10,0,100,"放电中")]
    [InlineData(9,88,0,88,"放电中")]
    public void ShortReports(byte id,byte value,byte power,int level,string state)
    {
        var e=Receiver with {Vid=0x25a7,Pid=0xfa07,Input=0,Output=0,Feature=17};
        Assert.True(CompxAulaHidProvider.Matches(e));
        Assert.True(CompxAulaHidProvider.Matches(e with {Vid=0x3554,Pid=0xf58a,Input=17,Output=17,Feature=0}));
        Assert.False(CompxAulaHidProvider.Matches(e with {Feature=0}));
        var r=CompxAulaHidProvider.Request(17);
        Assert.Equal("0804000000000000000000000000000049",Convert.ToHexString(r));
        r[0]=id;
        r[6]=value;
        r[7]=power;
        r[16]=(byte)(0x55-id-4-value-power);
        Assert.Equal((level,state),CompxAulaHidProvider.Parse(r,17));
        r[16]++;
        Assert.Null(CompxAulaHidProvider.Parse(r,17));
    }
}
