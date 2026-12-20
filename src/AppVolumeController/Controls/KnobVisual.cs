using System.Windows;
using System.Windows.Media;
using AppVolumeController.Services;

namespace AppVolumeController.Controls;

/// <summary>
/// Hardware studio rotary knob visual rendered inside a re-templated Slider (KnobSlider).
/// Draws a 270-degree amber/accent arc, dark bezel, radial body, and a calibrated rim indicator.
/// </summary>
public sealed class KnobVisual : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(KnobVisual),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(KnobVisual),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(KnobVisual),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsMutedProperty = DependencyProperty.Register(
        nameof(IsMuted), typeof(bool), typeof(KnobVisual),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public bool IsMuted { get => (bool)GetValue(IsMutedProperty); set => SetValue(IsMutedProperty, value); }

    private bool resourcesReady;
    private SolidColorBrush accentBrush = Brushes.Orange, dangerBrush = Brushes.Red, recessBrush = Brushes.Black, hcSurfaceBrush = Brushes.Black;
    private Brush accentArcBrush = Brushes.Orange, rimBrush = Brushes.Gray, faceBrush = Brushes.DimGray;
    private Pen litAccentTickPen = null!, litDangerTickPen = null!, dimTickPen = null!;
    private Pen recessTrackPen = null!, recessIndicatorPen = null!, accentHaloPen = null!, dangerHaloPen = null!;
    private Pen accentArcPen = null!, dangerArcPen = null!, accentIndicatorPen = null!, dangerIndicatorPen = null!;
    private Pen hcBorderPen = null!, rimBorderPen = null!, faceBorderPen = null!, etchPen = null!;

    private static SolidColorBrush FrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen FrozenRoundPen(Brush b, double width)
    {
        var p = new Pen(b, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (p.CanFreeze) p.Freeze();
        return p;
    }

    private static Pen FrozenPen(Brush b, double width)
    {
        var p = new Pen(b, width);
        if (p.CanFreeze) p.Freeze();
        return p;
    }

    public KnobVisual()
    {
        IsHitTestVisible = false;
        Focusable = false;
        Loaded += (_, _) => { ThemeService.Changed += OnThemeChanged; RefreshResources(); };
        Unloaded += (_, _) => ThemeService.Changed -= OnThemeChanged;
    }

    private void RefreshResources()
    {
        bool hc = ThemeService.UsesHighContrast;
        var p = ThemeService.CurrentPalette;
        bool dark = ThemeService.IsCurrentThemeDark;

        accentBrush = FrozenBrush(p.Accent);
        dangerBrush = FrozenBrush(p.Danger);
        var inactiveBrush = FrozenBrush(p.LineStrong);
        recessBrush = FrozenBrush(hc ? p.Border : dark ? ThemeService.Hex("#060B13") : ThemeService.Hex("#CDD6E4"));
        hcSurfaceBrush = FrozenBrush(p.Surface0);

        litAccentTickPen = FrozenRoundPen(accentBrush, 1.7);
        litDangerTickPen = FrozenRoundPen(dangerBrush, 1.7);
        dimTickPen = FrozenRoundPen(inactiveBrush, 1.3);
        recessTrackPen = FrozenRoundPen(recessBrush, 7);
        recessIndicatorPen = FrozenRoundPen(recessBrush, 6);
        accentIndicatorPen = FrozenRoundPen(accentBrush, 3.5);
        dangerIndicatorPen = FrozenRoundPen(dangerBrush, 3.5);

        accentHaloPen = FrozenRoundPen(FrozenBrush(Color.FromArgb(40, p.Accent.R, p.Accent.G, p.Accent.B)), 12);
        dangerHaloPen = FrozenRoundPen(FrozenBrush(Color.FromArgb(40, p.Danger.R, p.Danger.G, p.Danger.B)), 12);

        if (hc)
        {
            accentArcBrush = accentBrush;
        }
        else
        {
            var grad = new LinearGradientBrush(p.AccentDeep, p.Accent2, new Point(0, 1), new Point(0.8, 0));
            grad.Freeze();
            accentArcBrush = grad;
        }
        accentArcPen = FrozenRoundPen(accentArcBrush, 5);
        dangerArcPen = FrozenRoundPen(dangerBrush, 5);

        hcBorderPen = FrozenPen(inactiveBrush, 1.5);
        rimBorderPen = FrozenPen(recessBrush, 1.5);
        faceBorderPen = FrozenPen(recessBrush, 1);

        var hairline = TryFindResource("HairlineBrush") as Brush ?? inactiveBrush;
        etchPen = FrozenPen(hairline, 0.8);

        var rim = new LinearGradientBrush { StartPoint = new Point(0.16, 0), EndPoint = new Point(0.77, 1) };
        rim.GradientStops.Add(new GradientStop(dark ? p.Secondary : Colors.White, 0));
        rim.GradientStops.Add(new GradientStop(p.Surface4, 0.28));
        rim.GradientStops.Add(new GradientStop(p.LineStrong, 0.55));
        rim.GradientStops.Add(new GradientStop(p.Surface3, 0.78));
        rim.GradientStops.Add(new GradientStop(p.Surface0, 1));
        rim.Freeze();
        rimBrush = rim;

        var face = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.35, 0.04),
            RadiusX = 0.58, RadiusY = 0.58
        };
        face.GradientStops.Add(new GradientStop(dark ? p.Surface4 : Colors.White, 0));
        face.GradientStops.Add(new GradientStop(dark ? p.Surface2 : p.Surface1, 0.63));
        face.GradientStops.Add(new GradientStop(dark ? p.Surface0 : p.Surface3, 1));
        face.Freeze();
        faceBrush = face;
        resourcesReady = true;
    }

    private void OnThemeChanged() { RefreshResources(); InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 16) return;
        if (!resourcesReady) RefreshResources();

        double cx = ActualWidth / 2.0;
        double cy = ActualHeight / 2.0;
        double radius = size / 2.0 - 6.0;
        double range = Math.Max(0.0001, Maximum - Minimum);
        double norm = Math.Clamp((Value - Minimum) / range, 0.0, 1.0);

        bool hc = ThemeService.UsesHighContrast;
        const double start = 135, sweep = 270;
        double track = radius - 16;
        double body = track - 9;
        if (body <= 0) return;
        var center = new Point(cx, cy);
        var indicator = IsMuted ? dangerBrush : accentBrush;
        Point Polar(double r, double t)
        {
            double angle = (start + sweep * t) * Math.PI / 180;
            return new Point(cx + r * Math.Cos(angle), cy + r * Math.Sin(angle));
        }

        // Calibrated, backlit scale with longer marks every ten percent.
        var litTick = IsMuted ? litDangerTickPen : litAccentTickPen;
        for (int i = 0; i <= 50; i++)
        {
            double t = i / 50d;
            dc.DrawLine(t <= norm ? litTick : dimTickPen, Polar(track + 8, t), Polar(track + (i % 5 == 0 ? 16 : 11), t));
        }
        dc.DrawGeometry(null, recessTrackPen, BuildArc(cx, cy, track, start, sweep));
        if (norm > 0)
        {
            var arc = BuildArc(cx, cy, track, start, sweep * norm);
            if (!hc)
                dc.DrawGeometry(null, IsMuted ? dangerHaloPen : accentHaloPen, arc);
            dc.DrawGeometry(null, IsMuted ? dangerArcPen : accentArcPen, arc);
            dc.DrawEllipse(indicator, null, Polar(track, norm), 3.6, 3.6);
        }

        if (hc)
        {
            dc.DrawEllipse(hcSurfaceBrush, hcBorderPen, center, body, body);
        }
        else
        {
            // A chamfered edge around a recessed center. All dimensions are in DIPs.
            dc.DrawEllipse(recessBrush, null, new Point(cx, cy + 3), body + 2, body + 2);
            dc.DrawEllipse(rimBrush, rimBorderPen, center, body, body);
            dc.DrawEllipse(faceBrush, faceBorderPen, center, body - 3, body - 3);
            for (int i = 5; i <= 11; i += 2)
                dc.DrawEllipse(null, etchPen, center, body - i, body - i);
        }
        dc.DrawLine(recessIndicatorPen, Polar(body - 13, norm), Polar(body - 3, norm));
        dc.DrawLine(IsMuted ? dangerIndicatorPen : accentIndicatorPen, Polar(body - 13, norm), Polar(body - 3, norm));
    }

    private static StreamGeometry BuildArc(double cx, double cy, double r, double startDeg, double sweepDeg)
    {
        double startRad = startDeg * Math.PI / 180.0;
        double endRad = (startDeg + sweepDeg) * Math.PI / 180.0;
        var startPt = new Point(cx + r * Math.Cos(startRad), cy + r * Math.Sin(startRad));
        var endPt = new Point(cx + r * Math.Cos(endRad), cy + r * Math.Sin(endRad));

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(startPt, false, false);
            ctx.ArcTo(endPt, new Size(r, r), 0, sweepDeg > 180.0, SweepDirection.Clockwise, true, false);
        }
        geom.Freeze();
        return geom;
    }
}

/// <summary>Static contour lines behind the dial. Independent of the live audio display.</summary>
public sealed class DialBackdrop : FrameworkElement
{
    private bool resourcesReady;
    private Brush? glowBrush;
    private Pen? threadPen;

    public DialBackdrop()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { ThemeService.Changed += OnThemeChanged; RefreshResources(); };
        Unloaded += (_, _) => ThemeService.Changed -= OnThemeChanged;
    }

    private void RefreshResources()
    {
        var p = ThemeService.CurrentPalette;
        var glow = new RadialGradientBrush(Color.FromArgb(55, p.Accent.R, p.Accent.G, p.Accent.B), Colors.Transparent);
        glow.Freeze();
        glowBrush = glow;
        var accent = TryFindResource("AccentBrush") as Brush ?? Brushes.Orange;
        var pen = new Pen(accent, 0.85);
        if (pen.CanFreeze) pen.Freeze();
        threadPen = pen;
        resourcesReady = true;
    }

    private void OnThemeChanged() { RefreshResources(); InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 10 || ThemeService.UsesHighContrast) return;
        if (!resourcesReady) RefreshResources();
        dc.DrawRectangle(glowBrush, null, new Rect(0, 0, w, h));
        var threads = new StreamGeometry();
        using (var ctx = threads.Open())
        {
            for (int i = 0; i < 19; i++)
            {
                double t = i / 18d;
                double y = h * (0.37 + 0.26 * t);
                ctx.BeginFigure(new Point(0, y), false, false);
                ctx.BezierTo(new Point(w * 0.14, h * (1.06 - 0.68 * t)),
                    new Point(w * 0.20, h * (0.02 + 0.55 * t)), new Point(w / 2, h / 2), true, true);
                ctx.BezierTo(new Point(w * 0.8, h * (0.98 - 0.55 * t)),
                    new Point(w * 0.86, h * (0.68 * t - 0.06)), new Point(w, h - y), true, true);
            }
        }
        threads.Freeze();
        dc.PushOpacity(0.34);
        dc.DrawGeometry(null, threadPen, threads);
        dc.Pop();
    }
}
