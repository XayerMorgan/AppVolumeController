using System.Windows;
using System.Windows.Threading;
using AppVolumeController.Models;
using AppVolumeController.Controls;
using AppVolumeController.Services;

namespace AppVolumeController;

public partial class MainWindow
{
    private readonly DispatcherTimer demoTimer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly bool demo;

    private void DemoClick(object sender, RoutedEventArgs e)
    {
        if (demo) { Close(); return; }
        modalOpen = true;
        var appearance = ThemeService.Current.Copy();
        try
        {
            var window = new MainWindow(new Preferences { Appearance = appearance.Copy() }, demo: true)
            {
                Owner = this, Width = ActualWidth, Height = ActualHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            window.ShowDialog();
        }
        finally
        {
            ThemeService.Apply(appearance);
            modalOpen = false;
        }
    }

    private void StartDemo()
    {
        Title = "App Volume Controller · Demo";
        TitleBrandText.Text = "Demo mixer";
        DemoButton.Content = "Exit demo";
        DemoButton.ToolTip = "Return to the live mixer";
        System.Windows.Automation.AutomationProperties.SetName(DemoButton, "Exit demo");
        RefreshButton.Visibility = Visibility.Collapsed;
        Remember.Visibility = Visibility.Collapsed;
        DemoFlag.Visibility = Visibility.Visible;
        LoadPreviewRows(new[]
        {
            new AppRow { Key="discord", Name="Discord", Favorite=true, Volume=82, Detail="Voice chat" },
            new AppRow { Key="game", Name="Game audio", Favorite=true, Volume=56, Detail="Gameplay" },
            new AppRow { Key="chrome", Name="Google Chrome", Volume=36, Detail="Browser" },
            new AppRow { Key="obs64", Name="OBS Studio", Volume=50, Muted=true, Detail="Recording" },
            new AppRow { Key="spotify", Name="Spotify", Volume=30, Detail="Music" },
            new AppRow { Key="steam", Name="Steam", Volume=68, Detail="Notifications" }
        }, new[]
        {
            new OutputDeviceInfo("preview-headphones", "Studio headphones", true),
            new OutputDeviceInfo("preview-chat", "Headset · Voice chat", false),
            new OutputDeviceInfo("preview-game", "Monitor audio", false),
            new OutputDeviceInfo("preview-speakers", "Desk speakers", false),
            new OutputDeviceInfo("preview-browser", "Stream output", false),
            new OutputDeviceInfo("preview-hdmi", "HDMI display", false)
        });
        SeedDemoMixes();
        SetStatus(ShowOutputs ? "Try a device test or switch the simulated default." : "Select a mix to compare levels, then apply it or cancel.");
        demoTimer.Tick += (_, _) => UpdateDemo(Environment.TickCount64);
        if (SystemParameters.ClientAreaAnimation && !ThemeService.UsesHighContrast) demoTimer.Start();
        long now = Environment.TickCount64;
        // Populate the history immediately so the user can read both stereo traces on entry.
        for (int i = OutputHistory.Capacity - 1; i >= 0; i--) UpdateDemo(now - i * OutputHistory.BucketMs, historyOnly: i != 0);
    }

    internal void SeedDemoMixes()
    {
        if (!preview) return;
        var baseline = SavedMix.Capture("Current", Rows);
        preferences.Mixes = [
            new("Voice chat", baseline.Apps.Select(a => a.Key switch
            {
                "discord" => a with { Volume = 90, Muted = false },
                "spotify" or "steam" => a with { Muted = true },
                _ => a with { Volume = Math.Min(20, a.Volume) }
            }).ToList()),
            new("Music", baseline.Apps.Select(a => a.Key switch
            {
                "spotify" => a with { Volume = 78, Muted = false },
                "discord" => a with { Volume = 35 },
                _ => a with { Muted = true }
            }).ToList())
        ];
        RefreshMixBar();
    }

    private void UpdateDemo(long now, bool historyOnly = false)
    {
        // Synthetic levels only. The preview has no AudioService, endpoint or persisted settings.
        double time = now / 1000d;
        float sumL = 0, sumR = 0;
        foreach (var row in Rows)
        {
            double phase = row.Key switch { "discord" => 1.6, "game" => 2.3, "spotify" => 3.4, _ => 0 };
            double beat = 0.25 + 0.75 * Math.Pow(Math.Sin(time * phase + phase), 4);
            double texture = 0.58 + 0.23 * Math.Cos(time * 23 + phase) + 0.19 * Math.Sin(time * 47 * phase);
            double amplitude = row.Muted || phase == 0 ? 0 : row.Volume / 100d * beat * texture;
            float left = (float)(amplitude * (0.85 + 0.15 * Math.Sin(time * 5 + phase)));
            float right = (float)(amplitude * (0.83 - 0.17 * Math.Cos(time * 4 + phase)));
            if (!historyOnly)
            {
                bool wasPlaying = row.IsPlaying;
                row.UpdateBallistics(left, right, 0.04);
                playingChanged |= row.TrackSignal(left, right, now);
                playingChanged |= row.IsPlaying != wasPlaying;
            }
            sumL += left;
            sumR += right;
        }
        if (testTimer.IsEnabled && testDeviceId == (DeviceSelector.SelectedItem as OutputDeviceInfo)?.Id)
        {
            bool both = currentTest == TestSoundKind.Chime;
            sumL = both || now - testStarted < 650 ? .8f : 0;
            sumR = both || now - testStarted >= 650 ? .8f : 0;
        }
        float volume = MasterMute.IsChecked == true ? 0 : (float)(MasterSlider.Value / 100);
        float l = Math.Min(1, sumL * volume), r = Math.Min(1, sumR * volume);
        PushHistory(l, r, now);
        if (historyOnly) return;
        if (ShowOutputs && !miniMode) SampleDemoOutputs(now);
        ApplyMasterBallistics(l, r, 0.04);
        RefreshPlayingFilter();
    }
}
