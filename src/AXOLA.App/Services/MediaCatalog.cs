using System.Globalization;
using System.IO;
using Axola.Models;

namespace Axola.Services;

/// <summary>Supported file types, folder scanning, and display formatting.</summary>
public static class MediaCatalog
{
    public static readonly string[] VideoExtensions =
    {
        ".mp4", ".mkv", ".mov", ".avi", ".webm", ".m4v", ".wmv", ".flv", ".ts", ".m2ts", ".mts",
        ".mpg", ".mpeg", ".ogv", ".3gp", ".3g2", ".vob", ".rm", ".rmvb", ".asf", ".f4v", ".divx", ".mxf"
    };

    public static readonly string[] AudioExtensions =
    {
        ".mp3", ".flac", ".wav", ".aac", ".m4a", ".ogg", ".opus", ".wma", ".aiff", ".aif", ".alac",
        ".mka", ".ac3", ".dts", ".mid", ".midi"
    };

    public static readonly string[] SubtitleExtensions = { ".srt", ".vtt", ".ass", ".ssa", ".sub", ".sup" };

    private static readonly HashSet<string> VideoSet = new(VideoExtensions, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> AudioSet = new(AudioExtensions, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> SubtitleSet = new(SubtitleExtensions, StringComparer.OrdinalIgnoreCase);

    public static string MediaDialogFilter =>
        "Media files|" + BuildPattern(VideoExtensions.Concat(AudioExtensions)) +
        "|Video files|" + BuildPattern(VideoExtensions) +
        "|Audio files|" + BuildPattern(AudioExtensions) +
        "|All files|*.*";

    public static string SubtitleDialogFilter =>
        "Subtitle files|" + BuildPattern(SubtitleExtensions) + "|All files|*.*";

    public static bool IsSupported(string path) => IsVideoPath(path) || IsAudioPath(path);
    public static bool IsVideoPath(string path) => VideoSet.Contains(Path.GetExtension(path));
    public static bool IsAudioPath(string path) => AudioSet.Contains(Path.GetExtension(path));
    public static bool IsSubtitlePath(string path) => SubtitleSet.Contains(Path.GetExtension(path));

    public static long TryGetFileSize(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Top-level media files in a folder, sorted by name.</summary>
    public static List<string> ScanFolder(string folder)
    {
        var result = new List<string>();
        if (!Directory.Exists(folder)) return result;
        try
        {
            var files = Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)
                .Where(IsSupported)
                .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
            result.AddRange(files);
        }
        catch
        {
            // Unreadable folder: return what we have.
        }
        return result;
    }

    /// <summary>Expand a mix of files and folders into a de-duplicated media list.</summary>
    public static List<string> ExpandPaths(IEnumerable<string> paths)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            string path;
            try
            {
                path = Path.GetFullPath(raw.Trim().Trim('"'));
            }
            catch
            {
                continue;
            }

            if (File.Exists(path))
            {
                if (IsSupported(path) && seen.Add(path)) result.Add(path);
            }
            else if (Directory.Exists(path))
            {
                foreach (var file in ScanFolder(path))
                {
                    if (seen.Add(file)) result.Add(file);
                }
            }
        }
        return result;
    }

    public static string FormatTime(long milliseconds)
    {
        if (milliseconds < 0) milliseconds = 0;
        long totalSeconds = milliseconds / 1000;
        long hours = totalSeconds / 3600;
        long minutes = (totalSeconds % 3600) / 60;
        long seconds = totalSeconds % 60;
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours}:{minutes:00}:{seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes:00}:{seconds:00}");
    }

    public static string FormatRate(double rate)
    {
        if (Math.Abs(rate - Math.Round(rate)) < 0.001)
            return string.Create(CultureInfo.InvariantCulture, $"{rate:0.0}×");
        return string.Create(CultureInfo.InvariantCulture, $"{rate:0.##}×");
    }

    private static string BuildPattern(IEnumerable<string> extensions) =>
        string.Join(";", extensions.Select(e => "*" + e));
}
