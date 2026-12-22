using System.Windows;
using System.Windows.Media;

namespace Axola.Services;

/// <summary>Switches between the Dark and Light themes and picks the accent color.</summary>
public static class ThemeManager
{
    public static bool IsDark { get; private set; } = true;
    public static string CurrentName => IsDark ? "Dark" : "Light";
    public static string CurrentAccent { get; private set; } = "Red";
    public static event EventHandler? ThemeChanged;

    public static string NormalizeAccent(string? accent)
    {
        if (string.Equals(accent, "White", StringComparison.OrdinalIgnoreCase)) return "White";
        if (string.Equals(accent, "Mono", StringComparison.OrdinalIgnoreCase)) return "Mono";
        return "Red";
    }

    public static void Apply(string theme, string? accent = null)
    {
        IsDark = !string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase);
        if (accent != null) CurrentAccent = NormalizeAccent(accent);
        var r = Application.Current.Resources;

        if (IsDark)
        {
            SetBrush(r, "BgBrush", "#070708");
            SetBrush(r, "BgSecondaryBrush", "#0D0D0F");
            SetBrush(r, "TitleBarBrush", "#6609090A");
            SetBrush(r, "SidebarBrush", "#8C0B0B0C");
            SetBrush(r, "PanelBrush", "#B8121214");
            SetBrush(r, "PanelStrongBrush", "#D90F0F11");
            SetBrush(r, "PanelSoftBrush", "#6619191C");
            SetBrush(r, "ChipBrush", "#14FFFFFF");
            SetBrush(r, "ChipHoverBrush", "#24FFFFFF");
            SetBrush(r, "HairlineBrush", "#24FFFFFF");
            SetBrush(r, "HairlineSoftBrush", "#12FFFFFF");
            SetBrush(r, "InputBrush", "#0EFFFFFF");
            SetBrush(r, "StageGlassBrush", "#D90B0B0C");
            SetBrush(r, "StageChipBrush", "#99101012");
            SetBrush(r, "OverlayScrimBrush", "#B3000000");
            SetBrush(r, "StageBorderBrush", "#2EFFFFFF");
            SetBrush(r, "TrackBrush", "#38FFFFFF");
            SetBrush(r, "StageFrameBrush", "#000000");
            SetBrush(r, "TextPrimaryBrush", "#F4F4F0");
            SetBrush(r, "TextSecondaryBrush", "#A3A3A0");
            SetBrush(r, "TextTertiaryBrush", "#737370");
            SetBrush(r, "TextDisabledBrush", "#4C4C49");
            SetBrush(r, "InkBrush", "#0A0A0B");
            SetBrush(r, "CardBrush", "#121214");
            SetBrush(r, "SolidHoverBrush", "#FFFFFF");
            SetBrush(r, "ScrollThumbBrush", "#44FFFFFF");
            SetBrush(r, "SeekTickBrush", "#55FFFFFF");
            SetBrush(r, "OffDotBrush", "#26FFFFFF");
            SetBrush(r, "RingBrush", "#26FFFFFF");
            SetBrush(r, "AmbientDotBrush", "#FFFFFF");
            SetBrush(r, "PreviewBgBrush", "#121214");
            SetBrush(r, "AudioTileBrush", "#F0161618");
            SetBrush(r, "AudioTileBorderBrush", "#30FFFFFF");
            SetBrush(r, "ArtFrameBorderBrush", "#55FFFFFF");
            SetBrush(r, "DropCardBrush", "#0DFFFFFF");
            SetBrush(r, "DropCardBorderBrush", "#38FFFFFF");
            SetBrush(r, "DropIconBrush", "#16FFFFFF");
            SetBrush(r, "DragHintBrush", "#CC070708");

            SetLinear(r, "AmbientGradientBrush", ("#0C0A0D", 0), ("#070708", 0.55), ("#090C0C", 1));
            SetRadial(r, "AmbientGlowLeftBrush", ("#A636160F", 0), ("#4D2A1418", 0.5), ("#00000000", 1));
            SetRadial(r, "AmbientGlowRightBrush", ("#803E2A7A", 0), ("#33201B45", 0.55), ("#00000000", 1));
            SetRadial(r, "AmbientGlowBottomBrush", ("#802C5E57", 0), ("#33162F2C", 0.55), ("#00000000", 1));
            SetLinear(r, "StageBackdropBrush", ("#111013", 0), ("#09090A", 0.55), ("#0D0B0C", 1));
            SetRadial(r, "StageGlowLeftBrush", ("#B336160F", 0), ("#332A1418", 0.58), ("#00000000", 1));
            SetRadial(r, "StageGlowRightBrush", ("#993E2A7A", 0), ("#33201B45", 0.55), ("#00000000", 1));
            SetLinear(r, "PreviewGradientBrush", ("#2A1512", 0), ("#161619", 0.55), ("#25122A", 1));
            SetVertical(r, "TransportScrimBrush", ("#00000000", 0), ("#B3000000", 0.55), ("#E6000000", 1));
        }
        else
        {
            SetBrush(r, "BgBrush", "#F4F3EF");
            SetBrush(r, "BgSecondaryBrush", "#ECEBE6");
            SetBrush(r, "TitleBarBrush", "#F2F4F3EF");
            SetBrush(r, "SidebarBrush", "#F0EFEA");
            SetBrush(r, "PanelBrush", "#FFFFFF");
            SetBrush(r, "PanelStrongBrush", "#FFFFFF");
            SetBrush(r, "PanelSoftBrush", "#ECEBE6");
            SetBrush(r, "ChipBrush", "#0D000000");
            SetBrush(r, "ChipHoverBrush", "#1A000000");
            SetBrush(r, "HairlineBrush", "#26000000");
            SetBrush(r, "HairlineSoftBrush", "#14000000");
            SetBrush(r, "InputBrush", "#08000000");
            SetBrush(r, "StageGlassBrush", "#F2FFFFFF");
            SetBrush(r, "StageChipBrush", "#E6FFFFFF");
            SetBrush(r, "OverlayScrimBrush", "#66000000");
            SetBrush(r, "StageBorderBrush", "#22000000");
            SetBrush(r, "TrackBrush", "#30000000");
            SetBrush(r, "StageFrameBrush", "#ECEBE6");
            SetBrush(r, "TextPrimaryBrush", "#111113");
            SetBrush(r, "TextSecondaryBrush", "#5A5A55");
            SetBrush(r, "TextTertiaryBrush", "#85857E");
            SetBrush(r, "TextDisabledBrush", "#B3B3AC");
            SetBrush(r, "InkBrush", "#FCFCFA");
            SetBrush(r, "CardBrush", "#FFFFFF");
            SetBrush(r, "SolidHoverBrush", "#2A2A2C");
            SetBrush(r, "ScrollThumbBrush", "#3D000000");
            SetBrush(r, "SeekTickBrush", "#44000000");
            SetBrush(r, "OffDotBrush", "#29000000");
            SetBrush(r, "RingBrush", "#29000000");
            SetBrush(r, "AmbientDotBrush", "#000000");
            SetBrush(r, "PreviewBgBrush", "#ECEBE6");
            SetBrush(r, "AudioTileBrush", "#F5FFFFFF");
            SetBrush(r, "AudioTileBorderBrush", "#33000000");
            SetBrush(r, "ArtFrameBorderBrush", "#55000000");
            SetBrush(r, "DropCardBrush", "#0D000000");
            SetBrush(r, "DropCardBorderBrush", "#33000000");
            SetBrush(r, "DropIconBrush", "#14000000");
            SetBrush(r, "DragHintBrush", "#E6F4F3EF");

            SetLinear(r, "AmbientGradientBrush", ("#F8F7F3", 0), ("#F1F0EC", 0.55), ("#F4F3EF", 1));
            SetRadial(r, "AmbientGlowLeftBrush", ("#33E6A79B", 0), ("#14E6A79B", 0.5), ("#00E6A79B", 1));
            SetRadial(r, "AmbientGlowRightBrush", ("#2E9B8BC4", 0), ("#149B8BC4", 0.55), ("#009B8BC4", 1));
            SetRadial(r, "AmbientGlowBottomBrush", ("#2E6FB5AA", 0), ("#146FB5AA", 0.55), ("#006FB5AA", 1));
            SetLinear(r, "StageBackdropBrush", ("#FDFCF9", 0), ("#F4F3EF", 0.55), ("#F7F5F3", 1));
            SetRadial(r, "StageGlowLeftBrush", ("#40E6A79B", 0), ("#1FE6A79B", 0.58), ("#00E6A79B", 1));
            SetRadial(r, "StageGlowRightBrush", ("#3D9B8BC4", 0), ("#1F9B8BC4", 0.55), ("#009B8BC4", 1));
            SetLinear(r, "PreviewGradientBrush", ("#F3DED6", 0), ("#ECECEF", 0.55), ("#EDE0F2", 1));
            SetVertical(r, "TransportScrimBrush", ("#00F4F3EF", 0), ("#80F4F3EF", 0.55), ("#D9F4F3EF", 1));
        }

        ApplyAccentBrushes(r);
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    private static void ApplyAccentBrushes(ResourceDictionary r)
    {
        string accent, soft, bright;
        switch (CurrentAccent)
        {
            case "White":
                // White in Dark theme; deep ink in Light theme so it stays visible.
                if (IsDark) { accent = "#F4F4F0"; soft = "#33F4F4F0"; bright = "#FFFFFF"; }
                else { accent = "#111113"; soft = "#33111113"; bright = "#3A3A3C"; }
                break;
            case "Mono":
                if (IsDark) { accent = "#9C9C98"; soft = "#339C9C98"; bright = "#C4C4C0"; }
                else { accent = "#5A5A55"; soft = "#335A5A55"; bright = "#3A3A3C"; }
                break;
            default:
                accent = "#D71921"; soft = "#33D71921"; bright = "#FF4A50";
                break;
        }
        SetBrush(r, "AccentBrush", accent);
        SetBrush(r, "AccentSoftBrush", soft);
        SetBrush(r, "AccentBrightBrush", bright);
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static void SetBrush(ResourceDictionary resources, string key, string hex)
    {
        var brush = new SolidColorBrush(C(hex));
        brush.Freeze();
        resources[key] = brush;
    }

    private static void SetLinear(ResourceDictionary resources, string key, params (string Hex, double Offset)[] stops)
    {
        SetLinear(resources, key, new Point(0, 0), new Point(1, 1), stops);
    }

    private static void SetVertical(ResourceDictionary resources, string key, params (string Hex, double Offset)[] stops)
    {
        SetLinear(resources, key, new Point(0, 0), new Point(0, 1), stops);
    }

    private static void SetLinear(ResourceDictionary resources, string key, Point start, Point end, params (string Hex, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (hex, offset) in stops) brush.GradientStops.Add(new GradientStop(C(hex), offset));
        brush.Freeze();
        resources[key] = brush;
    }

    private static void SetRadial(ResourceDictionary resources, string key, params (string Hex, double Offset)[] stops)
    {
        var brush = new RadialGradientBrush();
        foreach (var (hex, offset) in stops) brush.GradientStops.Add(new GradientStop(C(hex), offset));
        brush.Freeze();
        resources[key] = brush;
    }
}
