using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AppVolumeController.Services;

namespace AudioCheck;

internal static class Program
{
    private static readonly string Log = Path.Combine(AppContext.BaseDirectory, "AudioCheck.log");

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--silent-source"])
        {
            try { return LiveCheck.RunSource(); }
            catch { return 1; }
        }
        using var instance = new Mutex(true, @"Local\AppVolumeController.AudioCheck", out bool first);
        if (!first) return 1;
        if (args is ["--quiet"]) return Task.Run(() => Check(_ => { })).GetAwaiter().GetResult();
        if (args.Length != 0) return 1;

        var app = new Application();
        var title = new TextBlock { Text = "Checking app volume", FontSize = 23, FontWeight = FontWeights.SemiBold };
        var details = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 16) };
        var footer = new TextBlock { Text = "Only the silent test app will change.", TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel { Margin = new Thickness(24) };
        panel.Children.Add(title);
        panel.Children.Add(details);
        panel.Children.Add(footer);
        var window = new Window
        {
            Title = "App Volume Controller | Audio check",
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.CanMinimize, SizeToContent = SizeToContent.Height,
            Width = 490, FontSize = 15, Content = panel, ShowActivated = false,
            Background = SystemColors.WindowBrush, Foreground = SystemColors.WindowTextBrush
        };
        int? result = null;
        window.Closing += (_, e) => e.Cancel = result == null;
        window.Loaded += async (_, _) =>
        {
            result = await Task.Run(() => Check(line => window.Dispatcher.Invoke(() =>
                details.Text += line + Environment.NewLine)));
            title.Text = result switch { 0 => "Audio check passed", 2 => "App lists unavailable", _ => "Audio check failed" };
            if (!SystemParameters.HighContrast)
                title.Foreground = result == 0 ? Brushes.DarkGreen : Brushes.Maroon;
            footer.Text = "Closing automatically. Check AudioCheck.log beside the test app for details.";
            await Task.Delay(6000);
            window.Close();
        };
        app.Run(window);
        return result ?? 1;
    }

    private static int Check(Action<string> display)
    {
        try
        {
            using var log = new StreamWriter(Log, append: false) { AutoFlush = true };
            var version = FileVersionInfo.GetVersionInfo(typeof(AudioService).Assembly.Location).ProductVersion;
            log.WriteLine($"{DateTimeOffset.Now:O}   App Volume Controller {version}");
            void Report(string line) { log.WriteLine(line); display(line); }
            int result;
            try
            {
                result = LiveCheck.Run(Report);
                if (result == 0)
                {
                    result = AppVolumeController.SelfTest.Run();
                    Report(result == 0 ? "The mixer's own audio and rescan checks passed."
                        : "The mixer's self-test failed. See self-test.log for details.");
                }
            }
            catch (Exception ex) { Report($"{ex.Message} (0x{ex.HResult:X8})"); result = 1; }
            log.WriteLine(result switch { 0 => "PASS", 2 => "BLOCKED", _ => "FAIL" });
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            display("Cannot write the result. Run the check from a writable folder.");
            return 1;
        }
    }
}
