using System.Windows;
using System.Windows.Media;
using AppVolumeController.Services;

namespace AppVolumeController.Controls;

/// <summary>Eight seconds of endpoint peak levels, left above center and right below.
/// Only peak measurements are kept in memory. No audio stream is opened.</summary>
public sealed class OutputHistory : FrameworkElement
{
    internal const int BucketMs = 40;
    internal const int Capacity = 8000 / BucketMs;
    private readonly (float L, float R)[] samples = new (float, float)[Capacity];
    private long lastBucket = -1;
    private int head;
    private int remaining;
    private long lastDraw;
    private bool dirty;
    private bool reducedMotion;
    private bool resourcesReady;
    private Pen? gridPen, centerPen, leftGlowPen, rightGlowPen, leftEdgePen, rightEdgePen, tipBorderPen;
    private Brush? leftFillBrush, rightFillBrush, leftTipBrush, rightTipBrush;
    private static readonly Brush UpperMask = MakeMask(true);
    private static readonly Brush LowerMask = MakeMask(false);

    private static Brush MakeMask(bool top)
    {
        var mask = new LinearGradientBrush(Color.FromArgb(175, 0, 0, 0), Color.FromArgb(31, 0, 0, 0), top ? 90 : 270);
        mask.Freeze();
        return mask;
    }

    private static Pen FrozenPen(Brush brush, double thickness, PenLineJoin join = PenLineJoin.Miter)
    {
        var pen = new Pen(brush, thickness) { LineJoin = join };
        if (pen.CanFreeze) pen.Freeze();
        return pen;
    }

    public OutputHistory()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { ThemeService.Changed += ApplyTheme; ApplyTheme(); };
        Unloaded += (_, _) => ThemeService.Changed -= ApplyTheme;
    }

    private void RefreshResources()
    {
        Brush BrushFor(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
        var hairline = BrushFor("HairlineBrush", Brushes.DimGray);
        var lineStrong = BrushFor("LineStrongBrush", Brushes.Gray);
        var surface1 = BrushFor("Surface1Brush", Brushes.Black);
        leftFillBrush = BrushFor("HistoryLeftBrush", Brushes.Cyan);
        rightFillBrush = BrushFor("HistoryRightBrush", Brushes.MediumPurple);
        leftTipBrush = BrushFor("LeftBrush", Brushes.Cyan);
        rightTipBrush = BrushFor("RightBrush", Brushes.MediumPurple);
        gridPen = FrozenPen(hairline, 1);
        centerPen = FrozenPen(lineStrong, 1);
        leftGlowPen = FrozenPen(leftFillBrush, 5, PenLineJoin.Round);
        rightGlowPen = FrozenPen(rightFillBrush, 5, PenLineJoin.Round);
        leftEdgePen = FrozenPen(leftFillBrush, 1.5, PenLineJoin.Round);
        rightEdgePen = FrozenPen(rightFillBrush, 1.5, PenLineJoin.Round);
        tipBorderPen = FrozenPen(surface1, 1);
        resourcesReady = true;
    }

    private void ApplyTheme()
    {
        reducedMotion = !SystemParameters.ClientAreaAnimation || ThemeService.UsesHighContrast;
        RefreshResources();
        InvalidateVisual();
    }

    internal void Clear()
    {
        Array.Clear(samples);
        lastBucket = -1;
        remaining = 0;
        dirty = false;
        lastDraw = 0;
        InvalidateVisual();
    }

    internal (float L, float R) Read(int age) => samples[(head + Capacity - age) % Capacity];

    // Use elapsed time so a slow poll cannot stretch the time axis.
    internal void Push(float left, float right, long milliseconds)
    {
        left = float.IsFinite(left) ? Math.Clamp(left, 0f, 1f) : 0f;
        right = float.IsFinite(right) ? Math.Clamp(right, 0f, 1f) : 0f;
        long bucket = milliseconds / BucketMs;
        int advance = lastBucket < 0 ? 0 : (int)Math.Clamp(bucket - lastBucket, 0, Capacity);
        lastBucket = bucket;
        if (remaining > 0 && advance > 0)
        {
            for (int i = 0; i < advance; i++)
            {
                head = (head + 1) % Capacity;
                samples[head] = default;
            }
            remaining = Math.Max(0, remaining - advance);
            dirty = true;
        }
        if (left > 0.001f || right > 0.001f)
        {
            var current = samples[head];
            samples[head] = (Math.Max(left, current.L), Math.Max(right, current.R));
            remaining = Capacity;
            dirty = true;
        }
        if (dirty && (!reducedMotion || milliseconds - lastDraw >= 500))
        {
            lastDraw = milliseconds;
            dirty = false;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth - 4, h = ActualHeight, mid = h / 2;
        if (w < 10 || h < 10) return;
        if (!resourcesReady) RefreshResources();
        var grid = gridPen!;
        for (int i = 0; i <= 16; i++)
        {
            double x = Math.Round(i * (w - 1) / 16) + 0.5;
            if (i % 2 == 0) dc.DrawLine(grid, new Point(x, 0), new Point(x, h));
            else dc.DrawLine(grid, new Point(x, mid - 3), new Point(x, mid + 3));
        }
        for (int i = 1; i <= 3; i++)
            dc.DrawLine(grid, new Point(0, h * i / 4), new Point(w, h * i / 4));

        if (remaining > 0)
        {
            DrawChannel(true, leftFillBrush!, leftGlowPen!, leftEdgePen!, leftTipBrush!);
            DrawChannel(false, rightFillBrush!, rightGlowPen!, rightEdgePen!, rightTipBrush!);
        }
        dc.DrawLine(centerPen!, new Point(0, mid), new Point(w, mid));

        void DrawChannel(bool left, Brush brush, Pen glowPen, Pen edgePen, Brush tipBrush)
        {
            double step = w / (Capacity - 1);
            double span = (mid - 1) * (left ? -1 : 1);
            var shape = new StreamGeometry();
            using (var ctx = shape.Open())
            {
                ctx.BeginFigure(new Point(0, mid), true, true);
                for (int i = 0; i < Capacity; i++)
                {
                    var sample = Read(Capacity - 1 - i);
                    // Square-root amplitude keeps quieter peaks legible at small heights.
                    double level = Math.Sqrt(Math.Clamp(left ? sample.L : sample.R, 0, 1));
                    ctx.LineTo(new Point(step * i, mid + span * level), i > 0, false);
                }
                ctx.LineTo(new Point(w, mid), false, false);
            }
            shape.Freeze();
            bool contrast = ThemeService.UsesHighContrast;
            if (!contrast) dc.PushOpacityMask(left ? UpperMask : LowerMask);
            dc.DrawGeometry(brush, null, shape);
            if (!contrast)
            {
                dc.Pop();
                dc.PushOpacity(.13);
                dc.DrawGeometry(null, glowPen, shape);
                dc.Pop();
            }
            dc.DrawGeometry(null, edgePen, shape);
            double latest = left ? Read(0).L : Read(0).R;
            if (latest <= .001) return;
            var tip = new Point(w, mid + span * Math.Sqrt(Math.Min(1, latest)));
            dc.DrawEllipse(tipBrush, tipBorderPen, tip, 3.5, 3.5);
        }
    }
}
