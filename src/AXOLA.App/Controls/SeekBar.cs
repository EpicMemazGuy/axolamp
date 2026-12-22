using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Axola.Controls;

/// <summary>Lightweight draggable bar used for seeking and volume.</summary>
public sealed class SeekBar : FrameworkElement
{
    private const double SidePad = 7.0;
    private const double Knob = 7.0;
    private bool _dragging;

    private static Brush Frozen(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(SeekBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, null, CoerceValue));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(SeekBar),
        new FrameworkPropertyMetadata(Frozen(0x38, 0xFF, 0xFF, 0xFF), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillBrushProperty = DependencyProperty.Register(
        nameof(FillBrush), typeof(Brush), typeof(SeekBar),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThumbBrushProperty = DependencyProperty.Register(
        nameof(ThumbBrush), typeof(Brush), typeof(SeekBar),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TickBrushProperty = DependencyProperty.Register(
        nameof(TickBrush), typeof(Brush), typeof(SeekBar),
        new FrameworkPropertyMetadata(Frozen(0x66, 0xFF, 0xFF, 0xFF), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowTicksProperty = DependencyProperty.Register(
        nameof(ShowTicks), typeof(bool), typeof(SeekBar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public SeekBar()
    {
        Height = 24;
        Focusable = true;
        Cursor = Cursors.Hand;
        IsEnabledChanged += (_, _) => InvalidateVisual();
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetCurrentValue(ValueProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush FillBrush
    {
        get => (Brush)GetValue(FillBrushProperty);
        set => SetValue(FillBrushProperty, value);
    }

    public Brush ThumbBrush
    {
        get => (Brush)GetValue(ThumbBrushProperty);
        set => SetValue(ThumbBrushProperty, value);
    }

    public Brush TickBrush
    {
        get => (Brush)GetValue(TickBrushProperty);
        set => SetValue(TickBrushProperty, value);
    }

    public bool ShowTicks
    {
        get => (bool)GetValue(ShowTicksProperty);
        set => SetValue(ShowTicksProperty, value);
    }

    /// <summary>Fires while the user drags or clicks. The value is a fraction from 0 to 1.</summary>
    public event EventHandler<double>? ValueChanging;

    /// <summary>Fires when the user finishes a drag or click.</summary>
    public event EventHandler<double>? ValueCommitted;

    private static object CoerceValue(DependencyObject d, object value)
    {
        double v = (double)value;
        if (double.IsNaN(v) || double.IsInfinity(v)) return 0.0;
        return Math.Clamp(v, 0.0, 1.0);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsEnabled) return;
        Focus();
        _dragging = CaptureMouse();
        SetFromX(e.GetPosition(this).X, true);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) SetFromX(e.GetPosition(this).X, true);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        SetFromX(e.GetPosition(this).X, true);
        _dragging = false;
        ReleaseMouseCapture();
        InvalidateVisual();
        ValueCommitted?.Invoke(this, Value);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_dragging) return;
        _dragging = false;
        InvalidateVisual();
        ValueCommitted?.Invoke(this, Value);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!IsEnabled) return;
        double next = Math.Clamp(Value + (e.Delta > 0 ? 0.02 : -0.02), 0.0, 1.0);
        Value = next;
        ValueChanging?.Invoke(this, next);
        ValueCommitted?.Invoke(this, next);
        e.Handled = true;
    }

    /// <summary>Converts a horizontal position in the bar to a fraction from 0 to 1.</summary>
    public double FractionAtX(double x)
    {
        double usable = Math.Max(1.0, ActualWidth - SidePad * 2);
        return Math.Clamp((x - SidePad) / usable, 0.0, 1.0);
    }

    private void SetFromX(double x, bool notify)
    {
        double usable = Math.Max(1.0, ActualWidth - SidePad * 2);
        double v = Math.Clamp((x - SidePad) / usable, 0.0, 1.0);
        Value = v;
        if (notify) ValueChanging?.Invoke(this, v);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 200 : availableSize.Width;
        return new Size(w, 24);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        // Full-size transparent fill keeps the whole bar easy to hit.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (!IsEnabled) dc.PushOpacity(0.35);

        double x0 = SidePad;
        double x1 = Math.Max(x0 + 1, w - SidePad);
        double trackW = x1 - x0;
        double cy = h / 2.0;
        double trackH = 4.0;
        double value = Math.Clamp(Value, 0.0, 1.0);

        dc.DrawRoundedRectangle(TrackBrush, null, new Rect(x0, cy - trackH / 2, trackW, trackH), trackH / 2, trackH / 2);

        if (ShowTicks)
        {
            for (int i = 1; i < 4; i++)
            {
                double tx = x0 + trackW * (i / 4.0);
                dc.DrawEllipse(TickBrush, null, new Point(tx, cy), 1.2, 1.2);
            }
        }

        double fillW = trackW * value;
        if (fillW > 0.2)
        {
            double fw = Math.Max(fillW, trackH);
            dc.DrawRoundedRectangle(FillBrush, null, new Rect(x0, cy - trackH / 2, Math.Min(fw, trackW), trackH), trackH / 2, trackH / 2);
        }

        if (IsEnabled)
        {
            double tx = x0 + fillW;
            double r = _dragging ? Knob : (IsMouseOver ? Knob - 1.0 : Knob - 2.2);
            dc.DrawEllipse(ThumbBrush, null, new Point(tx, cy), r, r);
        }

        if (!IsEnabled) dc.Pop();
    }
}
