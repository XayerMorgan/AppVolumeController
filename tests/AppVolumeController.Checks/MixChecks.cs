using System.Windows;
using System.Windows.Controls;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController;

internal static partial class UiTest
{
    private static void CheckMixes(Action<bool, string> assert)
    {
        CheckFadeAndRules(assert);
        CheckHistory(assert);
        var settings = new Preferences();
        settings.For("player").Volume = 49;
        var engine = new MixEngine(settings);
        ChannelState tab1 = new(.314f, false), tab2 = new(.61f, true), other = new(.75f, false);
        var order = new List<string>();
        var a = new MixTarget("player", "first", () => tab1,
            v => { order.Add("gain"); tab1 = tab1 with { Gain = v }; },
            m => { order.Add("mute"); tab1 = tab1 with { Muted = m }; });
        var b = new MixTarget("player", "second", () => tab2, v => tab2 = tab2 with { Gain = v }, m => tab2 = tab2 with { Muted = m });
        var c = new MixTarget("other", "third", () => other, v => other = other with { Gain = v }, m => other = other with { Muted = m });
        var edits = new Dictionary<string, MixEdit> { ["player"] = new(80, true) };
        assert(engine.Apply("Quiet", [a,b,c], edits) == 1 && tab1 == tab2 && other == new ChannelState(.75f, false),
            "Grouped sessions change together and unrelated apps are untouched");
        assert(order.SequenceEqual(["mute","gain"]) && settings.For("player").Volume == 80, "Mute precedes a gain change");
        assert(engine.Apply("Again", [a,b], edits) == 0 && engine.CanUndo && engine.Caption == "Quiet", "A no-op preserves Undo");
        order.Clear();
        assert(engine.Undo([b,a]) == 1 && !engine.CanUndo && tab1 == new ChannelState(.314f, false) && tab2 == new ChannelState(.61f, true),
            "Undo restores different underlying session levels by identity, including sub-percent precision");
        assert(order.SequenceEqual(["gain","mute"]) && settings.For("player").Volume == 49 && settings.For("player").Muted == null,
            "Undo lowers gain before unmuting and restores remembered settings");
        engine.Apply("Quiet", [a,b], edits);
        tab1 = tab1 with { Gain = .23f };
        assert(engine.Undo([a]) == 1 && engine.Missed == 1 && tab1 == new ChannelState(.23f, false), "External edits survive Undo and a disconnected tab is skipped");
        engine.Apply("Quiet", [a], edits);
        engine.MarkChanged("player", true);
        engine.Undo([a]);
        assert(tab1 == new ChannelState(.80f, false), "Explicit later edits win even at exactly the recalled gain");
        var broken = a with { SetGain = _ => throw new InvalidOperationException() };
        edits["player"] = new(30, true);
        assert(engine.Apply("Bad", [broken], edits) == 0 && engine.Missed == 1 && !tab1.Muted && !engine.CanUndo,
            "A partial session failure rolls back mute and reports a skipped session");
        var valid = new AppLevel("music", "Music", 46, false);
        var normalized = SavedMix.Normalize([null!, new(" Desk ", [null!, valid, valid with { Key="MUSIC" },
            valid with { Key="process-10" }, valid with { Key="other", Volume=1000 }]), new("desk", [valid]),
            new("Second", [valid]), new("Third", [valid]), new("Fourth", [valid])]);
        assert(normalized.Count == 3 && normalized[0].Name == "Desk" && normalized[0].Apps.Count == 1 &&
            normalized[1].Name == "Second", "Corrupt entries, duplicates, transient processes and extra slots are excluded");
    }

    private static void CheckFadeAndRules(Action<bool, string> assert)
    {
        var settings = new Preferences();
        var engine = new MixEngine(settings);
        ChannelState music = new(.85f, true), game = new(.8f, false);
        var writes = new List<string>();
        var a = new MixTarget("music", "one", () => music,
            v => { writes.Add("gain"); music = music with { Gain = v }; },
            m => { writes.Add("mute"); music = music with { Muted = m }; });
        var b = new MixTarget("game", "two", () => game, v => game = game with { Gain = v }, m => game = game with { Muted = m });
        var edits = new Dictionary<string, MixEdit> { ["music"] = new(60, false), ["game"] = new(90, true) };
        engine.Prepare("Music", [a,b], edits);
        engine.Advance(0);
        assert(music == new ChannelState(0, false) && writes.SequenceEqual(["gain", "mute"]), "Fading in silences an initially muted channel before unmuting it");
        engine.Advance(.5);
        assert(music == new ChannelState(.30f, false) && game == new ChannelState(.40f, false) && !engine.CanUndo &&
            settings.For("music").Volume == null, "A fade changes audible levels gradually without persisting intermediate settings");
        assert(engine.Advance(1) == 2 && music == new ChannelState(.60f, false) && game == new ChannelState(.90f, true),
            "A fade finishes with exact target gains, including a muted channel");
        assert(engine.Undo([b,a]) == 2 && game == new ChannelState(.8f, false) && music == new ChannelState(.85f, true),
            "A complete fade is one reversible operation");
        engine.Prepare("Music", [a,b], edits);
        engine.Advance(.3);
        game = game with { Gain = .43f };
        engine.Advance(.6);
        assert(engine.Advance(1) == 1 && engine.Missed == 1 && game == new ChannelState(.43f, false),
            "An outside volume edit takes priority over the remaining fade");
        engine.Undo([a,b]);
        var rules = new MixRules();
        var musicMix = new SavedMix("Music", [new("music", "Music", 60, false)]) { TriggerKey = "music" };
        var gameMix = new SavedMix("Play", [new("game", "Game", 90, false)]) { TriggerKey = "game" };
        SavedMix? Scan(string[] keys, string device = "one", bool complete = true) =>
            rules.Observe([musicMix, gameMix], keys, device, complete);
        assert(Scan(["music"]) == null && Scan(["music","music"]) == null, "Startup and extra tabs do not trigger automatic mixes");
        assert(Scan(["music","game"]) == gameMix && Scan(["music","game"]) == null, "An app joining triggers its mix exactly once");
        assert(Scan(["music"]) == null && Scan(["music","game"]) == null, "A one-scan dropout does not retrigger a rule");
        assert(Scan([]) == null && Scan([]) == null && Scan(["game","MUSIC"]) == musicMix, "After two absent scans, simultaneous connections use saved slot order");
        assert(Scan([], complete:false) == null && Scan(["game"]) == null && Scan(["music"], "two") == null,
            "Session access recovery and output changes establish a fresh baseline");
        var clean = SavedMix.Normalize([musicMix, musicMix with { Name = "Duplicate" }, gameMix with { TriggerKey = "missing" }]);
        assert(clean[0].TriggerKey == "music" && clean.Skip(1).All(m => m.TriggerKey == null), "Invalid and duplicate automatic rules are dropped without losing saved levels");

        // Case-insensitive keys & case-sensitive caller dictionary + no-op Prepare short-circuit
        ChannelState mixed = new(.25f, false);
        var mixedTarget = new MixTarget("Spotify", "inst-1", () => mixed, v => mixed = mixed with { Gain = v }, m => mixed = mixed with { Muted = m });
        var sensitiveEdits = new Dictionary<string, MixEdit> { ["spotify"] = new(64, true) };
        assert(engine.Prepare("CaseTest", [mixedTarget], sensitiveEdits) == 1 && engine.HasPending, "Prepare matches keys case-insensitively even with a case-sensitive edit map");
        assert(engine.Advance(1) == 1 && !engine.HasPending && mixed == new ChannelState(.64f, true), "Case-insensitive mix applies cleanly");
        assert(engine.Prepare("NoOpFade", [mixedTarget], sensitiveEdits) == 0 && !engine.HasPending, "No-op Prepare returns 0 and avoids stalling a fade timer");
        var upperTarget = mixedTarget with { Key = "SPOTIFY" };
        assert(engine.Undo([upperTarget]) == 1 && mixed == new ChannelState(.25f, false), "Undo matches channel keys case-insensitively");
        assert(engine.Redo([upperTarget]) == 1 && mixed == new ChannelState(.64f, true), "Redo matches channel keys case-insensitively");
    }

    private static void CheckMixWindows(MainWindow window, Preferences settings, string output, Action<bool, string> assert)
    {
        MixWindow Open(SavedMix? existing)
        {
            var dialog = new MixWindow(existing, SavedMix.Capture("Mix 3", window.Rows), settings.Mixes, window.CommitMix, true, window.Rows)
                { Owner = window };
            dialog.Show();
            Pump();
            return dialog;
        }

        assert(window.MainScroll.ScrollableHeight < 1, "Six apps and Undo fit without scrolling at 1280 x 860");
        var player = window.Rows.Single(r => r.Key == "spotify");
        var before = SavedMix.Capture("Before", window.Rows);
        var device = window.DeviceSelector.SelectedItem;
        var master = window.MasterSlider.Value;
        var review = Open(settings.Mixes[1]);
        Capture(review, output, "mix-review.png");
        assert(!player.Muted && player.Volume == 60 && review.Commit.IsEnabled, "Opening a mix has no audio effect");
        Click(review.Commit);
        assert(window.UndoMixButton.IsEnabled && player.Volume == 78 && window.Rows.Single(r => r.Key == "steam").Muted &&
            window.MasterSlider.Value == master && window.DeviceSelector.SelectedItem == device, "Applying a mix leaves master volume and output alone");
        Click(window.UndoMixButton);
        assert(!window.UndoMixButton.IsEnabled && before.Apps.SequenceEqual(SavedMix.Capture("Now", window.Rows).Apps), "Undo returns every app to its previous state");
        Click(window.RedoMixButton);
        assert(window.UndoMixButton.IsEnabled && !window.RedoMixButton.IsEnabled && player.Volume == 78, "Redo reapplies the mix from the toolbar");
        Click(window.UndoMixButton);
        var fade = Open(settings.Mixes[1]);
        Click(fade.Fade);
        var deadline = Environment.TickCount64 + 3000;
        while (!window.UndoMixButton.IsEnabled && Environment.TickCount64 < deadline) { Thread.Sleep(20); Pump(); }
        assert(window.UndoMixButton.IsEnabled && player.Volume == 78 && window.MasterSlider.Value == master,
            "The timed fade completes in the WPF mixer and preserves the output");
        Click(window.UndoMixButton);
        assert(before.Apps.SequenceEqual(SavedMix.Capture("After fade", window.Rows).Apps), "Undo restores a faded mix");
        var rule = Open(settings.Mixes[1]);
        rule.TriggerApp.SelectedValue = "spotify";
        Pump();
        assert(rule.SaveRule.IsEnabled && settings.Mixes[1].TriggerKey == null, "Selecting an app alone cannot arm a rule");
        Click(rule.SaveRule);
        assert(settings.Mixes[1].TriggerKey == "spotify" && player.Volume == 60, "Saving a rule never changes the current audio");
        var conflict = Open(settings.Mixes[0]);
        conflict.TriggerApp.SelectedValue = "spotify";
        Pump();
        assert(!conflict.SaveRule.IsEnabled && conflict.AutoHelp.Text.Contains("Music"), "A duplicate rule is blocked with an explanation");
        conflict.Close();
        rule = Open(settings.Mixes[1]);
        rule.TriggerApp.SelectedValue = "";
        Click(rule.SaveRule);
        assert(settings.Mixes[1].TriggerKey == null, "An existing rule can be disabled without removing the mix");
        window.SearchBox.Text = "Discord";
        Pump();
        var card = (ContentPresenter)window.AppList.ItemContainerGenerator.ContainerFromIndex(0);
        Click(Descendants<Button>(card).First(b => b.DataContext is AppRow && System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Quick settings")));
        assert(window.QuickSetPopup.IsOpen && window.QuickSetHeading.Text == "Discord", "Quick settings identify the selected app");
        Click(window.MuteOthers);
        assert(!window.QuickSetPopup.IsOpen && window.Rows.All(r => r.Muted == (r.Key != "discord")), "Mute others includes filtered apps without changing the chosen channel");
        Click(window.UndoMixButton);
        assert(before.Apps.SequenceEqual(SavedMix.Capture("Now", window.Rows).Apps), "Undo restores the original mute pattern including previously muted channels");
        var create = Open(null);
        create.MixName.Text = " music ";
        assert(!create.Commit.IsEnabled && create.Feedback.Text.Length > 0, "Mix names are unique regardless of case and whitespace");
        create.MixName.Text = "Focus";
        Capture(create, output, "mix-save.png");
        Click(create.Commit);
        assert(settings.Mixes.Count == 3 && settings.Mixes[2].Apps.Count == 6 && !window.NewMixButton.IsVisible,
            "Saving while filtered includes all apps and respects the three-mix limit");
        window.SearchBox.Clear();
        Click(window.AllToMax);
        player.Volume = 35;
        Click(window.UndoMixButton);
        assert(player.Volume == 35 && window.Rows.First(r => r.Key == "discord").Volume == 23, "All-app Undo protects later fader edits");
        var replace = Open(settings.Mixes[2]);
        Click(replace.Replace);
        assert(replace.IsVisible && settings.Mixes[2].Apps.Single(a => a.Key == "spotify").Volume == 60, "Replace requires explicit confirmation");
        Click(replace.Commit);
        assert(settings.Mixes[2].Apps.Single(a => a.Key == "spotify").Volume == 35, "Replace updates the chosen slot");
        var delete = Open(settings.Mixes[2]);
        Click(delete.Remove);
        assert(delete.IsVisible && settings.Mixes.Count == 3, "Delete requires explicit confirmation");
        Click(delete.Commit);
        assert(settings.Mixes.Count == 2 && window.NewMixButton.IsVisible && player.Volume == 35, "Deleting a saved mix frees a slot and leaves audio alone");
        player.Volume = 60;
        var transient = new AppRow { Key = "process-45", Name = "Temporary" };
        assert(!SavedMix.CanSave(transient), "Process-only identities never enter a mix");
        var offline = Open(new SavedMix("Offline", [new("closed", "Closed", 40, false)]));
        assert(!offline.Commit.IsEnabled, "A mix with no connected apps cannot be applied");
        offline.Close();

        var demo = new MainWindow(new Preferences { Appearance = ThemeService.Current.Copy() }, demo: true) { Owner = window };
        demo.Show(); Pump();
        assert(demo.DemoFlag.IsVisible && !demo.Remember.IsVisible && demo.Rows.Count == 6 && demo.MixButtons.Children.Count == 2, "Demo loads six sample channels, two mixes and a visible no-audio notice");
        Capture(demo, output, "demo-mixer.png");
        CheckOutputView(demo, output, assert);
        Click(demo.AllToMax);
        assert(demo.Rows.All(r => r.Volume == 100) && window.Rows.Any(r => r.Volume != 100), "Demo faders are isolated from the owner");
        Click(demo.UndoMixButton);
        demo.Width = 640; demo.Height = 600; Pump();
        Capture(demo, output, "demo-narrow.png");
        Click(demo.DemoButton);
        assert(!demo.IsVisible, "Exit demo returns to the owner");
    }
}
