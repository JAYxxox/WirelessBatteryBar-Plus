namespace WirelessBatteryBar.Core;

public static class GameSirSapjoyHidProvider
{
    internal const string Protocol = "GameSir 2.4G (SAPJoy)";
    static readonly byte[] QueryFrame = [0x07, 0x03, 0x0a, 0x01, .. new byte[28]];

    internal static bool Matches(Endpoint e) => ProtocolMatrix.Lookup(e)?.Family == Family.Sapjoy;

    internal static byte[] BuildQuery() => (byte[])QueryFrame.Clone();

    public static (int? percent, string state)? Parse(byte[] report)
    {
        if (report.Length != 64 || report[0] != 0x06 || report[1] is < 14 or > 63 || report[2] != 0x0a || report[3] != 0x01)
            return null;
        // When the dongle has no paired/active controller, identity bytes and battery are all zero.
        bool hasIdentity = false;
        for (int i = 4; i <= 12; i++)
            if (report[i] != 0) { hasIdentity = true; break; }
        byte raw = report[13];
        if (!hasIdentity && raw == 0) return null;
        if (raw == 0xff) return (null, "充电中");
        if (raw <= 100) return (raw, "放电中");
        return null;
    }

    internal static DeviceBatteryInfo Describe(Endpoint e, int? percent, string state)
    {
        string name = string.IsNullOrWhiteSpace(e.Product) ||
            e.Product.Contains("dongle", StringComparison.OrdinalIgnoreCase)
            ? "GameSir 2.4G 手柄"
            : e.Product;
        return e.Device(Protocol, percent, DeviceCategory.Gamepad, state) with { Name = name };
    }

    internal static DeviceBatteryInfo? Read(Endpoint e)
    {
        bool active=Matches(e);
        if (!active && ProtocolMatrix.Listener(e)?.Family!=Family.Sapjoy) return null;
        using var io = new HidSession(e, active);
        var reply = io.Exchange(active ? QueryFrame : null, r => Parse(r).HasValue, 450);
        var parsed=Parse(reply)!.Value;
        var result=Describe(e,parsed.percent,parsed.state);
        return active ? result : result with {Connection="USB",Protocol="GameSir SAPJoy (USB)"};
    }
}
