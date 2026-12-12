using System.Runtime.InteropServices;
namespace WirelessBatteryBar.Core;
internal static class StandardHidBatteryProvider
{
    [DllImport("hid")] static extern int HidP_GetValueCaps(int type,[Out] byte[] caps,ref ushort count,IntPtr data);
    [DllImport("hid")] static extern int HidP_GetUsageValue(int type,ushort page,ushort link,ushort usage,out uint value,IntPtr data,byte[] report,int size);
    public static DeviceBatteryInfo? Read(Endpoint e)
    {
        using var io=new HidSession(e,false);
        var handle=io.Handle;
        if(handle.IsInvalid || !Native.HidD_GetPreparsedData(handle,out var data)) return null;
        try
        {
            foreach(int type in new[]{2,0})
            {
                int size=type==2?e.Feature:e.Input;
                if(size==0) continue;
                ushort count=256;
                var caps=new byte[72*count];
                if(HidP_GetValueCaps(type,caps,ref count,data)!=0x110000) continue;
                for(int i=0;i<count;i++)
                {
                    int pos=i*72;
                    ushort page=BitConverter.ToUInt16(caps,pos), first=BitConverter.ToUInt16(caps,pos+56);
                    ushort last=caps[pos+12]!=0?BitConverter.ToUInt16(caps,pos+58):first;
                    ushort usage=page switch {6=>0x20,0x85=>0x64,_=>0};
                    // Power Device collections use Battery System fields for relative/absolute charge.
                    if(page==0x85 && first==0x65) usage=first;
                    if(usage==0 || usage<first || usage>last) continue;
                    int min=BitConverter.ToInt32(caps,pos+40),max=BitConverter.ToInt32(caps,pos+44);
                    if(max<=min || min<0 || (page is 0x84 or 0x85 && max!=100)) continue;
                    byte id=caps[pos+2];
                    byte[] report=new byte[size];
                    if(type==2)
                    {
                        report[0]=id;
                        if(!FeatureReports.Transfer(e.Path,handle,report,false)) continue;
                    }
                    else
                    {
                        report=io.Exchange(null,r=>r[0]==id);
                    }
                    if(HidP_GetUsageValue(type,page,BitConverter.ToUInt16(caps,pos+6),usage,out uint value,data,report,report.Length)==0x110000 && value>=min && value<=max)
                        return e.Device("Standard HID Battery",(int)Math.Round(100d*(value-min)/(max-min)),BluetoothBatteryProvider.Category(e.Product));
                }
            }
            return null;
        }
        finally { Native.HidD_FreePreparsedData(data); }
    }
}
