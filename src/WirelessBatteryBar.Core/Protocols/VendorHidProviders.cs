namespace WirelessBatteryBar.Core;
public static class VendorHidProviders
{
    public static string? Match(Endpoint e) => (e.Vid,e.Pid,e.Page,e.Usage) switch
    {
        (0x1038,0x2244,0xffc0,_) when Interface(e,3) => "SteelSeries Nova Elite",
        (0x1b1c,0x0a55,0xffc5,1) when Interface(e,3) => "Corsair VOID Elite",
        (0x03f0,0x08be,0xff13,0xff00) when e.Output==64 => "HyperX Cloud Alpha 2",
        (0x0951,0x173f,0xff00,1) when Interface(e,3) && e.Feature==64 => "HyperX Cloud Core",
        (0x0b05,0x1c92,0xff03,1) when Interface(e,4) && e.Output==64 => "ROG Raikiri II",
        (0x24ae,0x185a,0xff00,2 or 14) when Interface(e,1) => "Rapoo VT9 Pro",
        (0x1532,0x007d,>=0xff00,_) when Interface(e,2) && e.Feature==91 => "Razer DeathAdder V2 Pro",
        _=>null
    };
    static bool Interface(Endpoint e,int number)=>e.Path.Contains($"mi_{number:D2}",StringComparison.OrdinalIgnoreCase);
    public static DeviceBatteryInfo? Parse(Endpoint e,string family,byte[] r)
    {
        (int level,bool charging)? value=(family,r) switch
        {
            ("SteelSeries Nova Elite",[1,0xb0,_,_,_,_,<=100,..]) when r.Length>=16 && r[14]!=1 => (r[6],r[15]==2),
            ("Corsair VOID Elite",[0x64,0,_,0xb1,1 or 2 or 4 or 5,..])=> (r[2]&127,r[4]>=4),
            ("HyperX Cloud Alpha 2",[0x51,2,<=100,_,_,_,_,..])=>(r[2],(r[6]&128)!=0),
            ("ROG Raikiri II",[0xb0,0x12,4,_,_,<=100,..]) when r.Length>10=>(r[5],r[10]==1),
            ("Rapoo VT9 Pro",[0xbb,0xb0,0x42,0x20,3,1 or 2,<=100,..])=>(r[6],r[5]==2),
            _=>null
        };
        if(value is not {} v || v.level>100) return null;
        return e.Device(family,v.level,family.StartsWith("Rapoo")?DeviceCategory.Mouse:family.StartsWith("ROG")?DeviceCategory.Gamepad:DeviceCategory.Headset,v.charging?"充电中":"放电中");
    }
    internal static DeviceBatteryInfo? Read(Endpoint e,string family)
    {
        if(family.StartsWith("Razer") || family=="HyperX Cloud Core")
        {
            using var handle=Native.Open(e.Path,0xc0000000);
            if(handle.IsInvalid) return null;
            if(family=="HyperX Cloud Core")
            {
                var packet=new byte[64];
                new byte[]{255,7,0,253,4,12,241,2,1,4,240,12}.CopyTo(packet,0);
                if(!FeatureReports.Transfer(e.Path,handle,packet,true)) return null;
                Thread.Sleep(70);
                Array.Clear(packet); packet[0]=255;
                if(!FeatureReports.Transfer(e.Path,handle,packet,false) || packet[1]!=18 || packet[9] is not (3 or 5)) return null;
                int mv=BitConverter.ToUInt16(packet,11);
                if(mv is <3000 or >4500) return null;
                return e.Device(family,Math.Clamp((mv-3300)/9,0,100),DeviceCategory.Headset,packet[9]==5?"充电中":"放电中") with {Millivolts=mv,IsApproximate=true};
            }
            int? Query(byte cmd)
            {
                var p=new byte[91];
                p[2]=0x3f; p[6]=2; p[7]=7; p[8]=cmd;
                for(int i=3;i<=87;i++) p[89]^=p[i];
                if(!FeatureReports.Transfer(e.Path,handle,p,true)) return null;
                Thread.Sleep(5);
                Array.Clear(p);
                return FeatureReports.Transfer(e.Path,handle,p,false) && p[1]==2 && p[7]==7 && p[8]==cmd?p[10]:null;
            }
            return Query(0x80) is int raw?e.Device(family,(raw*100+127)/255,DeviceCategory.Mouse,Query(0x84)==1?"充电中":"已连接"):null;
        }
        byte[]? query=family switch {"SteelSeries Nova Elite"=>[1,0xb0],"Corsair VOID Elite"=>[0xc9,0x64],"HyperX Cloud Alpha 2"=>[0x50,2],"ROG Raikiri II"=>[0xb0,0x12,4],_=>null};
        using var io=new HidSession(e,query!=null);
        return Parse(e,family,io.Exchange(query,r=>Parse(e,family,r)!=null));
    }
}
