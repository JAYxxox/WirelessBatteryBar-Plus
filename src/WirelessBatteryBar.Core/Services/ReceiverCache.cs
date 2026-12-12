using System.Text.Json;

namespace WirelessBatteryBar.Core;

internal sealed class ReceiverCache(string path, string? fallback = null)
{
    DeviceBatteryInfo[]? last;

    static bool StorageError(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    internal string? Warning { get; private set; }

    static DateTime Modified(string file)
    {
        try { return File.GetLastWriteTimeUtc(file); }
        catch (Exception e) when (StorageError(e)) { return DateTime.MinValue; }
    }

    DeviceBatteryInfo[] Load(string file)
    {
        try
        {
            var data = JsonSerializer.Deserialize<DeviceBatteryInfo[]>(File.ReadAllText(file)) ?? [];
            return data.Where(d => d is { Connection: "2.4G", BatteryPercent: >= 0 and <= 100,
                Id: not null, Hardware: not null, Name: not null, Protocol: not null, State: not null }).ToArray();
        }
        catch (Exception e) when (StorageError(e) || e is JsonException) { return []; }
    }

    internal DeviceBatteryInfo[] Apply(Endpoint[] endpoints, DeviceBatteryInfo[] devices)
    {
        // A successful unplug scan may deliberately have persisted an empty array.
        last ??= Load(fallback != null && Modified(fallback) > Modified(path)
            ? fallback : path);
        var result = devices.ToList();
        var next = new List<DeviceBatteryInfo>();
        foreach (var receiver in endpoints.GroupBy(e => (e.Group, e.Hardware)))
        {
            var (group, hardware) = receiver.Key;
            bool Belongs(DeviceBatteryInfo d) => d.Connection == "2.4G" && d.Hardware == hardware &&
                (d.Id == group || d.Id.StartsWith(group + "/", StringComparison.Ordinal));
            var fresh = devices.Where(d => Belongs(d) && d.BatteryPercent is >= 0 and <= 100).ToArray();
            next.AddRange(fresh);
            foreach (var old in last.Where(Belongs))
            {
                if (fresh.Any(d => d.Id == old.Id || d.Id == group || old.Id == group)) continue;
                var live = result.FirstOrDefault(d => Belongs(d) && (d.Id == group || d.Id == old.Id));
                string state = live is { State: "充电中" } ? "充电中" : DeviceBatteryInfo.Sleeping;
                result.RemoveAll(d => Belongs(d) && (d.Id == group || d.Id == old.Id));
                result.Add(old with { State = state });
                next.Add(old);
            }
        }
        // Keep the last successful sample time in memory even when the payload is unchanged.
        bool changed = last.Length != next.Count ||
            last.Where((prior,i) => prior != (next[i] with { Updated = prior.Updated })).Any();
        last = next.ToArray();
        if (changed)
        {
            Warning = null;
            try { Save(path, last); }
            catch (Exception e) when (StorageError(e))
            {
                Warning = e.Message;
                if (fallback != null)
                {
                    try
                    {
                        Save(fallback, last);
                        Warning += $" 已改用 {fallback}";
                    }
                    catch (Exception retry) when (StorageError(retry))
                    {
                        Warning += $" 仅使用内存缓存。{retry.Message}";
                    }
                }
            }
        }
        return result.ToArray();
    }

    static void Save(string file, DeviceBatteryInfo[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + "." + Environment.ProcessId + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(data));
        File.Move(temp, file, true);
    }
}
