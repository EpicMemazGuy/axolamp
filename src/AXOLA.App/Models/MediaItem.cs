using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Axola.Services;

namespace Axola.Models;

/// <summary>One media file in the queue or recent list.</summary>
public sealed class MediaItem : INotifyPropertyChanged
{
    private double _durationMs;
    private bool _isCurrent;
    private int _index;
    private string? _videoInfoText;
    private string? _audioInfoText;
    private ImageSource? _artwork;

    public MediaItem(string filePath)
    {
        FilePath = Path.GetFullPath(filePath);
        FileName = Path.GetFileName(FilePath);
        Extension = Path.GetExtension(FilePath).TrimStart('.').ToUpperInvariant();
        if (string.IsNullOrEmpty(Extension)) Extension = "FILE";
        Title = Path.GetFileNameWithoutExtension(FilePath);
        if (string.IsNullOrWhiteSpace(Title)) Title = FileName;
        IsAudio = MediaCatalog.IsAudioPath(FilePath);
        FileSizeBytes = MediaCatalog.TryGetFileSize(FilePath);
        try
        {
            var info = new FileInfo(FilePath);
            CreatedUtc = info.Exists ? info.LastWriteTimeUtc : DateTime.MinValue;
        }
        catch
        {
            CreatedUtc = DateTime.MinValue;
        }
    }

    public string FilePath { get; }
    public string FileName { get; }
    public string Title { get; }
    public string Extension { get; }
    public bool IsAudio { get; }
    public bool IsVideo => !IsAudio;
    public string KindLabel => IsAudio ? "AUDIO" : "VIDEO";
    public long FileSizeBytes { get; }
    public DateTime CreatedUtc { get; }
    public string MatrixLabel => Extension.Length <= 4 ? Extension : Extension[..4];

    public string SizeText => FormatSize(FileSizeBytes);
    public string FormatLine => $"{Extension} · {KindLabel}";

    public double DurationMs
    {
        get => _durationMs;
        set
        {
            if (Math.Abs(_durationMs - value) < 0.5) return;
            _durationMs = value;
            Notify();
            Notify(nameof(DurationText));
            Notify(nameof(RecentMeta));
            Notify(nameof(QueueMeta));
        }
    }

    public string DurationText => _durationMs > 0 ? MediaCatalog.FormatTime((long)_durationMs) : "--:--";
    public string RecentMeta => _durationMs > 0 ? $"{Extension} · {DurationText}" : $"{Extension} · {SizeText}";
    public string QueueMeta => _durationMs > 0 ? $"{KindLabel} · {DurationText}" : KindLabel;

    public int Index
    {
        get => _index;
        set
        {
            if (_index == value) return;
            _index = value;
            Notify();
            Notify(nameof(IndexLabel));
        }
    }

    public string IndexLabel => (_index + 1).ToString("00", CultureInfo.InvariantCulture);

    public bool IsCurrent
    {
        get => _isCurrent;
        set
        {
            if (_isCurrent == value) return;
            _isCurrent = value;
            Notify();
        }
    }

    public string? VideoInfoText
    {
        get => _videoInfoText;
        set
        {
            if (_videoInfoText == value) return;
            _videoInfoText = value;
            Notify();
            Notify(nameof(PictureInfoText));
        }
    }

    public string? AudioInfoText
    {
        get => _audioInfoText;
        set
        {
            if (_audioInfoText == value) return;
            _audioInfoText = value;
            Notify();
            Notify(nameof(AudioLine));
        }
    }

    /// <summary>Embedded cover art or file thumbnail, when the file has one.</summary>
    public ImageSource? Artwork
    {
        get => _artwork;
        set
        {
            if (ReferenceEquals(_artwork, value)) return;
            _artwork = value;
            Notify();
        }
    }

    public bool ArtworkRequested { get; set; }

    public string PictureInfoText => IsAudio ? "Audio only" : (string.IsNullOrWhiteSpace(_videoInfoText) ? "—" : _videoInfoText!);
    public string AudioLine => string.IsNullOrWhiteSpace(_audioInfoText) ? $"{Extension} · {KindLabel}" : $"{Extension} · {_audioInfoText}";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "—";
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return string.Create(CultureInfo.InvariantCulture, $"{kb:0.#} KB");
        double mb = kb / 1024.0;
        if (mb < 1024) return string.Create(CultureInfo.InvariantCulture, $"{mb:0.#} MB");
        return string.Create(CultureInfo.InvariantCulture, $"{mb / 1024.0:0.##} GB");
    }
}
