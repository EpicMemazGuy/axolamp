using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Axola.Controls;

/// <summary>
/// Background dot field for the audio-only view. It stays calm when idle.
/// While audio plays, its dots drift, fade in and out, and grow and shrink with the beat.
/// The timer runs only while the control is active and visible.
/// </summary>
public sealed class BeatField : FrameworkElement
{
    private struct Dot
    {
        public double X;
        public double Y;
        public double Phase;
        public double Phase2;
        public double RadiusFactor;
        public double OpacityFactor;
        public bool Accent;
    }

    private const int PaletteLevels = 24;

    private readonly DispatcherTimer _timer;
    private Dot[] _dots = Array.Empty<Dot>();
    private double _builtWidth = -1;
    private double _builtHeight = -1;
    private int _builtSeed;
    private double _builtSpacing;
    private double _builtDensity;
    private double _builtDotRadius;

    private double _clock;
    private double _level;
    private double _targetLevel;

    private Brush[] _whitePalette = Array.Empty<Brush>();
    private Brush[] _accentPalette = Array.Empty<Brush>();
    private Brush? _cachedDotBrush;
    private Brush? _cachedAccentBrush;

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(BeatField),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnActiveChanged));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(BeatField),
        new FrameworkPropertyMetadata(0.0, OnLevelChanged));

    public static readonly DependencyProperty DotBrushProperty = DependencyProperty.Register(
        nameof(DotBrush), typeof(Brush), typeof(BeatField),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(BeatField),
        new FrameworkPropertyMetadata(Brushes.IndianRed, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(BeatField),
        new FrameworkPropertyMetadata(42.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SeedProperty = DependencyProperty.Register(
        nameof(Seed), typeof(int), typeof(BeatField),
        new FrameworkPropertyMetadata(11, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DensityProperty = DependencyProperty.Register(
        nameof(Density), typeof(double), typeof(BeatField),
        new FrameworkPropertyMetadata(0.58, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxOpacityProperty = DependencyProperty.Register(
        nameof(MaxOpacity), typeof(double), typeof(BeatField),
        new FrameworkPropertyMetadata(0.55, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DotRadiusProperty = DependencyProperty.Register(
        nameof(DotRadius), typeof(double), typeof(BeatField),
        new FrameworkPropertyMetadata(1.9, FrameworkPropertyMetadataOptions.AffectsRender));

    public BeatField()
    {
        IsHitTestVisible = false;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
        _timer.Tick += (_, _) => OnTick();
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public Brush DotBrush
    {
        get => (Brush)GetValue(DotBrushProperty);
        set => SetValue(DotBrushProperty, value);
    }

    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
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

    private static void OnActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var field = (BeatField)d;
        if (!field.IsActive)
        {
            field._level = 0;
            field._targetLevel = 0;
        }
        field.UpdateTimer();
        field.InvalidateVisual();
    }

    private static void OnLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var field = (BeatField)d;
        double value = (double)e.NewValue;
        field._targetLevel = double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Clamp(value, 0, 1);
    }

    private void UpdateTimer()
    {
        if (IsActive && IsVisible && IsLoaded)
        {
            if (!_timer.IsEnabled) _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void OnTick()
    {
        _clock += 0.04;
        double rate = _targetLevel > _level ? 0.5 : 0.11;
        _level += (_targetLevel - _level) * rate;
        if (_level < 0.0005) _level = 0;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 4 || h < 4) return;

        EnsureDots(w, h);
        EnsurePalettes();
        if (_dots.Length == 0) return;

        bool active = IsActive;
        double energy = active ? Math.Clamp(_level, 0, 1) : 0.0;
        double t = active ? _clock : 0.0;
        double maxOpacity = Math.Clamp(MaxOpacity, 0, 1);
        double cx = w * 0.5;
        double cy = h * 0.5;

        for (int i = 0; i < _dots.Length; i++)
        {
            ref readonly Dot dot = ref _dots[i];
            double dx = dot.X - cx;
            double dy = dot.Y - cy;
            double distance = Math.Sqrt(dx * dx + dy * dy);

            double shimmer = 0.5 + 0.5 * Math.Sin(t * 1.15 + dot.Phase);
            double ripple = 0.5 + 0.5 * Math.Sin(t * 2.9 - distance * 0.016 + dot.Phase2);

            double alpha = dot.OpacityFactor * maxOpacity * (0.32 + 0.48 * shimmer + energy * (0.55 + 0.70 * ripple));
            if (active && energy < 0.02) alpha += 0.06 * shimmer;
            if (alpha <= 0.015) continue;
            if (alpha > 0.92) alpha = 0.92;

            double accentBoost = dot.Accent ? 1.25 : 1.0;
            double scale = 1.0
                           + (active ? 0.34 * shimmer : 0.0)
                           + energy * accentBoost * (0.85 + 1.55 * ripple);
            double radius = _builtDotRadius * dot.RadiusFactor * scale;

            double moveX = 0;
            double moveY = 0;
            if (active)
            {
                double motion = 2.5 + 11.0 * energy;
                moveX = Math.Sin(t * 0.72 + dot.Phase) * motion * 0.55
                        + (dx / Math.Max(1.0, distance)) * energy * ripple * 7.0;
                moveY = Math.Cos(t * 0.61 + dot.Phase2) * motion * 0.55
                        + (dy / Math.Max(1.0, distance)) * energy * ripple * 7.0;
            }

            int level = (int)(alpha * PaletteLevels);
            if (level < 0) level = 0;
            if (level >= PaletteLevels) level = PaletteLevels - 1;
            Brush brush = dot.Accent ? _accentPalette[level] : _whitePalette[level];
            dc.DrawEllipse(brush, null, new Point(dot.X + moveX, dot.Y + moveY), radius, radius);
        }
    }

    private void EnsureDots(double w, double h)
    {
        double spacing = Math.Max(16.0, Spacing);
        int seed = Seed;
        double density = Math.Clamp(Density, 0.0, 1.0);
        double dotRadius = Math.Max(0.6, DotRadius);

        if (Math.Abs(w - _builtWidth) < 0.5 && Math.Abs(h - _builtHeight) < 0.5
            && seed == _builtSeed && Math.Abs(spacing - _builtSpacing) < 0.01
            && Math.Abs(density - _builtDensity) < 0.0001 && Math.Abs(dotRadius - _builtDotRadius) < 0.001)
            return;

        _builtWidth = w;
        _builtHeight = h;
        _builtSeed = seed;
        _builtSpacing = spacing;
        _builtDensity = density;
        _builtDotRadius = dotRadius;

        int cols = (int)Math.Ceiling(w / spacing) + 1;
        int rows = (int)Math.Ceiling(h / spacing) + 1;
        double offsetX = (w - (cols - 1) * spacing) * 0.5;
        double offsetY = (h - (rows - 1) * spacing) * 0.5;
        var list = new List<Dot>(Math.Max(16, (int)(cols * rows * density)));
        uint seedValue = (uint)(seed * 2654435761u + 97u);

        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < cols; i++)
            {
                uint hash = (uint)(i * 374761393 + j * 668265263) + seedValue;
                hash = (hash ^ (hash >> 13)) * 1274126177u;
                hash ^= hash >> 16;
                double keep = (hash & 0xFFFF) / 65535.0;
                if (keep >= density) continue;

                uint hash2 = hash * 2246822519u + 3266489917u;
                hash2 = (hash2 ^ (hash2 >> 15)) * 2246822519u;
                hash2 ^= hash2 >> 13;
                double r2 = (hash2 & 0xFFFF) / 65535.0;
                double r3 = ((hash2 >> 16) & 0xFFFF) / 65535.0;

                double x = offsetX + i * spacing + (r2 - 0.5) * spacing * 0.3;
                double y = offsetY + j * spacing + (r3 - 0.5) * spacing * 0.3;
                bool accent = ((hash2 >> 5) % 23u) == 0u;

                list.Add(new Dot
                {
                    X = x,
                    Y = y,
                    Phase = r2 * Math.PI * 2.0,
                    Phase2 = r3 * Math.PI * 2.0,
                    RadiusFactor = 0.62 + 0.68 * r3,
                    OpacityFactor = 0.45 + 0.55 * r2,
                    Accent = accent
                });
            }
        }
        _dots = list.ToArray();
    }

    private void EnsurePalettes()
    {
        if (ReferenceEquals(_cachedDotBrush, DotBrush) && ReferenceEquals(_cachedAccentBrush, AccentBrush)
            && _whitePalette.Length == PaletteLevels && _accentPalette.Length == PaletteLevels)
            return;

        _cachedDotBrush = DotBrush;
        _cachedAccentBrush = AccentBrush;
        _whitePalette = BuildPalette(DotBrush is SolidColorBrush white ? white.Color : Colors.White);
        _accentPalette = BuildPalette(AccentBrush is SolidColorBrush accent ? accent.Color : Color.FromRgb(0xD7, 0x19, 0x21));
    }

    private static Brush[] BuildPalette(Color color)
    {
        var brushes = new Brush[PaletteLevels];
        for (int i = 0; i < PaletteLevels; i++)
        {
            byte a = (byte)Math.Round((i + 1) / (double)PaletteLevels * 0.94 * 255.0);
            var brush = new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B));
            brush.Freeze();
            brushes[i] = brush;
        }
        return brushes;
    }
}
