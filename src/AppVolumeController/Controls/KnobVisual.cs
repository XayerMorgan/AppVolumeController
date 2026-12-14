using System.Windows;
using System.Windows.Media;
using AppVolumeController.Services;

namespace AppVolumeController.Controls;

/// <summary>
/// Hardware studio rotary knob visual rendered inside a re-templated Slider (KnobSlider).
/// Draws a 270-degree amber/accent arc, dark bezel, radial body, and rim indicator dot.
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

    public KnobVisual()
    {
        IsHitTestVisible = false;
        Focusable = false;
        Loaded += (_, _) => ThemeService.Changed += OnThemeChanged;
        Unloaded += (_, _) => ThemeService.Changed -= OnThemeChanged;
    }

    private void OnThemeChanged() => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 16) return;

        double cx = ActualWidth / 2.0;
        double cy = ActualHeight / 2.0;
        double radius = size / 2.0 - 6.0;
        double range = Math.Max(0.0001, Maximum - Minimum);
        double norm = Math.Clamp((Value - Minimum) / range, 0.0, 1.0);

        bool hc = ThemeService.UsesHighContrast;
        var p = ThemeService.CurrentPalette;
        bool dark = ThemeService.IsCurrentThemeDark;

        // 1. Outer recessed bezel ring
        double arcRadius = radius - 1.0;
        var bezelColor = hc ? p.Border : dark ? Color.FromRgb(0x09, 0x0C, 0x12) : Color.FromRgb(0xD3, 0xDC, 0xE8);
        var bezelPen = new Pen(new SolidColorBrush(bezelColor), 6.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        bezelPen.Freeze();

        // 270 degree arc: from 135 deg (bottom-left) clockwise to 405 deg (bottom-right)
        const double startDeg = 135.0;
        const double sweepDeg = 270.0;
        dc.DrawGeometry(null, bezelPen, BuildArc(cx, cy, arcRadius, startDeg, sweepDeg));

        // 2. Active arc in accent gradient (with soft outer glow in non-HC)
        if (norm > 0.005)
        {
            double activeSweep = Math.Max(1.0, norm * sweepDeg);
            var activeGeom = BuildArc(cx, cy, arcRadius, startDeg, activeSweep);
            Color activeColor = IsMuted ? p.Text3 : p.Accent;

            if (!hc && !IsMuted)
            {
                var glowBrush = new SolidColorBrush(Color.FromArgb(64, activeColor.R, activeColor.G, activeColor.B));
                glowBrush.Freeze();
                var glowPen = new Pen(glowBrush, 12.0)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round
                };
                glowPen.Freeze();
                dc.DrawGeometry(null, glowPen, activeGeom);
            }

            Brush arcBrush = hc || IsMuted
                ? new SolidColorBrush(activeColor)
                : new LinearGradientBrush(p.AccentDeep, p.Accent2, new Point(0, 1), new Point(1, 0));
            arcBrush.Freeze();
            var activePen = new Pen(arcBrush, 5.5)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            activePen.Freeze();
            dc.DrawGeometry(null, activePen, activeGeom);
        }

        // 3. Knob body (radial metallic/dark-glass disc)
        double bodyRadius = radius - 10.0;
        Brush bodyBrush;
        if (hc)
        {
            bodyBrush = new SolidColorBrush(p.Surface0);
        }
        else if (dark)
        {
            var rg = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.35, 0.25),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.65,
                RadiusY = 0.65
            };
            rg.GradientStops.Add(new GradientStop(p.Surface3, 0.0));
            rg.GradientStops.Add(new GradientStop(p.Surface1, 0.68));
            rg.GradientStops.Add(new GradientStop(p.Surface0, 1.0));
            bodyBrush = rg;
        }
        else
        {
            var rg = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.35, 0.25),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.65,
                RadiusY = 0.65
            };
            rg.GradientStops.Add(new GradientStop(Colors.White, 0.0));
            rg.GradientStops.Add(new GradientStop(p.Surface3, 1.0));
            bodyBrush = rg;
        }
        bodyBrush.Freeze();

        var rimPen = new Pen(new SolidColorBrush(hc ? p.Border : dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(40, 15, 23, 42)), 1.2);
        rimPen.Freeze();
        dc.DrawEllipse(bodyBrush, rimPen, new Point(cx, cy), bodyRadius, bodyRadius);

        // 4. Indicator dot on the rim
        double angleRad = (startDeg + norm * sweepDeg) * Math.PI / 180.0;
        double dotDist = bodyRadius - 10.0;
        double dx = cx + dotDist * Math.Cos(angleRad);
        double dy = cy + dotDist * Math.Sin(angleRad);
        var dotColor = IsMuted ? p.Text3 : p.Accent;
        var dotBrush = new SolidColorBrush(dotColor);
        dotBrush.Freeze();
        dc.DrawEllipse(dotBrush, null, new Point(dx, dy), 3.6, 3.6);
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
