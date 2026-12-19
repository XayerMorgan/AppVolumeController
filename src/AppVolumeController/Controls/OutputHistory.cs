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
    private static readonly Brush UpperMask = MakeMask(true);
    private static readonly Brush LowerMask = MakeMask(false);

    private static Brush MakeMask(bool top)
    {
        var mask = new LinearGradientBrush(Color.FromArgb(175, 0, 0, 0), Color.FromArgb(31, 0, 0, 0), top ? 90 : 270);
        mask.Freeze();
        return mask;
    }

    public OutputHistory()
    {
        IsHitTestVisible = false;
        Loaded += (_, _) => { ThemeService.Changed += ApplyTheme; ApplyTheme(); };
        Unloaded += (_, _) => ThemeService.Changed -= ApplyTheme;
    }

    private void ApplyTheme()
    {
        reducedMotion = !SystemParameters.ClientAreaAnimation || ThemeService.UsesHighContrast;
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
        Brush BrushFor(string key) => (Brush)FindResource(key);
        var grid = new Pen(BrushFor("HairlineBrush"), 1);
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
            DrawChannel(true, BrushFor("HistoryLeftBrush"));
            DrawChannel(false, BrushFor("HistoryRightBrush"));
        }
        dc.DrawLine(new Pen(BrushFor("LineStrongBrush"), 1), new Point(0, mid), new Point(w, mid));

        void DrawChannel(bool left, Brush brush)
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
                dc.DrawGeometry(null, new Pen(brush, 5) { LineJoin = PenLineJoin.Round }, shape);
                dc.Pop();
            }
            var edge = new Pen(brush, 1.5) { LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, edge, shape);
            double latest = left ? Read(0).L : Read(0).R;
            if (latest <= .001) return;
            var tip = new Point(w, mid + span * Math.Sqrt(Math.Min(1, latest)));
            dc.DrawEllipse(BrushFor(left ? "LeftBrush" : "RightBrush"),
                new Pen(BrushFor("Surface1Brush"), 1), tip, 3.5, 3.5);
        }
    }
}
