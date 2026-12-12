using System.Text.Json;
using Microsoft.Win32;

namespace WirelessBatteryBar.Core;

public sealed class AppSettings
{
    public DisplayMode Mode { get; set; }
    public bool Widget { get; set; } = true;
    public bool Tray { get; set; } = true;
    public int Offset { get; set; } = 6;
    public int Maximum { get; set; } = 5;
    public int Interval { get; set; } = 30;
    public int Threshold { get; set; } = 20;
    public bool Alerts { get; set; } = true;
    public bool Unknown { get; set; } = true;
    public Dictionary<string,string> Aliases { get; set; } = new();
}
public static class SettingsStore
{
    public static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WirelessBatteryBar");
    static string FilePath => Path.Combine(DirectoryPath, "settings.json");
    static bool StorageError(Exception ex) => ex is IOException or UnauthorizedAccessException or System.Security.SecurityException;
    public static AppSettings Load()
    {
        try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) when (StorageError(ex)) { return new(); }
        catch (JsonException) { return new(); }
    }
    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(settings));
            File.Move(FilePath + ".tmp", FilePath, true);
        }
        catch(Exception ex) when(StorageError(ex)) { System.Diagnostics.Trace.TraceWarning(ex.Message); }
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
