using WirelessBatteryBar.Core;
using Xunit;

namespace WirelessBatteryBar.Tests;

public class DeviceDiscoveryTests
{
    [Fact]
    public void Apex4DInputInfo()
    {
        var e=new Endpoint("mi_02","group","Flydigi VADER3",0x04b4,0x2412,0xffa0,1,32,32,0);
        var name=VendorHidProviders.Match(e)!;
        Assert.Equal("05EC",Convert.ToHexString(VendorHidProviders.Query(e)!));
        Assert.Null(VendorHidProviders.Query(e with { Path="mi_03" }));
        var b=new byte[32];
        b[0]=4;b[1]=255;b[2]=240;b[3]=84;b[11]=4;b[15]=236;
        DeviceBatteryInfo? Read()=>VendorHidProviders.Parse(e,name,b);
        Assert.Equal(80,Read()!.BatteryPercent);
        Assert.True(Read()!.IsApproximate);
        Assert.Equal("2.4G",Read()!.Connection);
        b[11]=0x12;b[13]=1;
        Assert.Equal(40,Read()!.BatteryPercent);
        Assert.Equal("充电中",Read()!.State);
        Assert.Equal("USB",Read()!.Connection);
        foreach(byte bad in new byte[]{0,6,0x17,0x30}) { b[11]=bad; Assert.Null(Read()); }
        b[11]=4;b[3]=85;Assert.Null(Read());
        b[3]=84;b[15]=0;Assert.Null(Read());
        Assert.Null(VendorHidProviders.Parse(e,name,b[..12]));
    }

    [Fact]
    public void PairedBluetoothIsHiddenUntilConnectedUnlessEnabled()
    {
        var settings=new AppSettings();
        var offline=new DeviceBatteryInfo("bt:001122334455","Headphones",DeviceCategory.Headset,"蓝牙",
            "Windows PnP",null,State:DeviceBatteryInfo.Disconnected);
        Assert.Empty(settings.Visible([offline]));
        var live=offline with { State="已连接", BatteryPercent=82 };
        Assert.Equal(live,Assert.Single(settings.Visible([live])));
        settings.ShowDisconnectedBluetooth=true;
        Assert.Equal(offline,Assert.Single(settings.Visible([offline])));
        settings.HiddenDevices.Add(offline.Id);
        Assert.Empty(settings.Visible([offline,live]));
    }

    [Fact]
    public void BluetoothMatchesAddressOrContainer()
    {
        var container=Guid.NewGuid();
        var online=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"AABBCCDDEEFF",container.ToString()};
        Assert.True(BluetoothBatteryProvider.IsOnline(online,"aabbccddeeff",[]));
        Assert.True(BluetoothBatteryProvider.IsOnline(online,"child",container.ToByteArray()));
        Assert.False(BluetoothBatteryProvider.IsOnline(online,"child",Guid.NewGuid().ToByteArray()));
    }

    [Fact]
    public void XiberiaIsRecognizedWithoutInventingAPercent()
    {
        var e=new Endpoint("mi_00","usb","XIBERIA S21GS PRO",0x0d8c,0x0331,0xff82,1,64,64,0);
        var device=BatteryMonitorService.Generic([e]);
        Assert.NotNull(device);
        Assert.Equal(DeviceCategory.Headset,device.Category);
        Assert.Null(device.BatteryPercent);
        Assert.Null(BatteryMonitorService.Generic([e with { Product="USB Audio" }]));
    }

    [Fact]
    public void OnlyIdentifyUnambiguousFlydigiController()
    {
        var e=new Endpoint("hid&ig_00","group","Controller (Flydigi VADER3)",0x045e,0x028e,1,5,15,0,0);
        var slot=new DeviceBatteryInfo("xinput/0","Xbox",DeviceCategory.Gamepad,"USB","XInput 1.4",null);
        var pad=Assert.Single(GamepadBatteryProvider.IdentifyFlydigi([e],[slot]));
        Assert.Equal(e.Group,pad.Id);
        Assert.Equal("2.4G",pad.Connection);
        Assert.Null(pad.BatteryPercent);
        Assert.Equal(slot,GamepadBatteryProvider.IdentifyFlydigi([e,e with {Group="other"}],[slot])[0]);
        Assert.Equal(slot,GamepadBatteryProvider.IdentifyFlydigi([e],[slot,slot with {Id="xinput/1"}])[0]);
        Assert.Equal(slot,GamepadBatteryProvider.IdentifyFlydigi([e with { Product="Xbox" }],[slot])[0]);
    }
}
