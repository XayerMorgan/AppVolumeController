using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using AppVolumeController.Models;

namespace AppVolumeController.Services;

public sealed record ThemePalette(
    Color Background,
    Color Surface,
    Color Raised,
    Color Hover,
    Color Text,
    Color Secondary,
    Color Border,
    Color Accent,
    Color AccentText,
    Color Surface0,
    Color Surface1,
    Color Surface2,
    Color Surface3,
    Color Surface4,
    Color Text3,
    Color LineStrong,
    Color Accent2,
    Color AccentDeep,
    Color OnAccent,
    Color SignalLow,
    Color SignalMid,
    Color SignalHot,
    Color Danger);

public static class ThemeService
{
    public static AppearancePreference Current { get; private set; } = new();
    public static ThemePalette CurrentPalette { get; private set; } = CreatePalette(new());
    public static event Action? Changed;
    public static bool UsesHighContrast => SystemParameters.HighContrast || Current.Theme == "High contrast";
    public static bool IsCurrentThemeDark => IsDarkTheme(Current.Theme, SystemUsesDarkTheme());

    public static void Initialize(AppearancePreference preference)
    {
        Apply(preference);
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
    }

    public static void Shutdown() => SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;

    private static void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.HasShutdownStarted)
            dispatcher.BeginInvoke(new Action(() => Apply(Current)));
    }

    public static void Apply(AppearancePreference preference)
    {
        Current = preference.Copy();
        Current.Normalize();
        bool sysDark = SystemUsesDarkTheme();
        bool sysHc = SystemParameters.HighContrast;
        var palette = CreatePalette(Current, sysDark, sysHc);
        CurrentPalette = palette;

        var resources = Application.Current.Resources;

        void SetBrush(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[key] = brush;
        }

        // Legacy semantic keys (kept 100% compatible)
        SetBrush("WindowBrush", palette.Background);
        SetBrush("SurfaceBrush", palette.Surface);
        SetBrush("RaisedBrush", palette.Raised);
        SetBrush("HoverBrush", palette.Hover);
        SetBrush("TextBrush", palette.Text);
        SetBrush("SecondaryBrush", palette.Secondary);
        SetBrush("BorderBrush", palette.Border);
        SetBrush("AccentBrush", palette.Accent);
        SetBrush("AccentTextBrush", palette.AccentText);

        // New surface & semantic token ladder
        SetBrush("Surface0Brush", palette.Surface0);
        SetBrush("Surface1Brush", palette.Surface1);
        SetBrush("Surface2Brush", palette.Surface2);
        SetBrush("Surface3Brush", palette.Surface3);
        SetBrush("Surface4Brush", palette.Surface4);
        SetBrush("CardSolidBrush", palette.Surface2);
        SetBrush("Text2Brush", palette.Secondary);
        SetBrush("Text3Brush", palette.Text3);
        SetBrush("LineStrongBrush", palette.LineStrong);
        SetBrush("Accent2Brush", palette.Accent2);
        SetBrush("AccentDeepBrush", palette.AccentDeep);
        SetBrush("OnAccentBrush", palette.OnAccent);
        SetBrush("SignalLowBrush", palette.SignalLow);
        SetBrush("SignalMidBrush", palette.SignalMid);
        SetBrush("SignalHotBrush", palette.SignalHot);
        SetBrush("DangerBrush", palette.Danger);

        bool hc = sysHc || Current.Theme == "High contrast";
        bool dark = IsDarkTheme(Current.Theme, sysDark);

        SetBrush("TileInkBrush", hc ? palette.Text : Colors.White);
        var left = hc ? palette.Text : Hex(dark ? "#40EBDA" : "#007B77");
        var right = hc ? palette.Accent : Hex(dark ? "#A18BFF" : "#5841CC");
        SetBrush("LeftBrush", left);
        SetBrush("RightBrush", right);
        SetBrush("HistoryLeftBrush", left);
        SetBrush("HistoryRightBrush", right);
        if (!hc)
        {
            var upper = new LinearGradientBrush(left, Hex(dark ? "#47BEFF" : "#0469B9"), 0);
            var lower = new LinearGradientBrush(Hex(dark ? "#539BFF" : "#245BD5"), right, 0);
            upper.Freeze();
            lower.Freeze();
            resources["HistoryLeftBrush"] = upper;
            resources["HistoryRightBrush"] = lower;
        }
        SetBrush("AccentGlowBrush", Color.FromArgb(hc ? (byte)0 : (byte)48, palette.Accent.R, palette.Accent.G, palette.Accent.B));
        SetBrush("AccentSoftBrush", Color.FromArgb(hc ? (byte)0 : (byte)26, palette.Accent.R, palette.Accent.G, palette.Accent.B));
        SetBrush("DangerSoftBrush", Color.FromArgb(hc ? (byte)0 : (byte)36, palette.Danger.R, palette.Danger.G, palette.Danger.B));
        SetBrush("SignalLowSoftBrush", Color.FromArgb(hc ? (byte)0 : (byte)36, palette.SignalLow.R, palette.SignalLow.G, palette.SignalLow.B));

        SetBrush("HairlineBrush", hc
            ? palette.Border
            : dark ? Color.FromArgb(20, 255, 255, 255) : Color.FromArgb(24, 15, 23, 42));
        SetBrush("TopHighlightBrush", hc
            ? Colors.Transparent
            : dark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(160, 255, 255, 255));
        SetBrush("TrackBgBrush", hc
            ? palette.Surface0
            : dark ? Hex("#070A0F") : Blend(palette.Surface3, palette.LineStrong, 0.25));
        SetBrush("MeterUnlitBrush", hc
            ? Color.FromRgb(40, 40, 40)
            : dark ? Blend(palette.Surface1, palette.LineStrong, 0.25) : Blend(palette.Surface3, palette.LineStrong, 0.22));
        SetBrush("FlyoutBrush", hc
            ? palette.Surface0
            : Color.FromArgb(240, palette.Surface4.R, palette.Surface4.G, palette.Surface4.B));
        SetBrush("MicaTintBrush", hc
            ? palette.Surface0
            : Color.FromArgb(204, palette.Surface0.R, palette.Surface0.G, palette.Surface0.B));

        if (hc)
        {
            SetBrush("AccentGradientBrush", palette.Accent);
            SetBrush("MeterGradientBrush", palette.Accent);
            SetBrush("CardGradientBrush", palette.Surface2);
            SetBrush("HeroNumberBrush", palette.Text);
            SetBrush("FaderCapBrush", palette.Surface0);
            resources["CardBorderThickness"] = new Thickness(1);
            resources["PanelShadowOpacity"] = 0.0;
        }
        else
        {
            var accentGrad = new LinearGradientBrush(palette.Accent2, palette.Accent, new Point(0, 0), new Point(1, 1));
            accentGrad.Freeze();
            resources["AccentGradientBrush"] = accentGrad;

            var meterGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            meterGrad.GradientStops.Add(new GradientStop(palette.SignalLow, 0.0));
            meterGrad.GradientStops.Add(new GradientStop(palette.SignalMid, 0.78));
            meterGrad.GradientStops.Add(new GradientStop(palette.SignalHot, 1.0));
            meterGrad.Freeze();
            resources["MeterGradientBrush"] = meterGrad;

            var cardGrad = new LinearGradientBrush(palette.Surface2, Blend(palette.Surface2, palette.Surface1, 0.35), new Point(0, 0), new Point(0, 1));
            cardGrad.Freeze();
            resources["CardGradientBrush"] = cardGrad;

            var heroGrad = new LinearGradientBrush(palette.Text, Blend(palette.Text, palette.Secondary, 0.25), new Point(0, 0), new Point(0, 1));
            heroGrad.Freeze();
            resources["HeroNumberBrush"] = heroGrad;

            var capGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            capGrad.GradientStops.Add(new GradientStop(dark ? Hex("#64778C") : Colors.White, 0));
            capGrad.GradientStops.Add(new GradientStop(dark ? Hex("#2D3B50") : Hex("#CEDBE9"), 0.4));
            capGrad.GradientStops.Add(new GradientStop(dark ? Hex("#121B2A") : Hex("#B8C6DA"), 0.55));
            capGrad.GradientStops.Add(new GradientStop(dark ? Hex("#425064") : Colors.White, 0.9));
            capGrad.GradientStops.Add(new GradientStop(dark ? Hex("#212B3B") : Hex("#B9C7D9"), 1));
            capGrad.Freeze();
            resources["FaderCapBrush"] = capGrad;

            resources["CardBorderThickness"] = new Thickness(1);
            resources["PanelShadowOpacity"] = dark ? 0.42 : 0.14;
        }

        // Accent swatches for AppearanceWindow
        foreach (string name in AppearancePreference.PresetAccents)
        {
            var option = Current.Copy();
            option.Accent = name;
            SetBrush(name + "SwatchBrush", CreatePalette(option, sysDark, sysHc).Accent);
        }

        SetBrush("LightThemeSwatchBrush", Hex("#F2F5FA"));
        SetBrush("WarmCreamThemeSwatchBrush", Hex("#F5F1E8"));
        SetBrush("DarkThemeSwatchBrush", Hex("#181F2C"));
        SetBrush("StudioThemeSwatchBrush", Hex("#0F131B"));
        SetBrush("SteamDeckThemeSwatchBrush", Hex("#121720"));
        SetBrush("CyberNeonThemeSwatchBrush", Hex("#231A3C"));
        SetBrush("EmeraldNightThemeSwatchBrush", Hex("#102420"));

        // Radii & Spacing tokens
        resources["RadiusChip"] = new CornerRadius(4);
        resources["RadiusButton"] = new CornerRadius(8);
        resources["RadiusCard"] = new CornerRadius(12);
        resources["RadiusPanel"] = new CornerRadius(16);
        resources["RadiusPill"] = new CornerRadius(999);

        resources["Space4"] = new Thickness(4);
        resources["Space8"] = new Thickness(8);
        resources["Space12"] = new Thickness(12);
        resources["Space16"] = new Thickness(16);
        resources["Space20"] = new Thickness(20);
        resources["Space24"] = new Thickness(24);
        resources["Space32"] = new Thickness(32);

        // Motion durations (honoring Windows "Animation effects" / ClientAreaAnimation)
        bool animate = SystemParameters.ClientAreaAnimation && !hc;
        resources["DurationFast"] = new Duration(TimeSpan.FromMilliseconds(animate ? 100 : 1));
        resources["DurationBase"] = new Duration(TimeSpan.FromMilliseconds(animate ? 150 : 1));
        resources["DurationPanel"] = new Duration(TimeSpan.FromMilliseconds(animate ? 200 : 1));

        // Typography scale (no text under 11px)
        double s = Current.TextScale;
        resources["MicroSize"] = Math.Max(11d, 11d * s);
        resources["SmallSize"] = Math.Max(11.5, 12d * s);
        resources["BodySize"] = 14d * s;
        resources["SubheadingSize"] = 16d * s;
        resources["HeadingSize"] = 20d * s;
        resources["TitleSize"] = 26d * s;
        resources["StripValueSize"] = Math.Min(24d * s, 32d);
        resources["KnobValueSize"] = Math.Min(44d * s, 50d);
        resources["HeroNumberSize"] = Math.Min(60d * s, 76d);

        Changed?.Invoke();
    }

    public static bool IsDarkTheme(string theme, bool systemDark) =>
        theme is "Dark" or "Studio" or "Steam Deck" or "Cyber Neon" or "Emerald Night" || (theme == "System" && systemDark);

    public static ThemePalette CreatePalette(AppearancePreference preference, bool systemDark = false, bool systemHighContrast = false)
    {
        if (systemHighContrast)
        {
            var bg = SystemColors.WindowColor;
            var ctrl = SystemColors.ControlColor;
            var fg = SystemColors.WindowTextColor;
            var hi = SystemColors.HighlightColor;
            var hiText = SystemColors.HighlightTextColor;
            return new(bg, bg, ctrl, ctrl, fg, fg, fg, hi, hiText,
                bg, bg, bg, ctrl, ctrl, fg, fg, hi, hi, hiText, hi, hi, hi, hi);
        }

        if (preference.Theme == "High contrast")
        {
            var yellow = Hex("#FFFF00");
            return new(Colors.Black, Colors.Black, Colors.Black, Colors.Black, Colors.White, Colors.White,
                Colors.White, yellow, Colors.Black,
                Colors.Black, Colors.Black, Colors.Black, Colors.Black, Colors.Black,
                Colors.White, Colors.White, yellow, yellow, Colors.Black,
                Hex("#00FF00"), yellow, Hex("#FF4D4D"), Hex("#FF4D4D"));
        }

        string resolvedTheme = preference.Theme == "System" ? (systemDark ? "Dark" : "Light") : preference.Theme;
        bool dark = IsDarkTheme(resolvedTheme, systemDark);

        var (s0, s1, s2, s3, s4, rawText, rawText2, rawText3, rawLine) = resolvedTheme switch
        {
            "Studio" => (
                Hex("#06080C"), Hex("#0F131B"), Hex("#141A24"), Hex("#1A2230"), Hex("#212B3B"),
                Hex("#EEF2F8"), Hex("#A9B4C4"), Hex("#8492A6"), Hex("#5B6A80")),
            "Steam Deck" => (
                Hex("#080B10"), Hex("#0F141D"), Hex("#151C28"), Hex("#1D2636"), Hex("#253145"),
                Hex("#F3F6FC"), Hex("#B6C2D4"), Hex("#8E9CB2"), Hex("#677790")),
            "Cyber Neon" => (
                Hex("#0D0818"), Hex("#150E25"), Hex("#1D1432"), Hex("#271B42"), Hex("#322354"),
                Hex("#F5F2FF"), Hex("#C4B6E2"), Hex("#A391CA"), Hex("#806DA8")),
            "Emerald Night" => (
                Hex("#071210"), Hex("#0D1E1B"), Hex("#122824"), Hex("#193630"), Hex("#21443D"),
                Hex("#EFFAF7"), Hex("#B2CFC9"), Hex("#8AB0A8"), Hex("#678B84")),
            "Warm Cream" => (
                Hex("#F3EEE4"), Hex("#FAF7F0"), Hex("#FFFDF9"), Hex("#EDE7DA"), Hex("#E2DAC8"),
                Hex("#241E16"), Hex("#52483B"), Hex("#635748"), Hex("#756857")),
            "Light" => (
                Hex("#EFF2F7"), Hex("#F7F9FC"), Hex("#FFFFFF"), Hex("#E8EEF5"), Hex("#DCE5F0"),
                Hex("#152030"), Hex("#45556B"), Hex("#56677D"), Hex("#64768C")),
            _ => ( // Dark
                Hex("#0C1018"), Hex("#111722"), Hex("#181F2C"), Hex("#232E3F"), Hex("#303D51"),
                Hex("#F5F7FC"), Hex("#C2CEE2"), Hex("#99ABC6"), Hex("#74869E"))
        };

        var surfaces = new[] { s0, s1, s2, s3, s4 };
        var text = EnsureContrast(rawText, surfaces, dark, 4.5);
        var text2 = EnsureContrast(rawText2, surfaces, dark, 4.5);
        var text3 = EnsureContrast(rawText3, surfaces, dark, 4.5);
        var lineStrong = EnsureContrast(rawLine, surfaces, dark, 3.05);

        var requested = preference.Accent switch
        {
            "Blue" => "#3B82F6",
            "Ice" => "#38BDF8",
            "Violet" => "#A78BFA",
            "Magenta" => "#EC4899",
            "Crimson" => "#F43F5E",
            "Orange" => "#FF9A3D",
            "Amber" => "#FFB224",
            "Lime" => "#84CC16",
            "Emerald" => "#10B981",
            "Custom" when TryParseHex(preference.CustomAccent, out _) => preference.CustomAccent,
            _ => "#14B8A6"
        };

        var accent = EnsureContrast(Hex(requested), surfaces, dark, 4.5);
        var accent2 = ShiftColor(accent, dark ? 22 : -18);
        var accentDeep = Blend(accent, Colors.Black, dark ? 0.25 : 0.18);
        var onAccent = ChooseOnAccent(accent);

        var signalLow = dark ? Hex("#36DFB0") : Hex("#008763");
        var signalMid = dark ? Hex("#FFC53D") : Hex("#D97706");
        var signalHot = dark ? Hex("#FF5A52") : Hex("#DC2626");
        var danger = EnsureContrast(signalHot, surfaces, dark, 4.5);

        return new(
            Background: s0,
            Surface: s2,
            Raised: s3,
            Hover: s4,
            Text: text,
            Secondary: text2,
            Border: lineStrong,
            Accent: accent,
            AccentText: onAccent,
            Surface0: s0,
            Surface1: s1,
            Surface2: s2,
            Surface3: s3,
            Surface4: s4,
            Text3: text3,
            LineStrong: lineStrong,
            Accent2: accent2,
            AccentDeep: accentDeep,
            OnAccent: onAccent,
            SignalLow: signalLow,
            SignalMid: signalMid,
            SignalHot: signalHot,
            Danger: danger);
    }

    public static Color ClampTintForSurface(Color tint, Color surface, bool dark)
    {
        return EnsureContrast(tint, new[] { surface }, dark, 3.05);
    }

    private static Color ChooseOnAccent(Color accent)
    {
        var darkInk = Hex("#1A1204");
        double cDark = Contrast(accent, darkInk);
        double cWhite = Contrast(accent, Colors.White);
        if (cDark >= cWhite)
            return cDark >= 4.5 ? darkInk : Colors.Black;
        return Colors.White;
    }

    // Adjust the requested color toward white/black, retaining its hue as far as possible.
    private static Color EnsureContrast(Color color, Color[] surfaces, bool dark, double minRatio = 4.5)
    {
        if (surfaces.All(surface => Contrast(color, surface) >= minRatio)) return color;
        var target = dark ? Colors.White : Colors.Black;
        for (int i = 1; i <= 255; i++)
        {
            double t = i / 255d;
            var candidate = Color.FromRgb(
                (byte)Math.Round(color.R + (target.R - color.R) * t),
                (byte)Math.Round(color.G + (target.G - color.G) * t),
                (byte)Math.Round(color.B + (target.B - color.B) * t));
            if (surfaces.All(surface => Contrast(candidate, surface) >= minRatio)) return candidate;
        }
        return target;
    }

    private static Color ShiftColor(Color c, int delta) => Color.FromRgb(
        (byte)Math.Clamp(c.R + delta, 0, 255),
        (byte)Math.Clamp(c.G + delta, 0, 255),
        (byte)Math.Clamp(c.B + delta, 0, 255));

    internal static Color Blend(Color a, Color b, double t) => Color.FromRgb(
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

    public static Color Hex(string value) { TryParseHex(value, out var color); return color; }

    public static bool SystemUsesDarkTheme()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int value && value == 0; }
        catch { return false; }
    }
}
