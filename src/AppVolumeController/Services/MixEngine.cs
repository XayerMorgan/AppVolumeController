using AppVolumeController.Models;

namespace AppVolumeController.Services;

internal readonly record struct ChannelState(float Gain, bool Muted);
internal readonly record struct MixEdit(int? Volume, bool? Muted);
internal sealed record MixTarget(string Key, string Id, Func<ChannelState> Read, Action<float> SetGain, Action<bool> SetMute);

/// <summary>Only app controls participate. Undo holds values and IDs, never stale Core Audio objects.</summary>
internal sealed class MixEngine(Preferences preferences)
{
    private sealed record Step(string Key, string Id, ChannelState Before, ChannelState After);
    private readonly List<Step> steps = [];
    private readonly Dictionary<string, MixEdit> oldPreferences = new(StringComparer.OrdinalIgnoreCase);

    public bool CanUndo => steps.Count != 0;
    public string Caption { get; private set; } = "";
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
    private IReadOnlyDictionary<string, MixEdit> nextEdits = new Dictionary<string, MixEdit>();

    public int Apply(string caption, IEnumerable<MixTarget> channels, IReadOnlyDictionary<string, MixEdit> edits)
    {
        Prepare(caption, channels, edits);
        return Advance(1);
    }

    // The window pauses device rescans only while these live references are needed.
    public void Prepare(string caption, IEnumerable<MixTarget> channels, IReadOnlyDictionary<string, MixEdit> edits)
    {
        if (pending.Count != 0) throw new InvalidOperationException("Finish the previous mix before starting another.");
        nextCaption = caption;
        nextEdits = edits;
        Missed = 0;
        foreach (var target in channels)
        {
            if (!edits.TryGetValue(target.Key, out var edit)) continue;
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
        steps.Clear();
        steps.AddRange(changes);
        manuallyEditedGain.Clear();
        manuallyEditedMute.Clear();
        Caption = nextCaption;
        oldPreferences.Clear();
        foreach (var key in changes.Select(s => s.Key).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var pref = preferences.For(key);
            oldPreferences[key] = new(pref.Volume, pref.Muted);
            pref.Volume = nextEdits[key].Volume ?? pref.Volume;
            pref.Muted = nextEdits[key].Muted ?? pref.Muted;
        }
        return oldPreferences.Count;
    }

    public int Undo(IEnumerable<MixTarget> channels)
    {
        Missed = 0;
        var live = channels.ToLookup(c => (c.Key, c.Id));
        var restored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var step in steps)
        {
            var target = live[(step.Key, step.Id)].FirstOrDefault();
            if (target == null) { Missed++; continue; }
            try
            {
                var current = target.Read();
                // Preserve manual changes made since the mix was applied.
                bool gain = !manuallyEditedGain.Contains(step.Key) && !SameGain(step.Before.Gain, step.After.Gain) && SameGain(current.Gain, step.After.Gain);
                bool mute = !manuallyEditedMute.Contains(step.Key) && step.Before.Muted != step.After.Muted && current.Muted == step.After.Muted;
                if (!gain && !mute) { Missed++; continue; }
                var next = new ChannelState(gain ? step.Before.Gain : current.Gain, mute ? step.Before.Muted : current.Muted);
                Write(target, current, next);
                restored.Add(target.Key);
            }
            catch { Missed++; }
        }
        steps.Clear();
        foreach (var (key, previous) in oldPreferences)
        {
            var pref = preferences.For(key);
            if (!manuallyEditedGain.Contains(key)) pref.Volume = previous.Volume;
            if (!manuallyEditedMute.Contains(key)) pref.Muted = previous.Muted;
        }
        oldPreferences.Clear();
        manuallyEditedGain.Clear();
        manuallyEditedMute.Clear();
        return restored.Count;
    }

    private readonly HashSet<string> manuallyEditedGain = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> manuallyEditedMute = new(StringComparer.OrdinalIgnoreCase);

    public void MarkChanged(string key, bool volume)
    {
        if (CanUndo) (volume ? manuallyEditedGain : manuallyEditedMute).Add(key);
    }
}
