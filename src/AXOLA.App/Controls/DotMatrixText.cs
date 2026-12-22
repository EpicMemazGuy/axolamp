using System.Windows;
using System.Windows.Media;

namespace Axola.Controls;

/// <summary>Vector dot-matrix text, used only for accents such as the logo and timecodes.</summary>
public sealed class DotMatrixText : FrameworkElement
{
    private static readonly Dictionary<char, string[]> Glyphs = BuildGlyphs();

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(DotMatrixText),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DotBrushProperty = DependencyProperty.Register(
        nameof(DotBrush), typeof(Brush), typeof(DotMatrixText),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OffDotBrushProperty = DependencyProperty.Register(
        nameof(OffDotBrush), typeof(Brush), typeof(DotMatrixText),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DotSizeProperty = DependencyProperty.Register(
        nameof(DotSize), typeof(double), typeof(DotMatrixText),
        new FrameworkPropertyMetadata(2.4, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(DotMatrixText),
        new FrameworkPropertyMetadata(1.4, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowOffDotsProperty = DependencyProperty.Register(
        nameof(ShowOffDots), typeof(bool), typeof(DotMatrixText),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public Brush DotBrush
    {
        get => (Brush)GetValue(DotBrushProperty);
        set => SetValue(DotBrushProperty, value);
    }

    public Brush? OffDotBrush
    {
        get => (Brush?)GetValue(OffDotBrushProperty);
        set => SetValue(OffDotBrushProperty, value);
    }

    public double DotSize
    {
        get => (double)GetValue(DotSizeProperty);
        set => SetValue(DotSizeProperty, value);
    }

    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    public bool ShowOffDots
    {
        get => (bool)GetValue(ShowOffDotsProperty);
        set => SetValue(ShowOffDotsProperty, value);
    }

    private double Unit => Math.Max(0.5, DotSize + Gap);
    private int Columns(char c) => c switch
    {
        ' ' => 2,
        ':' => 1,
        '.' => 1,
        '!' => 1,
        'I' => 5,
        _ => 5
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        var text = Text ?? string.Empty;
        if (text.Length == 0) return new Size(0, 0);
        double width = 0;
        double unit = Unit;
        foreach (var ch in text)
        {
            width += Columns(char.ToUpperInvariant(ch)) * unit + Gap * 2.0;
        }
        width = Math.Max(0, width - Gap * 2.0);
        double height = 7 * unit - Gap;
        return new Size(width, height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var text = Text ?? string.Empty;
        if (text.Length == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        double dot = DotSize;
        double gap = Gap;
        double unit = Unit;
        double radius = dot / 2.0;
        var onBrush = DotBrush ?? Brushes.White;
        var offBrush = ShowOffDots ? OffDotBrush : null;
        double x = 0;

        foreach (var raw in text)
        {
            char ch = char.ToUpperInvariant(raw);
            if (ch == ' ')
            {
                x += 2 * unit + gap * 2.0;
                continue;
            }
            if (!Glyphs.TryGetValue(ch, out var rows)) rows = Glyphs['?'];
            int cols = rows[0].Length;
            double cellW = cols * unit + gap * 2.0;
            for (int r = 0; r < 7; r++)
            {
                string row = rows[r];
                for (int c = 0; c < cols; c++)
                {
                    bool on = c < row.Length && row[c] == '1';
                    var brush = on ? onBrush : offBrush;
                    if (brush == null) continue;
                    var center = new Point(x + c * unit + radius, r * unit + radius);
                    dc.DrawEllipse(brush, null, center, radius, radius);
                }
            }
            x += cellW;
        }
    }

    private static Dictionary<char, string[]> BuildGlyphs()
    {
        var d = new Dictionary<char, string[]>
        {
            ['A'] = R("01110", "10001", "10001", "11111", "10001", "10001", "10001"),
            ['B'] = R("11110", "10001", "10001", "11110", "10001", "10001", "11110"),
            ['C'] = R("01110", "10001", "10000", "10000", "10000", "10001", "01110"),
            ['D'] = R("11110", "10001", "10001", "10001", "10001", "10001", "11110"),
            ['E'] = R("11111", "10000", "10000", "11110", "10000", "10000", "11111"),
            ['F'] = R("11111", "10000", "10000", "11110", "10000", "10000", "10000"),
            ['G'] = R("01110", "10001", "10000", "10111", "10001", "10001", "01111"),
            ['H'] = R("10001", "10001", "10001", "11111", "10001", "10001", "10001"),
            ['I'] = R("11111", "00100", "00100", "00100", "00100", "00100", "11111"),
            ['J'] = R("00111", "00010", "00010", "00010", "00010", "10010", "01100"),
            ['K'] = R("10001", "10010", "10100", "11000", "10100", "10010", "10001"),
            ['L'] = R("10000", "10000", "10000", "10000", "10000", "10000", "11111"),
            ['M'] = R("10001", "11011", "10101", "10101", "10001", "10001", "10001"),
            ['N'] = R("10001", "11001", "10101", "10011", "10001", "10001", "10001"),
            ['O'] = R("01110", "10001", "10001", "10001", "10001", "10001", "01110"),
            ['P'] = R("11110", "10001", "10001", "11110", "10000", "10000", "10000"),
            ['Q'] = R("01110", "10001", "10001", "10001", "10101", "10010", "01101"),
            ['R'] = R("11110", "10001", "10001", "11110", "10100", "10010", "10001"),
            ['S'] = R("01111", "10000", "10000", "01110", "00001", "00001", "11110"),
            ['T'] = R("11111", "00100", "00100", "00100", "00100", "00100", "00100"),
            ['U'] = R("10001", "10001", "10001", "10001", "10001", "10001", "01110"),
            ['V'] = R("10001", "10001", "10001", "10001", "10001", "01010", "00100"),
            ['W'] = R("10001", "10001", "10001", "10101", "10101", "10101", "01010"),
            ['X'] = R("10001", "10001", "01010", "00100", "01010", "10001", "10001"),
            ['Y'] = R("10001", "10001", "01010", "00100", "00100", "00100", "00100"),
            ['Z'] = R("11111", "00001", "00010", "00100", "01000", "10000", "11111"),
            ['0'] = R("01110", "10001", "10011", "10101", "11001", "10001", "01110"),
            ['1'] = R("00100", "01100", "00100", "00100", "00100", "00100", "01110"),
            ['2'] = R("01110", "10001", "00001", "00010", "00100", "01000", "11111"),
            ['3'] = R("11110", "00001", "00001", "01110", "00001", "00001", "11110"),
            ['4'] = R("00010", "00110", "01010", "10010", "11111", "00010", "00010"),
            ['5'] = R("11111", "10000", "11110", "00001", "00001", "10001", "01110"),
            ['6'] = R("00110", "01000", "10000", "11110", "10001", "10001", "01110"),
            ['7'] = R("11111", "00001", "00010", "00100", "01000", "01000", "01000"),
            ['8'] = R("01110", "10001", "10001", "01110", "10001", "10001", "01110"),
            ['9'] = R("01110", "10001", "10001", "01111", "00001", "00010", "01100"),
            [':'] = R("0", "0", "1", "0", "1", "0", "0"),
            ['.'] = R("0", "0", "0", "0", "0", "0", "1"),
            ['!'] = R("1", "1", "1", "1", "1", "0", "1"),
            ['-'] = R("00000", "00000", "00000", "11111", "00000", "00000", "00000"),
            ['/'] = R("00001", "00001", "00010", "00100", "01000", "10000", "10000"),
            ['?'] = R("01110", "10001", "00001", "00010", "00100", "00000", "00100")
        };
        return d;
    }

    private static string[] R(params string[] rows) => rows;
}
