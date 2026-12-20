using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController;

public partial class MainWindow : Window
{
    public ObservableCollection<AppRow> Rows { get; } = new();
    public ObservableCollection<OutputDeviceInfo> OutputDevices { get; } = new();
    public ICollectionView VisibleRows { get; }

    private readonly AudioService? audio;
    private readonly Preferences preferences;
    private readonly bool preview;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer meterTimer;
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };

    private HashSet<string> previous = new();
    private bool syncing;
    private DateTime lastKeyboardAdjustment;
    private DateTime lastMeterTick = DateTime.UtcNow;
    private string? saveError;

    // Master meter ballistics state
    private double masterPeakL, masterPeakR, masterHoldL, masterHoldR;
    private double masterHoldTimerL, masterHoldTimerR;

    private string? monitoredDevice;
    private long lastPeakLabel;
    private float recentPeak;
    private bool playingChanged;
    private bool ActivityFilter => FilterPlaying.IsChecked == true || FilterRecent.IsChecked == true;

    // Quick-set flyout target
    private AppRow? quickSetTarget;

    // Rotary knob vertical drag state
    private bool draggingKnob;
    private double knobDragStartY;
    private double knobDragStartValue;
    private string cachedSearchQuery = "";

    public MainWindow(Preferences? preferences = null, bool preview = false, bool demo = false)
    {
        this.demo = demo;
        preview |= demo;
        this.preferences = preferences ?? (preview ? new Preferences() : Preferences.Load());
        this.preview = preview;
        mixes = new MixEngine(this.preferences);
        if (!preview) audio = new();

        VisibleRows = CollectionViewSource.GetDefaultView(Rows);
        VisibleRows.Filter = MatchesFilter;

        meterTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, OnMeterTick, Dispatcher);
        meterTimer.Stop();

        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 16);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 16);
        DataContext = this;
        InitializeOutputs();
        InitializeMini();
        Remember.IsChecked = this.preferences.RememberVolumes;

        ConsoleScroll.SizeChanged += (_, _) => UpdateStripSize();
        ApplyViewMode();
        RefreshMixBar();
        ThemeService.Changed += OnThemeChanged;
        SourceInitialized += (_, _) => ApplyWindowBackdrop();
        StateChanged += (_, _) => OnWindowStateChanged();

        Loaded += (_, _) =>
        {
            ApplyWindowBackdrop();
            UpdateResponsiveLayout();
            if (!preview) Refresh();
            else if (demo) StartDemo();
        };

        timer.Tick += (_, _) =>
        {
            if (!fadeTimer.IsEnabled && !modalOpen && !MixPopup.IsOpen && !MiniShortcut.IsDropDownOpen && Mouse.Captured == null && !DeviceSelector.IsDropDownOpen && !QuickSetPopup.IsOpen &&
                DateTime.UtcNow - lastKeyboardAdjustment > TimeSpan.FromMilliseconds(800))
                Refresh();
        };

        fadeTimer.Tick += (_, _) => AdvanceFade();
        // Resolve an in-progress transition before a new command or session rebuild.
        PreviewMouseDown += (_, _) => AdvanceFade(true);
        PreviewMouseWheel += (_, _) => AdvanceFade(true);
        Closing += (_, _) => AdvanceFade(true);
        testTimer.Tick += (_, _) => UpdateTestFeedback();
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); Save(); };
        AppList.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(new Action(() => { if (!IsAppsListFocused()) Sort(); }));
        ConsoleAppList.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(new Action(() => { if (!IsAppsListFocused()) Sort(); }));

        if (!preview)
        {
            timer.Start();
            meterTimer.Start();
        }

        Closed += (_, _) =>
        {
            ThemeService.Changed -= OnThemeChanged;
            timer.Stop();
            meterTimer.Stop();
            demoTimer.Stop();
            testTimer.Stop();
            if (saveTimer.IsEnabled) { saveTimer.Stop(); Save(); }
            hotkey?.Dispose();
            audio?.Dispose();
        };
    }

    private bool IsAppsListFocused() => AppList.IsKeyboardFocusWithin || ConsoleAppList.IsKeyboardFocusWithin || MiniList.IsKeyboardFocusWithin;

    private void OnThemeChanged()
    {
        foreach (var row in Rows) row.RefreshTintBrushes();
        foreach (var channel in Channels) channel.Level.RefreshTintBrushes();
        if (demo) demoTimer.IsEnabled = WindowState != WindowState.Minimized && SystemParameters.ClientAreaAnimation && !ThemeService.UsesHighContrast;
        RefreshMixBar();
        ApplyViewMode();
        ApplyWindowBackdrop();
        UpdateResponsiveLayout();
    }

    private void ApplyWindowBackdrop()
    {
        bool requestMica = string.Equals(ThemeService.Current.Backdrop, "Mica", StringComparison.OrdinalIgnoreCase);
        BackdropService.Apply(this, ThemeService.IsCurrentThemeDark, requestMica, preview);
    }

    private void OnWindowStateChanged()
    {
        if (demo) demoTimer.IsEnabled = WindowState != WindowState.Minimized && SystemParameters.ClientAreaAnimation && !ThemeService.UsesHighContrast;
        if (preview) return;
        if (WindowState == WindowState.Minimized)
        {
            meterTimer.Stop();
        }
        else if (!meterTimer.IsEnabled)
        {
            lastMeterTick = DateTime.UtcNow;
            meterTimer.Start();
        }
    }

    private void WindowSizeChanged(object sender, SizeChangedEventArgs e) => UpdateResponsiveLayout();

    private void UpdateResponsiveLayout()
    {
        if (WorkspaceGrid == null) return;
        if (miniMode)
        {
            UpdateMiniSize();
            return;
        }
        double scale = ThemeService.Current.TextScale;
        bool twoColumn = ActualWidth >= 1000 + (scale - 1) * 440 && scale < 1.75;
        bool compact = !twoColumn && scale <= 1.25;
        var labelVisibility = ActualWidth < 993 ? Visibility.Collapsed : Visibility.Visible;
        MiniLabel.Visibility = OutputsModeLabel.Visibility = ActualWidth < 835 ? Visibility.Collapsed : Visibility.Visible;
        ListModeLabel.Visibility = ConsoleModeLabel.Visibility = ActualWidth < 705 ? Visibility.Collapsed : Visibility.Visible;
        DemoLabel.Visibility = labelVisibility;
        RescanLabel.Visibility = AppearanceLabel.Visibility = HelpLabel.Visibility = labelVisibility;
        HeaderMixSummary.Visibility = ActualWidth < 1100 ? Visibility.Collapsed : Visibility.Visible;
        CompactControlsColumn.Width = compact ? new GridLength(1.3, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(OutputControls, compact ? 1 : 0);
        Grid.SetRow(OutputControls, compact ? 1 : 2);
        OutputControls.Margin = compact ? new Thickness(18, 6, 0, 0) : new Thickness(0);
        bool wrapToolbar = scale > 1.25 || (scale > 1 && ActualWidth < 1120);
        Grid.SetRow(SearchPanel, wrapToolbar ? 1 : 0);
        Grid.SetColumn(SearchPanel, wrapToolbar ? 0 : 1);
        SearchField.Width = wrapToolbar ? 320 : 188;
        ChannelLegend.Visibility = scale > 1.5 ? Visibility.Collapsed : Visibility.Visible;
        bool tightOutputs = ShowOutputs && compactGraph && ActualHeight < 930;
        Timeline.Visibility = !tightOutputs && ActualHeight >= 810 && !compact && scale == 1 ? Visibility.Visible : Visibility.Collapsed;
        History.Height = tightOutputs ? 38 : ActualHeight < 790 || compact ? 48 : Timeline.Visibility == Visibility.Visible ? 68 : 74;
        History.Visibility = ActualHeight < 700 ? Visibility.Collapsed : Visibility.Visible;
        bool fixedList = twoColumn && scale == 1 && ActualHeight >= 770;
        AppScroll.MaxHeight = fixedList ? Math.Max(240, ActualHeight - 416) : double.PositiveInfinity;
        MixButtons.MaxWidth = Math.Max(290, ActualWidth - (twoColumn ? 535 + 160 * (scale - 1) : 175));
        MixHint.MaxWidth = ActualWidth < 1040 ? 155 : 310;
        Resources["RowLayout"] = scale >= 1.5 ? "Stacked" : "Inline";
        Resources["DeviceListHeight"] = scale * (ActualHeight < 810 ? 102d : 140d);
        bool wrapFooter = scale >= 1.5 && ActualWidth < 1100;
        Grid.SetRow(Status, wrapFooter ? 1 : 0);
        Grid.SetColumn(Status, wrapFooter ? 0 : 1);
        Grid.SetColumnSpan(Status, wrapFooter ? 2 : 1);
        Status.HorizontalAlignment = wrapFooter ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        Status.Margin = wrapFooter ? new Thickness(0, 3, 0, 0) : new Thickness(16, 0, 0, 0);
        UpdateStripSize();
        if (twoColumn)
        {
            MasterColumn.Width = new GridLength(332 + 160 * (scale - 1));
            GutterColumn.Width = new GridLength(16);
            AppsColumn.Width = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(MasterPanel, 0);
            Grid.SetRow(MasterPanel, 0);
            Grid.SetColumnSpan(MasterPanel, 1);
            Grid.SetColumn(MixerPanel, 2);
            Grid.SetRow(MixerPanel, 0);
            Grid.SetColumnSpan(MixerPanel, 1);
            MasterPanel.Margin = new Thickness(0);
            SetOutputLayout(true);
        }
        else
        {
            MasterColumn.Width = new GridLength(1, GridUnitType.Star);
            GutterColumn.Width = new GridLength(0);
            AppsColumn.Width = new GridLength(0);
            Grid.SetColumn(MasterPanel, 0);
            Grid.SetRow(MasterPanel, ShowOutputs ? 1 : 0);
            Grid.SetColumnSpan(MasterPanel, 3);
            Grid.SetColumn(MixerPanel, 0);
            Grid.SetRow(MixerPanel, ShowOutputs ? 0 : 1);
            Grid.SetColumnSpan(MixerPanel, 3);
            MasterPanel.Margin = new Thickness(0);
            SetOutputLayout(false);
        }
    }

    private void UpdateStripSize()
    {
        double scale = ThemeService.Current.TextScale;
        double min = 126 * scale;
        double width = Math.Max(min, ConsoleScroll.ActualWidth - 2);
        int count = Math.Clamp(VisibleRows.Cast<AppRow>().Count(), 1, Math.Max(1, (int)(width / (min + 8))));
        double strip = Math.Clamp(Math.Floor(width / count) - 8, min, 190 * scale);
        if (!Equals(Resources["StripWidth"], strip)) Resources["StripWidth"] = strip;
        var height = new GridLength(Math.Clamp(ActualHeight - 654, 164, 360));
        if (!Equals(Resources["StripHeight"], height)) Resources["StripHeight"] = height;
    }

    public void ApplyViewMode()
    {
        if (AppList == null || ConsoleScroll == null) return;
        bool isConsole = string.Equals(ThemeService.Current.View, "Console", StringComparison.OrdinalIgnoreCase);

        ViewListRadio.IsChecked = !isConsole && !ShowOutputs;
        ViewConsoleRadio.IsChecked = isConsole && !ShowOutputs;
        ViewOutputsRadio.IsChecked = ShowOutputs;
        UpdateResponsiveLayout();

        AppsHeading.Text = isConsole ? "Channels" : "App mixer";

        AppScroll.Visibility = isConsole ? Visibility.Collapsed : Visibility.Visible;
        ConsoleScroll.Visibility = isConsole ? Visibility.Visible : Visibility.Collapsed;

        UpdateStripSize();
    }

    private void ViewToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string view }) return;
        useOutputFallback = false;
        preferences.Appearance.View = view;
        ThemeService.Current.View = view;
        ApplyViewMode();
        MainScroll.ScrollToTop();
        if (demo) SetStatus(ShowOutputs ? "Try a device test or switch the simulated default." : "Select a mix to compare levels, then apply it or cancel.");
        Save();
    }

    internal static bool MatchesSearch(AppRow row, string trimmedQuery)
    {
        if (string.IsNullOrEmpty(trimmedQuery)) return true;
        if (row.Name.Contains(trimmedQuery, StringComparison.CurrentCultureIgnoreCase)) return true;
        return !string.IsNullOrWhiteSpace(row.Key) &&
               !row.Key.StartsWith("process-", StringComparison.OrdinalIgnoreCase) &&
               row.Key.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase);
    }

    private bool MatchesFilter(object value)
    {
        if (value is not AppRow row) return false;
        if (FavoritesOnly?.IsChecked == true && !row.Favorite) return false;
        if (FilterPlaying?.IsChecked == true && !row.IsPlaying) return false;
        if (FilterRecent?.IsChecked == true && !row.IsRecent) return false;
        return MatchesSearch(row, cachedSearchQuery);
    }

    private void Refresh(bool announce = false, bool allowRule = true)
    {
        if (audio == null || fadeTimer.IsEnabled) return;
        syncing = true;
        try
        {
            audio.Scan();
            foreach (var group in audio.Sessions.GroupBy(s => s.Key, StringComparer.OrdinalIgnoreCase))
            {
                var first = group.First();
                var pref = preferences.For(group.Key);
                var sessions = group.ToList();
                foreach (var session in sessions.Where(s => !previous.Contains(s.Id)))
                    if (preferences.RememberVolumes && !group.Key.StartsWith("process-", StringComparison.OrdinalIgnoreCase))
                        try
                        {
                            if (pref.Muted == true) session.Control.SimpleAudioVolume.Mute = true;
                            if (pref.Volume.HasValue) session.Control.SimpleAudioVolume.Volume = Math.Clamp(pref.Volume.Value, 0, 100) / 100f;
                            if (pref.Muted == false) session.Control.SimpleAudioVolume.Mute = false;
                        }
                        catch { }

                var row = Rows.FirstOrDefault(r => string.Equals(r.Key, group.Key, StringComparison.OrdinalIgnoreCase));
                if (row == null)
                {
                    var (icon, rawTint) = IconService.GetIconAndTint(first.Path, group.Key);
                    row = new() { Key = group.Key, Name = first.Name, Icon = icon, RawTint = rawTint, Favorite = pref.Favorite };
                    row.RefreshTintBrushes();
                    row.Changed = Change;
                    Rows.Add(row);
                }
                row.Sessions = sessions;
                try
                {
                    var (peakL, peakR) = GetGroupPeakStereo(sessions);
                    int peak = (int)Math.Round(Math.Clamp(Math.Max(peakL, peakR) * 100f, 0f, 100f));
                    row.Sync((int)Math.Round(first.Control.SimpleAudioVolume.Volume * 100), sessions.All(s => s.Control.SimpleAudioVolume.Mute), peak);
                    playingChanged |= row.TrackSignal(peakL, peakR, Environment.TickCount64);
                    bool mixedVolume = sessions.Any(s => Math.Abs(s.Control.SimpleAudioVolume.Volume * 100 - row.Volume) > 1);
                    bool mixedMute = !row.Muted && sessions.Any(s => s.Control.SimpleAudioVolume.Mute);
                    row.Detail = sessions.Count == 1 ? "1 session" : $"{sessions.Count} sessions";
                    if (mixedVolume) row.Detail += " · Mixed";
                    if (mixedMute) row.Detail += " · Some muted";
                }
                catch { row.Detail = "Reconnecting…"; }
            }

            if (ActivityFilter && !IsAppsListFocused())
                playingChanged |= Rows.Any(row => MatchesFilter(row) != VisibleRows.Contains(row));
            var keys = audio.Sessions.Select(s => s.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var row in Rows.Where(r => !keys.Contains(r.Key)).ToList())
            {
                if (Keyboard.FocusedElement is FrameworkElement focused && focused.DataContext == row) { if (miniMode) MiniAll.Focus(); else SearchBox.Focus(); }
                Rows.Remove(row);
            }
            Sort();
            // Keep known IDs through a brief access failure. Reconnecting to the same
            // sessions should not overwrite changes made in another mixer.
            if (audio.IncompleteScan) previous.UnionWith(audio.Sessions.Select(s => s.Id));
            else previous = audio.Sessions.Select(s => s.Id).ToHashSet();

            SyncOutputDevices(audio.OutputDevices);
            var state = default(ChannelState);
            bool hasOutput = audio.Master != null && audio.TryReadOutput(audio.Master.ID, out state);
            MasterSlider.IsEnabled = MasterKnobSlider.IsEnabled = MasterMute.IsEnabled = hasOutput;
            DeviceSelector.IsEnabled = OutputDevices.Count > 0;
            TestChimeButton.IsEnabled = TestStereoButton.IsEnabled = hasOutput || OutputDevices.Count > 0;
            MasterPresetBar.IsEnabled = hasOutput;
            if (monitoredDevice != audio.Master?.ID)
            {
                monitoredDevice = audio.Master?.ID;
                ResetHistory();
                SetMasterPeak(0, 0);
            }
            if (hasOutput)
            {
                MasterSlider.Value = Math.Round(state.Gain * 100);
                MasterMute.IsChecked = state.Muted;
                MasterKnobSlider.Tag = MasterMute.IsChecked == true;
                UpdateMasterMeter(0.033);
            }
            else
            {
                MasterSlider.Value = 0;
                MasterMute.IsChecked = false;
                MasterKnobSlider.Tag = false;
                OutputPeak.Text = "Offline";
                SetMasterPeak(0, 0);
            }

            UpdateListState();
            if (announce || saveError != null || Environment.TickCount64 >= statusUntil)
                SetStatus(saveError ?? (audio.Error == null
                ? (announce ? "Audio sessions refreshed." : miniMode ? "Ctrl+M returns to the full mixer." : "Refreshing every 3 s · F5 rescan · Ctrl+F search")
                : hasOutput && Rows.Count == 0 ? "Windows did not return an app list. Master output is available."
                : "Some audio devices are unavailable. Check your output connection, then rescan."), announce || audio.Error != null);
            Status.ToolTip = saveError ?? audio.Error;
            SyncChannels();
            var triggered = mixRules.Observe(preferences.Mixes, keys, monitoredDevice, !audio.IncompleteScan);
            if (allowRule && triggered != null)
                CommitMix(MixOperation.Fade, triggered);
        }
        catch (Exception e) { mixRules.Reset(); SetStatus("Unable to refresh audio. Rescan to try again.", true); Status.ToolTip = e.Message; }
        finally { syncing = false; }
    }

    private void OnMeterTick(object? sender, EventArgs e)
    {
        if (syncing || preview || audio == null) return;
        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - lastMeterTick).TotalSeconds, 0.01, 0.25);
        lastMeterTick = now;

        UpdateMasterMeter(dt);
        PollDeviceMeters(dt);
        foreach (var row in Rows)
        {
            if (row.Sessions.Count == 0) continue;
            var (l, r) = GetGroupPeakStereo(row.Sessions);
            bool wasPlaying = row.IsPlaying;
            row.UpdateBallistics(l, r, dt);
            playingChanged |= row.TrackSignal(l, r, Environment.TickCount64);
            playingChanged |= row.IsPlaying != wasPlaying;
        }
        RefreshPlayingFilter();
    }

    private void RefreshPlayingFilter()
    {
        if (playingChanged && ActivityFilter && Mouse.Captured == null &&
            !QuickSetPopup.IsOpen && !IsAppsListFocused())
        {
            RefreshFilter();
        }
    }

    private void UpdateMasterMeter(double dt)
    {
        if (audio?.Master == null) { SetMasterPeak(0, 0); return; }
        try
        {
            var meter = audio.Master.AudioMeterInformation;
            float l, r;
            if (meter.PeakValues.Count >= 2) { l = meter.PeakValues[0]; r = meter.PeakValues[1]; }
            else { l = r = meter.MasterPeakValue; }

            if (MasterMute.IsChecked == true) l = r = 0;
            ApplyMasterBallistics(l, r, dt);
            PushHistory(l, r, Environment.TickCount64);
        }
        catch { SetMasterPeak(0, 0); PushHistory(0, 0, Environment.TickCount64); }
    }

    private void ResetHistory()
    {
        History.Clear();
        recentPeak = 0;
        lastPeakLabel = 0;
        OutputPeak.Text = MasterSlider.IsEnabled ? "Standby" : "Offline";
    }

    internal void PushHistory(float left, float right, long milliseconds)
    {
        History.Push(left, right, milliseconds);
        recentPeak = Math.Max(recentPeak, Math.Max(left, right));
        if (milliseconds - lastPeakLabel < 500) return;
        OutputPeak.Text = MasterMute.IsChecked == true ? "Muted"
            : recentPeak <= 0.001f ? "Standby" : $"{20 * Math.Log10(recentPeak):0.0} dBFS";
        recentPeak = 0;
        lastPeakLabel = milliseconds;
    }

    private void ApplyMasterBallistics(float rawL, float rawR, double dt)
    {
        double normL = AppRow.LinearToNormalizedDb(rawL);
        double normR = AppRow.LinearToNormalizedDb(rawR);

        double releaseStep = (20.0 / 60.0) * dt;
        double holdDecayStep = (26.0 / 60.0) * dt;

        masterPeakL = normL >= masterPeakL ? normL : Math.Max(0.0, masterPeakL - releaseStep);
        masterPeakR = normR >= masterPeakR ? normR : Math.Max(0.0, masterPeakR - releaseStep);

        if (masterPeakL >= masterHoldL) { masterHoldL = masterPeakL; masterHoldTimerL = 1.2; }
        else if (masterHoldTimerL > 0) masterHoldTimerL -= dt;
        else masterHoldL = Math.Max(masterPeakL, masterHoldL - holdDecayStep);

        if (masterPeakR >= masterHoldR) { masterHoldR = masterPeakR; masterHoldTimerR = 1.2; }
        else if (masterHoldTimerR > 0) masterHoldTimerR -= dt;
        else masterHoldR = Math.Max(masterPeakR, masterHoldR - holdDecayStep);

        PushMasterMeterUi();
    }

    private void SetMasterPeak(double normL, double normR)
    {
        masterPeakL = Math.Clamp(normL, 0.0, 1.0);
        masterPeakR = Math.Clamp(normR, 0.0, 1.0);
        masterHoldL = Math.Max(masterPeakL, masterPeakL > 0 ? Math.Min(1.0, masterPeakL + 0.06) : 0);
        masterHoldR = Math.Max(masterPeakR, masterPeakR > 0 ? Math.Min(1.0, masterPeakR + 0.06) : 0);
        PushMasterMeterUi();
    }

    private void PushMasterMeterUi()
    {
        bool muted = MasterMute?.IsChecked == true;
        int pct = (int)Math.Round(Math.Max(masterPeakL, masterPeakR) * 100.0);
        if (MasterLedMeter != null)
        {
            MasterLedMeter.IsMuted = muted;
            MasterLedMeter.PeakL = masterPeakL;
            MasterLedMeter.PeakR = masterPeakR;
            MasterLedMeter.HoldL = masterHoldL;
            MasterLedMeter.HoldR = masterHoldR;
        }
        if (MasterPeakText != null)
        {
            MasterPeakText.Text = !MasterSlider.IsEnabled ? "Offline" : muted ? "Muted" : pct >= 3 ? "Signal" : "Standby";
        }
        if (MasterSignalDot != null)
        {
            string key = muted ? "DangerBrush" : pct >= 3 ? "SignalLowBrush" : "Text3Brush";
            if (MasterSignalDot.Tag as string != key)
            {
                MasterSignalDot.Tag = key;
                MasterSignalDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, key);
            }
        }
    }

    private static (float L, float R) GetGroupPeakStereo(IEnumerable<SessionInfo> sessions)
    {
        float maxL = 0f, maxR = 0f;
        foreach (var s in sessions)
        {
            try
            {
                var info = s.Control.AudioMeterInformation;
                float l, r;
                if (info.PeakValues.Count >= 2) { l = info.PeakValues[0]; r = info.PeakValues[1]; }
                else { l = r = info.MasterPeakValue; }
                if (l > maxL) maxL = l;
                if (r > maxR) maxR = r;
            }
            catch { }
        }
        return (maxL, maxR);
    }

    private void SyncOutputDevices(IReadOnlyList<OutputDeviceInfo> latest)
    {
        bool changed = OutputDevices.Count != latest.Count ||
            OutputDevices.Zip(latest).Any(pair => pair.First != pair.Second);
        if (changed)
        {
            OutputDevices.Clear();
            foreach (var device in latest) OutputDevices.Add(device);
        }
        var selected = OutputDevices.FirstOrDefault(d => d.IsDefault) ?? OutputDevices.FirstOrDefault();
        if (!Equals(DeviceSelector.SelectedItem, selected))
            DeviceSelector.SelectedItem = selected;
        if (OutputDeviceCount != null)
            OutputDeviceCount.Text = OutputDevices.Count.ToString(CultureInfo.InvariantCulture);
    }

    private void Sort()
    {
        if (IsAppsListFocused() || Mouse.Captured != null) return;
        var ordered = Rows.OrderByDescending(r => r.Favorite).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        for (int i = 0; i < ordered.Count; i++)
        {
            int current = Rows.IndexOf(ordered[i]);
            if (current != i) Rows.Move(current, i);
        }
    }

    private void Change(AppRow row, string field)
    {
        if (syncing) return;
        var pref = preferences.For(row.Key);
        if (field == "mute") playingChanged = true;
        if (field == "favorite")
        {
            pref.Favorite = row.Favorite;
            Sort();
            if (FavoritesOnly.IsChecked == true && !row.Favorite)
            {
                if (miniMode) MiniAll.Focus(); else SearchBox.Focus();
                VisibleRows.Refresh();
            }
            UpdateListState();
            Save();
            return;
        }
        if (preview)
        {
            mixes.MarkChanged(row.Key, field == "volume");
            if (demo && !demoTimer.IsEnabled) UpdateDemo(Environment.TickCount64);
            return;
        }
        int succeeded = 0;
        foreach (var session in row.Sessions)
            try
            {
                if (field == "volume") session.Control.SimpleAudioVolume.Volume = row.Volume / 100f;
                else session.Control.SimpleAudioVolume.Mute = row.Muted;
                succeeded++;
            }
            catch { }
        if (succeeded > 0)
        {
            mixes.MarkChanged(row.Key, field == "volume");
            if (field == "volume") pref.Volume = row.Volume; else pref.Muted = row.Muted;
            saveTimer.Stop(); saveTimer.Start();
        }
        if (succeeded < row.Sessions.Count) SetStatus("An app's audio session changed. Rescan to reconnect.", true);
    }

    private void Save()
    {
        if (preview) return;
        try { preferences.Save(); if (saveError != null) SetStatus("Preferences saved.", true); saveError = null; }
        catch (Exception e) { saveError = "Could not save preferences. Your changes will last only for this session."; SetStatus(saveError, true); Status.ToolTip = e.Message; }
    }

    private long statusUntil;

    private void SetStatus(string text, bool announce = false)
    {
        if (announce) statusUntil = Environment.TickCount64 + 5000;
        if (Status.Text == text) return;
        Status.Text = text;
        if (announce) (UIElementAutomationPeer.FromElement(Status) ?? UIElementAutomationPeer.CreatePeerForElement(Status))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void UpdateListState()
    {
        int count = VisibleRows.Cast<AppRow>().Count();
        AppCount.Text = count == Rows.Count ? $"{count}" : $"{count} / {Rows.Count}";
        if (HeaderMixSummary != null)
        {
            int deviceCount = OutputDevices.Count;
            HeaderMixSummary.Text = deviceCount > 0 && Rows.Count == 0 && audio?.ReadableOutputs == 0
                ? $"{deviceCount} output{(deviceCount == 1 ? "" : "s")} · Apps unavailable"
                : $"{deviceCount} output{(deviceCount == 1 ? "" : "s")} · {Rows.Count} app{(Rows.Count == 1 ? "" : "s")}";
        }
        MasterQuickActions.Visibility = Rows.Count == 0 && !mixes.CanUndo && !mixes.CanRedo ? Visibility.Collapsed : Visibility.Visible;
        NewMixButton.IsEnabled = Rows.Any(SavedMix.CanSave);
        MixHint.Text = Rows.Count == 0 ? audio?.Error != null ? "Waiting for app access" : "Play audio to save a mix" : "Save app levels for later";
        DemoAction.Visibility = Rows.Count == 0 && !preview ? Visibility.Visible : Visibility.Collapsed;
        UpdateStripSize();
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        WindowsMixer.Visibility = Rows.Count == 0 && audio?.Error != null ? Visibility.Visible : Visibility.Collapsed;
        if (count > 0) return;
        bool filtered = Rows.Count != 0;
        bool unavailable = audio?.Error != null;
        bool noRecent = filtered && FilterRecent.IsChecked == true && Rows.All(row => !row.IsRecent);
        EmptyTitle.Text = noRecent ? "No audio in the last minute" : filtered ? "No matching apps" : unavailable ? "Audio sessions unavailable" : "No audio sessions yet";
        EmptyDescription.Text = filtered
            ? "Clear the search and filters to show all connected apps."
            : unavailable ? "Windows did not share the app list. Rescan or open the Windows mixer to adjust individual apps."
            : "Play audio in a game, browser, or music app. Its controls will appear here automatically.";
        EmptyAction.Content = filtered ? "Show all apps" : "Rescan";
    }

    private void EmptyActionClick(object sender, RoutedEventArgs e)
    {
        if (Rows.Count == 0) { Refresh(true); return; }
        FilterAll.IsChecked = true;
        MiniAll.IsChecked = true;
        SearchBox.Clear();
        RefreshFilter();
        if (miniMode) MiniAll.Focus(); else SearchBox.Focus();
    }

    private void OutputDeviceItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            var match = OutputDevices.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
            if (match != null) DeviceSelector.SelectedItem = match;
        }
    }

    private void DeviceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (syncing || DeviceSelector.SelectedItem is not OutputDeviceInfo selected) return;
        if (testTimer.IsEnabled)
        {
            testTimer.Stop();
            UpdateTestFeedback();
            audio?.StopTestSound();
        }
        if (preview)
        {
            syncing = true;
            try
            {
                var updated = OutputDevices.Select(d => d with { IsDefault = d.Id == selected.Id }).ToList();
                SyncOutputDevices(updated);
                SyncChannels();
                if (Channels.FirstOrDefault(c => c.Device.IsDefault) is { } channel)
                {
                    MasterSlider.Value = channel.Level.Volume;
                    MasterMute.IsChecked = channel.Level.Muted;
                    MasterKnobSlider.Tag = channel.Level.Muted;
                }
                ResetHistory();
                SetStatus($"Preview · Default output set to {selected.Name}", true);
            }
            finally { syncing = false; }
            return;
        }
        if (audio == null || selected.IsDefault) return;
        try
        {
            if (audio.SetDefaultOutputDevice(selected.Id))
            {
                Refresh();
                SetStatus($"Default playback device changed to {selected.Name}.", true);
            }
            else
            {
                Refresh();
                SetStatus("Could not switch default playback device.", true);
            }
        }
        catch (Exception ex)
        {
            Refresh();
            SetStatus("Could not switch default playback device. Check Windows Sound settings.", true);
            Status.ToolTip = ex.Message;
        }
    }

    private readonly DispatcherTimer testTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private long testStarted;
    private TestSoundKind currentTest;

    private void BeginTestFeedback(TestSoundKind kind)
    {
        testStarted = Environment.TickCount64;
        currentTest = kind;
        testTimer.Start();
        UpdateTestFeedback();
    }

    private void UpdateTestFeedback()
    {
        long elapsed = Environment.TickCount64 - testStarted;
        bool stereo = currentTest == TestSoundKind.StereoLeftRight;
        if (elapsed >= (stereo ? 1250 : 650)) testTimer.Stop();
        ChimeLabel.Text = testTimer.IsEnabled && !stereo ? "Chime" : "_Test sound";
        StereoLabel.Text = !testTimer.IsEnabled || !stereo ? "_Left / Right" : elapsed < 650 ? "Left" : "Right";
        if (testTimer.IsEnabled && stereo)
            StereoLabel.SetResourceReference(ForegroundProperty, elapsed < 650 ? "LeftBrush" : "RightBrush");
        else StereoLabel.ClearValue(ForegroundProperty);
    }

    private void TestChimeClick(object sender, RoutedEventArgs e) => PlayTest(TestSoundKind.Chime);
    private void TestStereoClick(object sender, RoutedEventArgs e) => PlayTest(TestSoundKind.StereoLeftRight);

    private void PlayTest(TestSoundKind kind, OutputDeviceInfo? target = null)
    {
        target ??= DeviceSelector.SelectedItem as OutputDeviceInfo;
        testDeviceId = target?.Id;
        string targetName = target?.Name ?? "default output";
        string description = kind == TestSoundKind.StereoLeftRight ? "left and right stereo test" : "test sound";
        if (preview)
        {
            BeginTestFeedback(kind);
            if (target?.IsDefault == true) SetMasterPeak(0.76, 0.68);
            SampleDemoOutputs(Environment.TickCount64);
            SetStatus(demo ? $"Simulated {description} on {targetName}. No sound is sent." : $"Preview · Playing {description} on {targetName}", true);
            return;
        }
        if (audio == null) return;
        try
        {
            audio.PlayTestSound(kind, target?.Id);
            BeginTestFeedback(kind);
            SetStatus($"Playing {description} on {targetName}.", true);
        }
        catch (Exception ex)
        {
            SetStatus("Could not play test sound. Check your output device and mute state.", true);
            Status.ToolTip = ex.Message;
        }
    }

    private void MasterPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, CultureInfo.InvariantCulture, out int preset))
            MasterSlider.Value = Math.Clamp(preset, 0, 100);
    }

    private void QuickSetOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is AppRow row)
            OpenQuickSetPopup(row, fe);
    }

    private void AppRowRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is AppRow row)
        {
            OpenQuickSetPopup(row, fe);
            e.Handled = true;
        }
    }

    private void OpenQuickSetPopup(AppRow row, UIElement target)
    {
        quickSetTarget = row;
        QuickSetHeading.Text = row.Name;
        QuickSetHeading.ToolTip = row.Name;
        MuteOthers.IsEnabled = Rows.Any(other => other != row);
        System.Windows.Automation.AutomationProperties.SetName(MuteOthers, $"Mute all other apps except {row.Name}");
        QuickSetPopup.PlacementTarget = target;
        QuickSetPopup.IsOpen = true;
    }

    private void QuickSetOpened(object sender, EventArgs e) => QuickFirst.Focus();

    private void CloseQuickSet()
    {
        var anchor = QuickSetPopup.PlacementTarget;
        QuickSetPopup.IsOpen = false;
        if (anchor is { IsVisible: true }) anchor.Focus();
    }

    private void QuickSetKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        CloseQuickSet();
    }

    private void MuteOthersClick(object sender, RoutedEventArgs e)
    {
        CloseQuickSet();
        if (quickSetTarget is not { } keep || !Rows.Contains(keep)) return;
        var edits = Rows.Where(r => r != keep).ToDictionary(r => r.Key, _ => new MixEdit(null, true), StringComparer.OrdinalIgnoreCase);
        ApplyEdits($"Mute others for {keep.Name}", edits);
    }

    private void QuickSetPresetClick(object sender, RoutedEventArgs e)
    {
        if (quickSetTarget != null && sender is Button { Tag: string tag } && int.TryParse(tag, CultureInfo.InvariantCulture, out int preset))
        {
            quickSetTarget.Volume = Math.Clamp(preset, 0, 100);
            CloseQuickSet();
        }
    }

    internal static bool TryApplyRowKey(AppRow row, Key key, ModifierKeys modifiers)
    {
        if (modifiers != ModifierKeys.None) return false;
        switch (key)
        {
            case Key.D0 or Key.NumPad0:
                row.Volume = 0;
                return true;
            case Key.D1 or Key.NumPad1:
                row.Volume = 25;
                return true;
            case Key.D2 or Key.NumPad2:
                row.Volume = 50;
                return true;
            case Key.D3 or Key.NumPad3:
                row.Volume = 75;
                return true;
            case Key.D4 or Key.NumPad4:
                row.Volume = 100;
                return true;
            case Key.M:
                row.Muted = !row.Muted;
                return true;
            case Key.F:
                row.Favorite = !row.Favorite;
                return true;
            default:
                return false;
        }
    }

    private void AppRowKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not AppRow row) return;
        if (e.OriginalSource is TextBox) return;
        if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key == Key.F10)
        {
            OpenQuickSetPopup(row, fe);
            e.Handled = true;
            return;
        }
        if (TryApplyRowKey(row, e.Key, Keyboard.Modifiers))
            e.Handled = true;
    }

    private void StripMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppRow clicked })
        {
            foreach (var r in Rows) r.IsSelected = ReferenceEquals(r, clicked);
        }
    }

    private void AppListMouseWheel(object sender, MouseWheelEventArgs e)
    {
        // Return the wheel to the page at a boundary, including stacked layouts with no list scroll.
        if (MainScroll.ScrollableHeight <= 0) return;
        if (e.Delta > 0 ? AppScroll.VerticalOffset > 0 : AppScroll.VerticalOffset < AppScroll.ScrollableHeight) return;
        e.Handled = true;
        MainScroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            { RoutedEvent = Mouse.MouseWheelEvent, Source = MainScroll });
    }

    private void ConsoleMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (ConsoleScroll.ScrollableWidth <= 0) return;
        double current = ConsoleScroll.HorizontalOffset;
        double target = Math.Clamp(current - e.Delta, 0, ConsoleScroll.ScrollableWidth);
        if (Math.Abs(target - current) < 0.1) return;
        ConsoleScroll.ScrollToHorizontalOffset(target);
        e.Handled = true;
    }

    private void KnobLostCapture(object sender, MouseEventArgs e) => draggingKnob = false;

    private void KnobMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Slider slider) return;
        draggingKnob = true;
        knobDragStartY = e.GetPosition(this).Y;
        knobDragStartValue = slider.Value;
        slider.Focus();
        slider.CaptureMouse();
        e.Handled = true;
    }

    internal static double ComputeKnobDragValue(double startValue, double deltaY, double min, double max, bool fine) =>
        Math.Clamp(Math.Round(startValue + deltaY * (fine ? 0.2 : 0.6)), min, max);

    internal static double ComputeKnobWheelValue(double current, double min, double max, int delta, bool fine)
    {
        double step = fine ? 1.0 : 2.0;
        return Math.Clamp(current + (delta > 0 ? step : -step), min, max);
    }

    private void KnobMouseMove(object sender, MouseEventArgs e)
    {
        if (!draggingKnob || sender is not Slider slider) return;
        double deltaY = knobDragStartY - e.GetPosition(this).Y;
        bool fine = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        slider.SetCurrentValue(Slider.ValueProperty, ComputeKnobDragValue(knobDragStartValue, deltaY, slider.Minimum, slider.Maximum, fine));
        e.Handled = true;
    }

    private void KnobMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!draggingKnob || sender is not Slider slider) return;
        draggingKnob = false;
        slider.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void KnobMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not Slider slider) return;
        bool fine = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        slider.SetCurrentValue(Slider.ValueProperty, ComputeKnobWheelValue(slider.Value, slider.Minimum, slider.Maximum, e.Delta, fine));
        e.Handled = true;
    }

    private void ResetAllVolumesClick(object sender, RoutedEventArgs e)
    {
        ApplyEdits("All to 100%", Rows.ToDictionary(r => r.Key, _ => new MixEdit(100, null), StringComparer.OrdinalIgnoreCase));
    }

    private void UnmuteAllAppsClick(object sender, RoutedEventArgs e)
    {
        ApplyEdits("Unmute all", Rows.ToDictionary(r => r.Key, _ => new MixEdit(null, false), StringComparer.OrdinalIgnoreCase));
    }

    private void RefreshClick(object sender, RoutedEventArgs e) => Refresh(true);
    private void RememberClick(object sender, RoutedEventArgs e) { preferences.RememberVolumes = Remember.IsChecked == true; Save(); }
    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (Empty == null) return;
        string next = SearchBox?.Text.Trim() ?? "";
        if (next == cachedSearchQuery) return;
        cachedSearchQuery = next;
        RefreshFilter();
    }

    private void FilterClick(object sender, RoutedEventArgs e)
    {
        if (FavoritesOnly?.IsChecked == false && FilterPlaying?.IsChecked == false && FilterRecent?.IsChecked == false && FilterAll != null)
            FilterAll.IsChecked = true;
        RefreshFilter();
    }

    private void RefreshFilter()
    {
        playingChanged = false;
        string previousCount = AppCount.Text;
        VisibleRows.Refresh();
        UpdateListState();
        if (previousCount != AppCount.Text)
            (UIElementAutomationPeer.FromElement(AppCount) ?? UIElementAutomationPeer.CreatePeerForElement(AppCount))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void ClearSearchClick(object sender, RoutedEventArgs e) { SearchBox.Clear(); SearchBox.Focus(); }

    private void MinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseClick(object sender, RoutedEventArgs e) => Close();

    private void AppearanceClick(object sender, RoutedEventArgs e)
    {
        var dialog = new AppearanceWindow(preferences.Appearance, appearance =>
        {
            var previousAppearance = preferences.Appearance;
            preferences.Appearance = appearance.Copy();
            try { if (!preview) preferences.Save(); }
            catch { preferences.Appearance = previousAppearance; throw; }
        }) { Owner = this };
        dialog.ShowDialog();
        AppearanceButton.Focus();
    }

    private void WindowKeyDown(object sender, KeyEventArgs e)
    {
        AdvanceFade(true);
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.M)
        {
            e.Handled = true;
            SetMini(!miniMode);
        }
        else if (miniMode && e.Key == Key.Escape && !QuickSetPopup.IsOpen && !MixPopup.IsOpen && !MiniShortcut.IsDropDownOpen)
        {
            e.Handled = true;
            SetMini(false);
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
        {
            e.Handled = true;
            OpenMix(null);
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z && !SearchBox.IsKeyboardFocusWithin)
        {
            e.Handled = true;
            UndoMix();
        }
        else if (!SearchBox.IsKeyboardFocusWithin && ((Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y)
            || (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z)))
        {
            e.Handled = true;
            RedoMix();
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.D1 or Key.D2 or Key.D3)
        {
            int index = e.Key - Key.D1;
            e.Handled = true;
            if (index < preferences.Mixes.Count) OpenMix(preferences.Mixes[index]);
        }
        else if (e.Key == Key.F1) { HelpClick(this, e); e.Handled = true; }
        else if (e.Key == Key.F5) { Refresh(true); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.O)
        {
            if (miniMode) SetMini(false);
            ViewToggleClick(ViewOutputsRadio, e);
            ViewOutputsRadio.Focus();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.L)
        {
            if (miniMode) SetMini(false);
            var target = !ShowOutputs && string.Equals(ThemeService.Current.View, "List", StringComparison.OrdinalIgnoreCase)
                ? ViewConsoleRadio
                : ViewListRadio;
            ViewToggleClick(target, e);
            target.Focus();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            if (miniMode) SetMini(false);
            if (ShowOutputs) ViewToggleClick(ViewListRadio, e);
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.OemComma) { AppearanceClick(this, e); e.Handled = true; }
        else if (e.Key == Key.Escape && QuickSetPopup.IsOpen) { CloseQuickSet(); e.Handled = true; }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocused) { SearchBox.Clear(); e.Handled = true; }
        if (Keyboard.FocusedElement is Slider && e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End)
            lastKeyboardAdjustment = DateTime.UtcNow;
    }

    private void HelpClick(object sender, RoutedEventArgs e)
    {
        try
        {
            string path = DesktopIntegration.HelpPath();
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus("Could not open help. Check the default browser or visit the project's GitHub user guide.", true);
            Status.ToolTip = ex.Message;
        }
    }

    private void MasterChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!syncing && IsLoaded) SyncDefaultChannel();
        if (demo && !syncing && !demoTimer.IsEnabled) UpdateDemo(Environment.TickCount64);
        if (syncing || audio?.Master == null) return;
        try { audio.Master.AudioEndpointVolume.MasterVolumeLevelScalar = (float)e.NewValue / 100; }
        catch (Exception ex) { SetStatus("Output unavailable. Check your device, then rescan.", true); Status.ToolTip = ex.Message; }
    }

    private void MasterMuteChanged(object sender, RoutedEventArgs e)
    {
        if (syncing || !IsLoaded) return;
        try
        {
            SyncDefaultChannel();
            bool muted = MasterMute.IsChecked == true;
            if (MasterKnobSlider != null) MasterKnobSlider.Tag = muted;
            if (audio?.Master != null) audio.Master.AudioEndpointVolume.Mute = muted;
            if (muted) { SetMasterPeak(0, 0); ResetHistory(); }
            OutputPeak.Text = muted ? "Muted" : "Standby";
            PushMasterMeterUi();
        }
        catch (Exception ex) { SetStatus("Could not change output mute. Rescan to reconnect.", true); Status.ToolTip = ex.Message; }
    }

    internal void LoadPreviewRows(IEnumerable<AppRow> rows, IEnumerable<OutputDeviceInfo>? previewDevices = null)
    {
        syncing = true;
        try
        {
            Rows.Clear();
            int index = 0;
            (float L, float R)[] samplePeaks =
            {
                (0.45f, 0.38f),
                (0.72f, 0.65f),
                (0.0f, 0.0f),
                (0.28f, 0.24f),
                (0.0f, 0.0f),
                (0.0f, 0.0f)
            };
            foreach (var row in rows)
            {
                var (_, tint) = IconService.GetIconAndTint(null, row.Key);
                row.RawTint ??= tint;
                row.RefreshTintBrushes();
                row.Changed = Change;
                if (row.Peak == 0 && !row.Muted && index < samplePeaks.Length)
                {
                    var (l, r) = samplePeaks[index];
                    if (l > 0 || r > 0)
                    {
                        row.UpdateBallistics(l, r, 0.033);
                        row.TrackSignal(l, r, Environment.TickCount64);
                    }
                }
                if (index == 0) row.IsSelected = true;
                index++;
                Rows.Add(row);
            }
            var devices = (previewDevices ?? new[]
            {
                new OutputDeviceInfo("preview-speakers", "Speakers", true),
                new OutputDeviceInfo("preview-headphones", "Headphones", false)
            }).ToList();
            SyncOutputDevices(devices);
            DeviceSelector.IsEnabled = OutputDevices.Count > 0;
            TestChimeButton.IsEnabled = TestStereoButton.IsEnabled = OutputDevices.Count > 0;
            ResetHistory();
            MasterSlider.Value = 72;
            SetMasterPeak(0.74, 0.66);
            SyncChannels();
            SyncDefaultChannel();
            SampleDemoOutputs(480);
            Sort();
            UpdateListState();
            SetStatus("Preview · No audio settings are changed");
        }
        finally { syncing = false; }
    }
}
