using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Axola.Controls;

/// <summary>
/// Small time entry field drawn by the app itself. It accepts digits and colons, so it does not
/// depend on the system input language or culture data.
/// </summary>
public sealed class TimeInput : FrameworkElement
{
    private readonly DispatcherTimer _caretTimer;
    private bool _caretOn = true;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(TimeInput),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(
        nameof(Background), typeof(Brush), typeof(TimeInput),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(
        nameof(BorderBrush), typeof(Brush), typeof(TimeInput),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
        nameof(Foreground), typeof(Brush), typeof(TimeInput),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontFamilyProperty = DependencyProperty.Register(
        nameof(FontFamily), typeof(FontFamily), typeof(TimeInput),
        new FrameworkPropertyMetadata(new FontFamily("Consolas"), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = DependencyProperty.Register(
        nameof(FontSize), typeof(double), typeof(TimeInput),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public event EventHandler? SubmitRequested;
    public event EventHandler? CancelRequested;

    public TimeInput()
    {
        Focusable = true;
        Cursor = Cursors.IBeam;
        Height = 44;
        MinWidth = 120;
        _caretTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
        _caretTimer.Tick += (_, _) =>
        {
            _caretOn = !_caretOn;
            InvalidateVisual();
        };
        GotKeyboardFocus += (_, _) =>
        {
            _caretOn = true;
            _caretTimer.Start();
            InvalidateVisual();
        };
        LostKeyboardFocus += (_, _) =>
        {
            _caretTimer.Stop();
            InvalidateVisual();
        };
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, (value ?? string.Empty).Length > 12 ? value![..12] : (value ?? string.Empty));
    }

    public Brush Background
    {
        get => (Brush)GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public Brush BorderBrush
    {
        get => (Brush)GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        e.Handled = true;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Enter)
        {
            SubmitRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            CancelRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Back)
        {
            string current = Text;
            if (current.Length > 0) Text = current[..^1];
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete)
        {
            Text = string.Empty;
            e.Handled = true;
            return;
        }

        char? typed = null;
        if (e.Key >= Key.D0 && e.Key <= Key.D9) typed = (char)('0' + (e.Key - Key.D0));
        else if (e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9) typed = (char)('0' + (e.Key - Key.NumPad0));
        else if (e.Key is Key.OemSemicolon or Key.Oem1 or Key.OemPeriod or Key.Decimal) typed = ':';
        if (typed.HasValue && Text.Length < 12)
        {
            Text += typed.Value;
            e.Handled = true;
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        bool focused = IsKeyboardFocused;
        var background = Background ?? Brushes.Transparent;
        var border = focused ? (Foreground ?? Brushes.White) : (BorderBrush ?? Brushes.Gray);
        dc.DrawRoundedRectangle(background, new Pen(border, focused ? 1.4 : 1.0), new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1)), 14, 14);

        var typeface = new Typeface(FontFamily ?? new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var text = new FormattedText(Text ?? string.Empty, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, FontSize, Foreground ?? Brushes.White, pixelsPerDip);
        double x = 12;
        double y = (h - text.Height) / 2.0;
        dc.DrawText(text, new Point(x, y));

        if (focused && _caretOn)
        {
            double caretX = x + text.WidthIncludingTrailingWhitespace + 1;
            dc.DrawLine(new Pen(Foreground ?? Brushes.White, 1.4), new Point(caretX, y + 3), new Point(caretX, y + text.Height - 3));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TimeInputAutomationPeer(this);

    private sealed class TimeInputAutomationPeer : FrameworkElementAutomationPeer, IValueProvider
    {
        public TimeInputAutomationPeer(TimeInput owner) : base(owner) { }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Edit;

        protected override string GetClassNameCore() => "TimeInput";

        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Value ? this : base.GetPattern(patternInterface);

        public bool IsReadOnly => false;

        public string Value => ((TimeInput)Owner).Text;

        public void SetValue(string value)
        {
            var owner = (TimeInput)Owner;
            string old = owner.Text;
            owner.Text = value ?? string.Empty;
            RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, old, owner.Text);
        }
    }
}
