using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WirelessBatteryBar.Core;

internal enum HidOperation { Read, Write, GetFeature, SetFeature }

internal static class OverlappedTransfer
{
    [DllImport("kernel32", SetLastError = true)]
    static extern bool ReadFile(SafeFileHandle handle, IntPtr buffer, int size, out int count, IntPtr overlapped);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool WriteFile(SafeFileHandle handle, IntPtr buffer, int size, out int count, IntPtr overlapped);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle handle, uint code, IntPtr input, int inputSize,
        IntPtr output, int outputSize, out int count, IntPtr overlapped);
    [DllImport("kernel32", SetLastError = true)]
    static extern bool GetOverlappedResult(SafeFileHandle handle, IntPtr overlapped, out int count, bool wait);
    [DllImport("kernel32")]
    static extern bool CancelIoEx(SafeFileHandle handle, IntPtr overlapped);

    static readonly ConcurrentDictionary<string,int> draining = new(StringComparer.OrdinalIgnoreCase);
    internal static bool IsDraining(string path) => draining.ContainsKey(path);

    public static int Run(string path, SafeFileHandle handle, HidOperation operation, byte[] data, int timeout)
    {
        var done = new EventWaitHandle(false, EventResetMode.ManualReset);
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        var ov = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
        bool deferred = false;
        void Release()
        {
            Marshal.FreeHGlobal(ov);
            pin.Free();
            done.Dispose();
        }
        try
        {
            Marshal.StructureToPtr(new NativeOverlapped { EventHandle = done.SafeWaitHandle.DangerousGetHandle() }, ov, false);
            IntPtr buffer = pin.AddrOfPinnedObject();
            int count;
            bool complete = operation switch
            {
                HidOperation.Read => ReadFile(handle, buffer, data.Length, out count, ov),
                HidOperation.Write => WriteFile(handle, buffer, data.Length, out count, ov),
                HidOperation.SetFeature => DeviceIoControl(handle, 0xb0191, buffer, data.Length, 0, 0, out count, ov),
                HidOperation.GetFeature => DeviceIoControl(handle, 0xb0192, 0, 0, buffer, data.Length, out count, ov),
                _ => throw new ArgumentOutOfRangeException(nameof(operation))
            };
            if (complete) return count;
            int error = Marshal.GetLastWin32Error();
            if (error != 997) throw new IOException(operation.ToString(), new Win32Exception(error));
            if (done.WaitOne(timeout))
            {
                if (GetOverlappedResult(handle, ov, out count, false)) return count;
                throw new IOException(operation.ToString(), new Win32Exception(Marshal.GetLastWin32Error()));
            }
            CancelIoEx(handle, ov);
            handle.Dispose();
            if (!done.WaitOne(40))
            {
                // Closing a file does not certify completion. Keep the event, buffer and OVERLAPPED
                // alive until the kernel signals this exact request; suppress retries in the meantime.
                draining.AddOrUpdate(path, 1, (_, count) => count + 1);
                deferred = true;
                ThreadPool.RegisterWaitForSingleObject(done, (_, _) =>
                {
                    Release();
                    while (draining.TryGetValue(path, out int n))
                    {
                        if (n == 1 ? draining.TryRemove(new KeyValuePair<string,int>(path,n)) : draining.TryUpdate(path,n-1,n)) break;
                    }
                }, null, Timeout.Infinite, true);
            }
            throw new OperationCanceledException("HID 查询超时，会话已关闭");
        }
        finally { if (!deferred) Release(); }
    }
}
internal static class FeatureReports
{
    public static bool Transfer(string path, SafeFileHandle handle, byte[] data, bool write)
    {
        if(OverlappedTransfer.IsDraining(path)) return false;
        try { OverlappedTransfer.Run(path, handle, write ? HidOperation.SetFeature : HidOperation.GetFeature, data, 350); return true; }
        catch (IOException) { return false; }
    }
}
