using WirelessBatteryBar.Core;
using Xunit;
namespace WirelessBatteryBar.Tests;

public class ProtocolTests
{
    static Endpoint Sample=>new("mi_01","container","Receiver",0x3554,0xfa09,1,6,64,64,0);
    [Theory][InlineData(1,50,50)][InlineData(0,50,null)][InlineData(1,101,null)][InlineData(1,0,0)]
    public void Moondrop(byte online,byte raw,int? expected)=>Assert.Equal(expected,MoondropHeadsetProvider.Parse([75,128,39,6,0,0,0,0,online,raw]));
    [Fact] public void RejectMalformedMoondrop()=>Assert.Null(MoondropHeadsetProvider.Parse([75,128,39,5,0,0,0,0,1,50]));
    [Theory][InlineData(0x1004,51,0,0,51,"放电中")][InlineData(0x1000,93,0,1,93,"充电中")][InlineData(0x1001,14,216,128,50,"充电中")]
    public void Logitech(int feature,byte a,byte b,byte c,int expected,string state)
    {var value=LogitechHidppProvider.Parse(feature,[17,1,9,10,a,b,c]);Assert.Equal(expected,value?.level);Assert.Equal(state,value?.state);}
    [Fact] public void VoltageRejectsDisconnectedCell()=>Assert.Null(LogitechHidppProvider.Parse(0x1001,new byte[20]));
    [Theory][InlineData("Buds Hands-Free AG","Buds")][InlineData("Redmi Buds 6 青春版 Avrcp Transport","Redmi Buds 6 青春版")]
    public void BluetoothNames(string raw,string expected)=>Assert.Equal(expected,BluetoothBatteryProvider.Clean(raw));
    [Fact] public void RemoveDuplicateReportsButKeepSeparateDevices()
    {
        var a=Sample.Device("Windows PnP",80,DeviceCategory.Earbuds) with {Id="bt:1",Connection="蓝牙"};
        var b=a with {Protocol="BLE GATT 180F",BatteryPercent=79};
        Assert.Equal(2,BatteryMonitorService.Merge([a,b,b with {Id="bt:2"}]).Length);
        Assert.Equal(79,BatteryMonitorService.Merge([a,b]).Single().BatteryPercent);
    }
    [Fact] public void CustomRuleRequiresOptInAndExactEndpoint()
    {
        var rule=HidRule.Template(Sample) with {Prefix="01 02",Offset=2};
        Assert.False(rule.Matches(Sample));rule=rule with {Enabled=true};
        Assert.True(rule.Matches(Sample));Assert.False(rule.Matches(Sample with {Pid=1}));
        Assert.Equal(77,rule.Parse([1,2,77]));Assert.Null(rule.Parse([2,1,77]));Assert.Null(rule.Parse([1,2,255]));
    }
    [Fact] public void UnknownReceiverAndAura()
    {
        var d=BatteryMonitorService.Generic([Sample]);Assert.Equal(DeviceCategory.Keyboard,d?.Category);Assert.Null(d?.BatteryPercent);
        Assert.Null(BatteryMonitorService.Generic([Sample with {Vid=0xb05,Pid=0x1939,Product="Wireless Receiver"}]));
    }
    [Fact] public void PassiveRapoo()
    {
        var e=Sample with {Vid=0x24ae,Pid=0x185a,Page=0xff00,Usage=2};
        var family=VendorHidProviders.Match(e);Assert.NotNull(family);
        Assert.Equal(72,VendorHidProviders.Parse(e,family,[187,176,66,32,3,1,72])?.BatteryPercent);
        Assert.Null(VendorHidProviders.Parse(e,family,[187,176,66,32,3,3,72]));
    }
    [Fact] public void DualSenseOffsetDependsOnTransport()
    {
        var r=new byte[78];r[0]=49;r[54]=0x15;
        var d=GamepadBatteryProvider.Parse(Sample with {Vid=0x54c,Pid=0xce6},r);
        Assert.Equal(50,d?.BatteryPercent);Assert.Equal("蓝牙",d?.Connection);
    }
}
