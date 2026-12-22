using System.Windows;
using System.Windows.Media;

namespace Axola.Controls;

/// <summary>Static, deterministic field of faint dots. No animation and no bitmaps.</summary>
public sealed class DotField : FrameworkElement
{
    public static readonly DependencyProperty DotBrushProperty = DependencyProperty.Register(
        nameof(DotBrush), typeof(Brush), typeof(DotField),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(DotField),
        new FrameworkPropertyMetadata(30.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SeedProperty = DependencyProperty.Register(
        nameof(Seed), typeof(int), typeof(DotField),
        new FrameworkPropertyMetadata(11, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DensityProperty = DependencyProperty.Register(
        nameof(Density), typeof(double), typeof(DotField),
        new FrameworkPropertyMetadata(0.55, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxOpacityProperty = DependencyProperty.Register(
        nameof(MaxOpacity), typeof(double), typeof(DotField),
        new FrameworkPropertyMetadata(0.28, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DotRadiusProperty = DependencyProperty.Register(
        nameof(DotRadius), typeof(double), typeof(DotField),
        new FrameworkPropertyMetadata(1.15, FrameworkPropertyMetadataOptions.AffectsRender));

    public DotField()
    {
        IsHitTestVisible = false;
    }

    public Brush DotBrush
    {
        get => (Brush)GetValue(DotBrushProperty);
        set => SetValue(DotBrushProperty, value);
    }

    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public int Seed
    {
        get => (int)GetValue(SeedProperty);
        set => SetValue(SeedProperty, value);
    }

    public double Density
    {
        get => (double)GetValue(DensityProperty);
        set => SetValue(DensityProperty, value);
    }

    public double MaxOpacity
    {
        get => (double)GetValue(MaxOpacityProperty);
        set => SetValue(MaxOpacityProperty, value);
    }

    public double DotRadius
    {
        get => (double)GetValue(DotRadiusProperty);
        set => SetValue(DotRadiusProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double spacing = Math.Max(8.0, Spacing);
        var baseColor = DotBrush is SolidColorBrush scb ? scb.Color : Colors.White;
        double maxOpacity = Math.Clamp(MaxOpacity, 0.0, 1.0);
        int density = (int)Math.Round(Math.Clamp(Density, 0.0, 1.0) * 100.0);
        double radius = Math.Max(0.5, DotRadius);

        var variants = new SolidColorBrush[4];
        for (int i = 0; i < 4; i++)
        {
            double fade = 0.25 + i * 0.25;
            byte a = (byte)Math.Clamp(baseColor.A * maxOpacity * fade, 0, 255);
            var b = new SolidColorBrush(Color.FromArgb(a, baseColor.R, baseColor.G, baseColor.B));
            b.Freeze();
            variants[i] = b;
        }

        int cols = (int)Math.Ceiling(w / spacing) + 1;
        int rows = (int)Math.Ceiling(h / spacing) + 1;
        uint seed = (uint)(Seed * 2654435761u + 97u);
        for (int j = 0; j < rows; j++)
        {
            double y = spacing * 0.5 + j * spacing;
            for (int i = 0; i < cols; i++)
            {
                uint hash = (uint)(i * 374761393 + j * 668265263) + seed;
                hash = (hash ^ (hash >> 13)) * 1274126177u;
                hash ^= hash >> 16;
                if ((int)(hash % 100u) >= density) continue;
                double x = spacing * 0.5 + i * spacing;
                int variant = (int)((hash >> 9) % 4u);
                dc.DrawEllipse(variants[variant], null, new Point(x, y), radius, radius);
            }
        }
    }
}
