using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController;

internal static partial class UiTest
{
    private static void CheckHistory(Action<bool, string> assert)
    {
        var prefs = new Preferences();
        var engine = new MixEngine(prefs);
        ChannelState state = new(.12f, false);
        var target = new MixTarget("music", "tab1", () => state, v => state = state with { Gain = v },
            m => state = state with { Muted = m });
        int Apply(int percent, bool muted = false) => engine.Apply($"Level {percent}", [target],
            new Dictionary<string, MixEdit> { ["music"] = new(percent, muted) });
        Apply(42);
        Apply(80, true);
        assert(engine.UndoCount == 2 && engine.Undo([target]) == 1 && state == new ChannelState(.42f, false)
            && engine.RedoCaption == "Level 80", "History tracks the action and the prior mute and volume");
        engine.Undo([target]);
        assert(state.Gain == .12f && !engine.CanUndo && engine.RedoCount == 2 && prefs.For("music").Volume == null,
            "Undo reaches the original level and unset preference");
        engine.Redo([target]);
        assert(Apply(42) == 0 && engine.CanRedo && prefs.For("music").Volume == 42, "No-op edits retain the redo branch");
        engine.MarkChanged("music", true);
        engine.Redo([target]);
        assert(state == new ChannelState(.42f, true) && prefs.For("music").Volume == 42,
            "Redo respects an explicit gain edit while restoring the mute change");
        engine.Undo([target]);
        Apply(35);
        assert(!engine.CanRedo, "A new mix replaces the redo branch");
        assert(engine.Undo([]) == 0 && engine.Missed == 1 && !engine.CanRedo, "Closed sessions cannot be resurrected by Redo");
        for (int i = 1; i <= 13; i++) Apply(i);
        assert(engine.UndoCount == 12, "The mix history is bounded to twelve actions");
        while (engine.CanUndo) engine.Undo([target]);
        assert(state.Gain == .01f && engine.RedoCount == 12, "History evicts the oldest action first");
        while (engine.CanRedo) engine.Redo([target]);
        assert(state.Gain == .13f && prefs.For("music").Volume == 13, "Redo replays the surviving actions in order");
    }

    private static void SelectRadio(RadioButton option)
    {
        option.IsChecked = true;
        option.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump();
    }

    private static void CheckOutputView(MainWindow window, string output, Action<bool, string> assert)
    {
        var row = new AppRow { Volume = 50 };
        assert(!row.TrackSignal(.001f, 0, 100) && row.TrackSignal(0, .5f, 200), "A right-only peak enters Recent above the meter floor");
        row.TrackSignal(0, 0, 59_200);
        assert(row.IsRecent && !row.IsPlaying && row.StatusLine.Contains("59s ago"), "Recent reports elapsed time after a sound stops");
        row.Muted = true;
        assert(row.TrackSignal(.5f, 0, 60_200) && !row.IsRecent, "A muted peak cannot extend the 60-second window");
        SelectRadio(window.FilterRecent);
        assert(window.VisibleRows.Cast<AppRow>().Any() && window.VisibleRows.Cast<AppRow>().All(r => r.IsRecent)
            && window.VisibleRows.Cast<AppRow>().Count() < window.Rows.Count, "Recent excludes silent apps");
        SelectRadio(window.FilterAll);
        var original = SavedMix.Capture("Before", window.Rows);
        var master = window.MasterSlider.Value;
        var current = window.DeviceSelector.SelectedItem;
        SelectRadio(window.ViewOutputsRadio);
        window.SampleDemoOutputs(Environment.TickCount64);
        assert(window.Deck.IsVisible && window.History.IsVisible && !window.AppsCard.IsVisible &&
            window.Deck.Cards.Items.Count == 6, "Outputs shows six simulated devices with the shared output history");
        Capture(window, output, "outputs.png");
        ContentPresenter Card(int index) => (ContentPresenter)window.Deck.Cards.ItemContainerGenerator.ContainerFromIndex(index);
        var second = window.Channels[1];
        var card = Card(1);
        var fader = Descendants<Slider>(card).Single();
        fader.SetCurrentValue(RangeBase.ValueProperty, 33d);
        Pump();
        Click(Descendants<Button>(card).Single(b => AutomationProperties.GetName(b).StartsWith("Test sound on")));
        assert(second.Level.Volume == 33 && window.MasterSlider.Value == master && window.DeviceSelector.SelectedItem == current
            && window.Status.Text.Contains(second.Device.Name), "Fading and testing a different output keep the default and master intact");
        var peer = UIElementAutomationPeer.CreatePeerForElement(Descendants<CheckBox>(card).Single())!;
        ((IToggleProvider)peer.GetPattern(PatternInterface.Toggle)!).Toggle();
        Pump();
        assert(second.Level.Muted && window.MasterMute.IsChecked == false, "Mute is local to the selected output");
        Click(Descendants<Button>(card).Single(b => b.Name == "Choose"));
        assert(window.MasterSlider.Value == 33 && window.MasterMute.IsChecked == true && window.Channels[1].Device.IsDefault,
            "Changing the default adopts that output's existing volume and mute");
        window.MasterSlider.Value = 46;
        window.MasterMute.IsChecked = false;
        Pump();
        assert(second.Level.Volume == 46 && !second.Level.Muted, "Master edits propagate to the default device card");
        Descendants<Slider>(Card(1)).Single().SetCurrentValue(RangeBase.ValueProperty, 49d);
        Pump();
        assert(window.MasterSlider.Value == 49 && window.Channels[0].Level.Volume == master, "Default card edits update the dial without altering the previous output");
        Click(Descendants<Button>(Card(0)).Single(b => b.Name == "Choose"));
        var appearance = ThemeService.Current.Copy();
        ThemeService.Apply(new() { Theme = "Light", Accent = "Blue", TextScale = 2, View = "Outputs" });
        window.Width = 640;
        window.Height = 600;
        Pump();
        Capture(window, output, "outputs-large.png");
        assert(window.Deck.IsVisible && window.MainScroll.ScrollableHeight > 0 && window.MainScroll.ExtentWidth <= window.MainScroll.ViewportWidth + 1 &&
            Card(0).ActualWidth > 450, "Outputs reflows to one scrollable column at 200% text");
        ThemeService.Apply(appearance);
        SelectRadio(window.ViewListRadio);
        assert(window.MasterSlider.Value == master && original.Apps.SequenceEqual(SavedMix.Capture("After", window.Rows).Apps),
            "Returning to the original device recovers its volume and preserves every app");
    }
}
