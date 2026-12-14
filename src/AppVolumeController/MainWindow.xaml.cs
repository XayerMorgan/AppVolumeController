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

    // Quick-set flyout target
    private AppRow? quickSetTarget;

    // Rotary knob vertical drag state
    private bool draggingKnob;
    private double knobDragStartY;
    private double knobDragStartValue;

    public MainWindow(Preferences? preferences = null, bool preview = false)
    {
        this.preferences = preferences ?? Preferences.Load();
        this.preview = preview;
        if (!preview) audio = new();

        VisibleRows = CollectionViewSource.GetDefaultView(Rows);
        VisibleRows.Filter = MatchesFilter;

        meterTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render, OnMeterTick, Dispatcher);
        meterTimer.Stop();

        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 16);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 16);
        DataContext = this;
        Remember.IsChecked = this.preferences.RememberVolumes;

        ApplyViewMode();
        ThemeService.Changed += OnThemeChanged;
        SourceInitialized += (_, _) => ApplyWindowBackdrop();
        StateChanged += (_, _) => OnWindowStateChanged();

        Loaded += (_, _) =>
        {
            ApplyWindowBackdrop();
            UpdateResponsiveLayout();
            if (!preview) Refresh();
        };

        timer.Tick += (_, _) =>
        {
            if (Mouse.Captured == null && !DeviceSelector.IsDropDownOpen && !QuickSetPopup.IsOpen &&
                DateTime.UtcNow - lastKeyboardAdjustment > TimeSpan.FromMilliseconds(800))
                Refresh();
        };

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
            if (saveTimer.IsEnabled) { saveTimer.Stop(); Save(); }
            audio?.Dispose();
        };
    }

    private bool IsAppsListFocused() => AppList.IsKeyboardFocusWithin || ConsoleAppList.IsKeyboardFocusWithin;

    private void OnThemeChanged()
    {
        foreach (var row in Rows) row.RefreshTintBrushes();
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
        bool twoColumn = ActualWidth >= 980 && ThemeService.Current.TextScale < 1.75;
        if (twoColumn)
        {
            MasterColumn.Width = new GridLength(324);
            GutterColumn.Width = new GridLength(16);
            AppsColumn.Width = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(MasterPanel, 0);
            Grid.SetRow(MasterPanel, 0);
            Grid.SetColumnSpan(MasterPanel, 1);
            Grid.SetColumn(AppsCard, 2);
            Grid.SetRow(AppsCard, 0);
            Grid.SetColumnSpan(AppsCard, 1);
            MasterPanel.Margin = new Thickness(0);
            OutputDevicesCard.Visibility = Visibility.Visible;
        }
        else
        {
            MasterColumn.Width = new GridLength(1, GridUnitType.Star);
            GutterColumn.Width = new GridLength(0);
            AppsColumn.Width = new GridLength(0);
            Grid.SetColumn(MasterPanel, 0);
            Grid.SetRow(MasterPanel, 0);
            Grid.SetColumnSpan(MasterPanel, 3);
            Grid.SetColumn(AppsCard, 0);
            Grid.SetRow(AppsCard, 1);
            Grid.SetColumnSpan(AppsCard, 3);
            MasterPanel.Margin = new Thickness(0, 0, 0, 14);
            OutputDevicesCard.Visibility = Visibility.Collapsed;
        }
    }

    public void ApplyViewMode()
    {
        if (AppList == null || ConsoleScroll == null) return;
        bool isConsole = string.Equals(ThemeService.Current.View, "Console", StringComparison.OrdinalIgnoreCase);

        if (ViewListRadio != null) ViewListRadio.IsChecked = !isConsole;
        if (ViewConsoleRadio != null) ViewConsoleRadio.IsChecked = isConsole;

        TitleBrandText.Text = isConsole ? "App Volume Studio" : "App Volume";
        AppsHeading.Text = isConsole ? "Channels" : "Apps";

        AppList.Visibility = isConsole ? Visibility.Collapsed : Visibility.Visible;
        ConsoleScroll.Visibility = isConsole ? Visibility.Visible : Visibility.Collapsed;

        ConsoleMasterHeader.Visibility = isConsole ? Visibility.Visible : Visibility.Collapsed;
        ConsoleKnobZone.Visibility = isConsole ? Visibility.Visible : Visibility.Collapsed;
        ListMasterControls.Visibility = isConsole ? Visibility.Collapsed : Visibility.Visible;
        MasterPresetBar.Visibility = isConsole ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ViewToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: string view }) return;
        preferences.Appearance.View = view;
        ThemeService.Current.View = view;
        ApplyViewMode();
        Save();
    }

    private bool MatchesFilter(object value)
    {
        if (value is not AppRow row) return false;
        if (FavoritesOnly?.IsChecked == true && !row.Favorite) return false;
        if (FilterPlaying?.IsChecked == true && !row.IsPlaying) return false;
        string query = SearchBox?.Text.Trim() ?? "";
        return string.IsNullOrEmpty(query) || row.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void Refresh(bool announce = false)
    {
        if (audio == null) return;
        syncing = true;
        try
        {
            audio.Scan();
            foreach (var group in audio.Sessions.GroupBy(s => s.Key))
            {
                var first = group.First();
                var pref = preferences.For(group.Key);
                var sessions = group.ToList();
                foreach (var session in sessions.Where(s => !previous.Contains(s.Id)))
                    if (preferences.RememberVolumes)
                        try
                        {
                            if (pref.Volume.HasValue) session.Control.SimpleAudioVolume.Volume = Math.Clamp(pref.Volume.Value, 0, 100) / 100f;
                            if (pref.Muted.HasValue) session.Control.SimpleAudioVolume.Mute = pref.Muted.Value;
                        }
                        catch { }

                var row = Rows.FirstOrDefault(r => r.Key == group.Key);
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
                    bool mixedVolume = sessions.Any(s => Math.Abs(s.Control.SimpleAudioVolume.Volume * 100 - row.Volume) > 1);
                    bool mixedMute = !row.Muted && sessions.Any(s => s.Control.SimpleAudioVolume.Mute);
                    row.Detail = sessions.Count == 1 ? "1 session" : $"{sessions.Count} sessions";
                    if (mixedVolume) row.Detail += " · Mixed";
                    if (mixedMute) row.Detail += " · Some muted";
                }
                catch { row.Detail = "Reconnecting…"; }
            }

            var keys = audio.Sessions.Select(s => s.Key).ToHashSet();
            foreach (var row in Rows.Where(r => !keys.Contains(r.Key)).ToList())
            {
                if (Keyboard.FocusedElement is FrameworkElement focused && focused.DataContext == row) SearchBox.Focus();
                Rows.Remove(row);
            }
            Sort();
            previous = audio.Sessions.Select(s => s.Id).ToHashSet();

            SyncOutputDevices(audio.OutputDevices);
            bool hasOutput = audio.Master != null;
            MasterSlider.IsEnabled = MasterKnobSlider.IsEnabled = MasterMute.IsEnabled = hasOutput;
            DeviceSelector.IsEnabled = OutputDevices.Count > 0;
            TestChimeButton.IsEnabled = TestStereoButton.IsEnabled = hasOutput || OutputDevices.Count > 0;
            DeviceName.Text = audio.Master?.FriendlyName ?? "No default playback device";
            if (audio.Master != null)
            {
                MasterSlider.Value = Math.Round(audio.Master.AudioEndpointVolume.MasterVolumeLevelScalar * 100);
                MasterMute.IsChecked = audio.Master.AudioEndpointVolume.Mute;
                MasterKnobSlider.Tag = MasterMute.IsChecked == true;
                MasterValue.Text = $"{MasterSlider.Value:0}%";
                UpdateMasterMeter(0.033);
            }
            else
            {
                MasterSlider.Value = 0;
                MasterMute.IsChecked = false;
                MasterKnobSlider.Tag = false;
                MasterValue.Text = "—";
                SetMasterPeak(0, 0);
            }

            UpdateListState();
            SetStatus(saveError ?? (audio.Error == null
                ? (announce ? "Audio sessions refreshed." : "Refreshing every 3 s · F5 rescan · Ctrl+F search")
                : "Some audio devices are unavailable. Check your output connection, then rescan."), announce || audio.Error != null);
            Status.ToolTip = saveError ?? audio.Error;
        }
        catch (Exception e) { SetStatus("Unable to refresh audio. Rescan to try again.", true); Status.ToolTip = e.Message; }
        finally { syncing = false; }
    }

    private void OnMeterTick(object? sender, EventArgs e)
    {
        if (syncing || preview || audio == null) return;
        var now = DateTime.UtcNow;
        double dt = Math.Clamp((now - lastMeterTick).TotalSeconds, 0.01, 0.25);
        lastMeterTick = now;

        UpdateMasterMeter(dt);
        foreach (var row in Rows)
        {
            if (row.Sessions.Count == 0) continue;
            var (l, r) = GetGroupPeakStereo(row.Sessions);
            row.UpdateBallistics(l, r, dt);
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

            ApplyMasterBallistics(l, r, dt);
        }
        catch { SetMasterPeak(0, 0); }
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
        if (MasterPeakBar != null) MasterPeakBar.Value = pct;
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
            MasterPeakText.Text = muted ? "Muted" : pct >= 3 ? "Signal" : "Standby";
        }
        if (MasterSignalDot != null)
        {
            string key = muted ? "DangerBrush" : pct >= 3 ? "SignalLowBrush" : "Text3Brush";
            MasterSignalDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, key);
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
        if (field == "favorite")
        {
            pref.Favorite = row.Favorite;
            Sort();
            if (FavoritesOnly.IsChecked == true && !row.Favorite)
            {
                SearchBox.Focus();
                VisibleRows.Refresh();
            }
            UpdateListState();
            Save();
            return;
        }
        if (preview) return;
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

    private void SetStatus(string text, bool announce = false)
    {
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
            int deviceCount = Math.Max(OutputDevices.Count, 1);
            HeaderMixSummary.Text = $"{deviceCount} output{(deviceCount == 1 ? "" : "s")} · {Rows.Count} app{(Rows.Count == 1 ? "" : "s")}";
        }
        Empty.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyTitle.Text = Rows.Count == 0 ? "No audio sessions yet" : "No matching apps";
        EmptyDescription.Text = Rows.Count == 0
            ? "Play some audio in an app, then rescan. Apps will also appear automatically."
            : "Try a different search term or switch the filter to All.";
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
        if (preview)
        {
            syncing = true;
            try
            {
                var updated = OutputDevices.Select(d => d with { IsDefault = d.Id == selected.Id }).ToList();
                SyncOutputDevices(updated);
                DeviceName.Text = $"{selected.Name} · Preview output";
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
                SetStatus("Could not switch default playback device.", true);
            }
        }
        catch (Exception ex)
        {
            SetStatus("Could not switch default playback device. Check Windows Sound settings.", true);
            Status.ToolTip = ex.Message;
        }
    }

    private void TestChimeClick(object sender, RoutedEventArgs e) => PlayTest(TestSoundKind.Chime);
    private void TestStereoClick(object sender, RoutedEventArgs e) => PlayTest(TestSoundKind.StereoLeftRight);

    private void PlayTest(TestSoundKind kind)
    {
        string targetName = (DeviceSelector.SelectedItem as OutputDeviceInfo)?.Name ?? DeviceName.Text;
        string description = kind == TestSoundKind.StereoLeftRight ? "left and right stereo test" : "test sound";
        if (preview)
        {
            SetMasterPeak(0.76, 0.68);
            SetStatus($"Preview · Playing {description} on {targetName}", true);
            return;
        }
        if (audio == null) return;
        try
        {
            audio.PlayTestSound(kind, (DeviceSelector.SelectedItem as OutputDeviceInfo)?.Id);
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
        QuickSetPopup.PlacementTarget = target;
        QuickSetPopup.IsOpen = true;
    }

    private void QuickSetPresetClick(object sender, RoutedEventArgs e)
    {
        if (quickSetTarget != null && sender is Button { Tag: string tag } && int.TryParse(tag, CultureInfo.InvariantCulture, out int preset))
        {
            quickSetTarget.Volume = Math.Clamp(preset, 0, 100);
            QuickSetPopup.IsOpen = false;
        }
    }

    private void AppRowKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not AppRow row) return;
        if (Keyboard.Modifiers == ModifierKeys.Shift && e.Key == Key.F10)
        {
            OpenQuickSetPopup(row, fe);
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            int? preset = e.Key switch
            {
                Key.D1 or Key.NumPad1 => 25,
                Key.D2 or Key.NumPad2 => 50,
                Key.D3 or Key.NumPad3 => 75,
                Key.D4 or Key.NumPad4 => 100,
                _ => null
            };
            if (preset.HasValue)
            {
                row.Volume = preset.Value;
                e.Handled = true;
            }
        }
    }

    private void StripMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppRow clicked })
        {
            foreach (var r in Rows) r.IsSelected = ReferenceEquals(r, clicked);
        }
    }

    // Rotary Knob vertical drag + scroll wheel support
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

    private void KnobMouseMove(object sender, MouseEventArgs e)
    {
        if (!draggingKnob || sender is not Slider slider) return;
        double deltaY = knobDragStartY - e.GetPosition(this).Y;
        slider.Value = Math.Clamp(Math.Round(knobDragStartValue + deltaY * 0.6), slider.Minimum, slider.Maximum);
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
        slider.Value = Math.Clamp(slider.Value + (e.Delta > 0 ? 2 : -2), slider.Minimum, slider.Maximum);
        e.Handled = true;
    }

    private void ResetAllVolumesClick(object sender, RoutedEventArgs e)
    {
        foreach (var row in Rows) row.Volume = 100;
        SetStatus("All connected applications set to 100% volume.", true);
    }

    private void UnmuteAllAppsClick(object sender, RoutedEventArgs e)
    {
        foreach (var row in Rows) row.Muted = false;
        SetStatus("All connected applications unmuted.", true);
    }

    private void RefreshClick(object sender, RoutedEventArgs e) => Refresh(true);
    private void RememberClick(object sender, RoutedEventArgs e) { preferences.RememberVolumes = Remember.IsChecked == true; Save(); }
    private void SearchChanged(object sender, TextChangedEventArgs e) { if (Empty == null) return; RefreshFilter(); }

    private void FilterClick(object sender, RoutedEventArgs e)
    {
        if (FavoritesOnly?.IsChecked == false && FilterPlaying?.IsChecked == false && FilterAll != null)
            FilterAll.IsChecked = true;
        RefreshFilter();
    }

    private void RefreshFilter()
    {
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
        if (e.Key == Key.F1) { HelpClick(this, e); e.Handled = true; }
        else if (e.Key == Key.F5) { Refresh(true); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.OemComma) { AppearanceClick(this, e); e.Handled = true; }
        else if (e.Key == Key.Escape && QuickSetPopup.IsOpen) { QuickSetPopup.IsOpen = false; e.Handled = true; }
        else if (e.Key == Key.Escape && SearchBox.IsKeyboardFocused) { SearchBox.Clear(); e.Handled = true; }
        if (Keyboard.FocusedElement is Slider && e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End)
            lastKeyboardAdjustment = DateTime.UtcNow;
    }

    private void HelpClick(object sender, RoutedEventArgs e)
    {
        string path = System.IO.Path.Combine(AppContext.BaseDirectory, "HELP.html");
        try
        {
            if (!System.IO.File.Exists(path)) throw new System.IO.FileNotFoundException("HELP.html is missing from the application folder.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus("Could not open help. Open HELP.html in the app folder or visit the project's GitHub user guide.", true);
            Status.ToolTip = ex.Message;
        }
    }

    private void MasterChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (MasterValue != null) MasterValue.Text = $"{e.NewValue:0}%";
        if (syncing || audio?.Master == null) return;
        try { audio.Master.AudioEndpointVolume.MasterVolumeLevelScalar = (float)e.NewValue / 100; }
        catch (Exception ex) { SetStatus("Output unavailable. Check your device, then rescan.", true); Status.ToolTip = ex.Message; }
    }

    private void MasterMuteClick(object sender, RoutedEventArgs e)
    {
        try
        {
            bool muted = MasterMute.IsChecked == true;
            if (MasterKnobSlider != null) MasterKnobSlider.Tag = muted;
            if (audio?.Master != null) audio.Master.AudioEndpointVolume.Mute = muted;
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
                    if (l > 0 || r > 0) row.UpdateBallistics(l, r, 0.033);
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
            var active = OutputDevices.FirstOrDefault(d => d.IsDefault) ?? OutputDevices.FirstOrDefault();
            DeviceName.Text = active != null ? $"{active.Name} · Preview output" : "Speakers · Preview output";
            MasterSlider.Value = 72;
            MasterValue.Text = "72%";
            SetMasterPeak(0.74, 0.66);
            Sort();
            UpdateListState();
            SetStatus("Preview · No audio settings are changed");
        }
        finally { syncing = false; }
    }
}
