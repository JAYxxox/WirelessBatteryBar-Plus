using System.Text.Json;
using Microsoft.Win32;

namespace WirelessBatteryBar.Core;

public sealed class AppSettings
{
    public DisplayMode Mode { get; set; }
    HashSet<string> hidden = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> HiddenDevices
    {
        get => hidden;
        set => hidden = new(value ?? [], StringComparer.OrdinalIgnoreCase);
    }

    public DeviceBatteryInfo[] Visible(IEnumerable<DeviceBatteryInfo> all) =>
        all.Where(d => (ShowDisconnectedBluetooth || d.State != DeviceBatteryInfo.Disconnected) && !HiddenDevices.Contains(d.Id) && (Unknown || d.Protocol != "2.4G 接收器")).ToArray();

    public void CycleMode() => Mode = (DisplayMode)(((int)Mode + 1) % Enum.GetValues<DisplayMode>().Length);

    public const int RingLimit = 4;
    public static readonly int[] PollIntervals = [1, 5, 15, 30, 60, 120];
    public static int ClampInterval(int seconds) => Math.Clamp(seconds, 1, 120);
    public int Overflow(int count) => Math.Max(0, count - (Mode == DisplayMode.NestedRings ? RingLimit : Maximum));
    public bool EmphasizeHint(int count) => Mode == DisplayMode.NestedRings && count is < 3 or > RingLimit;
    public bool Widget { get; set; } = true;
    public bool Tray { get; set; } = true;
    public int Offset { get; set; } = 6;
    public int Maximum { get; set; } = 5;
    public int Interval { get; set; } = 30;
    public int Threshold { get; set; } = 20;
    public bool Alerts { get; set; } = true;
    public bool ShowDisconnectedBluetooth { get; set; }
    public bool Unknown { get; set; } = true;
    public Dictionary<string,string> Aliases { get; set; } = new();
}
public static class SettingsStore
{
    public static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WirelessBatteryBar");
    static string FilePath => Path.Combine(DirectoryPath, "settings.json");
    static bool StorageError(Exception ex) => ex is IOException or UnauthorizedAccessException or System.Security.SecurityException;
    static string FallbackPath => Path.Combine(AppContext.BaseDirectory,"settings.json");
    public static AppSettings Load() => Load(FilePath,FallbackPath);

    internal static AppSettings Load(string primary,string fallback)
    {
        static DateTime Modified(string file)
        {
            try { return File.GetLastWriteTimeUtc(file); }
            catch(Exception ex) when(StorageError(ex)) { return DateTime.MinValue; }
        }
        foreach(string path in new[]{primary,fallback}.OrderByDescending(Modified))
        {
            try
            {
                if(File.Exists(path) && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) is {} settings)
                    return settings;
            }
            catch(Exception ex) when(StorageError(ex) || ex is JsonException) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
        }
        return new();
    }

    public static void Save(AppSettings settings) => Save(settings,FilePath,FallbackPath);
    internal static void Save(AppSettings settings,string primary,string fallback)
    {
        foreach(string path in new[]{primary,fallback})
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path+".tmp",JsonSerializer.Serialize(settings));
                File.Move(path+".tmp",path,true);
                return;
            }
            catch(Exception ex) when(StorageError(ex)) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
        }
    }
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static string? StartupCommand(string directory, string? processPath = null)
    {
        if (processPath != null && processPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && !Path.GetFileName(processPath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)
            && File.Exists(processPath))
            return $"\"{Path.GetFullPath(processPath)}\"";
        foreach (string name in new[] { "WirelessBatteryBar.exe", "WirelessBatteryBar.App.exe" })
        {
            var candidate = Path.Combine(directory, name);
            if (File.Exists(candidate)) return $"\"{Path.GetFullPath(candidate)}\"";
        }
        return null;
    }
    public static bool Startup
    {
        get
        {
            try
            {
                using var k=Registry.CurrentUser.OpenSubKey(Run);
                return StartupCommand(AppContext.BaseDirectory, Environment.ProcessPath) is string expected &&
                    string.Equals(expected,k?.GetValue("WirelessBatteryBar") as string,StringComparison.OrdinalIgnoreCase);
            }
            catch(Exception ex) when(StorageError(ex)) { return false; }
        }
        set
        {
            try
            {
                using var k=Registry.CurrentUser.CreateSubKey(Run);
                if(!value) k.DeleteValue("WirelessBatteryBar",false);
                else if(StartupCommand(AppContext.BaseDirectory, Environment.ProcessPath) is string command) k.SetValue("WirelessBatteryBar",command);
            }
            catch(Exception ex) when(StorageError(ex)) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
        }
    }
}
