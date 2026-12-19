using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using AppVolumeController.Services;

namespace AppVolumeController.Models;

public sealed class AppRow : INotifyPropertyChanged
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public ImageSource? Icon { get; init; }
    public Color? RawTint { get; set; }
    public List<SessionInfo> Sessions { get; set; } = new();
    public Action<AppRow, string>? Changed { get; set; }

    private int volume;
    private int peak;
    private double peakL, peakR, holdL, holdR;
    private double holdTimerL, holdTimerR;
    private bool muted, favorite, selected;
    private string detail = "";
    private Brush tileBrush = Brushes.Transparent;
    private Brush tintBrush = Brushes.Orange;
    private Brush tintGlowBrush = Brushes.Transparent;
    private Brush tintWashBrush = Brushes.Transparent;

    public AppRow()
    {
        RefreshTintBrushes();
    }

    public int Volume
    {
        get => volume;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (volume == clamped) return;
            volume = clamped;
            Notify();
            Changed?.Invoke(this, "volume");
        }
    }

    public int Peak
    {
        get => peak;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (peak == clamped) return;
            peak = clamped;
            double norm = clamped / 100.0;
            peakL = norm;
            peakR = norm;
            if (norm > holdL) { holdL = norm; holdTimerL = 1.2; }
            if (norm > holdR) { holdR = norm; holdTimerR = 1.2; }
            Notify();
            Notify(nameof(PeakL));
            Notify(nameof(PeakR));
            Notify(nameof(HoldL));
            Notify(nameof(HoldR));
            Notify(nameof(IsPlaying));
            Notify(nameof(ActivityText));
            Notify(nameof(StatusLine));
        }
    }

    public double PeakL => peakL;
    public double PeakR => peakR;
    public double HoldL => holdL;
    public double HoldR => holdR;

    private long? lastSignal;
    private int secondsAgo = -1;
    public bool IsRecent => secondsAgo >= 0;

    // Use raw peaks, not the visual meter's release tail. Keep only a timestamp for this row.
    internal bool TrackSignal(float left, float right, long now)
    {
        if (!muted && volume > 0 && Math.Max(left, right) > 0.001f) lastSignal = now;
        if (lastSignal is not long last) return false;
        long elapsed = Math.Max(0, now - last);
        int next = elapsed < 60_000 ? (int)(elapsed / 1000) : -1;
        if (next == secondsAgo) return false;
        bool wasRecent = IsRecent;
        secondsAgo = next;
        if (!IsRecent) lastSignal = null;
        if (!muted && !IsPlaying) Notify(nameof(StatusLine));
        if (wasRecent == IsRecent) return false;
        Notify(nameof(IsRecent));
        return true;
    }

    public bool IsPlaying => !muted && (peak >= 3 || Math.Max(peakL, peakR) > 0.04);

    public string ActivityText => muted ? "Muted" : IsPlaying ? "Playing" : "";

    public string StatusLine
    {
        get
        {
            if (muted) return "Muted";
            if (IsPlaying) return string.IsNullOrWhiteSpace(detail) ? "Playing" : $"Playing · {detail}";
            if (IsRecent)
            {
                string when = secondsAgo == 0 ? "Just now" : $"{secondsAgo}s ago";
                return string.IsNullOrWhiteSpace(detail) ? when : $"{when} \u00b7 {detail}";
            }
            return string.IsNullOrWhiteSpace(detail) ? "1 session" : detail;
        }
    }

    public string ShortInitial => string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim()[..1].ToUpperInvariant();

    // Use the shell icon when available, then a recognizable category or an initial.
    public string? CategoryGlyph => Key.ToLowerInvariant() switch
    {
        "discord" or "teams" or "ms-teams" or "slack" or "zoom" => "\uE8BD",
        "chrome" or "msedge" or "firefox" or "brave" or "opera" or "browser" => "\uE774",
        "spotify" or "music" or "itunes" or "applemusic" or "wmplayer" => "\uE8D6",
        "obs64" or "obs32" or "vlc" => "\uE714",
        "game" or "blackdesert64" or "blackdesert" or "nwn2main" or "steam" => "\uE7FC",
        "system" => "\uE767",
        _ => null
    };

    public Brush TileBrush => tileBrush;

    public bool Muted
    {
        get => muted;
        set
        {
            if (muted == value) return;
            muted = value;
            Notify();
            Notify(nameof(IsPlaying));
            Notify(nameof(ActivityText));
            Notify(nameof(StatusLine));
            Changed?.Invoke(this, "mute");
        }
    }

    public bool Favorite
    {
        get => favorite;
        set
        {
            if (favorite == value) return;
            favorite = value;
            Notify();
            Changed?.Invoke(this, "favorite");
        }
    }

    public bool IsSelected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            Notify();
        }
    }

    public string Detail
    {
        get => detail;
        set
        {
            if (detail == value) return;
            detail = value;
            Notify();
            Notify(nameof(StatusLine));
        }
    }

    public Brush TintBrush
    {
        get => tintBrush;
        private set { if (!ReferenceEquals(tintBrush, value)) { tintBrush = value; Notify(); } }
    }

    public Brush TintGlowBrush
    {
        get => tintGlowBrush;
        private set { if (!ReferenceEquals(tintGlowBrush, value)) { tintGlowBrush = value; Notify(); } }
    }

    public Brush TintWashBrush
    {
        get => tintWashBrush;
        private set { if (!ReferenceEquals(tintWashBrush, value)) { tintWashBrush = value; Notify(); } }
    }

    public void RefreshTintBrushes()
    {
        var (tint, glow, wash) = IconService.CreateTintBrushes(RawTint);
        TintBrush = tint;
        TintGlowBrush = glow;
        TintWashBrush = wash;
        if (ThemeService.UsesHighContrast || Icon != null)
            tileBrush = wash;
        else
        {
            var color = RawTint ?? ThemeService.CurrentPalette.Accent;
            var tile = new LinearGradientBrush(ThemeService.Blend(color, Colors.Black, 0.15),
                ThemeService.Blend(color, Colors.Black, 0.6), new System.Windows.Point(0.2, 0), new System.Windows.Point(0.8, 1));
            tile.Freeze();
            tileBrush = tile;
        }
        Notify(nameof(TileBrush));
    }

    /// <summary>
    /// Maps linear WASAPI peak values (0..1) to dB (-60..0 -> 0..1) with instant attack,
    /// ~20 dB/s release, and 1.2s peak hold.
    /// </summary>
    public void UpdateBallistics(float rawL, float rawR, double dtSeconds)
    {
        bool wasPlaying = IsPlaying;
        double oldHoldL = holdL, oldHoldR = holdR;
        double normL = LinearToNormalizedDb(rawL);
        double normR = LinearToNormalizedDb(rawR);

        double releaseStep = (20.0 / 60.0) * dtSeconds;
        double holdDecayStep = (26.0 / 60.0) * dtSeconds;

        double nextL = normL >= peakL ? normL : Math.Max(0.0, peakL - releaseStep);
        double nextR = normR >= peakR ? normR : Math.Max(0.0, peakR - releaseStep);

        if (nextL >= holdL) { holdL = nextL; holdTimerL = 1.2; }
        else if (holdTimerL > 0) { holdTimerL -= dtSeconds; }
        else { holdL = Math.Max(nextL, holdL - holdDecayStep); }

        if (nextR >= holdR) { holdR = nextR; holdTimerR = 1.2; }
        else if (holdTimerR > 0) { holdTimerR -= dtSeconds; }
        else { holdR = Math.Max(nextR, holdR - holdDecayStep); }

        bool changed = false;
        if (Math.Abs(nextL - peakL) >= 0.002 || (nextL == 0 && peakL != 0)) { peakL = nextL; Notify(nameof(PeakL)); changed = true; }
        if (Math.Abs(nextR - peakR) >= 0.002 || (nextR == 0 && peakR != 0)) { peakR = nextR; Notify(nameof(PeakR)); changed = true; }

        int intPeak = (int)Math.Round(Math.Max(peakL, peakR) * 100.0);
        if (peak != intPeak) { peak = intPeak; Notify(nameof(Peak)); changed = true; }

        if (holdL != oldHoldL) Notify(nameof(HoldL));
        if (holdR != oldHoldR) Notify(nameof(HoldR));

        if (changed && wasPlaying != IsPlaying)
        {
            Notify(nameof(IsPlaying));
            Notify(nameof(ActivityText));
            Notify(nameof(StatusLine));
        }
    }

    public static double LinearToNormalizedDb(float linear)
    {
        if (linear <= 0.001f) return 0.0;
        double db = 20.0 * Math.Log10(Math.Clamp(linear, 0.001f, 1.0f));
        return Math.Clamp((db + 60.0) / 60.0, 0.0, 1.0);
    }

    public void Sync(int v, bool m, int peakLevel = 0)
    {
        v = Math.Clamp(v, 0, 100);
        peakLevel = Math.Clamp(peakLevel, 0, 100);
        if (volume != v) { volume = v; Notify(nameof(Volume)); }
        if (muted != m) { muted = m; Notify(nameof(Muted)); Notify(nameof(IsPlaying)); Notify(nameof(ActivityText)); Notify(nameof(StatusLine)); }
        if (peakLevel > 0 && peak == 0) Peak = peakLevel;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Notify([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
}
