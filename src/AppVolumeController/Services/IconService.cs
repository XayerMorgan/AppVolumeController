using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AppVolumeController.Services;

/// <summary>
/// Loads high-resolution (48-64px+) application icons via IShellItemImageFactory
/// (falling back to ExtractAssociatedIcon) and extracts a contrast-safe app tint.
/// </summary>
public static class IconService
{
    private const int MaxCacheEntries = 256;
    private static readonly Dictionary<string, (ImageSource? Icon, Color? RawTint)> cache =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> KnownAppTints = new(StringComparer.OrdinalIgnoreCase)
    {
        ["discord"] = "#5865F2",
        ["chrome"] = "#FBBC04",
        ["msedge"] = "#38BDF8",
        ["firefox"] = "#FF7139",
        ["spotify"] = "#1DB954",
        ["steam"] = "#4EA1F3",
        ["obs64"] = "#9B7BFF",
        ["obs32"] = "#9B7BFF",
        ["vlc"] = "#FF8800",
        ["teams"] = "#7B83EB",
        ["ms-teams"] = "#7B83EB",
        ["blackdesert64"] = "#E85D3F",
        ["blackdesert"] = "#E85D3F",
        ["nwn2main"] = "#E85D3F",
        ["game"] = "#E85D3F",
        ["browser"] = "#FBBC04",
        ["system"] = "#8E9AAF"
    };

    public static (ImageSource? Icon, Color? RawTint) GetIconAndTint(string? executablePath, string appKey)
    {
        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            if (cache.TryGetValue(executablePath, out var cached))
                return (cached.Icon, cached.RawTint ?? GetFallbackTint(appKey));

            BitmapSource? icon = TryLoadShellIcon(executablePath, 64) ?? TryLoadAssociatedIcon(executablePath);
            Color? rawTint = icon != null ? ExtractDominantTint(icon) : null;
            if (cache.Count >= MaxCacheEntries) cache.Clear();
            cache[executablePath] = (icon, rawTint);
            return (icon, rawTint ?? GetFallbackTint(appKey));
        }

        return (null, GetFallbackTint(appKey));
    }

    public static (Brush Tint, Brush Glow, Brush Wash) CreateTintBrushes(Color? rawTint)
    {
        bool hc = ThemeService.UsesHighContrast;
        var palette = ThemeService.CurrentPalette;
        if (hc)
        {
            var accent = new SolidColorBrush(palette.Accent);
            accent.Freeze();
            var clear = Brushes.Transparent;
            return (accent, clear, clear);
        }

        Color baseColor = rawTint.HasValue
            ? ThemeService.ClampTintForSurface(rawTint.Value, ThemeService.IsCurrentThemeDark ? palette.Surface3 : palette.Surface1, ThemeService.IsCurrentThemeDark)
            : palette.Accent;

        var tint = new SolidColorBrush(baseColor);
        tint.Freeze();

        var glow = new SolidColorBrush(Color.FromArgb(68, baseColor.R, baseColor.G, baseColor.B));
        glow.Freeze();

        var wash = new LinearGradientBrush(
            Color.FromArgb(49, baseColor.R, baseColor.G, baseColor.B),
            Color.FromArgb(0, baseColor.R, baseColor.G, baseColor.B),
            new Point(0.5, 0),
            new Point(0.5, 1));
        wash.Freeze();

        return (tint, glow, wash);
    }

    private static Color? GetFallbackTint(string appKey)
    {
        if (string.IsNullOrWhiteSpace(appKey)) return null;
        if (KnownAppTints.TryGetValue(appKey, out var hex) && ThemeService.TryParseHex(hex, out var color))
            return color;
        return null;
    }

    private static BitmapSource? TryLoadShellIcon(string path, int size)
    {
        IntPtr hBitmap = IntPtr.Zero;
        IShellItemImageFactory? factory = null;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
            if (hr != 0 || factory == null) return null;

            hr = factory.GetImage(new SIZE(size, size), SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, out hBitmap);
            if (hr != 0 || hBitmap == IntPtr.Zero) return null;

            var bmp = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
        finally
        {
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            if (factory != null) Marshal.ReleaseComObject(factory);
        }
    }

    private static BitmapSource? TryLoadAssociatedIcon(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon == null) return null;
            var image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch { return null; }
    }

    private static Color? ExtractDominantTint(BitmapSource source)
    {
        try
        {
            var formatted = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

            int w = formatted.PixelWidth;
            int h = formatted.PixelHeight;
            if (w <= 0 || h <= 0) return null;

            byte[] pixels = new byte[w * h * 4];
            formatted.CopyPixels(pixels, w * 4, 0);

            double sumR = 0, sumG = 0, sumB = 0;
            double weightSum = 0;
            int step = Math.Max(1, (w * h) / 1024);

            for (int i = 0; i < w * h; i += step)
            {
                int idx = i * 4;
                byte b = pixels[idx];
                byte g = pixels[idx + 1];
                byte r = pixels[idx + 2];
                byte a = pixels[idx + 3];
                if (a <= 200) continue;

                double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
                double max = Math.Max(rf, Math.Max(gf, bf));
                double min = Math.Min(rf, Math.Min(gf, bf));
                double delta = max - min;
                double sat = max <= 0.001 ? 0 : delta / max;

                if (sat > 0.35 && max > 0.22)
                {
                    double weight = sat * max;
                    sumR += r * weight;
                    sumG += g * weight;
                    sumB += b * weight;
                    weightSum += weight;
                }
            }

            if (weightSum < 2.0) return null;
            return Color.FromRgb(
                (byte)Math.Clamp(Math.Round(sumR / weightSum), 0, 255),
                (byte)Math.Clamp(Math.Round(sumG / weightSum), 0, 255),
                (byte)Math.Clamp(Math.Round(sumB / weightSum), 0, 255));
        }
        catch { return null; }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        ref Guid riid,
        out IShellItemImageFactory ppv);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
        public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; }
    }

    [Flags]
    private enum SIIGBF
    {
        SIIGBF_RESIZETOFIT = 0x00,
        SIIGBF_BIGGERSIZEOK = 0x01,
        SIIGBF_ICONONLY = 0x04
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
    }
}
