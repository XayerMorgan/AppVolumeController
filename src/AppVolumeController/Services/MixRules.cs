using AppVolumeController.Models;

namespace AppVolumeController.Services;

/// <summary>Detect a newly connected app, never a new tab inside a connected app.</summary>
internal sealed class MixRules
{
    private HashSet<string>? previous;
    private HashSet<string>? older;
    private string? device;

    public SavedMix? Observe(IEnumerable<SavedMix> mixes, IEnumerable<string> appKeys, string? output, bool complete)
    {
        if (!complete || string.IsNullOrEmpty(output))
        {
            Reset();
            return null;
        }

        var current = appKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (device != output) Reset();
        device = output;
        // The first valid scan after startup, device changes or access loss only establishes a baseline.
        // Require two missing scans before an existing app is considered gone.
        var match = previous == null ? null : mixes.FirstOrDefault(m =>
            m.TriggerKey is { } key && current.Contains(key) && !previous.Contains(key) && older?.Contains(key) != true);
        older = previous;
        previous = current;
        return match;
    }

    public void Reset()
    {
        older = previous = null;
        device = null;
    }
}
