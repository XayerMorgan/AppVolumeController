using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController;

internal static partial class UiTest
{
    private static void CheckMini(MainWindow window, string output, Action<bool, string> assert)
    {
        var original = (window.ActualWidth, window.ActualHeight);
        var signal = window.History.Read(0);
        var channels = SavedMix.Capture("Before", window.Rows);
        window.SearchBox.Text = "Discord";
        Click(window.MiniButton);
        assert(window.MiniPanel.IsVisible && !window.MainScroll.IsVisible && window.Topmost &&
               window.MiniList.Items.Count == 6, "Mini floats above the desktop and clears hidden search text");
        assert(window.History.Read(0) == signal && window.History.IsVisible && window.MiniGraphSlot.Content == window.History,
            "Mini shares the live output graph with the full mixer");
        assert(window.MiniShortcut.SelectedIndex == 0 && !window.MiniShortcut.IsEnabled, "Preview cannot register a system shortcut");
        Capture(window, output, "mini-mixer.png");
        assert(window.MiniScroll.ScrollableHeight < 1, $"Six channels fit the default mini window (overflow {window.MiniScroll.ScrollableHeight})");
        Click(window.PinMini);
        assert(!window.Topmost, "Pin can release the floating mixer");
        window.MiniMaster.SetCurrentValue(RangeBase.ValueProperty, 37.0);
        Pump();
        assert(window.MasterSlider.Value == 37 && window.MasterKnobSlider.Value == 37, "Mini fader controls the same master level as the full dial");
        window.MasterSlider.Value = 72;
        Pump();
        assert(window.MiniMaster.Value == 72, "External master changes are visible in Mini");
        var mutePeer = UIElementAutomationPeer.CreatePeerForElement(window.MiniMute)!;
        ((IToggleProvider)mutePeer.GetPattern(PatternInterface.Toggle)!).Toggle();
        Pump();
        assert(window.MasterMute.IsChecked == true && window.OutputPeak.Text == "Muted", "Mini mute toggles the shared master state");
        ((IToggleProvider)mutePeer.GetPattern(PatternInterface.Toggle)!).Toggle();
        window.MiniStars.IsChecked = true;
        window.MiniStars.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump();
        assert(window.MiniList.Items.Count == 3 && window.FavoritesOnly.IsChecked == true, "Mini and full mixer share the favorites filter");
        SelectRadio(window.MiniRecent);
        assert(window.FilterRecent.IsChecked == true && window.MiniList.Items.Count == window.Rows.Count(r => r.IsRecent), "Mini shares the Recent filter");
        window.MiniAll.IsChecked = true;
        window.MiniAll.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump();
        var card = (ContentPresenter)window.MiniList.ItemContainerGenerator.ContainerFromIndex(0);
        var fader = Descendants<Slider>(card).Single();
        fader.SetCurrentValue(RangeBase.ValueProperty, 66d);
        assert(window.Rows[0].Volume == 66, "Compact channel faders update the shared session model");
        fader.SetCurrentValue(RangeBase.ValueProperty, (double)channels.Apps[0].Volume);
        Click(window.MiniMixButton);
        assert(window.MixPopup.IsOpen && window.MiniMixItems.Children.Count == 3, "Compact mix menu exposes two existing mixes and a save action");
        window.MixPopup.IsOpen = false;
        ThemeService.Apply(new() { Theme = "Light", Accent = "Blue", TextScale = 2 });
        window.Width = window.MinWidth; window.Height = window.MinHeight;
        Capture(window, output, "mini-large.png");
        assert(window.MiniScroll.ExtentWidth <= window.MiniScroll.ViewportWidth + 1 && window.MiniScroll.ViewportHeight > 70, "Mini leaves channel controls accessible at 200% text");
        ThemeService.Apply(new() { Theme = "Dark", Accent = "Orange", View = "List" });
        Click(window.ExpandMini);
        assert(!window.Topmost && window.MainScroll.IsVisible && window.FullGraphSlot.Content == window.History &&
               (window.ActualWidth,window.ActualHeight) == original, "Returning from Mini restores the full workspace and graph");
        assert(channels.Apps.SequenceEqual(SavedMix.Capture("After", window.Rows).Apps), "Switching layouts preserves the mix");
    }
}
