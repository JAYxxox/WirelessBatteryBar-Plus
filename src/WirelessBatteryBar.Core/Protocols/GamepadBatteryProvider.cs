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
