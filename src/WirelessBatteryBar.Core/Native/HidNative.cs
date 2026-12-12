using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Text;

namespace WirelessBatteryBar.Core;

internal static partial class Native
{
    internal const int Present = 2;
    [StructLayout(LayoutKind.Sequential)]
    internal struct DeviceData { public int Size; public Guid Guid; public int Number; public IntPtr Reserved; public static DeviceData New() => new() { Size = Marshal.SizeOf<DeviceData>() }; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyKey(Guid guid, int id) { public Guid Guid = guid; public int Id = id; }
    [DllImport("setupapi", CharSet=CharSet.Unicode)] internal static extern IntPtr SetupDiGetClassDevsW(in Guid guid, string? enumerator, IntPtr parent, int flags);
    [DllImport("setupapi")] internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr list);
    [DllImport("setupapi")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr list, IntPtr dev, in Guid guid, int index, ref DeviceData data);
    [DllImport("setupapi",CharSet=CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr list, ref DeviceData data, IntPtr detail, int size, out int required, ref DeviceData device);
    [DllImport("setupapi",CharSet=CharSet.Unicode)] internal static extern bool SetupDiGetDevicePropertyW(IntPtr list, ref DeviceData data, in PropertyKey key, out int type, [Out] byte[] buffer, int size, out int required, int flags);
    [DllImport("hid")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid")] static extern bool HidD_GetProductString(SafeFileHandle handle, [Out] byte[] buffer, int length);
    [DllImport("hid")] internal static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
    [DllImport("hid")] internal static extern bool HidD_FreePreparsedData(IntPtr data);
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct HidpCaps
    {
        public ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
        public fixed ushort Reserved[17];
        public ushort LinkNodes, InputButtons, InputValues, InputIndices, OutputButtons,
            OutputValues, OutputIndices, FeatureButtons, FeatureValues, FeatureIndices;
    }
    internal static int DetailHeaderSize(int pointerSize) => pointerSize == 8 ? 8 : 6;
    [DllImport("hid")] static extern int HidP_GetCaps(IntPtr data, out HidpCaps caps);
    [DllImport("hid")] static extern int HidP_InitializeReportForID(int type,byte reportId,IntPtr data,[Out] byte[] buffer,int size);

    [StructLayout(LayoutKind.Sequential)]
    struct Attributes { public int Size; public ushort Vendor,Product,Version; }
    [DllImport("hid")] static extern bool HidD_GetAttributes(SafeFileHandle handle,ref Attributes attributes);

    // Validate against the open handle, not just the enumeration snapshot. This is a
    // local HID parser operation and sends no data to the device.
    internal static bool SupportsRequest(Endpoint e, SafeFileHandle handle, byte id, bool feature)
    {
        var attributes=new Attributes { Size=Marshal.SizeOf<Attributes>() };
        if (!HidD_GetAttributes(handle,ref attributes) || attributes.Vendor!=e.Vid || attributes.Product!=e.Pid ||
            ProtocolMatrix.Lookup(e) is not {} p || p.Family==Family.AresonInput ||
            feature != (p.Family is Family.Razer or Family.CloudCore or Family.Areson) ||
            !HidD_GetPreparsedData(handle,out var data)) return false;
        try
        {
            if (HidP_GetCaps(data,out var caps)!=0x110000 ||
                (caps.UsagePage,caps.Usage,caps.InputLength,caps.OutputLength,caps.FeatureLength)
                    != (e.Page,e.Usage,e.Input,e.Output,e.Feature)) return false;
            // This receiver exposes a 31-byte value array. Windows cannot initialize
            // the report by ID, so validate the complete output descriptor directly.
            if(p.Family==Family.FlydigiDInput)
            {
                ushort count=1;
                var fields=new StandardHidBatteryProvider.ValueCaps[1];
                return !feature && id==5 && caps.OutputValues==1 && caps.OutputButtons==0 &&
                    StandardHidBatteryProvider.HidP_GetValueCaps(1,fields,ref count,data)==0x110000 &&
                    count==1 && fields[0] is { Page:0xffa0, ReportId:5, UsageMin:5, IsRange:0, BitSize:8, ReportCount:31 };
            }
            int length=feature ? e.Feature : e.Output;
            return length>0 && HidP_InitializeReportForID(feature ? 2 : 1,id,data,new byte[length],length)==0x110000;
        }
        finally { HidD_FreePreparsedData(data); }
    }
    [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern SafeFileHandle CreateFileW(string path, uint access, int share, IntPtr security, int creation, int flags, IntPtr template);
    internal static SafeFileHandle Open(string path, uint access) => CreateFileW(path, access, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
    internal static readonly PropertyKey Container = new(new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),2);
    internal static byte[] Property(IntPtr list, ref DeviceData device, PropertyKey key, out int type)
    {
        byte[] buffer = new byte[4096];
        return SetupDiGetDevicePropertyW(list, ref device, key, out type, buffer, buffer.Length, out int n, 0) ? buffer[..n] : [];
    }
    internal static Endpoint[] Enumerate()
    {
        var endpoints = new List<Endpoint>();
        HidD_GetHidGuid(out var guid);
        var list = SetupDiGetClassDevsW(guid,null,0,18);
        if (list == -1) return [];
        try
        {
            for (int index = 0; ; index++)
            {
                var iface = DeviceData.New();
                if (!SetupDiEnumDeviceInterfaces(list,0,guid,index,ref iface)) break;
                var device = DeviceData.New();
                SetupDiGetDeviceInterfaceDetailW(list,ref iface,0,0,out int size,ref device);
                if (size < 8) continue;
                var detail = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.WriteInt32(detail,DetailHeaderSize(IntPtr.Size));
                    if (!SetupDiGetDeviceInterfaceDetailW(list,ref iface,detail,size,out _,ref device)) continue;
                    string path = Marshal.PtrToStringUni(detail+4)!;
                    var match = System.Text.RegularExpressions.Regex.Match(path, @"vid_([0-9a-f]{4}).*pid_([0-9a-f]{4})",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    if (!match.Success) continue;
                    using var handle = Open(path,0);
                    if (handle.IsInvalid || !HidD_GetPreparsedData(handle,out var data)) continue;
                    try
                    {
                        if (HidP_GetCaps(data,out var caps) != 0x110000) continue;
                        var bytes = new byte[256];
                        string product = HidD_GetProductString(handle,bytes,bytes.Length) ? Encoding.Unicode.GetString(bytes).TrimEnd('\0') : "";
                        var container = Property(list,ref device,Container,out _);
                        endpoints.Add(new(path,container.Length == 16 ? new Guid(container).ToString() : path, product,
                            Convert.ToInt32(match.Groups[1].Value,16),Convert.ToInt32(match.Groups[2].Value,16),caps.UsagePage,caps.Usage,caps.InputLength,caps.OutputLength,caps.FeatureLength));
                    }
                    finally { HidD_FreePreparsedData(data); }
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(list); }
        return endpoints.ToArray();
    }
}
internal sealed class HidSession : IDisposable
{
    readonly Endpoint endpoint;
    internal readonly SafeFileHandle Handle;

    internal HidSession(Endpoint endpoint, bool write)
    {
        this.endpoint = endpoint;
        if (OverlappedTransfer.IsDraining(endpoint.Path)) throw new IOException("等待上次 HID 查询完成");
        Handle = Native.Open(endpoint.Path, write ? 0xc0000000 : 0x80000000);
        if (Handle.IsInvalid) { Handle.Dispose(); throw new IOException("无法打开 HID 端点"); }
    }
    internal byte[] Exchange(byte[]? command, Func<byte[],bool> accept, int timeout = 350)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        int Transfer(HidOperation op, byte[] buffer)
        {
            int remaining = timeout - (int)elapsed.ElapsedMilliseconds;
            if (remaining <= 0) { Dispose(); throw new OperationCanceledException(); }
            return OverlappedTransfer.Run(endpoint.Path, Handle, op, buffer, remaining);
        }
        if (command != null)
        {
            if (command.Length==0 || !Native.SupportsRequest(endpoint,Handle,command[0],false))
                throw new InvalidDataException("未验证的 HID 输出报告");
            if (command.Length > endpoint.Output) throw new InvalidDataException("输出报告太长");
            var frame = new byte[endpoint.Output];
            command.CopyTo(frame,0);
            if (Transfer(HidOperation.Write, frame) != frame.Length) throw new IOException("HID 写入不完整");
        }
        while (true)
        {
            var buffer = new byte[endpoint.Input];
            int n = Transfer(HidOperation.Read, buffer);
            if (n == 0) throw new EndOfStreamException();
            var report = buffer[..n];
            if (accept(report)) return report;
        }
    }
    public void Dispose() => Handle.Dispose();
}
