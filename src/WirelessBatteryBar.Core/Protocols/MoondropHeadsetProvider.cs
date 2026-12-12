namespace WirelessBatteryBar.Core;
public static class MoondropHeadsetProvider
{
    public static int? Parse(byte[] data) => data is [0x4b,0x80,0x27,>=6,_,_,_,_,not 0,<=100,..] ? data[9] : null;
    internal static DeviceBatteryInfo? Read(Endpoint e)
    {
        if (ProtocolMatrix.Lookup(e)?.Family != Family.Moon) return null;
        using var io=new HidSession(e,true);
        bool prefix=e.Output==65;
        byte[] frame=prefix?[0,0x4b,0x80,0x27,0]:[0x4b,0x80,0x27,0];
        var report=io.Exchange(frame,r=>r is [0x4b,0x80,0x27,>=6,..] or [0,0x4b,0x80,0x27,>=6,..]);
        if(report[0]==0) report=report[1..];
        return Parse(report) is int level ? e.Device("MOONDROP GM01 Pro",level,DeviceCategory.Headset) with {Name="MOONDROP GM01 Pro"} : null;
    }
}
