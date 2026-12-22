using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Axola.Controls;

public enum IconKind
{
    Play, Pause, Stop, Previous, Next, Shuffle, Repeat, RepeatOne,
    VolumeHigh, VolumeMute, VolumeLow, Fullscreen, FullscreenExit,
    Folder, File, Film, Music, Sliders, Subtitles, Camera, Close, Minimize,
    Maximize, Restore, ChevronLeft, ChevronRight, ChevronDown, Info, Trash,
    Plus, Check, Clock, Palette, Monitor, External, Replay, Dot, List, Sun, Moon,
    Pin, PiP, Keyboard
}

/// <summary>Small vector icon set drawn from geometry. Icons inherit their parent's Foreground brush.</summary>
public sealed class Icon : FrameworkElement
{
    private readonly record struct IconDef(Geometry Geometry, bool Filled);

    private static readonly Dictionary<IconKind, IconDef> Defs = BuildDefs();

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(IconKind), typeof(Icon),
        new FrameworkPropertyMetadata(IconKind.Play, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(Icon),
        new FrameworkPropertyMetadata(1.8, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner(typeof(Icon),
            new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public Icon()
    {
        Width = 18;
        Height = 18;
        IsHitTestVisible = false;
        Focusable = false;
    }

    public IconKind Kind
    {
        get => (IconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public double StrokeThickness
    {
        get => (double)GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        if (!Defs.TryGetValue(Kind, out var def)) return;
        var brush = Foreground ?? Brushes.White;
        double stroke = Math.Max(0.4, StrokeThickness);
        double inset = def.Filled ? 0.4 : stroke / 2.0 + 0.3;
        double scale = Math.Min((ActualWidth - inset * 2) / 24.0, (ActualHeight - inset * 2) / 24.0);
        if (scale <= 0) scale = Math.Min(ActualWidth, ActualHeight) / 24.0;
        if (scale <= 0) return;

        double tx = (ActualWidth - 24.0 * scale) / 2.0;
        double ty = (ActualHeight - 24.0 * scale) / 2.0;
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, tx, ty));
        if (def.Filled)
        {
            dc.DrawGeometry(brush, null, def.Geometry);
        }
        else
        {
            var pen = new Pen(brush, stroke / scale)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                DashCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            dc.DrawGeometry(null, pen, def.Geometry);
        }
        dc.Pop();
    }

    private static Geometry G(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    private static IconDef F(string data) => new(G(data), true);
    private static IconDef S(string data) => new(G(data), false);

    private static Dictionary<IconKind, IconDef> BuildDefs() => new()
    {
        [IconKind.Play] = F("M 8,5 L 19,12 L 8,19 Z"),
        [IconKind.Pause] = F("M 6.5,5 L 10,5 L 10,19 L 6.5,19 Z M 14,5 L 17.5,5 L 17.5,19 L 14,19 Z"),
        [IconKind.Stop] = F("M 6.5,6.5 L 17.5,6.5 L 17.5,17.5 L 6.5,17.5 Z"),
        [IconKind.Previous] = F("M 5.5,5.5 L 8,5.5 L 8,18.5 L 5.5,18.5 Z M 18.5,5.5 L 9.5,12 L 18.5,18.5 Z"),
        [IconKind.Next] = F("M 16,5.5 L 18.5,5.5 L 18.5,18.5 L 16,18.5 Z M 5.5,5.5 L 14.5,12 L 5.5,18.5 Z"),
        [IconKind.Shuffle] = S("M 3,7 L 7,7 C 11.5,7 12.5,17 17,17 L 21,17 M 17,13 L 21,17 L 17,21 M 3,17 L 7,17 C 9,17 10.4,15.8 11.6,14.2 M 12.4,9.8 C 13.6,8.2 15,7 17,7 L 21,7 M 17,3 L 21,7 L 17,11"),
        [IconKind.Repeat] = S("M 17,3 L 21,7 L 17,11 M 21,7 L 8,7 C 5.8,7 4,8.8 4,11 L 4,12 M 7,21 L 3,17 L 7,13 M 3,17 L 16,17 C 18.2,17 20,15.2 20,13 L 20,12"),
        [IconKind.RepeatOne] = S("M 17,3 L 21,7 L 17,11 M 21,7 L 8,7 C 5.8,7 4,8.8 4,11 L 4,12 M 7,21 L 3,17 L 7,13 M 3,17 L 16,17 C 18.2,17 20,15.2 20,13 L 20,12 M 11,10.5 L 12.5,9.5 L 12.5,15 M 11,15 L 14,15"),
        [IconKind.VolumeHigh] = S("M 3.5,9 L 7.5,9 L 12.5,5 L 12.5,19 L 7.5,15 L 3.5,15 Z M 16,9.2 C 17.4,10.7 17.4,13.3 16,14.8 M 18.5,6.8 C 21.2,9.7 21.2,14.3 18.5,17.2"),
        [IconKind.VolumeMute] = S("M 3.5,9 L 7.5,9 L 12.5,5 L 12.5,19 L 7.5,15 L 3.5,15 Z M 16,9.5 L 21,14.5 M 21,9.5 L 16,14.5"),
        [IconKind.VolumeLow] = S("M 3.5,9 L 7.5,9 L 12.5,5 L 12.5,19 L 7.5,15 L 3.5,15 Z M 16,9.5 C 17.2,10.8 17.2,13.2 16,14.5"),
        [IconKind.Fullscreen] = S("M 4,9 L 4,4 L 9,4 M 15,4 L 20,4 L 20,9 M 20,15 L 20,20 L 15,20 M 9,20 L 4,20 L 4,15"),
        [IconKind.FullscreenExit] = S("M 9,4 L 9,9 L 4,9 M 20,9 L 15,9 L 15,4 M 15,20 L 15,15 L 20,15 M 4,15 L 9,15 L 9,20"),
        [IconKind.Folder] = S("M 3,7 C 3,5.9 3.9,5 5,5 L 9.2,5 L 11.2,7.4 L 19,7.4 C 20.1,7.4 21,8.3 21,9.4 L 21,17 C 21,18.1 20.1,19 19,19 L 5,19 C 3.9,19 3,18.1 3,17 Z"),
        [IconKind.File] = S("M 6,3.5 L 13.5,3.5 L 18.5,8.5 L 18.5,20.5 L 6,20.5 Z M 13.5,3.5 L 13.5,8.5 L 18.5,8.5"),
        [IconKind.Film] = S("M 4,5 L 20,5 L 20,19 L 4,19 Z M 8,5 L 8,19 M 16,5 L 16,19 M 4,9 L 8,9 M 4,15 L 8,15 M 16,9 L 20,9 M 16,15 L 20,15"),
        [IconKind.Music] = S("M 9.5,18 L 9.5,6.2 L 19,4 L 19,16 M 9.5,18 A 2.5,2.5 0 1 1 4.5,18 A 2.5,2.5 0 1 1 9.5,18 M 19,16 A 2.5,2.5 0 1 1 14,16 A 2.5,2.5 0 1 1 19,16"),
        [IconKind.Sliders] = S("M 4,7 L 12,7 M 16,7 L 20,7 M 4,17 L 7,17 M 11,17 L 20,17 M 14,5 A 2,2 0 1 0 14,9 A 2,2 0 1 0 14,5 M 9,15 A 2,2 0 1 0 9,19 A 2,2 0 1 0 9,15"),
        [IconKind.Subtitles] = S("M 3.5,5.5 L 20.5,5.5 L 20.5,18.5 L 3.5,18.5 Z M 7,10.5 L 11.5,10.5 M 14,10.5 L 17,10.5 M 7,14.5 L 10,14.5 M 12.5,14.5 L 17,14.5"),
        [IconKind.Camera] = S("M 3.5,8 L 7.5,8 L 9,6 L 15,6 L 16.5,8 L 20.5,8 L 20.5,19 L 3.5,19 Z M 12,9.6 A 3,3 0 1 0 12,15.6 A 3,3 0 1 0 12,9.6"),
        [IconKind.Close] = S("M 6,6 L 18,18 M 18,6 L 6,18"),
        [IconKind.Minimize] = S("M 6,12 L 18,12"),
        [IconKind.Maximize] = S("M 6,6 L 18,6 L 18,18 L 6,18 Z"),
        [IconKind.Restore] = S("M 8.5,8.5 L 18,8.5 L 18,18 L 8.5,18 Z M 5.5,15.5 L 5.5,5.5 L 15.5,5.5 L 15.5,8.5"),
        [IconKind.ChevronLeft] = S("M 14.5,5.5 L 8,12 L 14.5,18.5"),
        [IconKind.ChevronRight] = S("M 9.5,5.5 L 16,12 L 9.5,18.5"),
        [IconKind.ChevronDown] = S("M 6,9.5 L 12,16 L 18,9.5"),
        [IconKind.Info] = S("M 12,3 A 9,9 0 1 0 12,21 A 9,9 0 1 0 12,3 M 12,11 L 12,16.5 M 12,7.6 L 12,7.7"),
        [IconKind.Trash] = S("M 4,7 L 20,7 M 9.5,7 L 9.5,4.5 L 14.5,4.5 L 14.5,7 M 6.5,7 L 7.5,20 L 16.5,20 L 17.5,7 M 10,10.5 L 10,16.5 M 14,10.5 L 14,16.5"),
        [IconKind.Plus] = S("M 12,5 L 12,19 M 5,12 L 19,12"),
        [IconKind.Check] = S("M 5,12.5 L 10,17.5 L 19,7"),
        [IconKind.Clock] = S("M 12,3 A 9,9 0 1 0 12,21 A 9,9 0 1 0 12,3 M 12,7.5 L 12,12 L 15.5,14"),
        [IconKind.Palette] = S("M 12,3 A 9,9 0 1 0 12,21 C 13.6,21 14.2,19.8 14.2,18.8 C 14.2,17.3 15.2,16.8 16.7,16.8 L 18.4,16.8 C 20,16.8 21,15.6 21,13.8 C 21,7.8 17,3 12,3 M 7.5,11.2 L 7.6,11.2 M 10.2,7.4 L 10.3,7.4 M 15.2,8 L 15.3,8 M 18,12.2 L 18.1,12.2"),
        [IconKind.Monitor] = S("M 3.5,5 L 20.5,5 L 20.5,17 L 3.5,17 Z M 8,21 L 16,21 M 12,17 L 12,21"),
        [IconKind.External] = S("M 14,4 L 20,4 L 20,10 M 20,4 L 11,13 M 10,6 L 5,6 L 5,19 L 18,19 L 18,14"),
        [IconKind.Replay] = S("M 20,12 A 8,8 0 1 1 17.6,6.3 M 18,3 L 18,7 L 14,7"),
        [IconKind.Dot] = F("M 12,8 A 4,4 0 1 0 12,16 A 4,4 0 1 0 12,8"),
        [IconKind.List] = S("M 4,7 L 20,7 M 4,12 L 20,12 M 4,17 L 14,17"),
        [IconKind.Sun] = S("M 12,8 A 4,4 0 1 0 12,16 A 4,4 0 1 0 12,8 M 12,2.5 L 12,4.5 M 12,19.5 L 12,21.5 M 2.5,12 L 4.5,12 M 19.5,12 L 21.5,12 M 5.3,5.3 L 6.7,6.7 M 17.3,17.3 L 18.7,18.7 M 18.7,5.3 L 17.3,6.7 M 6.7,17.3 L 5.3,18.7"),
        [IconKind.Moon] = S("M 20.5,14.5 A 8.8,8.8 0 1 1 9.5,3.5 A 7.0,7.0 0 0 0 20.5,14.5 Z"),
        [IconKind.Pin] = S("M 9,3.5 L 15,3.5 L 14,9 L 17.5,12.5 L 17,14 L 13,14 L 12,21 L 11,14 L 7,14 L 6.5,12.5 L 10,9 Z"),
        [IconKind.PiP] = S("M 3.5,5 L 20.5,5 L 20.5,19 L 3.5,19 Z M 12.5,12 L 18,12 L 18,16.5 L 12.5,16.5 Z"),
        [IconKind.Keyboard] = S("M 3,7 L 21,7 L 21,17 L 3,17 Z M 6.5,10.5 L 7.5,10.5 M 10,10.5 L 11,10.5 M 13.5,10.5 L 14.5,10.5 M 17,10.5 L 18,10.5 M 7,14 L 17,14")
    };
}
