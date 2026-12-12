using System.Buffers.Binary;
using static WirelessBatteryBar.Core.Family;
namespace WirelessBatteryBar.Core;

public static class VendorHidProviders
{
    static Profile? Find(Endpoint e)
    {
        var profile = ProtocolMatrix.Lookup(e) ?? ProtocolMatrix.Listener(e);
        return profile?.Family is Hidpp or Moon or Sapjoy or Aula or MHub or Compx or Areson or AresonInput
            ? null : profile;
    }

    public static string? Match(Endpoint e) => Find(e)?.Name;

    static byte Xor(ReadOnlySpan<byte> bytes)
    {
        byte result = 0;
        foreach (byte b in bytes) result ^= b;
        return result;
    }

    internal static ushort ModbusCrc(ReadOnlySpan<byte> payload)
    {
        int crc=0xffff;
        foreach (byte b in payload)
        {
            crc^=b;
            for(int bit=0;bit<8;bit++)
                crc=(crc>>1)^((crc&1)==1 ? 0xa001 : 0);
        }
        return (ushort)crc;
    }

    static bool ValidMcInfo(ReadOnlySpan<byte> r, bool keyboard)
    {
        if (r.Length!=64 || r is not [0x4d,1,1,_,0,9,0,0,0x37,0x38,..] ||
            r[3]!=(keyboard ? 20 : 16) || r[19]>1 || r[20]==0) return false;
        int end=8+r[3];
        if (r[end]!=Xor(r[2..end])) return false;
        var tail=r[(end+1)..].TrimEnd((byte)0);
        return tail.IsEmpty || keyboard && tail is [0,0,_] && tail[2]==r[end];
    }

    internal static byte[] RazerQuery(byte transaction, byte command)
    {
        if (transaction is not (0x1f or 0x3f or 0xff or 0x9f) || command is not (0x80 or 0x84))
            throw new ArgumentOutOfRangeException();
        byte[] packet = new byte[91];
        packet[2]=transaction;
        packet[6]=2;
        packet[7]=7;
        packet[8]=command;
        packet[89]=Xor(packet.AsSpan(3,86));
        return packet;
    }

    internal static int? RazerValue(ReadOnlySpan<byte> data, byte transaction, byte command)
    {
        if (data.Length == 91 && data[0] == 0) data=data[1..];
        if (data.Length != 90 || data[0]!=2 || data[1]!=transaction ||
            data[2..8] is not [0,0,0,2,7,_] || data[7]!=command ||
            Xor(data[2..88])!=data[88] || (command==0x84 && data[9]>1)) return null;
        return data[9];
    }

    static DeviceBatteryInfo Reading(Endpoint e, Profile p, int level, bool? charging, bool approximate=false)
    {
        string state=charging switch {true when level==100=>"已充满",true=>"充电中",false=>"放电中",_=>"已连接"};
        return e.Device(p.Name,level,p.Category,state) with
        {
            Name=string.IsNullOrWhiteSpace(e.Product) ? p.Name : e.Product,
            Connection=e.Path.Contains("bth",StringComparison.OrdinalIgnoreCase) ? "蓝牙" :
                p.Usb || (e.Vid,e.Pid) is (0x24ae,0x418a or 0x4613 or 0x4824) or (0x3537,0x10c5 or 0x0575)
                    ? "USB" : "2.4G",
            IsApproximate=approximate
        };
    }

    public static DeviceBatteryInfo? Parse(Endpoint e,string family,byte[] report)
        => Parse(e,family,report,false);

    internal static DeviceBatteryInfo? Parse(Endpoint e,string family,byte[] report,bool modern)
    {
        if (Find(e) is not {} p || p.Name!=family) return null;
        ReadOnlySpan<byte> r=report;
        if(p.Family==FlydigiDInput)
        {
            // Apex 4 device info. A zero byte right after wake is not a valid reading.
            if(r.Length!=32 || r is not [4,0xff,0xf0,0x54,..] || r[15]!=0xec || r[13] is not (0 or 1)) return null;
            int step=r[11]&15, status=r[11]>>4;
            if(r[11]==0 || step>5 || status>2) return null;
            return Reading(e,p,status==2?100:step*20,status!=0,true) with
            {
                Name="飞智 八爪鱼 4", Connection=r[13]==1?"USB":"2.4G",
                State=status switch { 1=>"充电中", 2=>"已充满", _=>"放电中" }
            };
        }
        if (p.Family is Haste or Scope or Nova5 or Nova7 or Aerox or Rival or Flydigi && r is [0,..]) r=r[1..];
        (int level,bool? charging)? value=(p.Family,r.Length) switch
        {
            (Ultimate3C,64) when r is [2,4 or 5,0,0,0xc0,0,46,0,..] &&
                r[18]==0x66 && r[19]==0x20 && r[21]>0 &&
                ModbusCrc(r[18..])==BinaryPrimitives.ReadUInt16LittleEndian(r[8..]) => (r[21],null),
            (McInfo,64) when ValidMcInfo(r,e.Pid==0x1015) => (r[20],r[19]==1),
            (McAudio,64) when r is [0x55,0xaa,1,1,3,0,1,11,1,..] && Xor(r[3..10])==r[10]
                => (r[9]&127,r[9]>=128),
            (Bragi,65) when r is [0,1,1,2,0,..] &&
                BinaryPrimitives.ReadUInt16LittleEndian(r[5..]) is >0 and <=10000 and var raw => ((raw+50)/100,null),
            (NovaElite,>=16) when r is [1,0xb0,..] && r[14]!=1 => (r[6],r[15]==2),
            (Nova7,>=4) when r is [0xb0,3,_,>0,..] => (r[2],r[3] is 1 or 2),
            (Nova5,>=5) when r is [0xb0,not 2,_,_,0 or 1,..] => (r[3],r[4]==1),
            (Aerox,>=2) when r[0]==0xd2 && (r[1]&127) is >=1 and <=21 => (((r[1]&127)-1)*5,r[1]>=128),
            (Rival,>=4) when r is [0xaa,_,_,0 or 1,..] => (r[1],r[3]==1),
            (CorsairVoid,>=5) when r is [0x64,0,_,0xb1,1 or 2 or 4 or 5,..] => (r[2]&127,r[4]>=4),
            (Slipstream,64) when r is [1,_,2,0,_,_,0,0,..] && r[1]==(p.Usb?0:1)
                && BinaryPrimitives.ReadUInt16LittleEndian(r[4..]) is <=1000 and var tenths => ((tenths+5)/10,null),
            (CloudCore,64) when r is [255,18,_,_,_,_,_,_,_,3 or 5,..] &&
                BinaryPrimitives.ReadUInt16LittleEndian(r[11..]) is >=3000 and <=4500 and var volts
                    => (Math.Clamp((volts-3300)/9,0,100),r[9]==5),
            (Alpha,>=7) when r is [0x51,2,..] => (r[2],(r[6]&128)!=0),
            (Haste,>=6) when r[0]==0x51 && r[4]>0 && r[5]<=2 => (r[4],r[5]!=0),
            (CloudIII,62) when r is [0x66,0x89 or 0x0d,..] && (r[2]|r[3])!=0 => (r[4],null),
            (Raikiri,>=11) when r is [0xb0,0x12,4,..] => (r[5],r[10]==1),
            (Scope,>=9) when r is [0x12,1,..] && r[8]<=1 => (r[5],r[8]==1),
            (Rapoo,>=7) when r is [0xbb,0xb0,0x42,0x20,3,1 or 2,..] => (r[6],r[5]==2),
            (Rapoo2,>=9) when r[0]==7 && r[7] is 1 or 2 => (r[8],r[7]==2),
            (RapooKeyboard,>=9) when r is [0xbd,1,..] && r[7] is 1 or 2 => (r[8],r[7]==2),
            (EightBitDo,>=15) when r[0]==EnhancedReport(e) && (r[14]&127)>0 &&
                (e.Pid!=0x6012 || r.Length==34) => (r[14]&127,r[14]>=128),
            (GameSirStatus,>=37) when r[0]==0x12 && r[1..37].IndexOfAnyExcept((byte)0)>=0 => (r[36],(r[35]&1)!=0),
            (Flydigi,>=12) when r is [0x5a,0xa5,1,_,_,130,..] && (modern ? r[6]<=1 : r[6] is 1 or 2) &&
                (r[11]&15)<=5 && r[11]<0x30 => (r[11]>=32?100:(r[11]&15)*20,r[11]>=16),
            (MediaTek,64) when r[0]==2 && r[8]==128 && r[9]==(e.Pid is 0x0565 or 0x056c ? 128 : 0) &&
                r[10]==0x21 && r[11]==1 && r[12]>0 && Xor(r[..62])==r[62] => (r[13],null),
            (Telink,21) when r is [0x51,6,1,0,0x8a,0x24,0x10 or 0x12 or 0x18,0xff,..] &&
                (r[10]&8)!=0 && r[12]<=2 => (r[11],r[12]!=0),
            _=>null
        };
        if (value is not { level: <=100 } v) return null;
        var device = Reading(e,p,v.level,v.charging,p.Family is Aerox or Flydigi);
        if (p.Family==CloudCore)
            return device with {Millivolts=BinaryPrimitives.ReadUInt16LittleEndian(r[11..]),IsApproximate=true};
        if ((p.Family==Flydigi && r[6]==(modern ? 0 : 1)) || (p.Family==Telink && (r[10]&7)==0))
            return device with {Connection="USB"};
        return device;
    }

    static int EnhancedReport(Endpoint e) => e.Pid switch
    {
        0x6009=>4, 0x6012=>1, _=>e.Path.Contains("bth",StringComparison.OrdinalIgnoreCase)?1:4
    };

    internal static byte[]? Query(Endpoint e) => ProtocolMatrix.Lookup(e) is {} p ? p.Family switch
    {
        FlydigiDInput=>[5,0xec],
        Ultimate3C=>[0x81,0x85,0xc0], McInfo=>[0x4d,1,1,0,0,9,0,0,8],
        McAudio=>[0x55,0xaa,1,0,1,0,1,11,0], Bragi=>[0,2,9,2,15],
        CorsairVoid=>[0xc9,0x64], NovaElite=>[1,0xb0], Nova7 or Nova5=>[0,0xb0], Aerox=>[0,0xd2], Rival=>[0,0xaa,1],
        Slipstream=>[2,(byte)(p.Usb?8:9),2,15], Haste=>[0,0x51], Scope=>[0,0x12,1],
        Alpha=>[0x50,2], Raikiri=>[0xb0,0x12,4], Flydigi=>[0,0x5a,0xa5,1,2,0],
        _=>null
    } : null;

    internal static DeviceBatteryInfo? Read(Endpoint e,string family)
    {
        if (Find(e) is not {} p || p.Name!=family) return null;
        bool active=ProtocolMatrix.Lookup(e)!=null;
        if (p.Family is Razer or CloudCore or Telink)
        {
            using var handle=Native.Open(e.Path,active ? 0xc0000000u : 0);
            if(handle.IsInvalid) return null;
            byte[]? Feature(byte id, byte[]? request)
            {
                if(request!=null)
                {
                    if(!active || request.Length!=e.Feature || !Native.SupportsRequest(e,handle,id,true) ||
                        !FeatureReports.Transfer(e.Path,handle,request,true)) return null;
                    Thread.Sleep(p.Family==CloudCore ? 70 : 15);
                }
                var packet=new byte[e.Feature];
                packet[0]=id;
                return FeatureReports.Transfer(e.Path,handle,packet,false) ? packet : null;
            }
            if (p.Family==Telink)
                return Feature(0x51,null) is {} r ? Parse(e,family,r) : null;
            if (p.Family==CloudCore)
            {
                var request=new byte[64];
                new byte[]{255,7,0,253,4,12,241,2,1,4,240,12}.CopyTo(request,0);
                return Feature(255,request) is {} packet ? Parse(e,family,packet) : null;
            }
            int? ReadPower(byte cmd) => Feature(0,active ? RazerQuery(p.Transaction,cmd) : null) is {} data
                ? RazerValue(data,p.Transaction,cmd) : null;
            if (ReadPower(0x80) is not int raw) return null;
            var reading=Reading(e,p,(raw*100+127)/255,active ? ReadPower(0x84) switch {1=>true,0=>false,_=>null} : null);
            return active ? reading : reading with { State="只读报告 · 采集时间未知" };
        }

        var query=Query(e);
        if(p.Family==FlydigiDInput)
        {
            if(!e.Product.Equals("Flydigi VADER3",StringComparison.OrdinalIgnoreCase)) return null;
            for(int attempt=0;attempt<3;attempt++)
            {
                try
                {
                    using var session=new HidSession(e,true);
                    var info=session.Exchange(query,r=>Parse(e,family,r)!=null,400);
                    return Parse(e,family,info);
                }
                catch(OperationCanceledException) when(attempt<2) { Thread.Sleep(attempt==0 ? 700 : 1900); }
            }
            return null;
        }
        using var io=new HidSession(e,query!=null);
        bool modern=false;
        if(p.Family==Flydigi && active)
        {
            var architecture=io.Exchange([0,0x5a,0xa5,7,0,0],r=>r is [0,0x5a,0xa5,7,_,_,..]);
            modern=architecture[4]==1 && architecture[5]==0;
        }
        var reply=io.Exchange(query,r=>Parse(e,family,r,modern)!=null);
        return Parse(e,family,reply,modern);
    }
}
