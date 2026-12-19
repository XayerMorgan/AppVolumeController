namespace AppVolumeController.Models;

public sealed record AppLevel(string Key, string Name, int Volume, bool Muted)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => Muted ? $"Muted ({Volume}%)" : $"{Volume}%";
}

public sealed record SavedMix(string Name, List<AppLevel> Apps)
{
    public string? TriggerKey { get; init; }

    public static bool CanTrigger(AppLevel app) => !app.Key.Equals("system", StringComparison.OrdinalIgnoreCase) &&
        !app.Key.StartsWith("process-", StringComparison.OrdinalIgnoreCase);

    public const int MaxMixes = 3;
    public const int MaxNameLength = 24;

    // Windows may only supply a transient process ID. Never recall it on a different process.
    public static bool CanSave(AppRow row) =>
        !string.IsNullOrWhiteSpace(row.Key) && !row.Key.StartsWith("process-", StringComparison.OrdinalIgnoreCase);

    public static SavedMix Capture(string name, IEnumerable<AppRow> rows) =>
        new(name.Trim(), rows.Where(CanSave).Select(r => new AppLevel(r.Key, r.Name, r.Volume, r.Muted)).ToList());

    public static List<SavedMix> Normalize(IEnumerable<SavedMix>? saved)
    {
        var result = new List<SavedMix>();
        foreach (var mix in saved ?? [])
        {
            if (mix?.Apps == null || string.IsNullOrWhiteSpace(mix.Name)) continue;
            var name = mix.Name.Trim();
            if (name.Length > MaxNameLength || result.Any(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            var apps = mix.Apps.Where(a => a != null && !string.IsNullOrWhiteSpace(a.Key) &&
                !a.Key.StartsWith("process-", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(a.Name) && a.Volume is >= 0 and <= 100)
                .DistinctBy(a => a.Key, StringComparer.OrdinalIgnoreCase).ToList();
            if (apps.Count > 0)
            {
                var trigger = apps.FirstOrDefault(a => CanTrigger(a) && a.Key.Equals(mix.TriggerKey, StringComparison.OrdinalIgnoreCase))?.Key;
                if (trigger != null && result.Any(m => string.Equals(m.TriggerKey, trigger, StringComparison.OrdinalIgnoreCase))) trigger = null;
                result.Add(new(name, apps) { TriggerKey = trigger });
            }
            if (result.Count == MaxMixes) break;
        }
        return result;
    }
}
