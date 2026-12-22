using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace Axola.Controls;

/// <summary>Circular audio-only visual. Its timer runs only while audio is playing and the control is visible.</summary>
public sealed class AudioGroove : FrameworkElement
{
    private readonly DispatcherTimer _timer;
    private double _phase;

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(AudioGroove),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnActiveChanged));

    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(AudioGroove),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(AudioGroove),
        new FrameworkPropertyMetadata(Brushes.IndianRed, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
        nameof(RingBrush), typeof(Brush), typeof(AudioGroove),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), FrameworkPropertyMetadataOptions.AffectsRender));

    public AudioGroove()
    {
        IsHitTestVisible = false;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) =>
        {
            _phase += 0.12;
            InvalidateVisual();
        };
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public Brush BarBrush
    {
        get => (Brush)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public Brush RingBrush
    {
        get => (Brush)GetValue(RingBrushProperty);
        set => SetValue(RingBrushProperty, value);
    }

    private static void OnActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((AudioGroove)d).UpdateTimer();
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
            if (IsLoaded) InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        double min = Math.Min(w, h);
        if (min < 60) return;
        var center = new Point(w / 2.0, h / 2.0);
        double inner = min * 0.30;
        double maxLen = min * 0.10;
        const double barWidth = 3.6;

        var ringPen = new Pen(RingBrush, 1.0);
        dc.DrawEllipse(null, ringPen, center, inner - 12, inner - 12);
        dc.DrawEllipse(null, ringPen, center, inner + maxLen + 12, inner + maxLen + 12);

        const int bars = 64;
        for (int i = 0; i < bars; i++)
        {
            double angle = (i / (double)bars) * Math.PI * 2.0 - Math.PI / 2.0;
            double amp;
            if (IsActive)
            {
                double a = Math.Abs(Math.Sin(_phase * 1.6 + i * 0.37) * 0.62 + Math.Sin(_phase * 0.73 + i * 0.83) * 0.38);
                double shape = 0.62 + 0.38 * Math.Abs(Math.Sin(angle * 2.0 + _phase * 0.45));
                amp = (0.14 + 0.86 * a) * shape;
            }
            else
            {
                amp = 0.16 + 0.12 * Math.Abs(Math.Sin(i * 0.9));
            }

            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            double r1 = inner + maxLen * amp;
            var p0 = new Point(center.X + cos * inner, center.Y + sin * inner);
            var p1 = new Point(center.X + cos * r1, center.Y + sin * r1);
            bool accent = IsActive ? i % 8 == 0 : i % 16 == 0;
            var pen = new Pen(accent ? AccentBrush : BarBrush, accent ? barWidth + 0.8 : barWidth)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            dc.DrawLine(pen, p0, p1);
        }
    }
}
