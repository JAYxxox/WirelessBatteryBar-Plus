using System.Text;
namespace WirelessBatteryBar.Core;

public static class LogitechHidppProvider
{
    public static (int level,string state,int? mv)? Parse(int feature,byte[] r)
    {
        if (r.Length < 7) return null;
        if (feature == 0x1001)
        {
            int mv = r[4]*256+r[5];
            if (mv is < 3000 or > 4500) return null;
            (int mv,int level)[] curve = [(3300,0),(3600,10),(3700,25),(3800,50),(3900,70),(4050,90),(4200,100)];
            var p = curve[0];
            foreach(var next in curve.Skip(1))
            {
                if (mv <= next.mv) return (Math.Max(0,p.level+(mv-p.mv)*(next.level-p.level)/(next.mv-p.mv)),(r[6]&128)!=0?"充电中":"放电中",mv);
                p=next;
            }
            return (100,(r[6]&128)!=0?"充电中":"放电中",mv);
        }
        if (feature is not (0x1004 or 0x1000) || r[4]>100) return null;
        return (r[4],r[6] switch {1 or 2 or 4=>"充电中",3=>"已充满",0=>"放电中",_=>"状态未知"},null);
    }
    internal static bool Matches(Endpoint e) => e.Vid == 0x046d &&
        ((e.Page == 0xff00 && (e.Usage, e.Input, e.Output) is (2, 20, 20) or (1, 7, 7)) ||
         (e.Page == 0xff43 && (e.Usage, e.Input, e.Output) is (0x0202 or 0x0302, 20, 20)));

    internal static List<DeviceBatteryInfo> Read(Endpoint e, IProgress<DeviceBatteryInfo>? progress, CancellationToken token)
    {
        HidSession? session = null;
        try
        {
            return ReadSlots(e,(frame,accept) =>
            {
                session ??= new HidSession(e,true);
                try { return session.Exchange(frame,accept,280); }
                catch { session.Dispose(); session=null; throw; }
            },progress,token);
        }
        finally { session?.Dispose(); }
    }

    internal static List<DeviceBatteryInfo> ReadSlots(Endpoint e, Func<byte[],Func<byte[],bool>,byte[]> exchange,
        IProgress<DeviceBatteryInfo>? progress = null, CancellationToken token = default)
    {
        var devices = new List<DeviceBatteryInfo>();
        byte[] slots = e.Page == 0xff43 ? [255] : [1, 2, 3, 4, 5, 6, 255];
        foreach(byte index in slots)
        {
            bool retried=false, unavailable=false;
            byte[]? Send(byte feature,byte function,params byte[] args)
            {
                byte id = (byte)(e.Output == 7 ? 0x10 : 0x11);
                byte[] frame = [id,index,feature,function,..args];
                bool Accept(byte[] r) =>r.Length>=7 && r[0]==id && r[1]==index &&
                    ((r[2]==feature && r[3]==function) || (r[2] is 0x8f or 0xff && r[3]==feature && r[4]==function));
                byte[] r;
                token.ThrowIfCancellationRequested();
                try { r = exchange(frame,Accept); }
                catch(Exception ex) when (!retried && !token.IsCancellationRequested && ex is IOException or OperationCanceledException or TimeoutException)
                {
                    // Read disposes the failed session. Replay only the interrupted query.
                    retried=true;
                    r = exchange(frame,Accept);
                }
                unavailable = r[2]==0x8f && r[5] is 8 or 9;
                return r[2] is 0x8f or 0xff ? null : r;
            }
            byte Resolve(int feature) => Send(0,0x0a,(byte)(feature>>8),(byte)feature)?[4] ?? 0;
            if(token.IsCancellationRequested) break;
            int before=devices.Count;
            try
            {
                var ping = Send(0,0x1a,0,0,0xaa);
                if (unavailable) continue;
                if (ping == null || ping[4]<2 || ping[6]!=0xaa)
                {
                    string connection = index == 255 ? "USB" : "2.4G";
                    var old = Send(0x81,0x0d);
                    if (old != null && old[4]<=100)
                        devices.Add(e.Device("HID++ 1.0 / 0D",old[4],DeviceCategory.Generic,old[5] is 0x30 or 0x50?"充电中":"放电中") with {Id=e.Group+"/"+index,Connection=connection});
                    else if (Send(0x81,0x07) is {} flags && (flags[4]&7) is 1 or 3 or 5 or 7)
                        devices.Add(e.Device("HID++ 1.0 / 07",(flags[4]&7) switch {1=>5,3=>20,5=>55,_=>90},DeviceCategory.Generic) with {Id=e.Group+"/"+index,Connection=connection,IsApproximate=true});
                    continue;
                }
                byte nameFeature=Resolve(5);
                string name=e.Product;
                DeviceCategory category=DeviceCategory.Generic;
                if (nameFeature!=0)
                {
                    int length=Send(nameFeature,0x0a)?[4]??0;
                    var bytes=new List<byte>();
                    while(bytes.Count<length && Send(nameFeature,0x1a,(byte)bytes.Count) is {} chunk)
                        bytes.AddRange(chunk.Skip(4).Take(length-bytes.Count));
                    if(bytes.Count>0) name=Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\0');
                    category=Send(nameFeature,0x2a)?[4] switch {0 or 1=>DeviceCategory.Keyboard,3 or 4=>DeviceCategory.Mouse,8=>DeviceCategory.Headset,5=>DeviceCategory.Gamepad,_=>BluetoothBatteryProvider.Category(name)};
                }
                foreach(int feature in new[]{0x1004,0x1000,0x1001})
                {
                    byte f=Resolve(feature);
                    if(f==0 || Send(f,(byte)(feature==0x1004?0x1a:0x0a)) is not {} reply || Parse(feature,reply) is not {} level) continue;
                    devices.Add(new(e.Group+"/"+index,name,category,index==255?"USB":"2.4G",$"HID++ 2.0 / {feature:X4}",level.level,e.Hardware,level.state,level.mv!=null,level.mv));
                    break;
                }
            }
            catch(OperationCanceledException) { }
            catch(IOException) { }
            catch(TimeoutException) { }
            finally { if(devices.Count>before && !token.IsCancellationRequested) progress?.Report(devices[^1]); }
        }
        return devices;
    }
}
