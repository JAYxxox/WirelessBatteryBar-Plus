using System.Runtime.InteropServices;
namespace WirelessBatteryBar.Core;
internal static class StandardHidBatteryProvider
{
    // hidpi.h: BOOLEAN is one byte. Range and NotRange share the last 8 USHORTs.
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct ValueCaps
    {
        public ushort Page;
        public byte ReportId, IsAlias;
        public ushort BitField, LinkCollection, LinkUsage, LinkPage;
        public byte IsRange, IsStringRange, IsDesignatorRange, IsAbsolute, HasNull, Reserved;
        public ushort BitSize, ReportCount;
        public fixed ushort Reserved2[5];
        public uint UnitsExp, Units;
        public int LogicalMin, LogicalMax, PhysicalMin, PhysicalMax;
        public ushort UsageMin, UsageMax, StringMin, StringMax, DesignatorMin, DesignatorMax, DataMin, DataMax;
    }

    [DllImport("hid")] internal static extern int HidP_GetValueCaps(int type,[Out] ValueCaps[] caps,ref ushort count,IntPtr data);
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
                var caps=new ValueCaps[count];
                if(HidP_GetValueCaps(type,caps,ref count,data)!=0x110000) continue;
                for(int i=0;i<count;i++)
                {
                    var cap=caps[i];
                    ushort page=cap.Page, first=cap.UsageMin;
                    ushort last=cap.IsRange!=0 ? cap.UsageMax : first;
                    ushort usage=page switch {6=>0x20,0x85=>0x64,_=>0};
                    // Power Device collections use Battery System fields for relative/absolute charge.
                    if(page==0x85 && first==0x65) usage=first;
                    if(usage==0 || usage<first || usage>last) continue;
                    int min=cap.LogicalMin,max=cap.LogicalMax;
                    if(max<=min || min<0 || (page is 0x84 or 0x85 && max!=100)) continue;
                    byte id=cap.ReportId;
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
                    if(HidP_GetUsageValue(type,page,cap.LinkCollection,usage,out uint value,data,report,report.Length)==0x110000 && value>=min && value<=max)
                        return e.Device("Standard HID Battery",(int)Math.Round(100d*(value-min)/(max-min)),BluetoothBatteryProvider.Category(e.Product));
                }
            }
            return null;
        }
        finally { Native.HidD_FreePreparsedData(data); }
    }
}
