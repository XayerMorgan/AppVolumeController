using System.Windows;
using System.Windows.Controls;
using AppVolumeController.Models;
using AppVolumeController.Services;

namespace AppVolumeController.Controls;

internal sealed record OutputChannel(OutputDeviceInfo Device, AppRow Level, bool CanAdjust);

public partial class OutputDeck : UserControl
{
    internal event Action<OutputDeviceInfo>? TestRequested;
    internal event Action<OutputDeviceInfo>? DefaultRequested;

    public OutputDeck()
    {
        Resources["OutputColumns"] = 1;
        InitializeComponent();
        SizeChanged += (_, _) => UpdateColumns();
    }

    internal void UpdateColumns()
    {
        var scale = ThemeService.Current.TextScale;
        int columns = Math.Clamp((int)(ActualWidth / (363 * scale)), 1, 3);
        if (!Equals(Resources["OutputColumns"], columns)) Resources["OutputColumns"] = columns;
    }

    private void TestClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: OutputChannel channel }) TestRequested?.Invoke(channel.Device);
    }

    private void DefaultClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: OutputChannel channel }) DefaultRequested?.Invoke(channel.Device);
    }
}
