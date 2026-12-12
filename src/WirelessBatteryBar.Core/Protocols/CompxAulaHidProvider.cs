namespace WirelessBatteryBar.Core;

internal static class CompxAulaHidProvider
{
    internal const string Protocol = "AULA / Compx 2.4G";

    internal static bool Matches(Endpoint e) => e.Page == 0xff02 && e switch
    {
        { Vid: 0x3554, Usage: 2, Input: 20, Output: 20 } => true,
        { Vid: 0x3554 or 0x25a7, Input: 17 } => e.Output == 17 || e.Feature == 17,
        _ => false
    };

    internal static byte[] Request(int size)
    {
        var frame = new byte[size];
        (frame[0], frame[1]) = size switch
        {
            20 => ((byte)0x13, (byte)0x4a),
            17 => ((byte)0x08, (byte)0x04),
            _ => throw new ArgumentOutOfRangeException(nameof(size))
        };
        frame[^1] = Checksum(frame, size);
        return frame;
    }

    static byte Checksum(byte[] report, int size)
    {
        int sum = 0;
        for (int i = 0; i < size - 1; i++) sum += report[i];
        return (byte)((size == 20 ? sum : 0x55 - sum) & 0xff);
    }

    internal static (int Level, string State)? Parse(byte[] r, int size)
    {
        if (size is not (17 or 20) || r.Length < size || Checksum(r, size) != r[size - 1]) return null;
        if (size == 17)
        {
            if (r[0] is not (8 or 9) || r[1] != 4 || r[6] > 100) return null;
            return (r[6] <= 10 ? r[6] * 10 : r[6], r[7] != 0 ? "充电中" : "放电中");
        }
        if (r[0] != 0x13 || (r[1] & 0x7f) != 0x4a || r[5] > 100) return null;
        return (r[5], (r[6] & 0x10) != 0 ? (r[5] == 100 ? "已充满" : "充电中")
            : r[6] == 1 ? "放电中" : "已连接");
    }

    internal static DeviceBatteryInfo Describe(Endpoint e, IEnumerable<Endpoint> group, int? level, string state)
    {
        var category = group.Any(x => (x.Page,x.Usage) == (1,6)) ? DeviceCategory.Keyboard
            : group.Any(x => (x.Page,x.Usage) == (1,2)) ? DeviceCategory.Mouse : DeviceCategory.Generic;
        string name = e.Product.Trim();
        if (name.Length == 0 || name.Equals("2.4G Wireless Receiver", StringComparison.OrdinalIgnoreCase))
            name = category switch
            {
                DeviceCategory.Keyboard => "2.4G 无线键盘",
                DeviceCategory.Mouse => "2.4G 无线鼠标",
                _ => "2.4G 无线接收器"
            };
        return e.Device(Protocol, level, category, state) with { Name = name };
    }

    internal static DeviceBatteryInfo Read(Endpoint e, IEnumerable<Endpoint> group)
    {
        using var io = new HidSession(e, true);
        var request = Request(e.Input);
        bool feature = e.Output != e.Input;
        if (feature && !FeatureReports.Transfer(e.Path, io.Handle, request, true))
            throw new IOException("无法发送 Compx 电量查询");
        var reply = io.Exchange(feature ? null : request, r => Parse(r, e.Input).HasValue);
        var reading = Parse(reply, e.Input)!.Value;
        return Describe(e, group, reading.Level, reading.State);
    }
}
