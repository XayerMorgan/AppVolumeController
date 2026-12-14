using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AppVolumeController.Services;

namespace AppVolumeController.Controls;

/// <summary>
/// Hardware-style stereo LED meter and glow-band meter with instant attack,
/// smooth release, peak-hold tick, and calm standby appearance.
/// Zero per-frame allocations; uses frozen cached brushes.
/// </summary>
public sealed class LedMeter : FrameworkElement
{
    private static readonly SolidColorBrush PeakTickBrush = CreateFrozenBrush(Color.FromRgb(0xFF, 0xD1, 0x66));
    private static readonly SolidColorBrush MutedLitBrush = CreateFrozenBrush(Color.FromRgb(0x64, 0x70, 0x82));

    public static readonly DependencyProperty PeakLProperty = DependencyProperty.Register(
        nameof(PeakL), typeof(double), typeof(LedMeter),
        new FrameworkPropertyMetadata(0.0, OnMeterChanged));

    public static readonly DependencyProperty PeakRProperty = DependencyProperty.Register(
        nameof(PeakR), typeof(double), typeof(LedMeter),
        new FrameworkPropertyMetadata(0.0, OnMeterChanged));

    public static readonly DependencyProperty HoldLProperty = DependencyProperty.Register(
        nameof(HoldL), typeof(double), typeof(LedMeter),
        new FrameworkPropertyMetadata(0.0, OnMeterChanged));

    public static readonly DependencyProperty HoldRProperty = DependencyProperty.Register(
        nameof(HoldR), typeof(double), typeof(LedMeter),
        new FrameworkPropertyMetadata(0.0, OnMeterChanged));

    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation), typeof(Orientation), typeof(LedMeter),
        new FrameworkPropertyMetadata(Orientation.Horizontal, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(int), typeof(LedMeter),
        new FrameworkPropertyMetadata(26, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StereoProperty = DependencyProperty.Register(
        nameof(Stereo), typeof(bool), typeof(LedMeter),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsMutedProperty = DependencyProperty.Register(
        nameof(IsMuted), typeof(bool), typeof(LedMeter),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GlowModeProperty = DependencyProperty.Register(
        nameof(GlowMode), typeof(bool), typeof(LedMeter),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public double PeakL { get => (double)GetValue(PeakLProperty); set => SetValue(PeakLProperty, value); }
    public double PeakR { get => (double)GetValue(PeakRProperty); set => SetValue(PeakRProperty, value); }
    public double HoldL { get => (double)GetValue(HoldLProperty); set => SetValue(HoldLProperty, value); }
    public double HoldR { get => (double)GetValue(HoldRProperty); set => SetValue(HoldRProperty, value); }
    public Orientation Orientation { get => (Orientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public int Segments { get => (int)GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }
    public bool Stereo { get => (bool)GetValue(StereoProperty); set => SetValue(StereoProperty, value); }
    public bool IsMuted { get => (bool)GetValue(IsMutedProperty); set => SetValue(IsMutedProperty, value); }
    public bool GlowMode { get => (bool)GetValue(GlowModeProperty); set => SetValue(GlowModeProperty, value); }

    private double lastPeakL = -1, lastPeakR = -1, lastHoldL = -1, lastHoldR = -1;

    public LedMeter()
    {
        IsHitTestVisible = false;
        Focusable = false;
        SnapsToDevicePixels = true;
        Loaded += (_, _) => ThemeService.Changed += OnThemeChanged;
        Unloaded += (_, _) => ThemeService.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged() => InvalidateVisual();

    private static void OnMeterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not LedMeter meter) return;
        double oldVal = (double)e.OldValue;
        double newVal = (double)e.NewValue;
        if (Math.Abs(newVal - oldVal) >= 0.002 || newVal == 0.0 || newVal == 1.0)
            meter.InvalidateVisual();
    }

    private static SolidColorBrush CreateFrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Brush GetResourceBrush(string key, Brush fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? fallback;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 1 || h <= 1) return;

        lastPeakL = PeakL;
        lastPeakR = PeakR;
        lastHoldL = HoldL;
        lastHoldR = HoldR;

        bool hc = ThemeService.UsesHighContrast;
        var palette = ThemeService.CurrentPalette;

        if (GlowMode)
        {
            RenderGlowBand(dc, w, h, hc, palette);
            return;
        }

        var unlitBrush = GetResourceBrush("MeterUnlitBrush", Brushes.DimGray);
        var lowBrush = IsMuted ? MutedLitBrush : GetResourceBrush("SignalLowBrush", Brushes.LimeGreen);
        var midBrush = IsMuted ? MutedLitBrush : GetResourceBrush("SignalMidBrush", Brushes.Gold);
        var hotBrush = IsMuted ? MutedLitBrush : GetResourceBrush("SignalHotBrush", Brushes.OrangeRed);
        var holdBrush = hc ? GetResourceBrush("AccentBrush", Brushes.Yellow) : PeakTickBrush;

        int segs = Math.Clamp(Segments, 8, 48);
        int channels = Stereo ? 2 : 1;
        double gap = 2.0;

        if (Orientation == Orientation.Horizontal)
        {
            double channelGap = channels > 1 ? 3.0 : 0.0;
            double rowH = Math.Max(2.0, (h - channelGap) / channels);
            double segW = Math.Max(2.0, (w - (segs - 1) * gap) / segs);
            double radius = Math.Min(1.5, Math.Min(rowH, segW) * 0.4);

            for (int ch = 0; ch < channels; ch++)
            {
                double peak = Math.Clamp(ch == 0 ? PeakL : PeakR, 0.0, 1.0);
                double hold = Math.Clamp(ch == 0 ? HoldL : HoldR, 0.0, 1.0);
                double y = ch * (rowH + channelGap);
                int litCount = peak > 0.005 ? (int)Math.Ceiling(peak * segs) : 0;
                int holdIdx = hold > 0.01 ? Math.Clamp((int)Math.Ceiling(hold * segs) - 1, 0, segs - 1) : -1;

                for (int i = 0; i < segs; i++)
                {
                    double x = i * (segW + gap);
                    double ratio = (double)(i + 1) / segs;
                    Brush fill;
                    if (i < litCount)
                    {
                        fill = ratio > 0.95 ? hotBrush : ratio > 0.80 ? midBrush : lowBrush;
                    }
                    else if (i == holdIdx)
                    {
                        fill = holdBrush;
                    }
                    else
                    {
                        fill = unlitBrush;
                    }

                    dc.DrawRoundedRectangle(fill, null, new Rect(x, y, segW, rowH), radius, radius);
                }
            }
        }
        else
        {
            // Vertical stereo meter (bottom-to-top, 2 columns L/R)
            double channelGap = channels > 1 ? 2.5 : 0.0;
            double colW = Math.Max(3.0, (w - channelGap) / channels);
            double segH = Math.Max(2.0, (h - (segs - 1) * gap) / segs);
            double radius = Math.Min(1.5, Math.Min(colW, segH) * 0.4);

            for (int ch = 0; ch < channels; ch++)
            {
                double peak = Math.Clamp(ch == 0 ? PeakL : PeakR, 0.0, 1.0);
                double hold = Math.Clamp(ch == 0 ? HoldL : HoldR, 0.0, 1.0);
                double x = ch * (colW + channelGap);
                int litCount = peak > 0.005 ? (int)Math.Ceiling(peak * segs) : 0;
                int holdIdx = hold > 0.01 ? Math.Clamp((int)Math.Ceiling(hold * segs) - 1, 0, segs - 1) : -1;

                for (int i = 0; i < segs; i++)
                {
                    double y = h - (i + 1) * segH - i * gap;
                    double ratio = (double)(i + 1) / segs;
                    Brush fill;
                    if (i < litCount)
                    {
                        fill = ratio > 0.95 ? hotBrush : ratio > 0.80 ? midBrush : lowBrush;
                    }
                    else if (i == holdIdx)
                    {
                        fill = holdBrush;
                    }
                    else
                    {
                        fill = unlitBrush;
                    }

                    dc.DrawRoundedRectangle(fill, null, new Rect(x, y, colW, segH), radius, radius);
                }
            }
        }
    }

    private void RenderGlowBand(DrawingContext dc, double w, double h, bool hc, ThemePalette palette)
    {
        if (IsMuted) return;
        double peak = Math.Clamp(Math.Max(PeakL, PeakR), 0.0, 1.0);
        double hold = Math.Clamp(Math.Max(HoldL, HoldR), 0.0, 1.0);
        if (peak <= 0.008 && hold <= 0.015) return;

        double bandH = Math.Min(16.0, h);
        double y = (h - bandH) / 2.0;

        if (peak > 0.008)
        {
            double bandW = Math.Max(4.0, peak * w);
            if (hc)
            {
                var solid = GetResourceBrush("AccentBrush", Brushes.Yellow);
                dc.DrawRoundedRectangle(solid, null, new Rect(0, y + bandH * 0.35, bandW, bandH * 0.3), 2, 2);
            }
            else
            {
                var sigColor = palette.SignalLow;
                var grad = new LinearGradientBrush(
                    Color.FromArgb(10, sigColor.R, sigColor.G, sigColor.B),
                    Color.FromArgb(72, sigColor.R, sigColor.G, sigColor.B),
                    new Point(0, 0.5),
                    new Point(1, 0.5));
                grad.Freeze();
                dc.DrawRoundedRectangle(grad, null, new Rect(0, y, bandW, bandH), bandH / 2.0, bandH / 2.0);
            }
        }

        if (hold > 0.02)
        {
            double hx = Math.Clamp(hold * w - 1.0, 0, w - 2.0);
            var tick = hc ? GetResourceBrush("AccentBrush", Brushes.Yellow) : PeakTickBrush;
            dc.DrawRoundedRectangle(tick, null, new Rect(hx, y + 2.0, 2.0, Math.Max(4.0, bandH - 4.0)), 1, 1);
        }
    }
}
