using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using AppVolumeController.Controls;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController;

public partial class MainWindow
{
    internal ObservableCollection<OutputChannel> Channels { get; } = [];
    private bool firstDeviceScan = true;
    private bool compactGraph;
    private bool useOutputFallback;
    private long nextDevicePoll;
    private int lastSignalCount = -1;
    private string? testDeviceId;
    private bool ShowOutputs => useOutputFallback || ThemeService.Current.View == "Outputs";

    private void InitializeOutputs()
    {
        Deck.Cards.ItemsSource = Channels;
        Deck.DefaultRequested += device =>
        {
            var match = OutputDevices.FirstOrDefault(d => d.Id == device.Id);
            if (match != null && !match.IsDefault) DeviceSelector.SelectedItem = match;
        };
        Deck.TestRequested += device => PlayTest(TestSoundKind.Chime, device);
        AccessActions.Visibility = preview ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetOutputLayout(bool wide)
    {
        bool show = ShowOutputs;
        Deck.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        AppsCard.Visibility = MixBar.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        SessionCard.Visibility = show && wide ? Visibility.Visible : Visibility.Collapsed;
        OutputDevicesCard.Visibility = !show && wide ? Visibility.Visible : Visibility.Collapsed;
        Deck.Notice.Visibility = wide && Channels.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        if (show) Deck.UpdateColumns();
    }

    private void SyncChannels()
    {
        // Retain the same objects on every scan to preserve keyboard focus and peak holds.
        var ids = OutputDevices.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        for (int i = Channels.Count - 1; i >= 0; i--)
            if (!ids.Contains(Channels[i].Device.Id)) Channels.RemoveAt(i);

        int index = 0;
        foreach (var device in OutputDevices.OrderByDescending(d => d.IsDefault))
        {
            var old = Channels.FirstOrDefault(c => c.Device.Id == device.Id);
            var row = old?.Level ?? CreateDeviceLevel(device, index);
            bool available = preview;
            if (audio != null)
            {
                available = audio.TryReadOutput(device.Id, out var state);
                if (available) row.Sync((int)Math.Round(state.Gain * 100), state.Muted);
                if (audio.ReadableOutputs != 0 || audio.Sessions.Count != 0 || old == null) row.Detail = audio.DescribeApps(device.Id);
            }
            else if (old == null)
            {
                row.Sync(device.IsDefault ? 72 : 24 + index * 17 % 66, index == 4);
                row.Detail = index switch
                {
                    0 => "Game audio · Discord · Spotify",
                    1 => "Discord",
                    2 => "Game audio · Steam",
                    3 => "Spotify",
                    4 => "Google Chrome",
                    _ => "No apps connected"
                };
            }
            if (old == null) Channels.Add(new(device, row, available));
            else if (old.Device != device || old.CanAdjust != available)
                Channels[Channels.IndexOf(old)] = new(device, row, available);
            index++;
        }

        bool many = Channels.Count >= 7;
        if (many != compactGraph)
        {
            compactGraph = many;
            UpdateResponsiveLayout();
        }
        Deck.Notice.Visibility = SessionCard.Visibility == Visibility.Visible && Channels.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        int readable = audio?.ReadableOutputs ?? Channels.Count;
        bool missing = readable == 0 && Channels.Count > 0 && Rows.Count == 0;
        OutputAccess.Text = Channels.Count == 0 ? "No playback devices" :
            $"{Channels.Count(c => c.CanAdjust)} of {Channels.Count} output levels available";
        SessionAccess.Text = preview ? "Demo devices use simulated levels. Adjustments and tests are silent."
            : Channels.Count == 0 ? "Connect a playback device and rescan."
            : missing ? "Windows did not provide app lists. Device controls and meters are still available."
            : $"{readable} of {Channels.Count} outputs report app sessions. App names show connections, and meters show activity.";
        Deck.Notice.Text = Channels.Count == 0 ? "Connect a playback device, then press F5 to rescan."
            : missing ? "App lists unavailable. Test a device or adjust its volume here."
            : preview ? "Simulated outputs. Tests and faders leave Windows audio unchanged."
            : "Test a device or set its volume without switching the Windows default.";
        UpdateSignalCount();

        // Only fall back automatically at launch. An explicit view choice always wins.
        if (firstDeviceScan && !preview && missing && Rows.Count == 0 && ThemeService.Current.View == "List")
        {
            useOutputFallback = true;
            ApplyViewMode();
        }
        else if (useOutputFallback && !missing && Rows.Count > 0)
        {
            useOutputFallback = false;
            ApplyViewMode();
        }
        firstDeviceScan = false;
    }

    private AppRow CreateDeviceLevel(OutputDeviceInfo device, int index)
    {
        Color color = (index % 6) switch
        {
            0 => Color.FromRgb(10, 192, 183),
            1 => Color.FromRgb(133, 104, 242),
            2 => Color.FromRgb(44, 148, 237),
            3 => Color.FromRgb(242, 133, 34),
            4 => Color.FromRgb(228, 73, 126),
            _ => Color.FromRgb(27, 170, 103)
        };
        var row = new AppRow { Key = device.Id, Name = device.Name, RawTint = color, Changed = ChangeDeviceLevel };
        row.RefreshTintBrushes();
        return row;
    }

    private void ChangeDeviceLevel(AppRow level, string field)
    {
        if (syncing) return;
        var channel = Channels.FirstOrDefault(c => c.Level == level);
        if (channel is not { CanAdjust: true }) return;
        if (channel.Device.IsDefault)
        {
            if (field == "mute") MasterMute.IsChecked = level.Muted;
            else MasterSlider.Value = level.Volume;
            return;
        }
        if (preview) return;
        if (audio?.TryChangeOutput(channel.Device.Id, field == "volume" ? level.Volume : null,
            field == "mute" ? level.Muted : null) != true)
        {
            SetStatus("Device changed. Rescan to reconnect.", true);
            SyncChannels();
        }
    }

    private void SyncDefaultChannel()
    {
        var channel = Channels.FirstOrDefault(c => c.Device.IsDefault);
        channel?.Level.Sync((int)Math.Round(MasterSlider.Value), MasterMute.IsChecked == true);
    }

    private void PollDeviceMeters(double dt)
    {
        if (!ShowOutputs || miniMode || audio == null) return;
        long now = Environment.TickCount64;
        if (now < nextDevicePoll) return;
        double elapsed = Math.Clamp((now - nextDevicePoll + 85) / 1000d, dt, .25);
        nextDevicePoll = now + 85;
        bool refreshLabels = now >= nextLevelLabel;
        if (refreshLabels) nextLevelLabel = now + 500;
        foreach (var channel in Channels)
        {
            var sample = audio.ReadOutputPeak(channel.Device.Id);
            if (sample == null)
            {
                channel.Level.UpdateBallistics(0, 0, elapsed);
                if (audio.ReadableOutputs == 0 && audio.Sessions.Count == 0) channel.Level.Detail = "Meter unavailable";
                continue;
            }
            var (left, right) = sample.Value;
            if (channel.Level.Muted) left = right = 0;
            channel.Level.UpdateBallistics(left, right, elapsed);
            if (refreshLabels && audio.ReadableOutputs == 0 && audio.Sessions.Count == 0)
                channel.Level.Detail = $"L {LevelLabel(left)}   R {LevelLabel(right)} dBFS";
        }
        UpdateSignalCount();
    }

    private long nextLevelLabel;
    private static string LevelLabel(float peak) => peak < .001f ? "−∞" : $"{20 * Math.Log10(peak):0.0}";

    private void UpdateSignalCount()
    {
        int count = Channels.Count(c => c.Level.IsPlaying);
        if (lastSignalCount == count) return;
        lastSignalCount = count;
        Deck.ActivityDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, count == 0 ? "Text3Brush" : "SignalLowBrush");
        Deck.Activity.Text = count == 0 ? "Standby" : $"{count} active";
    }

    internal void SampleDemoOutputs(long now)
    {
        if (!preview) return;
        for (int i = 0; i < Channels.Count; i++)
        {
            var output = Channels[i];
            double pulse = .15 + .76 * Math.Pow(Math.Cos(now / 480d + i * 2.3), 4);
            double activity = i % 3 == 2 ? 0 : pulse;
            if (output.Device.IsDefault && demo)
            {
                var latest = History.Read(0);
                output.Level.UpdateBallistics(latest.L, latest.R, .04);
                continue;
            }
            if (testTimer.IsEnabled && testDeviceId == output.Device.Id) activity = .85;
            float value = output.Level.Muted ? 0 : (float)(activity * output.Level.Volume / 100d);
            output.Level.UpdateBallistics(value, value * .68f, .04);
        }
        UpdateSignalCount();
    }
}
