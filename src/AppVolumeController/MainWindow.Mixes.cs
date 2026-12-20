using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController;

public partial class MainWindow
{
    private readonly MixEngine mixes;
    private readonly MixRules mixRules = new();
    private bool modalOpen;

    private void RefreshMixBar()
    {
        MixButtons.Children.Clear();
        foreach (var saved in preferences.Mixes)
        {
            int index = MixButtons.Children.Count + 1;
            var icon = new StackPanel { Orientation = Orientation.Horizontal, Height = 20, Margin = new Thickness(0, 0, 8, 0) };
            foreach (var level in saved.Apps.Take(6))
            {
                var bar = new Rectangle
                {
                    Width = 3, RadiusX = 1.5, RadiusY = 1.5, VerticalAlignment = VerticalAlignment.Bottom,
                    Height = level.Muted ? 3 : Math.Max(4, level.Volume / 5d), Margin = new Thickness(0, 0, 2, 0)
                };
                bar.SetResourceReference(Shape.FillProperty, level.Muted ? "Text3Brush" :
                    index == 1 ? "LeftBrush" : index == 2 ? "RightBrush" : "AccentBrush");
                icon.Children.Add(bar);
            }
            var label = new TextBlock { Text = saved.Name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 124 * ThemeService.Current.TextScale };
            label.SetResourceReference(TextBlock.FontSizeProperty, "SmallSize");
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(icon);
            content.Children.Add(label);
            var trigger = saved.Apps.FirstOrDefault(a => string.Equals(a.Key, saved.TriggerKey, StringComparison.OrdinalIgnoreCase));
            if (trigger != null)
            {
                var badge = new TextBlock { Text = "\uE895", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    Margin = new Thickness(7, 0, 0, 0), FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
                badge.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                content.Children.Add(badge);
            }
            var button = new Button
            {
                Content = content, Tag = saved, Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 8, 4), ToolTip = $"Review {saved.Name}  (Ctrl+{index})"
            };
            string rule = trigger == null ? "" : $". Automatically applies when {trigger.Name} connects";
            button.ToolTip += rule;
            System.Windows.Automation.AutomationProperties.SetName(button, $"Review mix {saved.Name}{rule}");
            System.Windows.Automation.AutomationProperties.SetAcceleratorKey(button, $"Ctrl+{index}");
            button.Click += (_, _) => OpenMix(saved);
            MixButtons.Children.Add(button);
        }
        NewMixButton.Visibility = preferences.Mixes.Count < SavedMix.MaxMixes ? Visibility.Visible : Visibility.Collapsed;
        NewMixButton.IsEnabled = Rows.Any(SavedMix.CanSave);
        MixHint.Visibility = preferences.Mixes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void NewMixClick(object sender, RoutedEventArgs e) => OpenMix(null);

    private void OpenMix(SavedMix? saved)
    {
        if (fadeTimer.IsEnabled) AdvanceFade(true);
        var name = Enumerable.Range(1, SavedMix.MaxMixes + 1).Select(n => $"Mix {n}")
            .First(n => !preferences.Mixes.Any(m => m.Name.Equals(n, StringComparison.OrdinalIgnoreCase)));
        var current = SavedMix.Capture(name, Rows);
        if (saved == null && (current.Apps.Count == 0 || preferences.Mixes.Count >= SavedMix.MaxMixes))
        {
            SetStatus(current.Apps.Count == 0 ? "Play audio in an app before saving a mix." : "Select a saved mix to replace or delete it.", true);
            return;
        }
        modalOpen = true;
        try
        {
            var dialog = new MixWindow(saved, current, preferences.Mixes, CommitMix, preview, Rows) { Owner = this };
            dialog.ShowDialog();
        }
        finally { modalOpen = false; }
    }

    internal bool CommitMix(MixOperation operation, SavedMix saved)
    {
        if (fadeTimer.IsEnabled) AdvanceFade(true);
        if (operation is MixOperation.Recall or MixOperation.Fade)
        {
            var edits = saved.Apps.ToDictionary(a => a.Key, a => new MixEdit(a.Volume, a.Muted), StringComparer.OrdinalIgnoreCase);
            if (operation == MixOperation.Fade)
            {
                if (mixes.Prepare(saved.Name, GetMixTargets(), edits) == 0)
                {
                    CompleteMixChange(0, saved.Name);
                    return true;
                }
                fadeStarted = Environment.TickCount64;
                fadeCaption = saved.Name;
                SetStatus($"Fading to {saved.Name}…");
                fadeTimer.Start();
            }
            else ApplyEdits(saved.Name, edits);
            return true;
        }
        var prior = preferences.Mixes;
        var updated = prior.ToList();
        int index = updated.FindIndex(m => m.Name.Equals(saved.Name, StringComparison.OrdinalIgnoreCase));
        if (operation == MixOperation.Save)
        {
            if (index >= 0 || updated.Count >= SavedMix.MaxMixes) return false;
            updated.Add(saved);
        }
        else if (index < 0) return false;
        else if (operation == MixOperation.Rule)
        {
            if (saved.TriggerKey is string key && (!saved.Apps.Any(a => string.Equals(a.Key, key, StringComparison.OrdinalIgnoreCase) && SavedMix.CanTrigger(a)) ||
                updated.Any(m => !m.Name.Equals(saved.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(m.TriggerKey, key, StringComparison.OrdinalIgnoreCase)))) return false;
            updated[index] = saved;
        }
        else if (operation == MixOperation.Replace) updated[index] = saved;
        else updated.RemoveAt(index);
        preferences.Mixes = updated;
        if (!preview)
        {
            try { preferences.Save(); }
            catch { preferences.Mixes = prior; return false; }
        }
        RefreshMixBar();
        SetStatus(operation switch
        {
            MixOperation.Delete => $"Deleted {saved.Name}.",
            MixOperation.Rule => saved.TriggerKey == null ? $"Automatic switching off for {saved.Name}." : $"Automatic switching on for {saved.Name}.",
            _ => $"Saved {saved.Name}."
        }, true);
        return true;
    }

    private IEnumerable<MixTarget> GetMixTargets()
    {
        foreach (var row in Rows)
        {
            if (preview)
            {
                yield return new(row.Key, row.Key, () => new(row.Volume / 100f, row.Muted),
                    value => row.Sync((int)Math.Round(value * 100), row.Muted), value => row.Sync(row.Volume, value));
                continue;
            }
            foreach (var session in row.Sessions)
                yield return new(row.Key, session.Id,
                    () => new(session.Control.SimpleAudioVolume.Volume, session.Control.SimpleAudioVolume.Mute),
                    value => session.Control.SimpleAudioVolume.Volume = value,
                    value => session.Control.SimpleAudioVolume.Mute = value);
        }
    }

    private readonly DispatcherTimer fadeTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private long fadeStarted;
    private string fadeCaption = "";

    private void AdvanceFade(bool finish = false)
    {
        if (!fadeTimer.IsEnabled) return;
        double progress = finish ? 1 : Math.Clamp((Environment.TickCount64 - fadeStarted) / 600.0, 0, 1);
        int changed = mixes.Advance(progress);
        if (progress >= 1)
        {
            fadeTimer.Stop();
            CompleteMixChange(changed, fadeCaption);
        }
        else if (!preview)
        {
            foreach (var row in Rows)
            {
                if (row.Sessions.Count == 0) continue;
                try
                {
                    var volume = row.Sessions[0].Control.SimpleAudioVolume;
                    row.Sync((int)Math.Round(volume.Volume * 100), row.Sessions.All(s => s.Control.SimpleAudioVolume.Mute));
                }
                catch { /* A closed channel will disappear on the next scan. */ }
            }
        }
    }

    private void ApplyEdits(string caption, Dictionary<string, MixEdit> edits)
    {
        if (fadeTimer.IsEnabled) AdvanceFade(true);
        int changed = mixes.Apply(caption, GetMixTargets(), edits);
        CompleteMixChange(changed, caption);
    }

    private void UndoMixClick(object sender, RoutedEventArgs e) => UndoMix();

    private void UndoMix()
    {
        if (fadeTimer.IsEnabled) AdvanceFade(true);
        if (!mixes.CanUndo) return;
        var caption = mixes.Caption;
        CompleteMixChange(mixes.Undo(GetMixTargets()), $"Undo {caption}");
    }

    private void RedoMixClick(object sender, RoutedEventArgs e) => RedoMix();

    private void RedoMix()
    {
        if (fadeTimer.IsEnabled) AdvanceFade(true);
        if (!mixes.CanRedo) return;
        var caption = mixes.RedoCaption;
        CompleteMixChange(mixes.Redo(GetMixTargets()), $"Redo {caption}");
    }

    private void CompleteMixChange(int changed, string caption)
    {
        UndoMixButton.IsEnabled = mixes.CanUndo;
        RedoMixButton.IsEnabled = mixes.CanRedo;
        UndoMixButton.ToolTip = mixes.CanUndo ? $"Undo {mixes.Caption} (Ctrl+Z) · {mixes.UndoCount} available" : "Undo a mix change (Ctrl+Z)";
        RedoMixButton.ToolTip = mixes.CanRedo ? $"Redo {mixes.RedoCaption} (Ctrl+Y) · {mixes.RedoCount} available" : "Redo a mix change (Ctrl+Y)";
        System.Windows.Automation.AutomationProperties.SetName(UndoMixButton, $"Undo {mixes.Caption}");
        System.Windows.Automation.AutomationProperties.SetName(RedoMixButton, $"Redo {mixes.RedoCaption}");
        if (!preview)
        {
            saveTimer.Stop();
            Save();
            Refresh(allowRule: false);
        }
        if (demo) UpdateDemo(Environment.TickCount64);
        RefreshFilter();
        string result = changed == 0 ? "No changes" : $"{changed} app{(changed == 1 ? "" : "s")} updated";
        string missed = mixes.Missed > 0 ? $" · {mixes.Missed} session{(mixes.Missed == 1 ? "" : "s")} skipped" : "";
        SetStatus(saveError ?? $"{caption} · {result}{missed}", true);
    }
}
