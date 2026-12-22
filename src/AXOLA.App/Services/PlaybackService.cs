using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using LibVLCSharp.WPF;

namespace Axola.Services;

public sealed record PlaybackMediaInfo(string? VideoInfo, string? AudioInfo);
public sealed record MediaStreamDetail(string Kind, string Codec, string Details, string Bitrate, string Language, string Name);

/// <summary>
/// Owns the VLC engine. The engine is created on the first play request and released when idle,
/// so the app uses no VLC playback memory while nothing is playing.
/// </summary>
public sealed class PlaybackService : IDisposable
{
    private readonly VideoView _videoView;
    private LibVLC? _libVLC;
    private MediaPlayer? _mediaPlayer;
    private Media? _media;
    private bool _coreInitialized;
    private bool _disposed;
    private int _volume = 80;
    private bool _muted;
    private float _rate = 1.0f;
    private string _subSize = "Medium";
    private string _subColor = "White";
    private string _subOutline = "Thin";
    private string _eqPreset = "Flat";
    private double _eqBass;
    private double _eqMid;
    private double _eqTreble;
    private Equalizer? _equalizer;

    public PlaybackService(VideoView videoView)
    {
        _videoView = videoView;
    }

    public bool IsEngineLoaded => _libVLC != null && _mediaPlayer != null;
    public bool IsPlaying => _mediaPlayer?.IsPlaying ?? false;
    public int Volume => _volume;
    public bool Muted => _muted;
    public float Rate => _rate;

    public long LengthMs
    {
        get
        {
            try { return _mediaPlayer?.Length ?? 0; }
            catch { return 0; }
        }
    }

    public long TimeMs
    {
        get
        {
            try { return _mediaPlayer?.Time ?? 0; }
            catch { return 0; }
        }
    }

    public bool IsSeekable
    {
        get
        {
            try { return _mediaPlayer?.IsSeekable ?? false; }
            catch { return false; }
        }
    }

    public event EventHandler? EngineLoaded;
    public event EventHandler? EngineReleased;
    public event EventHandler? Playing;
    public event EventHandler? Paused;
    public event EventHandler? EndReached;
    public event EventHandler<string>? EncounteredError;
    public event EventHandler<long>? LengthChanged;
    public event EventHandler? TracksChanged;

    private void EnsureEngine()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(PlaybackService));
        if (_libVLC != null && _mediaPlayer != null) return;

        if (!_coreInitialized)
        {
            Core.Initialize();
            _coreInitialized = true;
        }

        LibVLC? lib = null;
        MediaPlayer? player = null;
        try
        {
            lib = new LibVLC(BuildLibVlcArgs());
            try
            {
                lib.SetUserAgent("AXOLA Media Player", "AXOLA/1.0");
                lib.SetAppId("com.axola.player", "1.0.0", "axola");
            }
            catch
            {
                // Metadata hints are optional.
            }

            player = new MediaPlayer(lib)
            {
                EnableKeyInput = false,
                EnableMouseInput = false
            };

            player.Playing += OnPlayerPlaying;
            player.Paused += OnPlayerPaused;
            player.EndReached += OnPlayerEndReached;
            player.EncounteredError += OnPlayerEncounteredError;
            player.LengthChanged += OnPlayerLengthChanged;
            player.ESAdded += OnPlayerTracksChanged;
            player.ESDeleted += OnPlayerTracksChanged;
            player.ESSelected += OnPlayerTracksChanged;

            _libVLC = lib;
            _mediaPlayer = player;
            _videoView.MediaPlayer = player;

            try
            {
                player.Volume = _volume;
                player.Mute = _muted;
                player.SetRate(_rate);
            }
            catch
            {
                // Applied again when playback starts.
            }
            ApplyEqualizer();

            EngineLoaded?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            player?.Dispose();
            lib?.Dispose();
            _libVLC = null;
            _mediaPlayer = null;
            throw;
        }
    }

    /// <summary>Starts a local file. Returns false when VLC refuses to start it.</summary>
    public bool PlayFile(string path)
    {
        EnsureEngine();
        var player = _mediaPlayer!;
        var lib = _libVLC!;
        var media = new Media(lib, path, Media.FromType.FromPath);
        try
        {
            player.Volume = _volume;
            player.Mute = _muted;
            player.SetRate(_rate);
        }
        catch
        {
            // Non-fatal; playback can still start with defaults.
        }

        bool started;
        try
        {
            started = player.Play(media);
        }
        catch
        {
            media.Dispose();
            throw;
        }

        var old = _media;
        _media = media;
        try { old?.Dispose(); } catch { /* already released by VLC */ }
        ApplyEqualizer();
        return started;
    }

    public void ReleaseEngine()
    {
        if (_mediaPlayer == null && _libVLC == null) return;

        var player = _mediaPlayer;
        var lib = _libVLC;
        _mediaPlayer = null;
        _libVLC = null;

        if (player != null)
        {
            DetachPlayer(player);
            try { _videoView.MediaPlayer = null; } catch { /* window may be closing */ }
            try { player.Stop(); } catch { /* engine may already be stopped */ }
            try { player.Dispose(); } catch { /* best effort */ }
        }
        try { _media?.Dispose(); } catch { /* best effort */ }
        _media = null;
        try { _equalizer?.Dispose(); } catch { /* best effort */ }
        _equalizer = null;
        try { lib?.Dispose(); } catch { /* best effort */ }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        EngineReleased?.Invoke(this, EventArgs.Empty);
    }

    private void DetachPlayer(MediaPlayer player)
    {
        player.Playing -= OnPlayerPlaying;
        player.Paused -= OnPlayerPaused;
        player.EndReached -= OnPlayerEndReached;
        player.EncounteredError -= OnPlayerEncounteredError;
        player.LengthChanged -= OnPlayerLengthChanged;
        player.ESAdded -= OnPlayerTracksChanged;
        player.ESDeleted -= OnPlayerTracksChanged;
        player.ESSelected -= OnPlayerTracksChanged;
    }

    private void OnPlayerPlaying(object? sender, EventArgs e) => Playing?.Invoke(this, EventArgs.Empty);
    private void OnPlayerPaused(object? sender, EventArgs e) => Paused?.Invoke(this, EventArgs.Empty);
    private void OnPlayerEndReached(object? sender, EventArgs e) => EndReached?.Invoke(this, EventArgs.Empty);
    private void OnPlayerEncounteredError(object? sender, EventArgs e) => EncounteredError?.Invoke(this, "VLC could not play this file.");
    private void OnPlayerLengthChanged(object? sender, MediaPlayerLengthChangedEventArgs e) => LengthChanged?.Invoke(this, SafeLength());

    private void OnPlayerTracksChanged(object? sender, EventArgs e) => TracksChanged?.Invoke(this, EventArgs.Empty);
    private void OnPlayerTracksChanged(object? sender, MediaPlayerESAddedEventArgs e) => TracksChanged?.Invoke(this, EventArgs.Empty);
    private void OnPlayerTracksChanged(object? sender, MediaPlayerESDeletedEventArgs e) => TracksChanged?.Invoke(this, EventArgs.Empty);
    private void OnPlayerTracksChanged(object? sender, MediaPlayerESSelectedEventArgs e) => TracksChanged?.Invoke(this, EventArgs.Empty);

    private long SafeLength()
    {
        try { return _mediaPlayer?.Length ?? 0; }
        catch { return 0; }
    }

    public void Pause()
    {
        try { _mediaPlayer?.SetPause(true); } catch { /* ignore */ }
    }

    public void Resume()
    {
        try { _mediaPlayer?.SetPause(false); } catch { /* ignore */ }
    }

    public void StopPlayback()
    {
        try { _mediaPlayer?.Stop(); } catch { /* ignore */ }
    }

    public void SetVolume(int volume)
    {
        _volume = Math.Clamp(volume, 0, 100);
        try { if (_mediaPlayer != null) _mediaPlayer.Volume = _volume; } catch { /* ignore */ }
    }

    public void SetMuted(bool muted)
    {
        _muted = muted;
        try { if (_mediaPlayer != null) _mediaPlayer.Mute = _muted; } catch { /* ignore */ }
    }

    public void SetRate(double rate)
    {
        _rate = (float)Math.Clamp(rate, 0.25, 4.0);
        try { _mediaPlayer?.SetRate(_rate); } catch { /* ignore */ }
    }

    public void SeekToMs(long timeMs)
    {
        if (_mediaPlayer == null) return;
        long length = SafeLength();
        if (length <= 0) return;
        try
        {
            if (!_mediaPlayer.IsSeekable) return;
            long max = Math.Max(0, length - 150);
            _mediaPlayer.Time = Math.Clamp(timeMs, 0, max);
        }
        catch
        {
            // Seeking is not available yet.
        }
    }

    public void SeekBy(double seconds)
    {
        SeekToMs(TimeMs + (long)(seconds * 1000.0));
    }

    public TrackDescription[] GetAudioTracks()
    {
        try { return _mediaPlayer?.AudioTrackDescription ?? Array.Empty<TrackDescription>(); }
        catch { return Array.Empty<TrackDescription>(); }
    }

    public int CurrentAudioTrackId
    {
        get
        {
            try { return _mediaPlayer?.AudioTrack ?? -1; }
            catch { return -1; }
        }
    }

    public bool SelectAudioTrack(int id)
    {
        try { return _mediaPlayer?.SetAudioTrack(id) ?? false; }
        catch { return false; }
    }

    public TrackDescription[] GetSubtitleTracks()
    {
        try { return _mediaPlayer?.SpuDescription ?? Array.Empty<TrackDescription>(); }
        catch { return Array.Empty<TrackDescription>(); }
    }

    public int CurrentSubtitleId
    {
        get
        {
            try { return _mediaPlayer?.Spu ?? -1; }
            catch { return -1; }
        }
    }

    public bool SelectSubtitle(int id)
    {
        try { return _mediaPlayer?.SetSpu(id) ?? false; }
        catch { return false; }
    }

    public bool SetSubtitleFile(string path)
    {
        try { return _mediaPlayer?.SetSubtitleFile(path) ?? false; }
        catch { return false; }
    }

    /// <summary>Shifts subtitles by a number of milliseconds (positive shows them later).</summary>
    public void SetSubtitleDelayMs(int delayMs)
    {
        try { _mediaPlayer?.SetSpuDelay(Math.Clamp(delayMs, -60000, 60000) * 1000L); }
        catch { /* ignore */ }
    }

    public void ConfigureSubtitleStyle(string size, string color, string outline)
    {
        _subSize = size;
        _subColor = color;
        _subOutline = outline;
    }

    private string[] BuildLibVlcArgs()
    {
        int fontSize = _subSize switch { "Small" => 11, "Large" => 22, "X-Large" => 28, _ => 16 };
        int color = _subColor switch { "Yellow" => 0xFFFF00, "Cyan" => 0x00FFFF, "Green" => 0x00FF00, _ => 0xFFFFFF };
        int outline = _subOutline switch { "None" => 0, "Thick" => 3, _ => 1 };
        return new[]
        {
            "--no-video-title-show",
            $"--freetype-rel-fontsize={fontSize}",
            $"--freetype-color={color}",
            $"--freetype-outline-thickness={outline}",
            "--freetype-outline-color=0"
        };
    }

    // ------------------------------------------------------------------
    // Chapters
    // ------------------------------------------------------------------

    public int ChapterCount
    {
        get
        {
            try { return Math.Max(0, _mediaPlayer?.ChapterCount ?? 0); }
            catch { return 0; }
        }
    }

    public int CurrentChapter
    {
        get
        {
            try { return _mediaPlayer?.Chapter ?? -1; }
            catch { return -1; }
        }
    }

    public string[] GetChapters()
    {
        try
        {
            var player = _mediaPlayer;
            if (player == null) return Array.Empty<string>();
            int count = player.ChapterCount;
            if (count <= 0) return Array.Empty<string>();
            int title = player.Title;
            if (title < 0) title = 0;
            TrackDescription[] descriptions;
            try { descriptions = player.ChapterDescription(title); }
            catch { descriptions = Array.Empty<TrackDescription>(); }
            var names = new string[count];
            for (int i = 0; i < count; i++)
            {
                string? name = null;
                foreach (var d in descriptions)
                {
                    if (d.Id == i && !string.IsNullOrWhiteSpace(d.Name)) { name = d.Name.Trim(); break; }
                }
                if (name == null && i < descriptions.Length && !string.IsNullOrWhiteSpace(descriptions[i].Name))
                    name = descriptions[i].Name.Trim();
                names[i] = name ?? $"Chapter {i + 1}";
            }
            return names;
        }
        catch { return Array.Empty<string>(); }
    }

    public bool SetChapter(int index)
    {
        try
        {
            var player = _mediaPlayer;
            if (player == null) return false;
            if (index < 0 || index >= player.ChapterCount) return false;
            player.Chapter = index;
            return true;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------------
    // Equalizer
    // ------------------------------------------------------------------

    public string[] GetEqualizerPresetNames()
    {
        try
        {
            using var eq = new Equalizer();
            int count = (int)eq.PresetCount;
            var names = new string[count];
            for (int i = 0; i < count; i++) names[i] = eq.PresetName((uint)i);
            return names;
        }
        catch { return Array.Empty<string>(); }
    }

    public void ConfigureEqualizer(string preset, double bassDb, double midDb, double trebleDb)
    {
        _eqPreset = string.IsNullOrWhiteSpace(preset) ? "Flat" : preset;
        _eqBass = Math.Clamp(bassDb, -20.0, 20.0);
        _eqMid = Math.Clamp(midDb, -20.0, 20.0);
        _eqTreble = Math.Clamp(trebleDb, -20.0, 20.0);
        ApplyEqualizer();
    }

    public void RefreshEqualizer() => ApplyEqualizer();

    /// <summary>Reads a preset's average bass, middle and treble gain so the simple band sliders can show it.</summary>
    public bool TryGetPresetBands(string presetName, out double bassDb, out double midDb, out double trebleDb)
    {
        bassDb = midDb = trebleDb = 0;
        try
        {
            int idx = FindPresetIndex(presetName);
            if (idx < 0) return false;
            using var eq = new Equalizer((uint)idx);
            int count = (int)eq.BandCount;
            if (count <= 0) return false;
            double bass = 0, mid = 0, treble = 0;
            int nb = 0, nm = 0, nt = 0;
            for (int i = 0; i < count; i++)
            {
                double amp = eq.Amp((uint)i);
                if (i <= 2) { bass += amp; nb++; }
                else if (i <= 6) { mid += amp; nm++; }
                else { treble += amp; nt++; }
            }
            bassDb = nb > 0 ? Math.Round(bass / nb, 1) : 0;
            midDb = nm > 0 ? Math.Round(mid / nm, 1) : 0;
            trebleDb = nt > 0 ? Math.Round(treble / nt, 1) : 0;
            return true;
        }
        catch { return false; }
    }

    private int FindPresetIndex(string presetName)
    {
        try
        {
            using var eq = new Equalizer();
            int count = (int)eq.PresetCount;
            for (int i = 0; i < count; i++)
            {
                if (string.Equals(eq.PresetName((uint)i), presetName, StringComparison.OrdinalIgnoreCase)) return i;
            }
        }
        catch { /* ignore */ }
        return -1;
    }

    private void ApplyEqualizer()
    {
        try
        {
            var player = _mediaPlayer;
            if (player == null) return;
            var old = _equalizer;
            _equalizer = null;
            try { old?.Dispose(); } catch { /* ignore */ }

            if (string.IsNullOrEmpty(_eqPreset) || string.Equals(_eqPreset, "Flat", StringComparison.OrdinalIgnoreCase))
            {
                try { player.UnsetEqualizer(); } catch { /* ignore */ }
                return;
            }

            Equalizer eq;
            if (string.Equals(_eqPreset, "Custom", StringComparison.OrdinalIgnoreCase))
            {
                eq = new Equalizer();
                int bands = (int)eq.BandCount;
                for (int i = 0; i < bands; i++)
                {
                    double db = i <= 2 ? _eqBass : (i <= 6 ? _eqMid : _eqTreble);
                    eq.SetAmp((float)db, (uint)i);
                }
            }
            else
            {
                int idx = FindPresetIndex(_eqPreset);
                if (idx < 0)
                {
                    try { player.UnsetEqualizer(); } catch { /* ignore */ }
                    return;
                }
                eq = new Equalizer((uint)idx);
            }

            if (!player.SetEqualizer(eq))
            {
                eq.Dispose();
                return;
            }
            _equalizer = eq;
        }
        catch (Exception ex)
        {
            App.Log("Equalizer failed: " + ex.Message);
        }
    }

    // ------------------------------------------------------------------
    // Detailed stream info for the Media Info sheet
    // ------------------------------------------------------------------

    public List<MediaStreamDetail> ReadStreamDetails()
    {
        var list = new List<MediaStreamDetail>();
        try
        {
            var media = _media;
            if (media == null) return list;
            foreach (var track in media.Tracks)
            {
                string kind;
                string details = string.Empty;
                if (track.TrackType == TrackType.Video)
                {
                    kind = "Video";
                    if (track.TrackData != IntPtr.Zero)
                    {
                        var vt = Marshal.PtrToStructure<VideoTrack>(track.TrackData);
                        if (vt.Width > 0 && vt.Height > 0)
                        {
                            uint fpsNum = vt.FrameRateNum;
                            uint fpsDen = vt.FrameRateDen;
                            double fps = fpsDen > 0 ? fpsNum / (double)fpsDen : 0;
                            details = fps > 0.5 && fps < 240
                                ? string.Create(CultureInfo.InvariantCulture, $"{vt.Width} × {vt.Height} · {fps:0.##} FPS")
                                : string.Create(CultureInfo.InvariantCulture, $"{vt.Width} × {vt.Height}");
                        }
                    }
                }
                else if (track.TrackType == TrackType.Audio)
                {
                    kind = "Audio";
                    if (track.TrackData != IntPtr.Zero)
                    {
                        var at = Marshal.PtrToStructure<AudioTrack>(track.TrackData);
                        if (at.Channels > 0 || at.Rate > 0)
                        {
                            string channels = at.Channels switch
                            {
                                1 => "Mono",
                                2 => "Stereo",
                                6 => "5.1",
                                8 => "7.1",
                                > 0 and <= 16 => string.Create(CultureInfo.InvariantCulture, $"{at.Channels} channels"),
                                _ => "Audio"
                            };
                            details = at.Rate > 0 && at.Rate <= 384000
                                ? string.Create(CultureInfo.InvariantCulture, $"{channels} · {at.Rate / 1000.0:0.#} kHz")
                                : channels;
                        }
                    }
                }
                else if (track.TrackType == TrackType.Text)
                {
                    kind = "Subtitle";
                }
                else
                {
                    continue;
                }

                string codec = media.GetCodecDescription(track.TrackType, track.Codec);
                if (string.IsNullOrWhiteSpace(codec)) codec = "—";
                string bitrate = track.Bitrate > 0 ? FormatBitrate(track.Bitrate) : "—";
                string language = PtrToText(track.Language);
                string name = PtrToText(track.Description);
                list.Add(new MediaStreamDetail(kind, codec, string.IsNullOrEmpty(details) ? "—" : details, bitrate, string.IsNullOrEmpty(language) ? "—" : language, name));
            }
        }
        catch (Exception ex)
        {
            App.Log("ReadStreamDetails failed: " + ex.Message);
        }
        return list;
    }

    public static string FormatBitrate(double bitsPerSecond)
    {
        if (bitsPerSecond <= 0 || double.IsNaN(bitsPerSecond) || double.IsInfinity(bitsPerSecond)) return "—";
        if (bitsPerSecond >= 1_000_000) return string.Create(CultureInfo.InvariantCulture, $"{bitsPerSecond / 1_000_000.0:0.##} Mb/s");
        if (bitsPerSecond >= 1_000) return string.Create(CultureInfo.InvariantCulture, $"{bitsPerSecond / 1_000.0:0.#} kb/s");
        return string.Create(CultureInfo.InvariantCulture, $"{bitsPerSecond:0} b/s");
    }

    private static string PtrToText(IntPtr ptr)
    {
        try { return ptr == IntPtr.Zero ? string.Empty : (Marshal.PtrToStringUTF8(ptr) ?? string.Empty).Trim(); }
        catch { return string.Empty; }
    }

    public void SetAspectRatio(string? aspect)
    {
        try
        {
            if (_mediaPlayer != null) _mediaPlayer.AspectRatio = string.IsNullOrWhiteSpace(aspect) ? string.Empty : aspect;
        }
        catch
        {
            // Ignore unsupported ratios.
        }
    }

    public bool TryTakeSnapshot(string filePath)
    {
        try { return _mediaPlayer?.TakeSnapshot(0, filePath, 0, 0) ?? false; }
        catch { return false; }
    }

    /// <summary>Reads resolution and audio details from VLC after playback has started.</summary>
    public PlaybackMediaInfo ReadMediaInfo()
    {
        string? video = null;
        string? audio = null;
        try
        {
            var media = _media;
            if (media == null) return new PlaybackMediaInfo(null, null);
            foreach (var track in media.Tracks)
            {
                if (track.TrackData == IntPtr.Zero) continue;
                if (track.TrackType == TrackType.Video && video == null)
                {
                    var videoTrack = Marshal.PtrToStructure<VideoTrack>(track.TrackData);
                    if (videoTrack.Width == 0 || videoTrack.Height == 0) continue;
                    uint fpsNum = videoTrack.FrameRateNum;
                    uint fpsDen = videoTrack.FrameRateDen;
                    double fps = fpsDen > 0 ? fpsNum / (double)fpsDen : 0;
                    video = fps > 0.5 && fps < 240
                        ? string.Create(CultureInfo.InvariantCulture, $"{videoTrack.Width} × {videoTrack.Height} · {fps:0.##} FPS")
                        : string.Create(CultureInfo.InvariantCulture, $"{videoTrack.Width} × {videoTrack.Height}");
                }
                else if (track.TrackType == TrackType.Audio && audio == null)
                {
                    var audioTrack = Marshal.PtrToStructure<AudioTrack>(track.TrackData);
                    if (audioTrack.Channels == 0 && audioTrack.Rate == 0) continue;
                    string channels = audioTrack.Channels switch
                    {
                        1 => "Mono",
                        2 => "Stereo",
                        6 => "5.1",
                        8 => "7.1",
                        > 0 and <= 16 => string.Create(CultureInfo.InvariantCulture, $"{audioTrack.Channels} ch"),
                        _ => "Audio"
                    };
                    uint rate = audioTrack.Rate;
                    audio = rate > 0 && rate <= 384000
                        ? string.Create(CultureInfo.InvariantCulture, $"{channels} · {rate / 1000.0:0.#} kHz")
                        : channels;
                }
            }
        }
        catch (Exception ex)
        {
            // Metadata is optional.
            App.Log("ReadMediaInfo failed: " + ex.Message);
        }
        return new PlaybackMediaInfo(video, audio);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleaseEngine();
    }
}
