using AppVolumeController.Models;

namespace AppVolumeController.Services;

internal readonly record struct ChannelState(float Gain, bool Muted);
internal readonly record struct MixEdit(int? Volume, bool? Muted);
internal sealed record MixTarget(string Key, string Id, Func<ChannelState> Read, Action<float> SetGain, Action<bool> SetMute);

/// <summary>Only app controls participate. Undo holds values and IDs, never stale Core Audio objects.</summary>
internal sealed class MixEngine(Preferences preferences)
{
    private sealed record Step(string Key, string Id, ChannelState Before, ChannelState After);
    internal const int HistoryLimit = 12;
    private sealed class Entry(string caption, List<Step> steps)
    {
        public string Caption { get; } = caption;
        public List<Step> Steps { get; } = steps;
        public Dictionary<string, MixEdit> RestoreSettings { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> KeepVolume { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> KeepMute { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly List<Entry> undo = [];
    private readonly List<Entry> redo = [];
    public int UndoCount => undo.Count;
    public int RedoCount => redo.Count;
    public bool CanUndo => UndoCount != 0;
    public bool CanRedo => RedoCount != 0;
    public string Caption => undo.LastOrDefault()?.Caption ?? "";
    public string RedoCaption => redo.LastOrDefault()?.Caption ?? "";
    public int Missed { get; private set; }

    private static bool SameGain(float a, float b) => Math.Abs(a - b) < 0.00001f;

    // Muting first and unmuting last avoids a burst at the old volume.
    private static void Write(MixTarget channel, ChannelState from, ChannelState to)
    {
        if (!from.Muted && to.Muted) channel.SetMute(true);
        if (!SameGain(from.Gain, to.Gain)) channel.SetGain(to.Gain);
        if (from.Muted && !to.Muted) channel.SetMute(false);
    }

    private sealed class Pending(MixTarget target, Step step)
    {
        public MixTarget Target { get; } = target;
        public Step Step { get; } = step;
        public ChannelState Last { get; set; } = step.Before;
    }

    private readonly List<Pending> pending = [];
    private string nextCaption = "";
    private Dictionary<string, MixEdit> nextEdits = new(StringComparer.OrdinalIgnoreCase);
    public bool HasPending => pending.Count != 0;

    public int Apply(string caption, IEnumerable<MixTarget> channels, IReadOnlyDictionary<string, MixEdit> edits)
    {
        if (Prepare(caption, channels, edits) == 0) return 0;
        return Advance(1);
    }

    // The window pauses device rescans only while these live references are needed.
    public int Prepare(string caption, IEnumerable<MixTarget> channels, IReadOnlyDictionary<string, MixEdit> edits)
    {
        if (pending.Count != 0) throw new InvalidOperationException("Finish the previous mix before starting another.");
        nextCaption = caption;
        nextEdits = new Dictionary<string, MixEdit>(StringComparer.OrdinalIgnoreCase);
        foreach (var (k, v) in edits) nextEdits[k] = v;
        Missed = 0;
        foreach (var target in channels)
        {
            if (!nextEdits.TryGetValue(target.Key, out var edit)) continue;
            try
            {
                var before = target.Read();
                var after = new ChannelState(edit.Volume is int v ? Math.Clamp(v, 0, 100) / 100f : before.Gain,
                    edit.Muted ?? before.Muted);
                if (SameGain(before.Gain, after.Gain) && before.Muted == after.Muted) continue;
                pending.Add(new(target, new(target.Key, target.Id, before, after)));
            }
            catch { Missed++; }
        }
        return pending.Count;
    }

    private static ChannelState Interpolate(Step step, double progress)
    {
        if (progress >= 1) return step.After;
        if (step.Before.Muted && step.After.Muted) return step.Before;
        // Ease in and out. Muting channels reach silence before their stored level is set.
        double t = progress * progress * (3 - 2 * progress);
        float from = step.Before.Muted ? 0 : step.Before.Gain;
        float to = step.After.Muted ? 0 : step.After.Gain;
        return new((float)(from + (to - from) * t), false);
    }

    public int Advance(double progress)
    {
        progress = Math.Clamp(progress, 0, 1);
        bool final = progress >= 1;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            var item = pending[i];
            var target = item.Target;
            try
            {
                var current = target.Read();
                if (!SameGain(current.Gain, item.Last.Gain) || current.Muted != item.Last.Muted)
                {
                    // A change made in another mixer takes precedence over the rest of the fade.
                    pending.RemoveAt(i);
                    Missed++;
                    continue;
                }
                var next = Interpolate(item.Step, progress);
                try
                {
                    Write(target, current, next);
                    if (!final) item.Last = target.Read();
                }
                catch
                {
                    Write(target, target.Read(), item.Step.Before);
                    throw;
                }
            }
            catch
            {
                pending.RemoveAt(i);
                Missed++;
            }
        }
        if (!final) return 0;
        var changes = pending.Select(p => p.Step).ToList();
        pending.Clear();
        if (changes.Count == 0) return 0;
        var entry = new Entry(nextCaption, changes);
        foreach (var group in changes.GroupBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
        {
            var key = group.Key;
            var pref = preferences.For(key);
            entry.RestoreSettings[key] = new(pref.Volume, pref.Muted);
            if (group.Any(s => !SameGain(s.Before.Gain, s.After.Gain))) pref.Volume = nextEdits[key].Volume ?? pref.Volume;
            if (group.Any(s => s.Before.Muted != s.After.Muted)) pref.Muted = nextEdits[key].Muted ?? pref.Muted;
        }
        undo.Add(entry);
        if (undo.Count > HistoryLimit) undo.RemoveAt(0);
        redo.Clear();
        return entry.RestoreSettings.Count;
    }

    public int Undo(IEnumerable<MixTarget> channels) => Restore(undo, redo, channels);
    public int Redo(IEnumerable<MixTarget> channels) => Restore(redo, undo, channels);

    private int Restore(List<Entry> from, List<Entry> to, IEnumerable<MixTarget> channels)
    {
        Missed = 0;
        if (from.Count == 0 || pending.Count > 0) return 0;
        var entry = from[^1];
        from.RemoveAt(from.Count - 1);
        var inverse = new Entry(entry.Caption, []);
        var live = channels.ToLookup(c => (c.Key.ToLowerInvariant(), c.Id));
        foreach (var step in entry.Steps)
        {
            var target = live[(step.Key.ToLowerInvariant(), step.Id)].FirstOrDefault();
            if (target == null) { Missed++; continue; }
            try
            {
                var current = target.Read();
                bool gain = !entry.KeepVolume.Contains(step.Key) && !SameGain(step.Before.Gain, step.After.Gain) && SameGain(current.Gain, step.After.Gain);
                bool mute = !entry.KeepMute.Contains(step.Key) && step.Before.Muted != step.After.Muted && current.Muted == step.After.Muted;
                if (!gain && !mute) { Missed++; continue; }
                var next = new ChannelState(gain ? step.Before.Gain : current.Gain, mute ? step.Before.Muted : current.Muted);
                try { Write(target, current, next); }
                catch
                {
                    Write(target, target.Read(), current);
                    throw;
                }
                // Redo may only change fields and sessions that Undo actually restored.
                inverse.Steps.Add(new(step.Key, step.Id, current, next));
            }
            catch { Missed++; }
        }
        foreach (var group in inverse.Steps.GroupBy(step => step.Key, StringComparer.OrdinalIgnoreCase))
        {
            string key = group.Key;
            var pref = preferences.For(key);
            var previous = entry.RestoreSettings[key];
            inverse.RestoreSettings[key] = new(pref.Volume, pref.Muted);
            if (group.Any(s => !SameGain(s.Before.Gain, s.After.Gain))) pref.Volume = previous.Volume;
            if (group.Any(s => s.Before.Muted != s.After.Muted)) pref.Muted = previous.Muted;
        }
        if (inverse.Steps.Count > 0) to.Add(inverse);
        return inverse.RestoreSettings.Count;
    }

    public void MarkChanged(string key, bool volume)
    {
        // A later touch takes precedence over every earlier mix, even if the value matches.
        foreach (var entry in undo) (volume ? entry.KeepVolume : entry.KeepMute).Add(key);
        foreach (var entry in redo) (volume ? entry.KeepVolume : entry.KeepMute).Add(key);
    }
}
