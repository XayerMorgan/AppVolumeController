using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AppVolumeController.Models;
using AppVolumeController.Controls;
using AppVolumeController.Services;

namespace AppVolumeController;

// Deterministic UI checks. Preview windows never create an AudioService or write user preferences.
internal static partial class UiTest
{
    // Safe for hosted Windows CI: no window, audio endpoint, or user preferences required.
    public static int RunLogic()
    {
        var log = new List<string>();
        int result = 0;
        void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); log.Add("PASS: " + message); }
        try
        {
            var guide = DesktopIntegration.ReadHelp();
            Assert(guide.Contains("Pin to taskbar"), "Offline help includes taskbar instructions");
            Assert(guide.Contains("Ctrl</kbd>+<kbd>L") && guide.Contains("Shift"), "Offline help documents Ctrl+L view toggle and Shift fine knob control");
            if (DesktopIntegration.Standalone)
                Assert(guide.Contains("THIRD-PARTY-NOTICES") && guide.Contains("NAudio-LICENSE"), "Standalone includes runtime and dependency notices");
            else
                Assert(DesktopIntegration.HasMixerIdentity(), "The mixer process uses its stable Windows shortcut identity");
            CheckPalettes(Assert); CheckPreferences(Assert); CheckTestSounds(Assert); CheckMixes(Assert); CheckRowKeysAndHistory(Assert);
        }
        catch (Exception ex) { log.Add("FAIL: " + ex); result = 1; }
        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "logic-test.log"), log);
        return result;
    }

    public static int Run()
    {
        var log = new List<string>();
        string output = Path.Combine(AppContext.BaseDirectory, "ui-checks");
        Directory.CreateDirectory(output);
        void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); log.Add("PASS: " + message); }
        try
        {
            CheckPalettes(Assert);
            CheckPreferences(Assert);
            CheckTestSounds(Assert); CheckMixes(Assert);
            var preferences = new Preferences { Appearance = new() { Theme = "Dark" } };
            ThemeService.Apply(preferences.Appearance);
            var window = new MainWindow(preferences, preview: true);
            window.Show();
            Assert(File.ReadAllText(DesktopIntegration.HelpPath()) == DesktopIntegration.ReadHelp(), "F1 resolves the complete offline guide");
            Assert(AutomationProperties.GetName(window.HelpButton) == "Open user help" && AutomationProperties.GetAcceleratorKey(window.HelpButton) == "F1", "Help exposes an accessible label and its keyboard shortcut");
            window.LoadPreviewRows(new[]
            {
                new AppRow { Key = "game", Name = "Black Desert Online", Favorite = true, Volume = 42, Detail = "6 audio sessions" },
                new AppRow { Key = "discord", Name = "Discord", Favorite = true, Volume = 80, Detail = "3 audio sessions" },
                new AppRow { Key = "browser", Name = "Browser with a longer application name", Volume = 26, Muted = true, Detail = "2 audio sessions" }
            });
            Pump();
            Assert(AutomationProperties.GetName(window.DeviceSelector) == "Default playback device" && window.OutputDevices.Count == 2, "Output device selector exposes an accessible label and lists playback devices");
            Assert(AutomationProperties.GetName(window.TestChimeButton) == "Play test chime" && AutomationProperties.GetName(window.TestStereoButton) == "Play left and right stereo test", "Test sound buttons expose accessible names");
            Capture(window, output, "mixer-dark.png");
            window.PushHistory(0.25f, 0.7f, 500);
            window.PushHistory(0.5f, 0.1f, 510);
            Assert(window.History.Read(0) == (0.5f, 0.7f), "Stereo history holds independent channel maxima in each time slot");
            window.PushHistory(0, 0, 580);
            Assert(window.History.Read(2) == (0.5f, 0.7f) && window.History.Read(1) == default, "Missing polls leave empty time slots");
            window.PushHistory(0, 0, 8500);
            Assert(Enumerable.Range(0, OutputHistory.Capacity).All(i => window.History.Read(i) == default), "Old peaks expire after eight seconds");
            window.PushHistory(0.5f, 0.25f, 9020);
            Assert(window.OutputPeak.Text == $"{-6.0:0.0} dBFS", "Peak display converts half-scale output to decibels");
            window.MasterKnobSlider.Focus();
            Slider.IncreaseSmall.Execute(null, window.MasterKnobSlider);
            Pump();
            Assert(window.MasterSlider.Value == 73, "Rotary control updates the master fader in List view");
            Click(Descendants<Button>(window.MasterPresetBar).Single(b => b.Tag as string == "50"));
            Assert(window.MasterKnobSlider.Value == 50, "Presets and rotary knob stay synchronized after keyboard input");
            window.DeviceSelector.SelectedIndex = 1;
            Pump();
            Assert(window.DeviceSelector.SelectedItem is OutputDeviceInfo { Name: "Headphones", IsDefault: true } && window.Status.Text.Contains("Headphones"), "Selecting an output device updates the default playback device status");
            Assert(window.History.Read(0) == default && window.OutputPeak.Text == "Standby", "Changing playback devices clears the previous signal history");
            Click(window.TestChimeButton);
            Assert(window.Status.Text.Contains("Playing test sound on Headphones"), "Test sound button triggers playback feedback on the selected device");
            Click(window.TestStereoButton);
            Assert(window.Status.Text.Contains("Playing left and right stereo test on Headphones"), "Stereo test button triggers left/right channel feedback");
            window.DeviceSelector.SelectedIndex = 0;
            Pump();
            Assert(window.StereoLabel.Text == "_Left / Right", "Changing the output ends stereo test cues");
            window.SearchBox.Text = "dIsCoRd";
            Assert(window.VisibleRows.Cast<AppRow>().Single().Key == "discord", "Search matches names without case sensitivity");
            window.SearchBox.Text = "missing";
            Assert(window.Empty.Visibility == Visibility.Visible && window.EmptyTitle.Text == "No matching apps", "Search has a distinct empty state");
            Click(window.EmptyAction);
            Assert(window.SearchBox.Text == "" && window.Empty.Visibility == Visibility.Collapsed && window.FilterAll.IsChecked == true, "Show all apps recovers from an empty search");
            window.FavoritesOnly.IsChecked = true;
            window.FavoritesOnly.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert(window.VisibleRows.Cast<AppRow>().Count() == 2, "Favorites filter keeps only favorites");
            window.FavoritesOnly.IsChecked = false;
            window.FavoritesOnly.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Pump();

            var card = (ContentPresenter)window.AppList.ItemContainerGenerator.ContainerFromIndex(0);
            var slider = Descendants<Slider>(card).Single();
            var peer = UIElementAutomationPeer.CreatePeerForElement(slider)!;
            Assert(peer.GetName() == "Black Desert Online volume, percent", "App slider exposes an application-specific screen-reader name");
            var range = (IRangeValueProvider)peer.GetPattern(PatternInterface.RangeValue)!;
            Assert(range.Minimum == 0 && range.Maximum == 100 && range.SmallChange == 1 && range.LargeChange == 10, "Slider exposes the correct accessible range and keyboard increments");
            range.SetValue(51);
            Assert(window.Rows[0].Volume == 51, "Accessible slider changes update the bound value");
            slider.Focus();
            Slider.IncreaseSmall.Execute(null, slider);
            Assert(window.Rows[0].Volume == 52, "Keyboard slider command updates volume");
            Assert(slider.IsKeyboardFocused, "Volume control accepts keyboard focus");
            Capture(window, output, "mixer-keyboard-focus.png");

            var mute = Descendants<CheckBox>(card).First();
            var favorite = Descendants<CheckBox>(card).Last();
            slider.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            Assert(mute.IsKeyboardFocused, "Tab moves from the slider to mute without a focus trap");
            var mutePeer = UIElementAutomationPeer.CreatePeerForElement(mute)!;
            Assert(mutePeer.GetName() == "Mute Black Desert Online", "Mute exposes an application-specific name");
            ((IToggleProvider)mutePeer.GetPattern(PatternInterface.Toggle)!).Toggle();
            Assert(window.Rows[0].Muted && (string)mute.Content == "Muted", "Accessible mute toggles update the bound state and visible text");
            mute.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            Assert(favorite.IsKeyboardFocused, "Tab moves from mute to favorite without a focus trap");
            var favoritePeer = UIElementAutomationPeer.CreatePeerForElement(favorite)!;
            Assert(favoritePeer.GetName() == "Favorite Black Desert Online", "Favorite exposes an application-specific name");
            ((IToggleProvider)favoritePeer.GetPattern(PatternInterface.Toggle)!).Toggle();
            Pump();
            Assert(favorite.IsKeyboardFocused, "Changing a favorite preserves focus instead of moving its card");
            window.SearchBox.Focus(); Pump();
            Assert(window.Rows[0].Key == "discord", "Favorite sorting resumes after focus leaves the app list");

            // Capture verification screenshots at 1280x860 and 795x1024 in Dark, Studio (Console), Light, and High contrast
            window.LoadPreviewRows(new[]
            {
                new AppRow { Key = "discord", Name = "Discord", Favorite = true, Volume = 23, Detail = "3 sessions" },
                new AppRow { Key = "blackdesert64", Name = "Dungeons & Dragons Neverwinter Nights 2", Favorite = true, Volume = 25, Detail = "6 sessions" },
                new AppRow { Key = "chrome", Name = "Google Chrome", Favorite = true, Volume = 100, Detail = "1 session" },
                new AppRow { Key = "spotify", Name = "Spotify", Volume = 60, Detail = "1 session" },
                new AppRow { Key = "steam", Name = "Steam", Volume = 80, Detail = "2 sessions" },
                new AppRow { Key = "obs64", Name = "OBS Studio", Volume = 100, Muted = true, Detail = "1 session" }
            }, new[]
            {
                new OutputDeviceInfo("elgato", "Headphones (2- Elgato Wave:XLR)", true),
                new OutputDeviceInfo("speakers", "Speakers", false),
                new OutputDeviceInfo("monitor", "Monitor audio", false)
            });

            window.SeedDemoMixes();
            // Synthetic stereo peaks for preview images only.
            var random = new Random(25);
            for (int i = 0; i < OutputHistory.Capacity; i++)
            {
                double pulse = 0.18 + 0.76 * Math.Pow(Math.Cos(0.057 * i), 2);
                double envelope = pulse * (0.16 + 0.84 * random.NextDouble());
                float left = (float)(envelope * (0.5 + 0.5 * random.NextDouble()));
                float right = (float)(envelope * (0.25 + 0.75 * random.NextDouble()));
                window.PushHistory(left, right, i * OutputHistory.BucketMs);
            }
            Keyboard.ClearFocus();
            void CapturePair(AppearancePreference pref, string prefix)
            {
                ThemeService.Apply(pref);
                window.Width = 1280; window.Height = 860;
                Capture(window, output, $"{prefix}-1280x860.png");
                window.Width = 795; window.Height = 1024;
                Capture(window, output, $"{prefix}-795x1024.png");
            }

            CapturePair(new() { Theme = "Dark", Accent = "Orange", View = "List" }, "verify-dark-list");
            CapturePair(new() { Theme = "Studio", Accent = "Amber", View = "Console" }, "verify-studio-console");
            Assert(window.MasterKnobSlider.IsVisible && window.MasterPresetBar.IsVisible && window.ConsoleScroll.IsVisible, "Console retains the rotary control and presets");
            CapturePair(new() { Theme = "Light", Accent = "Blue", View = "List" }, "verify-light-list");
            CapturePair(new() { Theme = "High contrast", View = "List" }, "verify-high-contrast-list");

            // Also refresh canonical mixer-dark.png at 1280x860 Dark + Orange
            ThemeService.Apply(new() { Theme = "Dark", Accent = "Orange", View = "List" });
            window.Width = 1280; window.Height = 860;
            Capture(window, output, "mixer-dark.png");

            ThemeService.Apply(new() { Theme = "Light", Accent = "Blue", View = "List" });
            Capture(window, output, "mixer-light.png");
            ThemeService.Apply(new() { Theme = "Steam Deck", Accent = "Crimson", View = "List" });
            Capture(window, output, "mixer-steam-deck-crimson.png");
            ThemeService.Apply(new() { Theme = "Cyber Neon", Accent = "Magenta", View = "List" });
            Capture(window, output, "mixer-cyber-neon-magenta.png");
            ThemeService.Apply(new() { Theme = "Emerald Night", Accent = "Emerald", View = "List" });
            Capture(window, output, "mixer-emerald-night.png");
            ThemeService.Apply(new() { Theme = "Warm Cream", Accent = "Amber", View = "List" });
            Capture(window, output, "mixer-warm-cream.png");
            ThemeService.Apply(new() { Theme = "High contrast", View = "List" });
            Capture(window, output, "mixer-high-contrast.png");
            ThemeService.Apply(new() { Theme = "Dark", Accent = "Orange", View = "List" });
            CheckMini(window, output, Assert);
            CheckMixWindows(window, preferences, output, Assert);
            ThemeService.Apply(new() { Theme = "Dark", TextScale = 2, View = "List" });
            window.Width = 640; window.Height = 600;
            Capture(window, output, "mixer-large-text.png");
            Assert(window.MainScroll.ExtentWidth <= window.MainScroll.ViewportWidth + 1, "200% text has no horizontal overflow at minimum mixer width");
            var bigCard = (ContentPresenter)window.AppList.ItemContainerGenerator.ContainerFromIndex(0);
            Assert(Descendants<Slider>(bigCard).Single().ActualWidth > 400, "The 200% fader moves below the app name on a narrow screen");
            window.MainScroll.ScrollToBottom(); Pump();
            Capture(window, output, "mixer-large-text-bottom.png");

            window.LoadPreviewRows(Array.Empty<AppRow>());
            window.MainScroll.ScrollToTop();
            ThemeService.Apply(new() { Theme = "Dark" });
            window.Width = 860; window.Height = 850;
            Capture(window, output, "mixer-empty.png");
            Assert(window.EmptyTitle.Text == "No audio sessions yet", "No-session state explains how to find apps");

            var original = new AppearancePreference { Theme = "Dark" };
            AppearancePreference? saved = null;
            var dialog = new AppearanceWindow(original, p => saved = p.Copy()) { Owner = window };
            dialog.Show(); Pump();
            Capture(dialog, output, "appearance.png");
            Select(dialog.ThemeOptions, "Light");
            Assert(ThemeService.Current.Theme == "Light", "Theme selection previews immediately");
            Select(dialog.AccentOptions, "Custom");
            dialog.HexInput.Text = "#XYZ123";
            Click(dialog.SaveButton);
            Assert(dialog.IsVisible && saved == null && dialog.ColorFeedback.Text.Contains("#RRGGBB"), "Invalid custom color blocks saving and explains the format");
            dialog.HexInput.Text = "#FFFFFF";
            Click(dialog.SaveButton);
            Assert(saved?.CustomAccent == "#FFFFFF" && saved.Theme == "Light" && !dialog.IsVisible, "Saving persists the requested theme and valid custom color");
            Assert(ThemeService.Current.Theme == "Light", "Saved preview remains active");

            dialog = new AppearanceWindow(saved!, _ => throw new IOException("Simulated write failure")) { Owner = window };
            dialog.Show(); Pump();
            Select(dialog.ThemeOptions, "Dark");
            Click(dialog.SaveButton);
            Assert(dialog.IsVisible && dialog.SaveFeedback.Visibility == Visibility.Visible, "Save failure leaves settings open with recoverable feedback");
            Select(dialog.ScaleOptions, "2");
            dialog.Width = 520; dialog.Height = 600;
            Capture(dialog, output, "appearance-large-text.png");
            Assert(dialog.SettingsScroll.ExtentWidth <= dialog.SettingsScroll.ViewportWidth + 1, "200% settings text has no horizontal overflow at minimum width");
            dialog.SettingsScroll.ScrollToBottom(); Pump();
            Capture(dialog, output, "appearance-large-text-bottom.png");
            dialog.Close();
            Assert(ThemeService.Current.Theme == "Light" && ThemeService.Current.TextScale == 1, "Cancel or window close restores the full original appearance");
            dialog = new AppearanceWindow(saved!, p => saved = p.Copy()) { Owner = window };
            dialog.Show(); Pump();
            Click(Descendants<Button>(dialog).Single(b => b.Content as string == "Reset appearance"));
            Assert(ThemeService.Current.Theme == "System" && ThemeService.Current.Accent == "Teal" && ThemeService.Current.TextScale == 1, "Reset previews default appearance");
            dialog.Close();
            Assert(ThemeService.Current.Theme == "Light" && saved!.CustomAccent == "#FFFFFF", "Canceling a reset preserves the saved appearance");
            window.Close();
            File.WriteAllLines(Path.Combine(output, "results.log"), log);
            return 0;
        }
        catch (Exception ex)
        {
            log.Add("FAIL: " + ex);
            File.WriteAllLines(Path.Combine(output, "results.log"), log);
            return 1;
        }
    }

    private static void CheckPalettes(Action<bool, string> assert)
    {
        int checkedPalettes = 0;
        var allAccents = AppearancePreference.PresetAccents.Concat(new[] { "Custom" }).ToArray();
        foreach (string theme in AppearancePreference.ValidThemes.Where(t => t != "System"))
        foreach (string accent in allAccents)
        foreach (string custom in new[] { "#FFFFFF", "#000000", "#888888", "#FF0000", "#00FF00", "#0000FF" })
        {
            var p = ThemeService.CreatePalette(new() { Theme = theme, Accent = accent, CustomAccent = custom });
            foreach (var surface in new[] { p.Surface0, p.Surface1, p.Surface2, p.Surface3, p.Surface4 })
            {
                if (ThemeService.Contrast(p.Text, surface) < 4.5 || ThemeService.Contrast(p.Secondary, surface) < 4.5 ||
                    ThemeService.Contrast(p.Text3, surface) < 4.5 || ThemeService.Contrast(p.Accent, surface) < 4.5 ||
                    ThemeService.Contrast(p.LineStrong, surface) < 3)
                    throw new Exception($"Insufficient contrast: {theme}/{accent}/{custom}");
            }
            if (ThemeService.Contrast(p.OnAccent, p.Accent) < 4.5) throw new Exception("Selected indicator contrast failed");
            checkedPalettes++;
        }
        assert(true, $"{checkedPalettes} palette combinations meet 4.5:1 text and 3:1 control contrast");
        assert(!ThemeService.TryParseHex("red", out _) && !ThemeService.TryParseHex("#123", out _) && ThemeService.TryParseHex("#a1B2c3", out _), "Custom hex validation is strict and case insensitive");
        var systemDark = ThemeService.CreatePalette(new() { Theme = "System" }, systemDark: true);
        assert(systemDark == ThemeService.CreatePalette(new() { Theme = "Dark" }), "System theme resolves to the Windows preference");
        var systemContrast = ThemeService.CreatePalette(new() { Theme = "Light" }, systemHighContrast: true);
        assert(systemContrast.Background == SystemColors.WindowColor && systemContrast.Text == SystemColors.WindowTextColor && systemContrast.Accent == SystemColors.HighlightColor, "Windows high contrast overrides the chosen palette");
    }

    private static void CheckPreferences(Action<bool, string> assert)
    {
        string path = Path.Combine(Path.GetTempPath(), "appvolume-ui-" + Guid.NewGuid() + ".json");
        try
        {
            var preferences = new Preferences { Appearance = new() { Theme = "Studio", Accent = "Custom", CustomAccent = "#AABBCC", TextScale = 2, View = "Console", Backdrop = "Solid" }, RememberVolumes = true };
            preferences.For("discord").Volume = 37;
            preferences.MiniShortcut = "Ctrl+Shift+F8";
            preferences.Mixes.Add(new("Talk", [new("discord", "Discord", 73, true)]) { TriggerKey = "discord" });
            preferences.Save(path);
            var loaded = Preferences.Load(path);
            assert(loaded.MiniShortcut == "Ctrl+Shift+F8" && new Preferences().MiniShortcut == "Off", "Global shortcut defaults off and persists explicit choices");
            assert(loaded.Mixes.Single().TriggerKey == "discord", "Opt-in app selection survives a restart");
            assert(loaded.Mixes.Single().Apps.Single() == new AppLevel("discord", "Discord", 73, true), "Saved mixes persist independently of remembered levels");
            assert(loaded.Appearance.Theme == "Studio" && loaded.Appearance.CustomAccent == "#AABBCC" && loaded.Appearance.TextScale == 2 && loaded.Appearance.View == "Console" && loaded.Appearance.Backdrop == "Solid" && loaded.For("DISCORD").Volume == 37 && loaded.RememberVolumes, "Appearance persists alongside existing audio preferences");
            File.WriteAllText(path, """{"Apps":{"a":null,"b":{"Volume":400},"B":{"Volume":21}},"Mixes":[null]}""");
            var partial = Preferences.Load(path);
            assert(partial.For("b").Volume == 21 && partial.Mixes.Count == 0 && !partial.Apps.ContainsKey("a"), "Invalid individual settings do not discard other app levels");
            File.WriteAllText(path, "{\"RememberVolumes\":true,\"Apps\":{}}");
            assert(Preferences.Load(path).Appearance.Theme == "System" && Preferences.Load(path).Appearance.View == "List" && Preferences.Load(path).Appearance.Backdrop == "Mica" && Preferences.Load(path).RememberVolumes, "Old preference files receive appearance defaults without losing audio settings");
            File.WriteAllText(path, "{\"Appearance\":{\"Theme\":\"invalid\",\"Accent\":null,\"CustomAccent\":\"oops\",\"TextScale\":99,\"View\":\"nope\",\"Backdrop\":\"nope\"}}");
            loaded = Preferences.Load(path);
            assert(loaded.Appearance.Theme == "System" && loaded.Appearance.Accent == "Teal" && loaded.Appearance.CustomAccent == "#14B8A6" && loaded.Appearance.TextScale == 1 && loaded.Appearance.View == "List" && loaded.Appearance.Backdrop == "Mica", "Invalid appearance preferences recover to safe defaults");
            File.WriteAllText(path, "{\"MiniShortcut\":\"Ctrl+Win+Invalid\"}");
            assert(Preferences.Load(path).MiniShortcut == "Off", "Invalid global shortcut recovers to Off");
            File.WriteAllText(path, "{\"MiniShortcut\":null}");
            assert(Preferences.Load(path).MiniShortcut == "Off", "Null global shortcut recovers to Off");
            File.WriteAllText(path, "{corrupt json");
            var recovered = Preferences.Load(path);
            string bakPath = path + ".corrupt.bak";
            assert(!recovered.RememberVolumes && File.Exists(bakPath) && File.ReadAllText(bakPath) == "{corrupt json", "Corrupt preferences preserve a .corrupt.bak copy before returning defaults");
            File.Delete(bakPath);
            // Torture test: 10,000-entry preference payload
            var huge = new Preferences();
            for (int i = 0; i < 10_000; i++) huge.Apps["app" + i] = new() { Volume = i % 101, Muted = i % 2 == 0 };
            huge.Save(path);
            var hugeLoaded = Preferences.Load(path);
            assert(hugeLoaded.Apps.Count == 10_000 && hugeLoaded.For("APP9999").Volume == 9999 % 101, "10,000-app preferences round-trip cleanly");
        }
        finally { File.Delete(path); }
    }

    private static void CheckRowKeysAndHistory(Action<bool, string> assert)
    {
        var row = new AppRow { Key = "discord", Name = "Discord", Volume = 50, Muted = false, Favorite = false };
        assert(MainWindow.TryApplyRowKey(row, Key.M, ModifierKeys.None) && row.Muted, "M toggles mute on focused app row");
        assert(MainWindow.TryApplyRowKey(row, Key.M, ModifierKeys.None) && !row.Muted, "M unmutes focused app row");
        assert(MainWindow.TryApplyRowKey(row, Key.F, ModifierKeys.None) && row.Favorite, "F toggles favorite on focused app row");
        assert(MainWindow.TryApplyRowKey(row, Key.D0, ModifierKeys.None) && row.Volume == 0, "0 sets focused app volume to 0%");
        assert(MainWindow.TryApplyRowKey(row, Key.D3, ModifierKeys.None) && row.Volume == 75, "3 sets focused app volume to 75%");
        assert(!MainWindow.TryApplyRowKey(row, Key.M, ModifierKeys.Control) && !row.Muted, "Modifier chords do not trigger single-key row shortcuts");

        var history = new OutputHistory();
        history.Push(float.NaN, float.PositiveInfinity, 100);
        assert(history.Read(0) == (0f, 0f), "OutputHistory sanitizes NaN and Infinity peaks to 0");
        history.Push(-0.5f, 2.5f, 140);
        assert(history.Read(0) == (0f, 1f), "OutputHistory clamps negative and out-of-range peaks");
        for (int i = 0; i < 10_000; i++)
            history.Push((i % 100) / 100f, ((i * 7) % 100) / 100f, 200L + i * OutputHistory.BucketMs);
        var latest = history.Read(0);
        assert(latest.L is >= 0f and <= 1f && latest.R is >= 0f and <= 1f, "OutputHistory remains bounded after 10,000 rapid pushes");

        var bdo = new AppRow { Key = "blackdesert64", Name = "Black Desert Online" };
        var transient = new AppRow { Key = "process-42", Name = "Background Audio" };
        assert(MainWindow.MatchesSearch(bdo, "desert") && MainWindow.MatchesSearch(bdo, "BLACKDESERT64"), "Search matches both display name and executable key case-insensitively");
        assert(!MainWindow.MatchesSearch(transient, "process-42") && MainWindow.MatchesSearch(transient, "background"), "Search ignores transient process-ID keys");

        assert(MainWindow.ComputeKnobWheelValue(50, 0, 100, 120, false) == 52 && MainWindow.ComputeKnobWheelValue(50, 0, 100, 120, true) == 51, "Knob wheel supports 2% standard and 1% Shift fine steps");
        assert(MainWindow.ComputeKnobDragValue(50, 10, 0, 100, false) == 56 && MainWindow.ComputeKnobDragValue(50, 10, 0, 100, true) == 52, "Knob drag supports standard and Shift fine precision");
        assert(MainWindow.ComputeKnobDragValue(98, 50, 0, 100, false) == 100 && MainWindow.ComputeKnobWheelValue(0, 0, 100, -120, true) == 0, "Knob adjustments clamp safely within bounds");

        // Headless off-screen control render sanity check (no Window.Show)
        void RenderHeadless(FrameworkElement element, double w, double h)
        {
            element.Measure(new Size(w, h));
            element.Arrange(new Rect(0, 0, w, h));
            var visual = new DrawingVisual();
            using var dc = visual.RenderOpen();
            var method = typeof(UIElement).GetMethod("OnRender", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            method.Invoke(element, [dc]);
        }
        RenderHeadless(history, 320, 74);
        RenderHeadless(new LedMeter { PeakL = 0.85, PeakR = 0.62, HoldL = 0.92, HoldR = 0.70 }, 240, 18);
        RenderHeadless(new KnobVisual { Value = 72, Minimum = 0, Maximum = 100 }, 160, 160);
        RenderHeadless(new DialBackdrop(), 300, 220);
        assert(true, "OutputHistory, LedMeter, KnobVisual, and DialBackdrop render headlessly without exceptions");

        assert(AudioService.FriendlyName("msedge", "msedge") == "Microsoft Edge" &&
               AudioService.FriendlyName("obs64", "obs64") == "OBS Studio" &&
               AudioService.FriendlyName("ms-teams", "ms-teams") == "Microsoft Teams" &&
               AudioService.FriendlyName("unknownapp", "CustomFallback") == "CustomFallback",
               "FriendlyName resolves common apps cleanly when executable metadata is unavailable");
    }

    private static void CheckTestSounds(Action<bool, string> assert)
    {
        var defDevice = new OutputDeviceInfo("id-1", "Speakers", true);
        var altDevice = new OutputDeviceInfo("id-2", "Headphones", false);
        assert(defDevice.DisplayName == "Speakers (Default)" && altDevice.DisplayName == "Headphones", "OutputDeviceInfo formats default indicator");

        var chime = AudioService.CreateTestWaveProvider(TestSoundKind.Chime);
        byte[] chimeBuf = new byte[16384];
        int chimeRead = chime.Read(chimeBuf, 0, chimeBuf.Length);
        assert(chimeRead > 0 && chimeBuf.Any(b => b != 0), "Synthesized chime generates non-silent PCM audio");

        var stereo = AudioService.CreateTestWaveProvider(TestSoundKind.StereoLeftRight);
        byte[] allBytes = new byte[44100 * 4 * 2];
        int totalBytes = stereo.Read(allBytes, 0, allBytes.Length);
        assert(totalBytes > 44100 * 4, "Synthesized stereo test generates full duration buffer");
        short earlyLeft = BitConverter.ToInt16(allBytes, 4000 * 4);
        short earlyRight = BitConverter.ToInt16(allBytes, 4000 * 4 + 2);
        int lateFrame = (int)(44100 * 0.8);
        short lateLeft = BitConverter.ToInt16(allBytes, lateFrame * 4);
        short lateRight = BitConverter.ToInt16(allBytes, lateFrame * 4 + 2);
        assert(earlyLeft != 0 && earlyRight == 0 && lateLeft == 0 && lateRight != 0, "Stereo test isolates left channel first and right channel second");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
    private static void Select(Panel panel, string tag) => panel.Children.OfType<RadioButton>().Single(r => (string)r.Tag == tag).IsChecked = true;
    private static void Click(Button button) { button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Pump(); }
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
    private static void Capture(Window window, string directory, string name)
    {
        window.UpdateLayout(); Pump();
        var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(Path.Combine(directory, name)); encoder.Save(stream);
    }
}
