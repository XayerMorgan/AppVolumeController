using System.Windows;
using System.Windows.Controls;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController;

internal enum MixOperation { Save, Recall, Fade, Replace, Delete, Rule }

public partial class MixWindow : Window
{
    private readonly SavedMix? saved;
    private readonly SavedMix current;
    private readonly IReadOnlyList<SavedMix> mixes;
    private readonly Func<MixOperation, SavedMix, bool> commit;
    private MixOperation operation;
    private readonly Dictionary<string, AppRow> connected;

    internal MixWindow(SavedMix? saved, SavedMix current, IReadOnlyList<SavedMix> mixes,
        Func<MixOperation, SavedMix, bool> commit, bool demo, IEnumerable<AppRow> rows)
    {
        connected = rows.ToDictionary(r => r.Key, StringComparer.OrdinalIgnoreCase);
        this.saved = saved;
        this.current = current;
        this.mixes = mixes;
        this.commit = commit;
        InitializeComponent();
        Width = Math.Min(SystemParameters.WorkArea.Width - 24, Width * ThemeService.Current.TextScale);
        Height = Math.Min(SystemParameters.WorkArea.Height - 24, Height * ThemeService.Current.TextScale);
        operation = saved == null ? MixOperation.Save : MixOperation.Recall;
        Heading.Text = saved?.Name ?? "Save this mix";
        Title = demo ? "Demo mixes" : "Saved mixes";
        NamePanel.Visibility = saved == null ? Visibility.Visible : Visibility.Collapsed;
        EditActions.Visibility = saved == null ? Visibility.Collapsed : Visibility.Visible;
        Replace.IsEnabled = current.Apps.Count > 0;
        AutoSection.Visibility = saved == null ? Visibility.Collapsed : Visibility.Visible;
        if (saved != null)
        {
            TriggerApp.ItemsSource = saved.Apps.Where(SavedMix.CanTrigger)
                .Select(a => new TriggerChoice(a.Key, a.Name)).Prepend(new("", "Off")).ToList();
            TriggerApp.SelectedValue = saved.TriggerKey ?? "";
            UpdateRuleState();
        }
        MixName.MaxLength = SavedMix.MaxNameLength;
        MixName.Text = current.Name;
        var levels = (saved ?? current).Apps;
        var now = current.Apps.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);
        int online = levels.Count(a => now.ContainsKey(a.Key));
        Summary.Text = saved == null ? "Includes every connected app, even when a filter is on."
            : online == levels.Count ? $"All {online} saved apps connected."
            : $"{online} of {levels.Count} apps connected. Offline apps will be skipped.";
        Scope.Text = (demo ? "Demo only. " : "") + "One level and mute setting per app. Master volume and output device stay unchanged.";
        ShowLevels(levels, now, saved == null);
        Commit.Content = saved == null ? "Save mix" : "Apply mix";
        Fade.Visibility = saved == null ? Visibility.Collapsed : Visibility.Visible;
        Fade.IsEnabled = online > 0;
        Commit.IsDefault = saved == null;
        Commit.IsEnabled = saved == null ? ValidName() : online > 0;
        if (saved == null)
        {
            CurrentHeader.Visibility = Visibility.Collapsed;
            LevelHeader.Text = "Volume";
            Grid.SetColumnSpan(LevelHeader, 2);
            Grid.SetColumn(LevelHeader, 1);
        }
        Loaded += (_, _) =>
        {
            if (saved == null) { MixName.Focus(); MixName.SelectAll(); }
            else if (Commit.IsEnabled) Commit.Focus();
        };
    }

    private void ShowLevels(List<AppLevel> levels, Dictionary<string, AppLevel> reference, bool creating = false)
    {
        Levels.ItemsSource = levels.Select(level =>
        {
            var row = connected.GetValueOrDefault(level.Key) ?? new AppRow { Key = level.Key, Name = level.Name };
            var other = reference.GetValueOrDefault(level.Key);
            return new
            {
                Row = row,
                Level = level,
                CurrentLabel = other?.Label ?? (operation == MixOperation.Replace ? "New app" : "Offline"),
                CurrentGain = other is { Muted: false } ? other.Volume : 0,
                SavedGain = level.Muted ? 0 : level.Volume,
                CurrentVisibility = creating ? Visibility.Collapsed : Visibility.Visible,
                LevelColumn = creating ? 1 : 2,
                LevelSpan = creating ? 2 : 1
            };
        }).ToList();
    }

    private bool ValidName() => !string.IsNullOrWhiteSpace(MixName.Text) &&
        !mixes.Any(m => m.Name.Equals(MixName.Text.Trim(), StringComparison.OrdinalIgnoreCase));

    private void NameChanged(object sender, TextChangedEventArgs e)
    {
        if (Commit == null || saved != null) return;
        Commit.IsEnabled = ValidName();
        Feedback.Text = Commit.IsEnabled || string.IsNullOrWhiteSpace(MixName.Text) ? "" : "A mix with this name already exists.";
    }

    private sealed record TriggerChoice(string Key, string Label);

    private void TriggerChanged(object sender, SelectionChangedEventArgs e) => UpdateRuleState();

    private void UpdateRuleState()
    {
        if (saved == null || TriggerApp.SelectedItem is not TriggerChoice option) return;
        var other = mixes.FirstOrDefault(m => m != saved && string.Equals(m.TriggerKey, option.Key, StringComparison.OrdinalIgnoreCase));
        SaveRule.IsEnabled = other == null && (saved.TriggerKey ?? "") != option.Key;
        AutoHelp.Text = other != null ? $"Already assigned to {other.Name}. Turn that rule off first."
            : option.Key == "" ? "Choose an app to fade to this mix when its audio session connects."
            : $"When {option.Label} connects, this mix can change volumes and unmute apps.";
    }

    private void SaveRuleClick(object sender, RoutedEventArgs e)
    {
        if (saved == null || !SaveRule.IsEnabled || TriggerApp.SelectedItem is not TriggerChoice option) return;
        if (commit(MixOperation.Rule, saved with { TriggerKey = option.Key == "" ? null : option.Key })) Close();
        else Feedback.Text = "Could not save the rule. Your previous settings are unchanged.";
    }

    private void ReplaceClick(object sender, RoutedEventArgs e)
    {
        operation = MixOperation.Replace;
        Summary.Text = "Replace all saved levels with the connected apps below?";
        LevelHeader.Text = "New";
        var previous = saved!.Apps.ToDictionary(a => a.Key, StringComparer.OrdinalIgnoreCase);
        ShowLevels(current.Apps, previous);
        CurrentHeader.Text = "Saved";
        bool dropsRule = saved.TriggerKey != null && current.Apps.All(a => !string.Equals(a.Key, saved.TriggerKey, StringComparison.OrdinalIgnoreCase));
        Confirm("Replace mix", dropsRule ? "The trigger app is offline. Replacing this mix removes offline apps and disables the rule."
            : "Apps that are currently offline will be removed from this mix.");
    }

    private void RemoveClick(object sender, RoutedEventArgs e)
    {
        operation = MixOperation.Delete;
        Commit.SetResourceReference(BackgroundProperty, "Surface2Brush");
        Commit.SetResourceReference(BorderBrushProperty, "DangerBrush");
        Commit.SetResourceReference(ForegroundProperty, "DangerBrush");
        Confirm("Delete mix", "Delete this saved mix permanently? Current audio will stay unchanged.");
    }

    private void Confirm(string label, string message)
    {
        Feedback.Text = message;
        Fade.Visibility = AutoSection.Visibility = Visibility.Collapsed;
        EditActions.Visibility = Visibility.Collapsed;
        Commit.IsEnabled = true;
        Commit.Content = label;
        Commit.Focus();
    }

    private void FadeClick(object sender, RoutedEventArgs e)
    {
        if (saved != null && operation == MixOperation.Recall && commit(MixOperation.Fade, saved)) Close();
    }

    private void CommitClick(object sender, RoutedEventArgs e)
    {
        if (operation == MixOperation.Save && !ValidName()) return;
        var mix = operation switch
        {
            MixOperation.Save => current with { Name = MixName.Text.Trim() },
            MixOperation.Replace => current with { Name = saved!.Name, TriggerKey = current.Apps.FirstOrDefault(a => string.Equals(a.Key, saved.TriggerKey, StringComparison.OrdinalIgnoreCase))?.Key },
            _ => saved!
        };
        if (commit(operation, mix)) Close();
        else Feedback.Text = "Windows couldn't save this mix. Check access to your preferences folder and try again.";
    }
}
