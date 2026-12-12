namespace WirelessBatteryBar.Core;

public enum DeviceCategory { Generic, Mouse, Keyboard, Headset, Earbuds, Gamepad }
public enum DisplayMode { Rings, RingPercent, Bars, NestedRings }
public record DeviceBatteryInfo(string Id, string Name, DeviceCategory Category, string Connection,
    string Protocol, int? BatteryPercent, string Hardware = "", string State = "已连接",
    bool IsApproximate = false, int? Millivolts = null)
{
    public const string Disconnected = "已配对 · 未连接";
    public const string Sleeping = "休眠中 · 上次读数";
    public DateTimeOffset Updated { get; init; } = DateTimeOffset.Now;
}
public record Endpoint(string Path, string Group, string Product, int Vid, int Pid,
    int Page, int Usage, int Input, int Output, int Feature)
{
    public string Hardware => $"{Vid:X4}:{Pid:X4}";
    public DeviceBatteryInfo Device(string protocol, int? percent, DeviceCategory category, string state = "已连接")
        => new(Group, Product, category, "2.4G", protocol, percent, Hardware, state);
}
public record Diagnostic(string Product, string Hardware, string Usage, int Input, int Output, int Feature, string Provider, string Status, Endpoint? Endpoint);
public record Snapshot(DeviceBatteryInfo[] Devices, Diagnostic[] Diagnostics);
