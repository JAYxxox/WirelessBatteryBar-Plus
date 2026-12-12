using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace WirelessBatteryBar.Core;

internal static partial class Native
{
    [DllImport("setupapi")] internal static extern bool SetupDiEnumDeviceInfo(IntPtr list,int index, ref DeviceData device);
    [DllImport("setupapi",CharSet=CharSet.Unicode)] internal static extern bool SetupDiGetDeviceInstanceIdW(IntPtr list,ref DeviceData data,StringBuilder id,int size,out int needed);
    [DllImport("setupapi",CharSet=CharSet.Unicode,EntryPoint="SetupDiGetClassDevsW")] internal static extern IntPtr AllClasses(IntPtr guid,string? enumerator,IntPtr parent,int flags);
}
public static class BluetoothBatteryProvider
{
    public static string Clean(string name) => Regex.Replace(name.Trim(),@"(?:\s+(?:Hands-Free(?: AG(?: Audio)?| HF)?|Avrcp Transport|Stereo))+$","",RegexOptions.IgnoreCase).Trim();
    public static DeviceCategory Category(string name) => name.ToLowerInvariant() switch
    {
        var s when Regex.IsMatch(s,"buds|earbud|耳塞|airpods") => DeviceCategory.Earbuds,
        var s when Regex.IsMatch(s,"headset|headphone|耳机") => DeviceCategory.Headset,
        var s when Regex.IsMatch(s,"mouse|鼠标|lightspeed") => DeviceCategory.Mouse,
        var s when Regex.IsMatch(s,"keyboard|键盘") => DeviceCategory.Keyboard,
        var s when Regex.IsMatch(s,"controller|gamepad|手柄") => DeviceCategory.Gamepad,
        _ => DeviceCategory.Generic
    };
    static readonly Native.PropertyKey Battery = new(new("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),2);
    static readonly Guid DeviceKey = new("A45C254E-DF1C-4EFD-8020-67D146A850E0");
    internal static async Task<List<DeviceBatteryInfo>> Pnp()
    {
        using var timeout = new CancellationTokenSource(2500);
        async Task<string[]> Connected(string selector)
        {
            const string address = "System.Devices.Aep.DeviceAddress";
            const string container = "System.Devices.Aep.ContainerId";
            var found = await DeviceInformation.FindAllAsync(selector, new[]{address,container}).AsTask(timeout.Token);
            var ids = new List<string>();
            foreach(var item in found)
            {
                if(item.Properties.TryGetValue(address,out var value) && value is string mac)
                    ids.Add(mac.Replace(":","").Replace("-",""));
                if(item.Properties.TryGetValue(container,out var guid) && guid is Guid id && id!=Guid.Empty)
                    ids.Add(id.ToString());
            }
            return ids.ToArray();
        }
        var classic = Connected(BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected));
        var le = Connected(BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected));
        var online = (await Task.WhenAll(classic,le)).SelectMany(x=>x).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return PnpReadings(online);
    }

    internal static bool IsOnline(HashSet<string> online,string id,byte[] container) =>
        online.Contains(id) || (container.Length==16 && online.Contains(new Guid(container).ToString()));

    static List<DeviceBatteryInfo> PnpReadings(HashSet<string> online)
    {
        var devices = new List<DeviceBatteryInfo>();
        var list = Native.AllClasses(0,null,0,6);
        if (list == -1) return devices;
        try
        {
            for (int index=0; ;index++)
            {
                var data = Native.DeviceData.New();
                if (!Native.SetupDiEnumDeviceInfo(list,index,ref data)) break;
                var raw = Native.Property(list,ref data,Battery,out int type);
                if (type != 3 || raw.Length != 1 || raw[0] > 100) continue;
                string name = "";
                foreach(int key in new[]{14,2})
                {
                    name = Clean(Encoding.Unicode.GetString(Native.Property(list,ref data,new(DeviceKey,key),out _)).TrimEnd('\0'));
                    if (name.Length > 0) break;
                }
                var instance = new StringBuilder(1024);
                Native.SetupDiGetDeviceInstanceIdW(list,ref data,instance,instance.Capacity,out _);
                var address = Regex.Match(instance.ToString(),@"(?:DEV_|&|_)([0-9A-F]{12})(?:&|_|\\|$)", RegexOptions.IgnoreCase);
                byte[] container = Native.Property(list,ref data,Native.Container,out _);
                string id = address.Success ? address.Groups[1].Value.ToUpperInvariant() : container.Length == 16 ? new Guid(container).ToString() : instance.ToString();
                if (string.IsNullOrWhiteSpace(name)) name = $"蓝牙设备 ({id})";
                bool connected = IsOnline(online,id,container);
                devices.Add(new("bt:"+id,name,Category(name),"蓝牙","Windows PnP",connected ? raw[0] : null,
                    State: connected ? "已连接" : DeviceBatteryInfo.Disconnected));
            }
        }
        finally { Native.SetupDiDestroyDeviceInfoList(list); }
        return devices;
    }
    internal static async Task<List<DeviceBatteryInfo>> Gatt()
    {
        using var discovery = new CancellationTokenSource(2000);
        var selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
        var found = await DeviceInformation.FindAllAsync(selector).AsTask(discovery.Token);
        var results = await Task.WhenAll(found.Select(async entry =>
        {
            using var timeout = new CancellationTokenSource(2000);
            try
            {
                var ct = timeout.Token;
                using var dev = await BluetoothLEDevice.FromIdAsync(entry.Id).AsTask(ct);
                if (dev == null) return null;
                var services = await dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery).AsTask(ct);
                try
                {
                    foreach(var service in services.Services)
                    {
                        var chars = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel).AsTask(ct);
                        foreach(var ch in chars.Characteristics)
                        {
                            var read = await ch.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct);
                            if (read.Status != GattCommunicationStatus.Success || read.Value.Length != 1) continue;
                            using var reader = DataReader.FromBuffer(read.Value);
                            int level = reader.ReadByte();
                            if (level <= 100) return new DeviceBatteryInfo($"bt:{dev.BluetoothAddress:X12}",Clean(dev.Name),Category(dev.Name),"蓝牙","BLE GATT 180F",level);
                        }
                    }
                }
                finally { foreach(var service in services.Services) service.Dispose(); }
            }
            catch (Exception) { /* Windows can revoke access on disconnect. */ }
            return null;
        }));
        return results.OfType<DeviceBatteryInfo>().ToList();
    }
}
