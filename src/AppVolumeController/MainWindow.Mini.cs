using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController;

public partial class MainWindow
{
    private bool miniMode, pinMini = true, changingShortcut;
    private Rect fullBounds, miniBounds = Rect.Empty;
    private WindowState fullState;
    private MiniHotkey? hotkey;

    private void InitializeMini()
    {
        MiniTitle.Text = demo ? "Mini  /  Demo" : "Mini mixer";
        MiniList.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsAppsListFocused()) Sort();
        }));
        MiniShortcut.ItemsSource = MiniHotkey.Choices.Keys;
        MiniShortcut.SelectedIndex = 0;
        if (preview)
        {
            MiniShortcut.IsEnabled = false;
            if (demo) ShortcutBar.Visibility = Visibility.Collapsed;
            return;
        }
        SourceInitialized += (_, _) =>
        {
            hotkey = new MiniHotkey(this, ToggleMiniFromShortcut);
            if (preferences.MiniShortcut is { Length: > 0 } desired && desired != "Off" && MiniHotkey.Choices.ContainsKey(desired))
            {
                if (hotkey.TrySet(desired)) SelectShortcut(desired);
                else SetStatus($"Shortcut {desired} is unavailable. Choose another in Mini.", true);
            }
        };
    }

    private void SelectShortcut(string name)
    {
        changingShortcut = true;
        try { MiniShortcut.SelectedItem = name; }
        finally { changingShortcut = false; }
    }

    private void ShortcutChanged(object sender, SelectionChangedEventArgs e)
    {
        if (changingShortcut || hotkey == null || MiniShortcut.SelectedItem is not string value) return;
        if (!hotkey.TrySet(value))
        {
            SelectShortcut(hotkey.Active);
            SetStatus($"{value} is unavailable. Choose another shortcut.", true);
            return;
        }
        preferences.MiniShortcut = value;
        SetStatus(value == "Off" ? "Global shortcut turned off." : $"{value} shows or minimizes Mini.", true);
        Save();
    }

    private void ToggleMiniFromShortcut()
    {
        if (!IsLoaded || !IsEnabled || modalOpen || Mouse.Captured != null || OwnedWindows.Cast<Window>().Any(w => w.IsVisible)) return;
        if (miniMode && WindowState != WindowState.Minimized && (IsActive || Topmost))
        {
            WindowState = WindowState.Minimized;
            return;
        }
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        SetMini(true);
        Activate();
    }

    private void PinMiniClick(object sender, RoutedEventArgs e)
    {
        pinMini = !pinMini;
        ApplyPin();
    }

    private void ApplyPin()
    {
        Topmost = miniMode && pinMini;
        PinGlyph.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, pinMini ? "AccentBrush" : "Text2Brush");
        PinGlyph.RenderTransformOrigin = new Point(.5, .5);
        PinGlyph.RenderTransform = new RotateTransform(pinMini ? 0 : 38);
        PinMini.ToolTip = pinMini ? "Unpin from top" : "Keep on top";
        AutomationProperties.SetName(PinMini, (string)PinMini.ToolTip);
    }

    private void MiniClick(object sender, RoutedEventArgs e) => SetMini(!miniMode);

    private void SetMini(bool enabled)
    {
        if (enabled == miniMode) return;
        QuickSetPopup.IsOpen = MixPopup.IsOpen = false;
        if (enabled)
        {
            fullState = WindowState;
            fullBounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            WindowState = WindowState.Normal;
            miniMode = true;
            TitleBar.Visibility = MainScroll.Visibility = MainFooter.Visibility = Visibility.Collapsed;
            FullGraphSlot.Content = null;
            MiniGraphSlot.Content = History;
            MiniPanel.Visibility = Visibility.Visible;
            MiniList.ItemsSource = VisibleRows;
            // A search field hidden in the full layout should never hide channels in Mini.
            SearchBox.Clear();
            MiniAll.IsChecked = FilterAll.IsChecked == true;
            MiniStars.IsChecked = FavoritesOnly.IsChecked == true;
            MiniPlaying.IsChecked = FilterPlaying.IsChecked == true;
            MiniRecent.IsChecked = FilterRecent.IsChecked == true;
            UpdateMiniSize();
            Width = miniBounds.IsEmpty ? Math.Max(MinWidth, 390) : Math.Max(MinWidth, miniBounds.Width);
            Height = miniBounds.IsEmpty ? Math.Min(700, SystemParameters.WorkArea.Height - 16) : miniBounds.Height;
            Left = miniBounds.IsEmpty ? fullBounds.Right - Width : miniBounds.Left;
            Top = miniBounds.IsEmpty ? fullBounds.Top + Math.Max(0, (fullBounds.Height - Height) / 2) : miniBounds.Top;
            ApplyPin();
            ExpandMini.Focus();
            SetStatus(demo ? "Demo only. No live audio or saved changes." : "Ctrl+M returns to the full mixer.");
        }
        else
        {
            miniBounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
            WindowState = WindowState.Normal;
            miniMode = false;
            ApplyPin();
            MiniPanel.Visibility = Visibility.Collapsed;
            MiniList.ItemsSource = null;
            MiniMixItems.Children.Clear();
            MiniGraphSlot.Content = null;
            FullGraphSlot.Content = History;
            TitleBar.Visibility = MainScroll.Visibility = MainFooter.Visibility = Visibility.Visible;
            MinWidth = 640;
            MinHeight = 500;
            Width = fullBounds.Width;
            Height = fullBounds.Height;
            Left = fullBounds.Left;
            Top = fullBounds.Top;
            WindowState = fullState;
            UpdateResponsiveLayout();
            MiniButton.Focus();
            SetStatus(demo ? "Demo only. No live audio or saved changes." : "Ctrl+M opens the Mini mixer.");
        }
    }

    private void UpdateMiniSize()
    {
        double scale = ThemeService.Current.TextScale;
        MiniMixLabel.Visibility = ActualWidth < 374 * scale ? Visibility.Collapsed : Visibility.Visible;
        MinWidth = 342 + 172 * (scale - 1);
        MinHeight = 386 + 112 * (scale - 1);
        History.Visibility = Visibility.Visible;
        History.Height = ActualHeight >= 510 ? 44 : 22;
    }

    private void MiniFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender == MiniStars) FavoritesOnly.IsChecked = true;
        else if (sender == MiniRecent) FilterRecent.IsChecked = true;
        else if (sender == MiniPlaying) FilterPlaying.IsChecked = true;
        else FilterAll.IsChecked = true;
        RefreshFilter();
        MiniScroll.ScrollToTop();
    }

    private void MiniMixClick(object sender, RoutedEventArgs e)
    {
        MiniMixItems.Children.Clear();
        void Add(string label, SavedMix? mix, bool enabled)
        {
            var button = new Button
            {
                Content = label, Style = (Style)FindResource("GhostButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left, IsEnabled = enabled
            };
            button.Click += (_, _) =>
            {
                MixPopup.IsOpen = false;
                MiniMixButton.Focus();
                OpenMix(mix);
            };
            MiniMixItems.Children.Add(button);
        }
        foreach (var mix in preferences.Mixes) Add(mix.Name, mix, true);
        if (preferences.Mixes.Count < SavedMix.MaxMixes)
            Add("＋  Save mix", null, Rows.Any(SavedMix.CanSave));
        MixPopup.IsOpen = true;
        MiniMixItems.Children.OfType<Button>().FirstOrDefault(b => b.IsEnabled)?.Focus();
    }

    private void MixPopupKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        MixPopup.IsOpen = false;
        MiniMixButton.Focus();
    }

    private void WindowsMixerClick(object sender, RoutedEventArgs e)
    {
        if (preview) return;
        try { Process.Start(new ProcessStartInfo("ms-settings:apps-volume") { UseShellExecute = true }); }
        catch { SetStatus("Open Sound in Windows Settings to adjust app volumes.", true); }
    }
}
