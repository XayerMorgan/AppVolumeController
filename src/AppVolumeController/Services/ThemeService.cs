using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using AppVolumeController.Models;

namespace AppVolumeController.Services;

public sealed record ThemePalette(Color Background, Color Surface, Color Raised, Color Hover,
    Color Text, Color Secondary, Color Border, Color Accent, Color AccentText);

public static class ThemeService
{
    public static AppearancePreference Current { get; private set; } = new();
    public static event Action? Changed;
    public static bool UsesHighContrast => SystemParameters.HighContrast || Current.Theme == "High contrast";

    public static void Initialize(AppearancePreference preference)
    {
        Apply(preference);
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
    }

    public static void Shutdown() => SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;

    private static void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        var dispatcher = Application.Current.Dispatcher;
        if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(new Action(() => Apply(Current)));
    }

    public static void Apply(AppearancePreference preference)
    {
        Current = preference.Copy();
        Current.Normalize();
        bool sysDark = SystemUsesDarkTheme();
        bool sysHc = SystemParameters.HighContrast;
        var palette = CreatePalette(Current, sysDark, sysHc);
        var resources = Application.Current.Resources;

        void SetBrush(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }

        SetBrush("WindowBrush", palette.Background);
        SetBrush("SurfaceBrush", palette.Surface);
        SetBrush("RaisedBrush", palette.Raised);
        SetBrush("HoverBrush", palette.Hover);
        SetBrush("TextBrush", palette.Text);
        SetBrush("SecondaryBrush", palette.Secondary);
        SetBrush("BorderBrush", palette.Border);
        SetBrush("AccentBrush", palette.Accent);
        SetBrush("AccentTextBrush", palette.AccentText);

        bool hc = sysHc || Current.Theme == "High contrast";
        SetBrush("AccentGlowBrush", Color.FromArgb(hc ? (byte)0 : (byte)44, palette.Accent.R, palette.Accent.G, palette.Accent.B));
        SetBrush("AccentSoftBrush", Color.FromArgb(hc ? (byte)0 : (byte)24, palette.Accent.R, palette.Accent.G, palette.Accent.B));

        if (hc)
        {
            SetBrush("AccentGradientBrush", palette.Accent);
            SetBrush("MeterGradientBrush", palette.Accent);
            SetBrush("CardGradientBrush", palette.Surface);
        }
        else
        {
            var accentEnd = ShiftColor(palette.Accent, IsDarkTheme(Current.Theme, sysDark) ? 28 : -22);
            var accentGrad = new LinearGradientBrush(palette.Accent, accentEnd, new Point(0, 0.5), new Point(1, 0.5));
            accentGrad.Freeze();
            resources["AccentGradientBrush"] = accentGrad;

            var meterMid = Blend(palette.Accent, Hex("#38BDF8"), 0.35);
            var meterPeak = Blend(palette.Accent, Hex("#F59E0B"), 0.55);
            var meterGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            meterGrad.GradientStops.Add(new GradientStop(palette.Accent, 0.0));
            meterGrad.GradientStops.Add(new GradientStop(meterMid, 0.65));
            meterGrad.GradientStops.Add(new GradientStop(meterPeak, 1.0));
            meterGrad.Freeze();
            resources["MeterGradientBrush"] = meterGrad;

            var cardBottom = Blend(palette.Surface, palette.Raised, 0.28);
            var cardGrad = new LinearGradientBrush(palette.Surface, cardBottom, new Point(0, 0), new Point(0, 1));
            cardGrad.Freeze();
            resources["CardGradientBrush"] = cardGrad;
        }

        foreach (string name in AppearancePreference.PresetAccents)
        {
            var option = Current.Copy();
            option.Accent = name;
            SetBrush(name + "SwatchBrush", CreatePalette(option, sysDark, sysHc).Accent);
        }

        SetBrush("LightThemeSwatchBrush", Hex("#F2F5FA"));
        SetBrush("WarmCreamThemeSwatchBrush", Hex("#F5F1E8"));
        SetBrush("DarkThemeSwatchBrush", Hex("#172237"));
        SetBrush("SteamDeckThemeSwatchBrush", Hex("#121720"));
        SetBrush("CyberNeonThemeSwatchBrush", Hex("#231A3C"));
        SetBrush("EmeraldNightThemeSwatchBrush", Hex("#102420"));

        resources["BodySize"] = 14d * Current.TextScale;
        resources["SmallSize"] = 12d * Current.TextScale;
        resources["HeadingSize"] = 20d * Current.TextScale;
        resources["TitleSize"] = 30d * Current.TextScale;
        Changed?.Invoke();
    }

    public static bool IsDarkTheme(string theme, bool systemDark) =>
        theme is "Dark" or "Steam Deck" or "Cyber Neon" or "Emerald Night" || (theme == "System" && systemDark);

    public static ThemePalette CreatePalette(AppearancePreference preference, bool systemDark = false, bool systemHighContrast = false)
    {
        if (systemHighContrast)
            return new(SystemColors.WindowColor, SystemColors.WindowColor, SystemColors.ControlColor,
                SystemColors.ControlColor, SystemColors.WindowTextColor, SystemColors.WindowTextColor,
                SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor);
        if (preference.Theme == "High contrast")
            return new(Colors.Black, Colors.Black, Colors.Black, Colors.Black, Colors.White, Colors.White,
                Colors.White, Hex("#FFFF00"), Colors.Black);

        string resolvedTheme = preference.Theme == "System" ? (systemDark ? "Dark" : "Light") : preference.Theme;
        bool dark = IsDarkTheme(resolvedTheme, systemDark);

        var (background, surface, raised, hover, rawText, rawSecondary, rawBorder) = resolvedTheme switch
        {
            "Steam Deck" => (Hex("#0A0D12"), Hex("#121720"), Hex("#1A2230"), Hex("#222C3E"), Hex("#F3F6FC"), Hex("#B6C2D4"), Hex("#7E8FA6")),
            "Cyber Neon" => (Hex("#100B1C"), Hex("#19122B"), Hex("#231A3C"), Hex("#2D224B"), Hex("#F5F2FF"), Hex("#C4B6E2"), Hex("#8D7BB2")),
            "Emerald Night" => (Hex("#091614"), Hex("#102420"), Hex("#17332D"), Hex("#1F4039"), Hex("#EFFAF7"), Hex("#B2CFC9"), Hex("#789B94")),
            "Warm Cream" => (Hex("#F5F1E8"), Hex("#FFFDF9"), Hex("#ECE6D8"), Hex("#E2DAC8"), Hex("#241E16"), Hex("#574D3F"), Hex("#756857")),
            "Light" => (Hex("#F2F5FA"), Hex("#FFFFFF"), Hex("#E8EFF6"), Hex("#DCE7F2"), Hex("#17263B"), Hex("#4A5D73"), Hex("#63778F")),
            _ => (Hex("#0E1525"), Hex("#172237"), Hex("#203049"), Hex("#26384D"), Hex("#F1F5FB"), Hex("#B4C2D4"), Hex("#8093AC"))
        };

        var surfaces = new[] { background, surface, raised, hover };
        var text = EnsureContrast(rawText, surfaces, dark, 4.5);
        var secondary = EnsureContrast(rawSecondary, surfaces, dark, 4.5);
        var border = EnsureContrast(rawBorder, surfaces, dark, 3.05);

        var requested = preference.Accent switch
        {
            "Blue" => "#3B82F6",
            "Ice" => "#38BDF8",
            "Violet" => "#A78BFA",
            "Magenta" => "#EC4899",
            "Crimson" => "#F43F5E",
            "Orange" => "#F97316",
            "Amber" => "#F59E0B",
            "Lime" => "#84CC16",
            "Emerald" => "#10B981",
            "Custom" when TryParseHex(preference.CustomAccent, out _) => preference.CustomAccent,
            _ => "#14B8A6"
        };
        var accent = EnsureContrast(Hex(requested), surfaces, dark, 4.5);
        var accentText = Contrast(accent, Colors.Black) >= Contrast(accent, Colors.White) ? Colors.Black : Colors.White;
        return new(background, surface, raised, hover, text, secondary, border, accent, accentText);
    }

    // Adjust the requested color toward white/black, retaining its hue as far as possible.
    private static Color EnsureContrast(Color color, Color[] surfaces, bool dark, double minRatio = 4.5)
    {
        if (surfaces.All(surface => Contrast(color, surface) >= minRatio)) return color;
        var target = dark ? Colors.White : Colors.Black;
        for (int i = 1; i <= 255; i++)
        {
            double t = i / 255d;
            var candidate = Color.FromRgb((byte)Math.Round(color.R + (target.R - color.R) * t),
                (byte)Math.Round(color.G + (target.G - color.G) * t), (byte)Math.Round(color.B + (target.B - color.B) * t));
            if (surfaces.All(surface => Contrast(candidate, surface) >= minRatio)) return candidate;
        }
        return target;
    }

    private static Color ShiftColor(Color c, int delta) => Color.FromRgb(
        (byte)Math.Clamp(c.R + delta, 0, 255),
        (byte)Math.Clamp(c.G + delta, 0, 255),
        (byte)Math.Clamp(c.B + delta, 0, 255));

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    public static double Contrast(Color a, Color b)
    {
        static double Luminance(Color c)
        {
            static double Linear(byte value) { double v = value / 255d; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
            return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        }
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }

    public static bool TryParseHex(string? value, out Color color)
    {
        color = default;
        if (value is null || value.Length != 7 || value[0] != '#' ||
            !uint.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb)) return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    private static Color Hex(string value) { TryParseHex(value, out var color); return color; }
    private static bool SystemUsesDarkTheme()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int value && value == 0; }
        catch { return false; }
    }
}
