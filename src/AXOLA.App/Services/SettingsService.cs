using System.IO;
using System.Text.Json;

namespace Axola.Services;

public sealed class AppSettings
{
    public int Volume { get; set; } = 80;
    public bool Muted { get; set; }
    public string Theme { get; set; } = "Dark";
    public string Accent { get; set; } = "Red";
    public double Rate { get; set; } = 1.0;
    public int RepeatMode { get; set; }
    public bool Shuffle { get; set; }
    public bool AlwaysOnTop { get; set; }
    public List<string> Recent { get; set; } = new();
    public string? LastFolder { get; set; }

    // Window placement: size and position are restored on the next launch.
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double WindowWidth { get; set; }
    public double WindowHeight { get; set; }
    public bool WindowMaximized { get; set; }

    // Resume positions: full file path -> last playback time in milliseconds.
    public Dictionary<string, long> Positions { get; set; } = new();

    // Subtitle look (size, color, outline are passed to VLC; delay is kept per session).
    public string SubtitleSize { get; set; } = "Medium";
    public string SubtitleColor { get; set; } = "White";
    public string SubtitleOutline { get; set; } = "Thin";

    // Equalizer: a VLC preset name, "Custom", or "Flat".
    public string EqualizerPreset { get; set; } = "Flat";
    public double EqualizerBass { get; set; }
    public double EqualizerMid { get; set; }
    public double EqualizerTreble { get; set; }
}

/// <summary>Local-only settings in %LOCALAPPDATA%\AXOLA\settings.json. No network access.</summary>
public sealed class SettingsService
{
    public const int MaxRecent = 50;
    public const int MaxPositions = 500;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _folder;
    private readonly string _filePath;

    public SettingsService()
    {
        _folder = App.DataFolder;
        _filePath = Path.Combine(_folder, "settings.json");
        Settings = new AppSettings();
    }

    public AppSettings Settings { get; private set; }
    public string DataFolder => _folder;
    public string SettingsFile => _filePath;

    public void Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                Settings = new AppSettings();
                Normalize();
                return;
            }
            var json = File.ReadAllText(_filePath);
            Settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            App.Log("Settings load failed: " + ex.Message);
            Settings = new AppSettings();
        }
        Normalize();
    }

    private void Normalize()
    {
        var s = Settings;
        s.Volume = Math.Clamp(s.Volume, 0, 100);
        s.Rate = Math.Clamp(s.Rate, 0.25, 4.0);
        s.Theme = string.Equals(s.Theme, "Light", StringComparison.OrdinalIgnoreCase) ? "Light" : "Dark";
        s.Accent = ThemeManager.NormalizeAccent(s.Accent);
        s.RepeatMode = Math.Clamp(s.RepeatMode, 0, 2);
        s.Recent ??= new List<string>();
        if (s.Recent.Count > MaxRecent) s.Recent = s.Recent.Take(MaxRecent).ToList();

        if (double.IsNaN(s.WindowWidth) || double.IsInfinity(s.WindowWidth) || s.WindowWidth < 0) s.WindowWidth = 0;
        if (double.IsNaN(s.WindowHeight) || double.IsInfinity(s.WindowHeight) || s.WindowHeight < 0) s.WindowHeight = 0;
        if (s.WindowLeft.HasValue && (double.IsNaN(s.WindowLeft.Value) || double.IsInfinity(s.WindowLeft.Value))) s.WindowLeft = null;
        if (s.WindowTop.HasValue && (double.IsNaN(s.WindowTop.Value) || double.IsInfinity(s.WindowTop.Value))) s.WindowTop = null;

        var positions = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        if (s.Positions != null)
        {
            foreach (var pair in s.Positions)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value <= 0) continue;
                if (positions.Count >= MaxPositions) break;
                positions[pair.Key] = pair.Value;
            }
        }
        s.Positions = positions;

        s.SubtitleSize = OneOf(s.SubtitleSize, SubtitleSizes, "Medium");
        s.SubtitleColor = OneOf(s.SubtitleColor, SubtitleColors, "White");
        s.SubtitleOutline = OneOf(s.SubtitleOutline, SubtitleOutlines, "Thin");
        s.EqualizerPreset = string.IsNullOrWhiteSpace(s.EqualizerPreset) ? "Flat" : s.EqualizerPreset.Trim();
        s.EqualizerBass = Math.Clamp(s.EqualizerBass, -12.0, 12.0);
        s.EqualizerMid = Math.Clamp(s.EqualizerMid, -12.0, 12.0);
        s.EqualizerTreble = Math.Clamp(s.EqualizerTreble, -12.0, 12.0);
    }

    public static readonly string[] SubtitleSizes = { "Small", "Medium", "Large", "X-Large" };
    public static readonly string[] SubtitleColors = { "White", "Yellow", "Cyan", "Green" };
    public static readonly string[] SubtitleOutlines = { "None", "Thin", "Thick" };

    private static string OneOf(string? value, string[] allowed, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        foreach (var candidate in allowed)
        {
            if (string.Equals(candidate, value.Trim(), StringComparison.OrdinalIgnoreCase)) return candidate;
        }
        return fallback;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(_folder);
            var json = JsonSerializer.Serialize(Settings, JsonOptions);
            var temp = _filePath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, _filePath, true);
        }
        catch (Exception ex)
        {
            App.Log("Settings save failed: " + ex.Message);
        }
    }

    public void AddRecent(string filePath)
    {
        Settings.Recent.RemoveAll(p => string.Equals(p, filePath, StringComparison.OrdinalIgnoreCase));
        Settings.Recent.Insert(0, filePath);
        if (Settings.Recent.Count > MaxRecent) Settings.Recent.RemoveRange(MaxRecent, Settings.Recent.Count - MaxRecent);
    }
}
