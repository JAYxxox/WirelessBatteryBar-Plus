namespace WirelessBatteryBar.Core;

internal static class CompxAulaHidProvider
{
    internal const string Protocol = "AULA / Compx 2.4G";

    internal static bool Matches(Endpoint e) =>
        ProtocolMatrix.Lookup(e)?.Family is Family.Aula or Family.MHub or Family.Compx or Family.Areson;

    internal static byte[] Request(int size, bool mhub = false)
    {
        var frame = new byte[size];
        (frame[0], frame[1]) = size switch
        {
            20 => ((byte)0x13, (byte)0x4a),
            17 => ((byte)0x08, (byte)0x04),
            _ => throw new ArgumentOutOfRangeException(nameof(size))
        };
        if (mhub && size == 20) frame[2] = 1;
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
        var device=e.Device(Protocol,level,category,state) with { Name=name };
        if (ProtocolMatrix.Lookup(e) is not {} profile || profile.Family==Family.Aula) return device;
        return device with { Category = profile.Category, Protocol = profile.Name + " / Compx",
            Name = name.StartsWith("2.4G 无线") ? profile.Name : name,
            Connection = profile.Usb ? "USB" : "2.4G", IsApproximate = profile.Family==Family.Areson };
    }

    internal static Endpoint? ReplyPort(Endpoint e, IEnumerable<Endpoint> group)
    {
        if (!Matches(e)) return null;
        if (ProtocolMatrix.Lookup(e)?.Family != Family.Areson) return e;
        var candidates = group.Where(other => other.Group == e.Group && other.Hardware == e.Hardware &&
            ProtocolMatrix.Lookup(other)?.Family == Family.AresonInput).Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    internal static DeviceBatteryInfo? Read(Endpoint e, IEnumerable<Endpoint> group)
    {
        if (ReplyPort(e,group) is not {} input) return null;
        var profile = ProtocolMatrix.Lookup(e)!;
        bool split = profile.Family == Family.Areson;
        using var io = new HidSession(input,!split);
        var request = Request(input.Input,profile.Family == Family.MHub);
        if (split)
        {
            using var writer = new HidSession(e,true);
            if (!Native.SupportsRequest(e,writer.Handle,request[0],true) ||
                !FeatureReports.Transfer(e.Path,writer.Handle,request,true)) return null;
        }
        var reply = io.Exchange(split ? null : request, r =>
            r.Length == input.Input && Parse(r,input.Input).HasValue &&
            (!split || r is [9,4,0,0,0,2,<=10,..]) &&
            (profile.Family != Family.Compx || (r[2]==0 && r[6]<=100)));
        var reading = Parse(reply,input.Input)!.Value;
        // Native CompX devices report percent directly. Only Areson uses ten steps.
        int level = profile.Family == Family.Compx ? reply[6] : reading.Level;
        return Describe(e,group,level,reading.State);
    }
}
