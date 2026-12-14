using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace AppVolumeController.Services;

/// <summary>
/// Applies Windows 11 22H2+ DWM Mica backdrop and immersive dark mode with safe fallback
/// to solid Surface0 on Windows 10, High Contrast, or Solid preference.
/// </summary>
public static class BackdropService
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMSBT_NONE = 1;
    private const int DWMSBT_MAINWINDOW = 2; // Mica

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static bool IsMicaSupported =>
        Environment.OSVersion.Version.Major >= 10 && Environment.OSVersion.Version.Build >= 22621;

    public static bool Apply(Window window, bool dark, bool requestMica, bool previewMode = false)
    {
        try
        {
            var helper = new WindowInteropHelper(window);
            if (helper.Handle == IntPtr.Zero) return false;

            int darkVal = dark ? 1 : 0;
            DwmSetWindowAttribute(helper.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));

            bool useMica = requestMica && !previewMode && !ThemeService.UsesHighContrast && IsMicaSupported;
            int backdropType = useMica ? DWMSBT_MAINWINDOW : DWMSBT_NONE;
            bool ok = false;

            if (IsMicaSupported)
            {
                ok = DwmSetWindowAttribute(helper.Handle, DWMWA_SYSTEMBACKDROP_TYPE, ref backdropType, sizeof(int)) == 0 && useMica;
            }

            if (ok)
            {
                window.Background = Brushes.Transparent;
                if (HwndSource.FromHwnd(helper.Handle)?.CompositionTarget is HwndTarget target)
                    target.BackgroundColor = Colors.Transparent;
                return true;
            }

            window.SetResourceReference(Window.BackgroundProperty, "Surface0Brush");
            if (HwndSource.FromHwnd(helper.Handle)?.CompositionTarget is HwndTarget solidTarget)
                solidTarget.BackgroundColor = ThemeService.CurrentPalette.Surface0;
            return false;
        }
        catch
        {
            window.SetResourceReference(Window.BackgroundProperty, "Surface0Brush");
            return false;
        }
    }
}
