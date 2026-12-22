using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Axola.Controls;
using Axola.Models;
using Axola.Services;
using LibVLCSharp.Shared.Structures;
using Microsoft.Win32;

namespace Axola;

internal enum PlaybackPhase { Empty, Opening, Playing, Paused, Stopped, Ended, Error }
internal enum RepeatMode { None, All, One }
internal enum SleepTimerMode { None, Timed, EndOfFile }
internal enum SleepAction { Pause, Stop }

public partial class MainWindow : Window
{
    private static readonly double[] SpeedPresets = { 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0 };
    private static readonly string[] PreferredEqPresets = { "Flat", "Classical", "Club", "Dance", "Full bass", "Full treble", "Live", "Party", "Pop", "Reggae", "Rock", "Techno" };
    private const int IdleReleaseSeconds = 30;
    private const int MaxHistory = 100;
    private const long ResumeMinMs = 3000;
    private const long ResumeEndMarginMs = 5000;
    private const string QueueDragFormat = "AXOLA.QueueItem";

    private readonly SettingsService _settingsService;
    private readonly PlaybackService _playback;
    private readonly string[] _startupArgs;
    private readonly Random _rng = new();

    private readonly ObservableCollection<MediaItem> _queue = new();
    private readonly List<MediaItem> _recent = new();
    private readonly ObservableCollection<MediaItem> _recentView = new();
    private readonly List<int> _history = new();
    private readonly HashSet<int> _shufflePlayed = new();

    private readonly DispatcherTimer _progressTimer;
    private readonly DispatcherTimer _idleReleaseTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _autoHideTimer;
    private readonly DispatcherTimer _trackRefreshTimer;
    private readonly DispatcherTimer _beatTimer;
    private readonly DispatcherTimer _resizeRestoreTimer;
    private readonly AudioMeter _audioMeter = new();
    private double _beatClock;
    private bool _meterLogged;

    private MediaItem? _currentItem;
    private PlaybackPhase _phase = PlaybackPhase.Empty;
    private RepeatMode _repeatMode = RepeatMode.None;
    private bool _shuffle;
    private bool _toolsOpen;
    private bool _isFullscreen;
    private bool _controlsHidden;
    private bool _switchingFullscreen;
    private bool _isClosing;
    private bool _seekDragging;
    private bool _engineEverLoaded;
    private string _recentFilter = "All";
    private DateTime _lastSingleClickToggleUtc = DateTime.MinValue;

    // Resume positions and window placement
    private long _pendingResumeMs;
    private bool _pendingResumeAuto;
    private bool _pauseAfterRestart;
    private DateTime _lastPositionSavedUtc = DateTime.MinValue;

    // Always on top
    private bool _alwaysOnTop;
    private bool _syncingAlwaysOnTop;

    // Seek hover preview
    private string? _seekPreviewPath;
    private ImageSource? _seekPreviewImage;
    private bool _seekPreviewLoading;

    // Queue drag reorder
    private Point _queueDragStart;
    private MediaItem? _queueDragItem;
    private bool _queueDragArmed;
    private DateTime _queueDragEndedUtc = DateTime.MinValue;
    private int _queueDropIndex = -1;

    // Subtitle style and delay
    private string _subtitleSize = "Medium";
    private string _subtitleColor = "White";
    private string _subtitleOutline = "Thin";
    private int _subtitleDelayMs;
    private string? _externalSubtitlePath;
    private string? _externalSubtitleItemPath;
    private bool _syncingSubtitleUi;

    // Equalizer
    private string _eqPreset = "Flat";
    private double _eqBass;
    private double _eqMid;
    private double _eqTreble;
    private bool _syncingEqUi;
    private bool _eqPresetsBuilt;

    // A-B loop
    private long _loopA = -1;
    private long _loopB = -1;
    private string? _loopItemPath;
    private DateTime _lastLoopSeekUtc = DateTime.MinValue;

    // Sleep timer
    private readonly DispatcherTimer _sleepTimer;
    private SleepTimerMode _sleepMode = SleepTimerMode.None;
    private SleepAction _sleepAction = SleepAction.Pause;
    private DateTime _sleepDeadline;
    private int _sleepMinutes;
    private bool _syncingSleepUi;

    // Mini player
    private MiniPlayerWindow? _miniPlayer;
    private bool _restoringFromMini;

    // Popups and chapter highlight
    private bool _syncingAccentChecks;
    private int _lastShownChapter = -2;
    private DateTime _lastChapterCheckUtc = DateTime.MinValue;

    private WindowChrome? _savedChrome;
    private WindowState _preFullscreenState = WindowState.Normal;
    private Rect _preFullscreenBounds;
    private HwndSource? _hwndSource;
    private bool _isLiveResizing;
    private bool _inSizeMoveLoop;
    private bool _syncingThemeChecks;

    public MainWindow(SettingsService settingsService, string[] startupArgs)
    {
        _settingsService = settingsService;
        _startupArgs = startupArgs ?? Array.Empty<string>();

        InitializeComponent();
        // The preview popup lives in the overlay window's tree, so bind it to the seek bar directly.
        SeekPreviewPopup.PlacementTarget = SeekBar;
        RestoreWindowBounds();

        RootGrid.SizeChanged += (_, e) => ApplyResponsiveShell(e.NewSize.Width);
        _playback = new PlaybackService(VideoView);

        QueueList.ItemsSource = _queue;
        RecentList.ItemsSource = _recentView;

        _progressTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(200) };
        _progressTimer.Tick += (_, _) => RefreshProgress();

        _idleReleaseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(IdleReleaseSeconds) };
        _idleReleaseTimer.Tick += IdleReleaseTimer_Tick;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            StageToast.Visibility = Visibility.Collapsed;
        };

        _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
        _autoHideTimer.Tick += AutoHideTimer_Tick;

        _trackRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _trackRefreshTimer.Tick += (_, _) =>
        {
            _trackRefreshTimer.Stop();
            if (_isClosing || !_playback.IsEngineLoaded) return;
            RefreshTracksUi();
            RefreshChaptersUi();
            RefreshMediaInfo(updateUi: true);
        };

        _sleepTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _sleepTimer.Tick += SleepTimer_Tick;

        _beatTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
        _beatTimer.Tick += (_, _) => UpdateBeatLevel();

        // Programmatic resizes (maximize, restore, snap) do not send WM_ENTERSIZEMOVE, so pause
        // animations for a short moment after the last WM_SIZE as well.
        _resizeRestoreTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _resizeRestoreTimer.Tick += (_, _) =>
        {
            _resizeRestoreTimer.Stop();
            if (_isClosing || !_isLiveResizing) return;
            _isLiveResizing = false;
            RefreshUi();
        };

        WirePlaybackEvents();

        SeekBar.ValueChanging += (_, fraction) =>
        {
            _seekDragging = true;
            long len = _playback.IsEngineLoaded ? _playback.LengthMs : 0;
            if (len > 0) CurrentTimeMatrix.Text = MediaCatalog.FormatTime((long)(len * fraction));
        };
        SeekBar.ValueCommitted += (_, fraction) =>
        {
            _seekDragging = false;
            if (_playback.IsEngineLoaded)
            {
                long len = _playback.LengthMs;
                if (len > 0 && _playback.IsSeekable) _playback.SeekToMs((long)(len * fraction));
            }
            RefreshProgress();
        };

        VolumeBar.ValueChanging += (_, fraction) => ApplyVolumeFromSlider(fraction);
        VolumeBar.ValueCommitted += (_, _) => SaveAudioSettings();

        SeekBar.MouseMove += SeekBar_MouseMove;
        SeekBar.MouseLeave += (_, _) => HideSeekPreview();

        JumpInput.SubmitRequested += (_, _) => ConfirmJump();
        JumpInput.CancelRequested += (_, _) => JumpPopup.IsOpen = false;

        VideoView.OverlayPreviewKeyDown += (_, e) => HandleShortcut(e);
        VideoView.SizeChanged += (_, _) => UpdateResponsiveLayout();

        InitializeStateFromSettings();
        RefreshUi();
    }

    private void WirePlaybackEvents()
    {
        _playback.EngineLoaded += (_, _) => Ui(OnEngineLoadedUi);
        _playback.EngineReleased += (_, _) => Ui(OnEngineReleasedUi);
        _playback.Playing += (_, _) => Ui(OnPlaybackPlaying);
        // The Paused event is intentionally not used for UI state: the UI updates at once on click,
        // which avoids a late native event flipping the button back.
        _playback.EndReached += (_, _) => Ui(OnPlaybackEndReached);
        _playback.EncounteredError += (_, message) => Ui(() => OnPlaybackError(message));
        _playback.LengthChanged += (_, length) => Ui(() => OnPlaybackLength(length));
        _playback.TracksChanged += (_, _) => Ui(ScheduleTrackRefresh);
    }

    private void Ui(Action action)
    {
        if (_isClosing) return;
        if (Dispatcher.CheckAccess()) action();
        else Dispatcher.BeginInvoke(DispatcherPriority.Normal, action);
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];

    private void InitializeStateFromSettings()
    {
        var s = _settingsService.Settings;
        _repeatMode = (RepeatMode)Math.Clamp(s.RepeatMode, 0, 2);
        _shuffle = s.Shuffle;
        _playback.SetVolume(s.Volume);
        _playback.SetMuted(s.Muted);
        _playback.SetRate(NormalizeRate(s.Rate));

        _recent.Clear();
        foreach (var path in s.Recent)
        {
            try
            {
                if (File.Exists(path) && MediaCatalog.IsSupported(path)) _recent.Add(new MediaItem(path));
            }
            catch
            {
                // Ignore bad recent entries.
            }
        }
        while (_recent.Count > SettingsService.MaxRecent) _recent.RemoveAt(_recent.Count - 1);

        ApplyThemeUi();
        UpdateVolumeUi();
        UpdateSpeedUi();
        UpdateRepeatShuffleUi();
        BuildRecentView();
        RefreshQueueMeta();

        _alwaysOnTop = s.AlwaysOnTop;
        Topmost = _alwaysOnTop;
        UpdateAlwaysOnTopUi();

        _subtitleSize = s.SubtitleSize;
        _subtitleColor = s.SubtitleColor;
        _subtitleOutline = s.SubtitleOutline;
        _playback.ConfigureSubtitleStyle(_subtitleSize, _subtitleColor, _subtitleOutline);
        ApplySubtitleStyleUi();

        _eqPreset = s.EqualizerPreset;
        _eqBass = s.EqualizerBass;
        _eqMid = s.EqualizerMid;
        _eqTreble = s.EqualizerTreble;
        _playback.ConfigureEqualizer(_eqPreset, _eqBass, _eqMid, _eqTreble);
        ApplyEqualizerUi();

        UpdateSleepUi();
        UpdateAbLoopUi();
    }

    private static double NormalizeRate(double rate)
    {
        double best = 1.0;
        double diff = double.MaxValue;
        foreach (var r in SpeedPresets)
        {
            double d = Math.Abs(r - rate);
            if (d < diff) { diff = d; best = r; }
        }
        return best;
    }

    // ---------------------------------------------------------------------
    // Window lifecycle and chrome
    // ---------------------------------------------------------------------

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        Interop.ApplyModernChrome(this);
        _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
        _hwndSource?.AddHook(WindowProc);
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // WM_ENTERSIZEMOVE / WM_EXITSIZEMOVE: pause the stage animations during a live resize
        // so dragging the window border stays smooth, then resume them when the drag ends.
        if (msg == 0x0231)
        {
            _inSizeMoveLoop = true;
            _resizeRestoreTimer.Stop();
            if (!_isLiveResizing)
            {
                _isLiveResizing = true;
                RefreshUi();
            }
        }
        else if (msg == 0x0232)
        {
            _inSizeMoveLoop = false;
            _resizeRestoreTimer.Stop();
            if (_isLiveResizing)
            {
                _isLiveResizing = false;
                RefreshUi();
            }
        }
        else if (msg == 0x0005 && wParam.ToInt64() != 1 && !_inSizeMoveLoop)
        {
            if (!_isLiveResizing)
            {
                _isLiveResizing = true;
                RefreshUi();
            }
            _resizeRestoreTimer.Stop();
            _resizeRestoreTimer.Start();
        }
        return IntPtr.Zero;
    }

    private void RestoreWindowBounds()
    {
        var s = _settingsService.Settings;
        if (s.WindowWidth < MinWidth - 0.5 || s.WindowHeight < MinHeight - 0.5 || !s.WindowLeft.HasValue || !s.WindowTop.HasValue) return;
        double vx = SystemParameters.VirtualScreenLeft;
        double vy = SystemParameters.VirtualScreenTop;
        double vw = Math.Max(1, SystemParameters.VirtualScreenWidth);
        double vh = Math.Max(1, SystemParameters.VirtualScreenHeight);
        double w = Math.Min(Math.Max(s.WindowWidth, MinWidth), vw);
        double h = Math.Min(Math.Max(s.WindowHeight, MinHeight), vh);
        double left = Math.Clamp(s.WindowLeft.Value, vx, Math.Max(vx, vx + vw - w));
        double top = Math.Clamp(s.WindowTop.Value, vy, Math.Max(vy, vy + vh - h));
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = left;
        Top = top;
        Width = w;
        Height = h;
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
    }

    private void SaveWindowBounds()
    {
        var s = _settingsService.Settings;
        if (_isFullscreen)
        {
            s.WindowMaximized = _preFullscreenState == WindowState.Maximized;
            if (!_preFullscreenBounds.IsEmpty && _preFullscreenBounds.Width >= MinWidth && _preFullscreenBounds.Height >= MinHeight)
            {
                s.WindowLeft = _preFullscreenBounds.Left;
                s.WindowTop = _preFullscreenBounds.Top;
                s.WindowWidth = _preFullscreenBounds.Width;
                s.WindowHeight = _preFullscreenBounds.Height;
            }
            return;
        }
        if (WindowState is WindowState.Maximized or WindowState.Minimized)
        {
            var rb = RestoreBounds;
            s.WindowMaximized = WindowState == WindowState.Maximized;
            if (!rb.IsEmpty && rb.Width >= MinWidth && rb.Height >= MinHeight)
            {
                s.WindowLeft = rb.Left;
                s.WindowTop = rb.Top;
                s.WindowWidth = rb.Width;
                s.WindowHeight = rb.Height;
            }
            return;
        }
        s.WindowMaximized = false;
        s.WindowLeft = Left;
        s.WindowTop = Top;
        s.WindowWidth = ActualWidth > 0 ? ActualWidth : Width;
        s.WindowHeight = ActualHeight > 0 ? ActualHeight : Height;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Interop.SetDark(this);
        ApplyResponsiveShell(ActualWidth);
        UpdateResponsiveLayout();

        var paths = _startupArgs
            .Where(a => !string.IsNullOrWhiteSpace(a) && !a.StartsWith("-", StringComparison.Ordinal))
            .ToArray();
        if (paths.Length > 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => AddAndPlay(paths)));
        }
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _isClosing = true;
        _progressTimer.Stop();
        _idleReleaseTimer.Stop();
        _toastTimer.Stop();
        _autoHideTimer.Stop();
        _trackRefreshTimer.Stop();
        _beatTimer.Stop();
        _resizeRestoreTimer.Stop();
        try { _audioMeter.Dispose(); } catch { /* best effort */ }
        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(WindowProc);
            _hwndSource = null;
        }

        SaveAudioSettings();
        SaveCurrentPositionNow();
        SaveWindowBounds();
        _sleepTimer.Stop();
        if (_miniPlayer != null)
        {
            var mini = _miniPlayer;
            _miniPlayer = null;
            _restoringFromMini = true;
            try { mini.Closing -= MiniPlayer_Closing; mini.Close(); } catch { /* best effort */ }
            _restoringFromMini = false;
        }
        _settingsService.Save();

        try { _playback.Dispose(); } catch (Exception ex) { App.Log("Dispose error: " + ex.Message); }
        try { VideoView.Dispose(); } catch { /* best effort */ }
        App.Log("Closed.");
    }

    private void AlwaysOnTop_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingAlwaysOnTop) return;
        _alwaysOnTop = AlwaysOnTopToggle.IsChecked == true;
        Topmost = _alwaysOnTop;
        _settingsService.Settings.AlwaysOnTop = _alwaysOnTop;
        _settingsService.Save();
        UpdateAlwaysOnTopUi();
        ShowToast(_alwaysOnTop ? "Always on top: on" : "Always on top: off");
    }

    private void UpdateAlwaysOnTopUi()
    {
        _syncingAlwaysOnTop = true;
        try { AlwaysOnTopToggle.IsChecked = _alwaysOnTop; }
        finally { _syncingAlwaysOnTop = false; }
        ToolTipService.SetToolTip(AlwaysOnTopToggle, _alwaysOnTop ? "Always on top: on · click for off" : "Always on top: off · click for on");
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_isFullscreen) return;
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.LeftButton != MouseButtonState.Pressed) return;
        try { DragMove(); } catch { /* ignore */ }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeRestore_Click(object sender, RoutedEventArgs e)
    {
        if (_isFullscreen) return;
        ToggleMaximize();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        bool max = WindowState == WindowState.Maximized;
        MaxRestoreIcon.Kind = max ? IconKind.Restore : IconKind.Maximize;
        ToolTipService.SetToolTip(MaxRestoreButton, max ? "Restore" : "Maximize");
        if (_isFullscreen && !_switchingFullscreen && WindowState != WindowState.Maximized)
        {
            ExitFullscreen();
        }
    }

    // ---------------------------------------------------------------------
    // Keyboard
    // ---------------------------------------------------------------------

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        HandleShortcut(e);
    }

    private void HandleShortcut(KeyEventArgs e)
    {
        if (_isClosing) return;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        if (JumpPopup.IsOpen || MediaInfoPopup.IsOpen || ShortcutsPopup.IsOpen)
        {
            if (e.Key == Key.Escape)
            {
                CloseSheets();
                e.Handled = true;
            }
            else if (ShortcutsPopup.IsOpen && (e.Key == Key.OemQuestion || e.Key == Key.F1))
            {
                ShortcutsPopup.IsOpen = false;
                e.Handled = true;
            }
            return;
        }

        if (ThemePopup.IsOpen && e.Key == Key.Escape)
        {
            ThemePopup.IsOpen = false;
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.OemQuestion:
            case Key.F1:
                if (!e.IsRepeat) ToggleShortcuts();
                e.Handled = true;
                break;
            case Key.J:
                if (!e.IsRepeat) OpenJump();
                e.Handled = true;
                break;
            case Key.A:
                if (!e.IsRepeat)
                {
                    if (shift) ClearAbLoop();
                    else SetLoopPoint(isStart: true);
                }
                e.Handled = true;
                break;
            case Key.B:
                if (!e.IsRepeat)
                {
                    if (shift) ClearAbLoop();
                    else SetLoopPoint(isStart: false);
                }
                e.Handled = true;
                break;
            case Key.Space:
                if (!e.IsRepeat) TogglePlayPause();
                e.Handled = true;
                break;
            case Key.O:
                if (shift) OpenFolder(); else OpenMedia();
                e.Handled = true;
                break;
            case Key.F:
                if (!e.IsRepeat) ToggleFullscreen();
                e.Handled = true;
                break;
            case Key.T:
                if (!e.IsRepeat) ToggleTools();
                e.Handled = true;
                break;
            case Key.Escape:
                if (_toolsOpen)
                {
                    _toolsOpen = false;
                    if (_isFullscreen && _phase == PlaybackPhase.Playing) RestartAutoHideTimer();
                    RefreshUi();
                }
                else if (_isFullscreen)
                {
                    ExitFullscreen();
                }
                e.Handled = true;
                break;
            case Key.M:
                if (!e.IsRepeat) ToggleMute();
                e.Handled = true;
                break;
            case Key.S:
                if (!e.IsRepeat) StopPlaybackByIdle();
                e.Handled = true;
                break;
            case Key.N:
                if (!e.IsRepeat) NextItem();
                e.Handled = true;
                break;
            case Key.P:
                if (!e.IsRepeat) PreviousItem();
                e.Handled = true;
                break;
            case Key.Left:
                SeekRelative(shift ? -30 : -5);
                e.Handled = true;
                break;
            case Key.Right:
                SeekRelative(shift ? 30 : 5);
                e.Handled = true;
                break;
            case Key.Up:
                AdjustVolume(5);
                e.Handled = true;
                break;
            case Key.Down:
                AdjustVolume(-5);
                e.Handled = true;
                break;
            case Key.MediaPlayPause:
                if (!e.IsRepeat) TogglePlayPause();
                e.Handled = true;
                break;
            case Key.MediaNextTrack:
                if (!e.IsRepeat) NextItem();
                e.Handled = true;
                break;
            case Key.MediaPreviousTrack:
                if (!e.IsRepeat) PreviousItem();
                e.Handled = true;
                break;
        }
    }

    // ---------------------------------------------------------------------
    // Opening and queueing media
    // ---------------------------------------------------------------------

    private void OpenMedia_Click(object sender, RoutedEventArgs e) => OpenMedia();

    private void OpenFolder_Click(object sender, RoutedEventArgs e) => OpenFolder();

    private void OpenMedia()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open media",
            Filter = MediaCatalog.MediaDialogFilter,
            Multiselect = true,
            CheckFileExists = true
        };
        var folder = _settingsService.Settings.LastFolder;
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)) dialog.InitialDirectory = folder;

        if (dialog.ShowDialog(this) == true)
        {
            var firstFolder = Path.GetDirectoryName(dialog.FileNames[0]);
            if (!string.IsNullOrWhiteSpace(firstFolder) && Directory.Exists(firstFolder))
            {
                _settingsService.Settings.LastFolder = firstFolder;
            }
            AddAndPlay(dialog.FileNames);
        }
    }

    private void OpenFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Open folder",
            Multiselect = false
        };
        var folder = _settingsService.Settings.LastFolder;
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)) dialog.InitialDirectory = folder;

        if (dialog.ShowDialog(this) != true) return;
        var files = MediaCatalog.ScanFolder(dialog.FolderName);
        if (files.Count == 0)
        {
            ShowToast("No supported media found in that folder (top level only).");
            return;
        }
        _settingsService.Settings.LastFolder = dialog.FolderName;
        _settingsService.Save();
        AddAndPlay(files);
    }

    private void AddAndPlay(IEnumerable<string> rawPaths)
    {
        var files = MediaCatalog.ExpandPaths(rawPaths);
        if (files.Count == 0)
        {
            ShowToast("No supported media found. Try MP4, MKV, MOV, MP3, FLAC, WAV, and similar.");
            return;
        }
        var first = AddToQueue(files);
        if (first == null) return;
        if (files.Count > 1) ShowToast($"{files.Count} files added to the queue.");
        PlayItem(first, pushHistory: true);
    }

    private void AddDroppedFiles(string[] rawPaths)
    {
        var files = MediaCatalog.ExpandPaths(rawPaths);
        if (files.Count == 0)
        {
            ShowToast("No supported media found in those items.");
            return;
        }
        var first = AddToQueue(files);
        if (first == null) return;
        bool idle = _currentItem == null || _phase is PlaybackPhase.Empty or PlaybackPhase.Stopped or PlaybackPhase.Ended or PlaybackPhase.Error;
        if (idle)
        {
            ShowToast($"{files.Count} files added. Starting the first one.");
            PlayItem(first, pushHistory: true);
        }
        else
        {
            ShowToast($"{files.Count} files added to the queue.");
        }
    }

    private MediaItem? AddToQueue(IEnumerable<string> files)
    {
        MediaItem? first = null;
        int added = 0;
        foreach (var path in files)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            MediaItem? item = _queue.FirstOrDefault(q => string.Equals(q.FilePath, path, StringComparison.OrdinalIgnoreCase));
            if (item == null)
            {
                item = new MediaItem(path);
                _queue.Add(item);
                added++;
            }
            first ??= item;
        }
        if (added > 0) RefreshQueueMeta();
        return first;
    }

    private MediaItem EnsureInQueue(MediaItem item)
    {
        var existing = _queue.FirstOrDefault(q => string.Equals(q.FilePath, item.FilePath, StringComparison.OrdinalIgnoreCase));
        if (existing != null) return existing;
        _queue.Add(item);
        RefreshQueueMeta();
        return item;
    }

    private void RefreshQueueMeta()
    {
        for (int i = 0; i < _queue.Count; i++) _queue[i].Index = i;
        _shufflePlayed.RemoveWhere(i => i < 0 || i >= _queue.Count);
        QueueCountText.Text = _queue.Count.ToString(CultureInfo.InvariantCulture);
        QueueEmpty.Visibility = _queue.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        QueueList.Visibility = _queue.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateQueueSelection();
    }

    private void UpdateQueueSelection()
    {
        if (_currentItem != null && _queue.Contains(_currentItem))
        {
            QueueList.SelectedItem = _currentItem;
            if (QueueList.IsVisible) QueueList.ScrollIntoView(_currentItem);
        }
        else
        {
            QueueList.SelectedItem = null;
        }
    }

    private void SetCurrentItem(MediaItem item)
    {
        if (_currentItem != null) _currentItem.IsCurrent = false;
        _currentItem = item;
        _currentItem.IsCurrent = true;
        UpdateQueueSelection();
    }

    private void QueueList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((DateTime.UtcNow - _queueDragEndedUtc).TotalMilliseconds < 250)
        {
            e.Handled = true;
            return;
        }
        if (e.OriginalSource is not DependencyObject source) return;
        if (FindAncestor<ButtonBase>(source) != null) return;
        var container = FindAncestor<ListBoxItem>(source);
        if (container?.DataContext is not MediaItem item) return;
        e.Handled = true;
        if (ReferenceEquals(item, _currentItem) && _phase is PlaybackPhase.Playing or PlaybackPhase.Paused or PlaybackPhase.Opening)
        {
            if (_phase == PlaybackPhase.Playing || _phase == PlaybackPhase.Paused) TogglePlayPause();
        }
        else
        {
            PlayItem(item, pushHistory: !ReferenceEquals(item, _currentItem));
        }
    }

    private void QueueRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: MediaItem item }) return;
        bool wasCurrent = ReferenceEquals(item, _currentItem);
        _queue.Remove(item);
        _history.Clear();
        _shufflePlayed.Clear();
        if (_currentItem != null)
        {
            int ci = _queue.IndexOf(_currentItem);
            if (ci >= 0) _shufflePlayed.Add(ci);
        }
        RefreshQueueMeta();
        RefreshUi();
        if (wasCurrent && _phase is PlaybackPhase.Playing or PlaybackPhase.Paused or PlaybackPhase.Opening)
            ShowToast("Removed from queue. Current playback continues.");
    }

    private void ClearQueue_Click(object sender, RoutedEventArgs e)
    {
        if (_queue.Count == 0) return;
        _queue.Clear();
        _history.Clear();
        _shufflePlayed.Clear();
        RefreshQueueMeta();
        RefreshUi();
        ShowToast("Queue cleared. Current playback, if any, continues.");
    }

    // ---------------------------------------------------------------------
    // Recent files
    // ---------------------------------------------------------------------

    private void BuildRecentView()
    {
        _recentView.Clear();
        IEnumerable<MediaItem> filtered = _recentFilter switch
        {
            "Video" => _recent.Where(i => i.IsVideo),
            "Audio" => _recent.Where(i => i.IsAudio),
            _ => _recent
        };
        foreach (var item in filtered) _recentView.Add(item);

        FilterAllButton.IsChecked = _recentFilter == "All";
        FilterVideoButton.IsChecked = _recentFilter == "Video";
        FilterAudioButton.IsChecked = _recentFilter == "Audio";

        RecentEmptyText.Visibility = _recentView.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_recentView.Count == 0)
        {
            RecentEmptyText.Text = _recent.Count == 0
                ? "Your recent files will appear here. Open a file or drop media on the stage."
                : $"No recent {_recentFilter.ToLowerInvariant()} files.";
        }
    }

    private void RecentFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: string filter })
        {
            _recentFilter = filter;
            BuildRecentView();
            RecentList.SelectedItem = null;
        }
    }

    private void RecentList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source) return;
        var container = FindAncestor<ListBoxItem>(source);
        if (container?.DataContext is not MediaItem recentItem) return;
        e.Handled = true;
        RecentList.SelectedItem = null;
        if (!File.Exists(recentItem.FilePath))
        {
            _recent.Remove(recentItem);
            BuildRecentView();
            ShowToast("That file is no longer at its saved path.");
            return;
        }
        var queueItem = EnsureInQueue(recentItem);
        PlayItem(queueItem, pushHistory: !ReferenceEquals(queueItem, _currentItem));
    }

    private void AddRecent(MediaItem item)
    {
        try
        {
            _recent.RemoveAll(r => string.Equals(r.FilePath, item.FilePath, StringComparison.OrdinalIgnoreCase));
            _recent.Insert(0, item);
            while (_recent.Count > SettingsService.MaxRecent) _recent.RemoveAt(_recent.Count - 1);
            _settingsService.AddRecent(item.FilePath);
            _settingsService.Save();
            BuildRecentView();
        }
        catch (Exception ex)
        {
            App.Log("AddRecent failed: " + ex.Message);
        }
    }

    private void ClearRecent_Click(object sender, RoutedEventArgs e)
    {
        if (_recent.Count == 0) return;
        _recent.Clear();
        _settingsService.Settings.Recent.Clear();
        _settingsService.Save();
        BuildRecentView();
        ShowToast("Recent list cleared. Files were not deleted.");
    }

    // ---------------------------------------------------------------------
    // Playback control
    // ---------------------------------------------------------------------

    private void PlayItem(MediaItem item, bool pushHistory, long? startAtMs = null)
    {
        if (item == null || _isClosing) return;

        if (!ReferenceEquals(_currentItem, item))
        {
            SaveCurrentPositionNow();
            if (pushHistory && _currentItem != null)
            {
                int prevIndex = _queue.IndexOf(_currentItem);
                if (prevIndex >= 0)
                {
                    _history.Add(prevIndex);
                    if (_history.Count > MaxHistory) _history.RemoveAt(0);
                }
            }
            SetCurrentItem(item);
            HideSeekPreview();
            _seekPreviewPath = null;
            _seekPreviewImage = null;
            _seekPreviewLoading = false;
        }

        if (!string.Equals(_loopItemPath, item.FilePath, StringComparison.OrdinalIgnoreCase)) ClearAbLoop(quiet: true);
        if (!string.Equals(_externalSubtitleItemPath, item.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            _externalSubtitlePath = null;
            _externalSubtitleItemPath = null;
        }

        // Resume where the file stopped last time, unless the caller asks for a specific time.
        if (startAtMs.HasValue)
        {
            _pendingResumeMs = Math.Max(0, startAtMs.Value);
            _pendingResumeAuto = false;
        }
        else if (_settingsService.Settings.Positions.TryGetValue(item.FilePath, out long savedPosition) && savedPosition >= ResumeMinMs)
        {
            _pendingResumeMs = savedPosition;
            _pendingResumeAuto = true;
        }
        else
        {
            _pendingResumeMs = 0;
            _pendingResumeAuto = false;
        }

        if (_shuffle)
        {
            int idx = _queue.IndexOf(item);
            if (idx >= 0) _shufflePlayed.Add(idx);
        }

        _idleReleaseTimer.Stop();
        _progressTimer.Stop();
        _trackRefreshTimer.Stop();
        _autoHideTimer.Stop();
        _toolsOpen = false;
        _controlsHidden = false;
        _seekDragging = false;
        _phase = PlaybackPhase.Opening;
        _pauseAfterRestart = startAtMs.HasValue && _pauseAfterRestart;
        AudioGroove.IsActive = false;

        if (!File.Exists(item.FilePath))
        {
            _pendingResumeMs = 0;
            _pendingResumeAuto = false;
            _pauseAfterRestart = false;
            try { _playback.StopPlayback(); } catch { /* ignore */ }
            OnPlaybackError("The file is no longer at that path: " + item.FilePath);
            return;
        }

        RefreshTracksUi();
        RefreshChaptersUi();
        RefreshUi();

        try
        {
            bool started = _playback.PlayFile(item.FilePath);
            App.Log($"Play requested: {item.FilePath} (started={started}, engineLoaded={_playback.IsEngineLoaded})");
            if (!started)
            {
                _pendingResumeMs = 0;
                _pendingResumeAuto = false;
                _pauseAfterRestart = false;
                OnPlaybackError("VLC did not start playback for this file.");
                return;
            }
            var folder = Path.GetDirectoryName(item.FilePath);
            if (!string.IsNullOrWhiteSpace(folder)) _settingsService.Settings.LastFolder = folder;
            AddRecent(item);
            UpdateEngineUi();
        }
        catch (Exception ex)
        {
            App.Log("PlayFile failed: " + ex);
            OnPlaybackError("VLC could not start. " + ex.Message);
        }
    }

    private void OnEngineLoadedUi()
    {
        _engineEverLoaded = true;
        EnsureEqualizerPresetsBuilt();
        UpdateEngineUi();
        RefreshUi();
    }

    private void OnEngineReleasedUi()
    {
        if (_isClosing) return;
        ResetAspectTilesToAuto();
        UpdateEngineUi();
        RefreshUi();
        // VLC is gone; return its unused pages to Windows once the UI has settled.
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            if (_isClosing) return;
            Interop.TrimWorkingSet();
            App.Log("Idle working set trimmed.");
        }));
    }

    private void OnPlaybackPlaying()
    {
        if (_isClosing || _currentItem == null) return;
        if (!_playback.IsPlaying) return;

        _phase = PlaybackPhase.Playing;
        long len = _playback.LengthMs;
        if (len > 0) _currentItem.DurationMs = len;
        if (!_progressTimer.IsEnabled) _progressTimer.Start();
        _trackRefreshTimer.Stop();
        _trackRefreshTimer.Start();
        RefreshTracksUi();
        RefreshChaptersUi();
        RefreshMediaInfo(updateUi: false);
        RefreshUi();
        ApplyPendingSubtitleSelection();
        _playback.RefreshEqualizer();
        ApplyPendingResume();
        if (_pauseAfterRestart)
        {
            _pauseAfterRestart = false;
            _playback.Pause();
            _phase = PlaybackPhase.Paused;
            _progressTimer.Stop();
            RefreshUi();
        }
        if (_miniPlayer != null && _currentItem != null && !_currentItem.IsAudio) RestoreFromMiniPlayer();
        if (_isFullscreen && _phase == PlaybackPhase.Playing) RestartAutoHideTimer();
    }

    private void ApplyPendingResume()
    {
        if (_pendingResumeMs <= 0 || _currentItem == null || !_playback.IsEngineLoaded) return;
        long len = _playback.LengthMs;
        if (len <= 0 || !_playback.IsSeekable) return;
        long target = _pendingResumeMs;
        bool auto = _pendingResumeAuto;
        _pendingResumeMs = 0;
        _pendingResumeAuto = false;
        if (target < ResumeMinMs || target >= len - ResumeEndMarginMs) return;
        _playback.SeekToMs(target);
        if (auto)
        {
            ShowToast("Resumed at " + MediaCatalog.FormatTime(target));
            App.Log("Resumed at " + target + " ms: " + (_currentItem?.FileName ?? string.Empty));
        }
    }

    private void ApplyPendingSubtitleSelection()
    {
        try { _playback.SetSubtitleDelayMs(_subtitleDelayMs); } catch { /* ignore */ }
        if (_currentItem != null && !string.IsNullOrEmpty(_externalSubtitlePath)
            && string.Equals(_externalSubtitleItemPath, _currentItem.FilePath, StringComparison.OrdinalIgnoreCase)
            && File.Exists(_externalSubtitlePath))
        {
            if (_playback.SetSubtitleFile(_externalSubtitlePath!)) ScheduleTrackRefresh();
        }
    }

    private void OnPlaybackLength(long length)
    {
        if (_currentItem == null || length <= 0) return;
        _currentItem.DurationMs = length;
        if (_pendingResumeMs > 0) ApplyPendingResume();
        RefreshUi();
    }

    private void ScheduleTrackRefresh()
    {
        if (_isClosing || !_playback.IsEngineLoaded) return;
        _trackRefreshTimer.Stop();
        _trackRefreshTimer.Start();
    }

    private void RefreshMediaInfo(bool updateUi)
    {
        if (_currentItem == null || _phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused)) return;
        var info = _playback.ReadMediaInfo();
        if (!string.IsNullOrWhiteSpace(info.VideoInfo)) _currentItem.VideoInfoText = info.VideoInfo;
        if (!string.IsNullOrWhiteSpace(info.AudioInfo)) _currentItem.AudioInfoText = info.AudioInfo;
        if (updateUi) RefreshUi();
    }

    private void OnPlaybackEndReached()
    {
        if (_isClosing) return;
        if (_phase is not (PlaybackPhase.Opening or PlaybackPhase.Playing or PlaybackPhase.Paused)) return;
        if (_currentItem == null)
        {
            FinishWithEnd();
            return;
        }

        if (_sleepMode == SleepTimerMode.EndOfFile)
        {
            _settingsService.Settings.Positions.Remove(_currentItem.FilePath);
            ResetSleepTimer();
            UpdateSleepUi();
            FinishWithEnd();
            ShowToast("Sleep timer: playback ended after this file.");
            App.Log("Sleep timer fired: end of file.");
            return;
        }

        // A finished file starts from the beginning next time.
        _settingsService.Settings.Positions.Remove(_currentItem.FilePath);

        if (_repeatMode == RepeatMode.One)
        {
            App.Log("End reached: repeat one.");
            PlayItem(_currentItem, pushHistory: false);
            return;
        }

        if (TryGetAutoNextIndex(out int next))
        {
            App.Log("End reached: auto-next index " + next);
            PlayItem(_queue[next], pushHistory: true);
            return;
        }

        FinishWithEnd();
    }

    private bool TryGetAutoNextIndex(out int index)
    {
        index = -1;
        if (_queue.Count == 0) return false;
        int cur = _currentItem != null ? _queue.IndexOf(_currentItem) : -1;

        if (_shuffle)
        {
            var candidates = new List<int>();
            for (int i = 0; i < _queue.Count; i++)
            {
                if (i != cur && !_shufflePlayed.Contains(i)) candidates.Add(i);
            }
            if (candidates.Count == 0)
            {
                if (_repeatMode == RepeatMode.All)
                {
                    _shufflePlayed.Clear();
                    if (cur >= 0) _shufflePlayed.Add(cur);
                    if (_queue.Count == 1)
                    {
                        index = 0;
                        return true;
                    }
                    for (int i = 0; i < _queue.Count; i++)
                    {
                        if (i != cur) candidates.Add(i);
                    }
                }
                else
                {
                    return false;
                }
            }
            index = candidates[_rng.Next(candidates.Count)];
            return true;
        }

        int next;
        if (cur < 0) next = 0;
        else
        {
            next = cur + 1;
            if (next >= _queue.Count)
            {
                if (_repeatMode == RepeatMode.All) next = 0;
                else return false;
            }
        }
        index = next;
        return true;
    }

    private void FinishWithEnd()
    {
        _progressTimer.Stop();
        _trackRefreshTimer.Stop();
        _autoHideTimer.Stop();
        _toolsOpen = false;
        _controlsHidden = false;
        _phase = PlaybackPhase.Ended;
        _pendingResumeMs = 0;
        _pendingResumeAuto = false;
        ClearAbLoop(quiet: true);
        SetResult("END OF QUEUE", "That's a wrap.", "Nothing else is queued. Replay this file, or open more media.", "Replay");
        StartIdleReleaseTimer();
        _settingsService.Save();
        RefreshUi();
        App.Log("End of queue.");
    }

    private void OnPlaybackError(string message)
    {
        if (_phase == PlaybackPhase.Error) return;
        _progressTimer.Stop();
        _trackRefreshTimer.Stop();
        _autoHideTimer.Stop();
        _toolsOpen = false;
        _controlsHidden = false;
        _seekDragging = false;
        _phase = PlaybackPhase.Error;
        _pendingResumeMs = 0;
        _pendingResumeAuto = false;
        _pauseAfterRestart = false;
        ClearAbLoop(quiet: true);
        AudioGroove.IsActive = false;
        SetResult("PLAYBACK ERROR", "VLC could not play this file.", "It may be missing, damaged, or in a format VLC cannot open. Try again, or open another file.", "Try again");
        StartIdleReleaseTimer();
        RefreshUi();
        ShowToast(message);
        App.Log($"Playback error: {message} | item={_currentItem?.FilePath}");
    }

    private void OnIdleTimerTick()
    {
        if (_isClosing || !_playback.IsEngineLoaded) return;
        if (_phase is PlaybackPhase.Stopped or PlaybackPhase.Ended or PlaybackPhase.Error or PlaybackPhase.Empty)
        {
            App.Log("Idle timeout: releasing VLC engine.");
            _playback.ReleaseEngine();
        }
    }

    private void IdleReleaseTimer_Tick(object? sender, EventArgs e)
    {
        _idleReleaseTimer.Stop();
        OnIdleTimerTick();
    }

    private void StartIdleReleaseTimer()
    {
        _idleReleaseTimer.Stop();
        if (_playback.IsEngineLoaded) _idleReleaseTimer.Start();
    }

    private void TogglePlayPause()
    {
        switch (_phase)
        {
            case PlaybackPhase.Playing:
                SaveCurrentPositionNow();
                _playback.Pause();
                _phase = PlaybackPhase.Paused;
                _progressTimer.Stop();
                _lastSingleClickToggleUtc = DateTime.UtcNow;
                _settingsService.Save();
                RefreshUi();
                break;
            case PlaybackPhase.Paused:
                _playback.Resume();
                _phase = PlaybackPhase.Playing;
                if (!_progressTimer.IsEnabled) _progressTimer.Start();
                RefreshUi();
                if (_isFullscreen) RestartAutoHideTimer();
                break;
            case PlaybackPhase.Opening:
                break;
            default:
                if (_currentItem != null)
                {
                    PlayItem(_currentItem, pushHistory: false);
                }
                else if (_queue.Count > 0)
                {
                    PlayItem(_queue[0], pushHistory: false);
                }
                else
                {
                    OpenMedia();
                }
                break;
        }
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e) => TogglePlayPause();

    private void StopPlaybackByIdle()
    {
        if (!_playback.IsEngineLoaded && _currentItem == null) return;
        SaveCurrentPositionNow();
        _pendingResumeMs = 0;
        _pendingResumeAuto = false;
        _pauseAfterRestart = false;
        ClearAbLoop(quiet: true);
        _settingsService.Save();
        _progressTimer.Stop();
        _trackRefreshTimer.Stop();
        _autoHideTimer.Stop();
        try { _playback.StopPlayback(); } catch { /* ignore */ }
        AudioGroove.IsActive = false;
        _toolsOpen = false;
        _controlsHidden = false;
        _seekDragging = false;
        _phase = PlaybackPhase.Stopped;
        SetResult("STOPPED", "Playback stopped.", $"VLC will release its playback memory after {IdleReleaseSeconds} seconds idle. Press play again whenever you like.", "Play again");
        StartIdleReleaseTimer();
        RefreshUi();
        ShowToast($"Playback stopped. VLC releases idle memory in {IdleReleaseSeconds} seconds.");
        App.Log("User stopped playback.");
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => StopPlaybackByIdle();

    private void Next_Click(object sender, RoutedEventArgs e) => NextItem();

    private void Previous_Click(object sender, RoutedEventArgs e) => PreviousItem();

    private void NextItem()
    {
        if (_queue.Count == 0)
        {
            ShowToast("Queue is empty. Open media to add files.");
            return;
        }
        int cur = _currentItem != null ? _queue.IndexOf(_currentItem) : -1;
        int next;
        if (_shuffle)
        {
            if (_queue.Count == 1) next = 0;
            else
            {
                do { next = _rng.Next(_queue.Count); } while (next == cur);
            }
        }
        else
        {
            next = cur + 1;
            if (cur < 0) next = 0;
            if (next >= _queue.Count)
            {
                if (_repeatMode == RepeatMode.All) next = 0;
                else
                {
                    ShowToast("End of queue. Turn on repeat to loop.");
                    return;
                }
            }
        }
        PlayItem(_queue[next], pushHistory: cur >= 0 && next != cur);
    }

    private void PreviousItem()
    {
        if (_queue.Count == 0 && _currentItem == null)
        {
            ShowToast("Nothing to go back to.");
            return;
        }

        if (_currentItem != null && _phase is PlaybackPhase.Playing or PlaybackPhase.Paused && _playback.IsEngineLoaded && _playback.TimeMs > 3000)
        {
            _playback.SeekToMs(0);
            RefreshProgress();
            return;
        }

        int target = -1;
        while (_history.Count > 0)
        {
            int idx = _history[^1];
            _history.RemoveAt(_history.Count - 1);
            if (idx >= 0 && idx < _queue.Count && !ReferenceEquals(_queue[idx], _currentItem))
            {
                target = idx;
                break;
            }
        }
        if (target < 0)
        {
            int cur = _currentItem != null ? _queue.IndexOf(_currentItem) : -1;
            if (cur > 0) target = cur - 1;
            else if (cur < 0 && _queue.Count > 0) target = 0;
        }
        if (target >= 0) PlayItem(_queue[target], pushHistory: false);
        else ShowToast("Start of queue.");
    }

    private void Shuffle_Click(object sender, RoutedEventArgs e)
    {
        _shuffle = ShuffleToggle.IsChecked == true;
        _shufflePlayed.Clear();
        if (_shuffle && _currentItem != null)
        {
            int idx = _queue.IndexOf(_currentItem);
            if (idx >= 0) _shufflePlayed.Add(idx);
        }
        _settingsService.Settings.Shuffle = _shuffle;
        _settingsService.Save();
        UpdateRepeatShuffleUi();
        ShowToast(_shuffle ? "Shuffle on" : "Shuffle off");
    }

    private void Repeat_Click(object sender, RoutedEventArgs e)
    {
        _repeatMode = (RepeatMode)(((int)_repeatMode + 1) % 3);
        _settingsService.Settings.RepeatMode = (int)_repeatMode;
        _settingsService.Save();
        if (_repeatMode == RepeatMode.All) _shufflePlayed.Clear();
        UpdateRepeatShuffleUi();
        ShowToast(_repeatMode switch
        {
            RepeatMode.All => "Repeat: all",
            RepeatMode.One => "Repeat: one",
            _ => "Repeat: off"
        });
    }

    private void UpdateRepeatShuffleUi()
    {
        ShuffleToggle.IsChecked = _shuffle;
        RepeatToggle.IsChecked = _repeatMode != RepeatMode.None;
        RepeatIcon.Kind = _repeatMode == RepeatMode.One ? IconKind.RepeatOne : IconKind.Repeat;
        ToolTipService.SetToolTip(RepeatToggle, _repeatMode switch
        {
            RepeatMode.All => "Repeat: all · click for one",
            RepeatMode.One => "Repeat: one · click for off",
            _ => "Repeat: off · click for all"
        });
    }

    private void ResultPrimary_Click(object sender, RoutedEventArgs e)
    {
        if (_currentItem != null) PlayItem(_currentItem, pushHistory: false);
        else OpenMedia();
    }

    private void SetResult(string kicker, string title, string detail, string buttonText)
    {
        ResultKicker.Text = kicker;
        ResultTitle.Text = title;
        ResultDetail.Text = detail;
        ResultPrimaryButton.Content = buttonText;
    }

    // ---------------------------------------------------------------------
    // Seek, volume, speed
    // ---------------------------------------------------------------------

    private void SeekRelative(double seconds)
    {
        if (!_playback.IsEngineLoaded || _currentItem == null || _phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused)) return;
        if (!_playback.IsSeekable) return;
        _playback.SeekBy(seconds);
        RefreshProgress();
    }

    private void RefreshProgress()
    {
        if (_currentItem == null)
        {
            CurrentTimeMatrix.Text = "00:00";
            DurationMatrix.Text = "00:00";
            SeekBar.Value = 0;
            return;
        }

        bool live = _playback.IsEngineLoaded && _phase is PlaybackPhase.Playing or PlaybackPhase.Paused;
        long len = live ? _playback.LengthMs : 0;
        if (len <= 0) len = (long)Math.Max(0, _currentItem.DurationMs);
        if (live && len > 0 && Math.Abs(_currentItem.DurationMs - len) > 1) _currentItem.DurationMs = len;

        if (_seekDragging) return;

        long time = live ? _playback.TimeMs : 0;
        if (_phase is PlaybackPhase.Opening or PlaybackPhase.Stopped or PlaybackPhase.Ended or PlaybackPhase.Error) time = 0;
        if (time < 0) time = 0;
        if (len > 0 && time > len) time = len;

        CurrentTimeMatrix.Text = MediaCatalog.FormatTime(time);
        DurationMatrix.Text = MediaCatalog.FormatTime(len);
        SeekBar.Value = len > 0 ? Math.Clamp(time / (double)len, 0.0, 1.0) : 0.0;

        if (_pendingResumeMs > 0) ApplyPendingResume();
        if (live) TrackCurrentPosition();
        CheckAbLoop(time);
        UpdateChapterHighlightIfNeeded();
    }

    private void SaveCurrentPositionNow()
    {
        var cur = _currentItem;
        if (cur == null || !_playback.IsEngineLoaded) return;
        if (_phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused)) return;
        long time = _playback.TimeMs;
        long len = _playback.LengthMs;
        if (time < ResumeMinMs || (len > 0 && time >= len - ResumeEndMarginMs))
        {
            _settingsService.Settings.Positions.Remove(cur.FilePath);
            return;
        }
        if (time > 0) _settingsService.Settings.Positions[cur.FilePath] = time;
    }

    private void TrackCurrentPosition()
    {
        if (_currentItem == null || !_playback.IsEngineLoaded) return;
        if (_phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused)) return;
        SaveCurrentPositionNow();
        if ((DateTime.UtcNow - _lastPositionSavedUtc).TotalSeconds >= 5)
        {
            _lastPositionSavedUtc = DateTime.UtcNow;
            PersistPositions();
        }
    }

    private void PersistPositions()
    {
        var positions = _settingsService.Settings.Positions;
        if (positions.Count > SettingsService.MaxPositions)
        {
            foreach (var key in positions.Keys.Take(positions.Count - SettingsService.MaxPositions).ToList()) positions.Remove(key);
        }
        _settingsService.Save();
    }

    private void ApplyVolumeFromSlider(double fraction)
    {
        int vol = (int)Math.Round(Math.Clamp(fraction, 0, 1) * 100);
        _playback.SetVolume(vol);
        if (vol > 0 && _playback.Muted) _playback.SetMuted(false);
        _settingsService.Settings.Volume = _playback.Volume;
        _settingsService.Settings.Muted = _playback.Muted;
        UpdateVolumeUi();
    }

    private void UpdateVolumeUi()
    {
        int vol = _playback.Volume;
        bool muted = _playback.Muted;
        VolumeBar.Value = vol / 100.0;
        VolumeText.Text = muted ? "MUTE" : vol.ToString(CultureInfo.InvariantCulture);
        MuteIcon.Kind = (muted || vol == 0) ? IconKind.VolumeMute : (vol < 45 ? IconKind.VolumeLow : IconKind.VolumeHigh);
    }

    private void SaveAudioSettings()
    {
        _settingsService.Settings.Volume = _playback.Volume;
        _settingsService.Settings.Muted = _playback.Muted;
        _settingsService.Save();
    }

    private void ToggleMute()
    {
        _playback.SetMuted(!_playback.Muted);
        SaveAudioSettings();
        UpdateVolumeUi();
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => ToggleMute();

    private void AdjustVolume(int delta)
    {
        int target = Math.Clamp(_playback.Volume + delta, 0, 100);
        if (target > 0 && _playback.Muted) _playback.SetMuted(false);
        _playback.SetVolume(target);
        SaveAudioSettings();
        UpdateVolumeUi();
    }

    private void UpdateSpeedUi()
    {
        double rate = _playback.Rate;
        SpeedButton.Content = MediaCatalog.FormatRate(rate);
        foreach (var tile in SpeedTiles())
        {
            double value = ParseRateTag(tile.Tag);
            tile.IsChecked = Math.Abs(value - rate) < 0.01;
        }
    }

    private IEnumerable<ToggleButton> SpeedTiles()
    {
        yield return SpeedTile025;
        yield return SpeedTile05;
        yield return SpeedTile075;
        yield return SpeedTile10;
        yield return SpeedTile125;
        yield return SpeedTile15;
        yield return SpeedTile175;
        yield return SpeedTile20;
    }

    private static double ParseRateTag(object? tag)
    {
        return tag != null && double.TryParse(Convert.ToString(tag, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 1.0;
    }

    private void SetSpeedRate(double rate)
    {
        _playback.SetRate(rate);
        _settingsService.Settings.Rate = _playback.Rate;
        _settingsService.Save();
        UpdateSpeedUi();
        ShowToast("Playback speed " + MediaCatalog.FormatRate(_playback.Rate));
    }

    private void SpeedTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton tile) SetSpeedRate(ParseRateTag(tile.Tag));
    }

    private void Speed_Click(object sender, RoutedEventArgs e)
    {
        double current = _playback.Rate;
        int nearest = 3;
        double diff = double.MaxValue;
        for (int i = 0; i < SpeedPresets.Length; i++)
        {
            double d = Math.Abs(SpeedPresets[i] - current);
            if (d < diff) { diff = d; nearest = i; }
        }
        SetSpeedRate(SpeedPresets[(nearest + 1) % SpeedPresets.Length]);
    }

    private IEnumerable<ToggleButton> AspectTiles()
    {
        yield return AspectAutoTile;
        yield return Aspect169Tile;
        yield return Aspect43Tile;
        yield return Aspect11Tile;
        yield return Aspect219Tile;
    }

    private void AspectTile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton tile) return;
        foreach (var t in AspectTiles()) t.IsChecked = ReferenceEquals(t, tile);
        string aspect = tile.Tag as string ?? string.Empty;
        _playback.SetAspectRatio(aspect);
        ShowToast(string.IsNullOrEmpty(aspect) ? "Aspect ratio: Auto" : "Aspect ratio: " + aspect);
    }

    private void ResetAspectTilesToAuto()
    {
        foreach (var t in AspectTiles()) t.IsChecked = ReferenceEquals(t, AspectAutoTile);
    }

    // ---------------------------------------------------------------------
    // Control center drawer and tracks
    // ---------------------------------------------------------------------

    private void Tools_Click(object sender, RoutedEventArgs e) => ToggleTools();

    private void ToggleTools()
    {
        if (_currentItem == null || _phase is not (PlaybackPhase.Opening or PlaybackPhase.Playing or PlaybackPhase.Paused)) return;
        _toolsOpen = !_toolsOpen;
        if (_toolsOpen)
        {
            _controlsHidden = false;
            _autoHideTimer.Stop();
            RefreshTracksUi();
            RefreshChaptersUi();
            EnsureEqualizerPresetsBuilt();
            ApplyEqualizerUi();
            UpdateSleepUi();
            UpdateAbLoopUi();
        }
        else if (_isFullscreen && _phase == PlaybackPhase.Playing)
        {
            RestartAutoHideTimer();
        }
        RefreshUi();
    }

    private void RefreshTracksUi()
    {
        AudioTracksPanel.Children.Clear();
        SubtitleTracksPanel.Children.Clear();
        if (!_isClosing && _playback.IsEngineLoaded && _currentItem != null)
        {
            var audioTracks = _playback.GetAudioTracks()
                .Where(t => t.Id >= 0 && !string.IsNullOrWhiteSpace(t.Name) && !string.Equals(t.Name.Trim(), "Disable", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            BuildTrackButtons(AudioTracksPanel, audioTracks, _playback.CurrentAudioTrackId, subtitle: false);
            AudioTracksEmpty.Visibility = audioTracks.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            var subtitleItems = new List<TrackDescription> { new() { Id = -1, Name = "Off" } };
            foreach (var track in _playback.GetSubtitleTracks())
            {
                if (track.Id < 0) continue;
                if (string.IsNullOrWhiteSpace(track.Name) || string.Equals(track.Name.Trim(), "Disable", StringComparison.OrdinalIgnoreCase)) continue;
                subtitleItems.Add(track);
            }
            BuildTrackButtons(SubtitleTracksPanel, subtitleItems, _playback.CurrentSubtitleId, subtitle: true);
        }
    }

    private void BuildTrackButtons(StackPanel panel, IReadOnlyList<TrackDescription> tracks, int currentId, bool subtitle)
    {
        int fallbackNumber = 0;
        foreach (var track in tracks)
        {
            string name;
            if (subtitle && track.Id == -1) name = "Off";
            else if (!string.IsNullOrWhiteSpace(track.Name)) name = track.Name.Trim();
            else name = $"Track {++fallbackNumber}";

            bool selected = subtitle && track.Id == -1
                ? currentId < 0
                : track.Id == currentId;

            var button = new ToggleButton
            {
                Style = (Style)FindResource("TrackToggle"),
                Content = name,
                Tag = track.Id,
                IsChecked = selected,
                Margin = new Thickness(0, 0, 0, 4),
                ToolTip = name
            };
            if (subtitle) button.Click += SubtitleTrack_Click;
            else button.Click += AudioTrack_Click;
            panel.Children.Add(button);
        }
    }

    private void AudioTrack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: int id } || id < 0) return;
        _playback.SelectAudioTrack(id);
        ScheduleTrackRefresh();
    }

    private void SubtitleTrack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: int id }) return;
        _playback.SelectSubtitle(id);
        ScheduleTrackRefresh();
    }

    private void LoadSubtitle_Click(object sender, RoutedEventArgs e)
    {
        if (!_playback.IsEngineLoaded || _currentItem == null) return;
        var dialog = new OpenFileDialog
        {
            Title = "Load subtitle file",
            Filter = MediaCatalog.SubtitleDialogFilter,
            Multiselect = false,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        bool ok = _playback.SetSubtitleFile(dialog.FileName);
        if (ok)
        {
            _externalSubtitlePath = dialog.FileName;
            _externalSubtitleItemPath = _currentItem.FilePath;
        }
        ShowToast(ok ? "Subtitle file loaded." : "VLC could not load that subtitle file.");
        ScheduleTrackRefresh();
    }

    private void Snapshot_Click(object sender, RoutedEventArgs e)
    {
        if (_currentItem == null || !_currentItem.IsVideo || !_playback.IsEngineLoaded || _phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused))
        {
            ShowToast("Play a video first to take a snapshot.");
            return;
        }
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "AXOLA Snapshots");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, $"AXOLA_{DateTime.Now:yyyyMMdd_HHmmss}.png");
            if (_playback.TryTakeSnapshot(file))
                ShowToast("Snapshot saved to Pictures\\AXOLA Snapshots");
            else
                ShowToast("Snapshot is not ready yet. Try again during playback.");
        }
        catch (Exception ex)
        {
            App.Log("Snapshot failed: " + ex.Message);
            ShowToast("Could not save the snapshot.");
        }
    }

    // ---------------------------------------------------------------------
    // Playlist files and queue reordering
    // ---------------------------------------------------------------------

    private void SavePlaylist_Click(object sender, RoutedEventArgs e)
    {
        if (_queue.Count == 0)
        {
            ShowToast("The queue is empty. Open media before saving a playlist.");
            return;
        }
        var dialog = new SaveFileDialog
        {
            Title = "Save playlist",
            Filter = "M3U playlist|*.m3u|M3U8 playlist|*.m3u8",
            DefaultExt = ".m3u",
            FileName = "AXOLA playlist.m3u",
            AddExtension = true,
            OverwritePrompt = true
        };
        var folder = _settingsService.Settings.LastFolder;
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine("#EXTM3U");
            foreach (var item in _queue)
            {
                long seconds = item.DurationMs > 0 ? (long)Math.Round(item.DurationMs / 1000.0) : -1;
                sb.Append("#EXTINF:").Append(seconds).Append(',').AppendLine(item.Title);
                sb.AppendLine(item.FilePath);
            }
            File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(false));
            ShowToast($"Saved {_queue.Count} items to {Path.GetFileName(dialog.FileName)}");
            App.Log("Playlist saved: " + dialog.FileName);
        }
        catch (Exception ex)
        {
            App.Log("Playlist save failed: " + ex.Message);
            ShowToast("Could not save the playlist.");
        }
    }

    private void LoadPlaylist_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Load playlist",
            Filter = "M3U playlist|*.m3u;*.m3u8|All files|*.*",
            Multiselect = false,
            CheckFileExists = true
        };
        var folder = _settingsService.Settings.LastFolder;
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true) return;
        var (files, skipped) = ReadPlaylist(dialog.FileName);
        if (files.Count == 0)
        {
            ShowToast(skipped > 0 ? "No playable local files were found in that playlist." : "That playlist has no entries.");
            return;
        }
        var first = AddToQueue(files);
        if (first == null) return;
        bool idle = _currentItem == null || _phase is PlaybackPhase.Empty or PlaybackPhase.Stopped or PlaybackPhase.Ended or PlaybackPhase.Error;
        ShowToast(skipped > 0 ? $"Loaded {files.Count} files from playlist. {skipped} entries skipped." : $"Loaded {files.Count} files from {Path.GetFileName(dialog.FileName)}.");
        if (idle) PlayItem(first, pushHistory: true);
        App.Log($"Playlist loaded: {dialog.FileName} ({files.Count} files, {skipped} skipped)");
    }

    private static (List<string> Files, int Skipped) ReadPlaylist(string playlistPath)
    {
        var files = new List<string>();
        int skipped = 0;
        try
        {
            string baseDir = Path.GetDirectoryName(Path.GetFullPath(playlistPath)) ?? string.Empty;
            foreach (var rawLine in File.ReadLines(playlistPath))
            {
                string line = rawLine.Trim().Trim('\uFEFF');
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                if (line.Contains("://", StringComparison.Ordinal))
                {
                    // Local files only; streams are skipped.
                    skipped++;
                    continue;
                }
                string path;
                try { path = Path.IsPathRooted(line) ? Path.GetFullPath(line) : Path.GetFullPath(Path.Combine(baseDir, line)); }
                catch { skipped++; continue; }
                if (File.Exists(path) && MediaCatalog.IsSupported(path)) files.Add(path);
                else skipped++;
            }
        }
        catch (Exception ex)
        {
            App.Log("Playlist read failed: " + ex.Message);
        }
        return (files, skipped);
    }

    private void QueueList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _queueDragArmed = false;
        _queueDragItem = null;
        if (e.OriginalSource is not DependencyObject source) return;
        if (FindAncestor<ButtonBase>(source) != null) return;
        var container = FindAncestor<ListBoxItem>(source);
        if (container?.DataContext is not MediaItem item) return;
        _queueDragStart = e.GetPosition(QueueList);
        _queueDragItem = item;
        _queueDragArmed = true;
    }

    private void QueueList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_queueDragArmed || _queueDragItem == null || e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(QueueList);
        if (Math.Abs(pos.X - _queueDragStart.X) < 6 && Math.Abs(pos.Y - _queueDragStart.Y) < 6) return;
        var item = _queueDragItem;
        _queueDragArmed = false;
        _queueDragItem = null;
        try
        {
            DragDrop.DoDragDrop(QueueList, new DataObject(QueueDragFormat, item), DragDropEffects.Move);
        }
        catch { /* ignore */ }
        finally
        {
            _queueDragEndedUtc = DateTime.UtcNow;
            QueueDropLine.Visibility = Visibility.Collapsed;
            _queueDropIndex = -1;
        }
    }

    private void QueueList_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(QueueDragFormat))
        {
            // A file drop over the queue: let the window drop handler take it.
            e.Handled = false;
            return;
        }
        e.Handled = true;
        e.Effects = DragDropEffects.Move;
        _queueDropIndex = GetQueueDropIndex(e.GetPosition(QueueList));
        ShowQueueDropLine(_queueDropIndex);
    }

    private void QueueList_DragLeave(object sender, DragEventArgs e)
    {
        QueueDropLine.Visibility = Visibility.Collapsed;
        _queueDropIndex = -1;
    }

    private void QueueList_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(QueueDragFormat)) return; // allow file drop to bubble to the window
        e.Handled = true;
        QueueDropLine.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(QueueDragFormat) is not MediaItem item) return;
        int target = GetQueueDropIndex(e.GetPosition(QueueList));
        _queueDropIndex = -1;
        _queueDragEndedUtc = DateTime.UtcNow;
        if (target < 0) return;
        MoveQueueItem(item, target);
    }

    private int GetQueueDropIndex(Point pos)
    {
        for (int i = 0; i < _queue.Count; i++)
        {
            if (QueueList.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem container) continue;
            var topLeft = container.TranslatePoint(new Point(0, 0), QueueList);
            double mid = topLeft.Y + container.ActualHeight / 2.0;
            if (pos.Y < mid) return i;
        }
        return _queue.Count;
    }

    private void ShowQueueDropLine(int index)
    {
        if (index < 0 || _queue.Count == 0)
        {
            QueueDropLine.Visibility = Visibility.Collapsed;
            return;
        }
        double y = 0;
        if (index >= _queue.Count)
        {
            if (QueueList.ItemContainerGenerator.ContainerFromIndex(_queue.Count - 1) is ListBoxItem last)
            {
                var p = last.TranslatePoint(new Point(0, 0), QueueList);
                y = p.Y + last.ActualHeight;
            }
        }
        else if (QueueList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem target)
        {
            y = target.TranslatePoint(new Point(0, 0), QueueList).Y;
        }
        var m = QueueDropLine.Margin;
        QueueDropLine.Margin = new Thickness(m.Left, Math.Max(0, y - 1), m.Right, 0);
        QueueDropLine.Visibility = Visibility.Visible;
    }

    private void MoveQueueItem(MediaItem item, int insertionIndex)
    {
        int oldIndex = _queue.IndexOf(item);
        if (oldIndex < 0) return;
        int newIndex = insertionIndex;
        if (newIndex > oldIndex) newIndex--;
        newIndex = Math.Clamp(newIndex, 0, _queue.Count - 1);
        if (newIndex == oldIndex) return;
        _queue.Move(oldIndex, newIndex);
        _history.Clear();
        _shufflePlayed.Clear();
        RefreshQueueMeta();
        if (_shuffle && _currentItem != null)
        {
            int ci = _queue.IndexOf(_currentItem);
            if (ci >= 0) _shufflePlayed.Add(ci);
        }
        ShowToast($"Moved to position {newIndex + 1} of {_queue.Count}.");
        App.Log($"Queue reordered: {item.FileName} -> {newIndex + 1}");
    }

    // ---------------------------------------------------------------------
    // Seek bar hover preview
    // ---------------------------------------------------------------------

    private void SeekBar_MouseMove(object sender, MouseEventArgs e)
    {
        var cur = _currentItem;
        if (cur == null || !SeekBar.IsEnabled)
        {
            HideSeekPreview();
            return;
        }
        long len = _playback.IsEngineLoaded && _phase is PlaybackPhase.Playing or PlaybackPhase.Paused
            ? _playback.LengthMs
            : (long)cur.DurationMs;
        if (len <= 0)
        {
            HideSeekPreview();
            return;
        }
        double fraction = SeekBar.FractionAtX(e.GetPosition(SeekBar).X);
        SeekPreviewTime.Text = MediaCatalog.FormatTime((long)(len * fraction));
        double width = SeekBar.ActualWidth;
        double offset = (fraction - 0.5) * width;
        double maxOffset = Math.Max(0, width / 2.0 - 96.0);
        SeekPreviewPopup.HorizontalOffset = Math.Clamp(offset, -maxOffset, maxOffset);
        if (!SeekPreviewPopup.IsOpen) SeekPreviewPopup.IsOpen = true;
        EnsureSeekPreviewThumbAsync(cur);
    }

    private void HideSeekPreview()
    {
        if (SeekPreviewPopup != null && SeekPreviewPopup.IsOpen) SeekPreviewPopup.IsOpen = false;
    }

    private void EnsureSeekPreviewThumbAsync(MediaItem cur)
    {
        if (cur.Artwork != null)
        {
            SeekPreviewImage.Source = cur.Artwork;
            SeekPreviewThumbFrame.Visibility = Visibility.Visible;
            return;
        }
        if (cur.IsAudio)
        {
            SeekPreviewThumbFrame.Visibility = Visibility.Collapsed;
            EnsureArtworkAsync(cur);
            return;
        }
        if (string.Equals(_seekPreviewPath, cur.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            if (_seekPreviewImage != null)
            {
                SeekPreviewImage.Source = _seekPreviewImage;
                SeekPreviewThumbFrame.Visibility = Visibility.Visible;
            }
            else
            {
                SeekPreviewThumbFrame.Visibility = Visibility.Collapsed;
            }
            return;
        }
        if (_seekPreviewLoading) return;
        _seekPreviewPath = cur.FilePath;
        _seekPreviewImage = null;
        _seekPreviewLoading = true;
        SeekPreviewThumbFrame.Visibility = Visibility.Collapsed;
        string path = cur.FilePath;
        var thread = new Thread(() =>
        {
            ImageSource? image = null;
            try { image = FileArtwork.TryLoadThumbnail(path, 320); }
            catch { /* no thumbnail for this file */ }
            Ui(() =>
            {
                _seekPreviewLoading = false;
                if (!string.Equals(_seekPreviewPath, path, StringComparison.OrdinalIgnoreCase)) return;
                _seekPreviewImage = image;
                if (image != null && _currentItem != null && string.Equals(_currentItem.FilePath, path, StringComparison.OrdinalIgnoreCase) && SeekPreviewPopup.IsOpen)
                {
                    SeekPreviewImage.Source = image;
                    SeekPreviewThumbFrame.Visibility = Visibility.Visible;
                }
            });
        })
        {
            IsBackground = true,
            Name = "AXOLA seek preview"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    // ---------------------------------------------------------------------
    // Subtitle style and delay
    // ---------------------------------------------------------------------

    private void SubtitleStyle_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingSubtitleUi || sender is not ToggleButton { Tag: string value } tile) return;
        if (tile.IsChecked != true)
        {
            // Clicking the active option must keep it selected.
            ApplySubtitleStyleUi();
            return;
        }
        string group;
        if (ReferenceEquals(tile, SubSizeSmall) || ReferenceEquals(tile, SubSizeMedium) || ReferenceEquals(tile, SubSizeLarge) || ReferenceEquals(tile, SubSizeXLarge)) group = "size";
        else if (ReferenceEquals(tile, SubOutlineNone) || ReferenceEquals(tile, SubOutlineThin) || ReferenceEquals(tile, SubOutlineThick)) group = "outline";
        else group = "color";

        if (group == "size") _subtitleSize = value;
        else if (group == "outline") _subtitleOutline = value;
        else _subtitleColor = value;

        var s = _settingsService.Settings;
        s.SubtitleSize = _subtitleSize;
        s.SubtitleColor = _subtitleColor;
        s.SubtitleOutline = _subtitleOutline;
        _playback.ConfigureSubtitleStyle(_subtitleSize, _subtitleColor, _subtitleOutline);
        _settingsService.Save();
        ApplySubtitleStyleUi();
        string label = group == "size" ? "Subtitle size: " + _subtitleSize : group == "outline" ? "Subtitle outline: " + _subtitleOutline : "Subtitle color: " + _subtitleColor;
        ShowToast(label);
        App.Log(label);
        RestartPlaybackForSubtitleStyle();
    }

    private void RestartPlaybackForSubtitleStyle()
    {
        if (_currentItem == null || !_playback.IsEngineLoaded || _phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused)) return;
        long time = Math.Max(0, _playback.TimeMs);
        bool wasPaused = _phase == PlaybackPhase.Paused;
        bool wasToolsOpen = _toolsOpen;
        _pauseAfterRestart = wasPaused;
        _playback.ReleaseEngine();
        PlayItem(_currentItem, pushHistory: false, startAtMs: Math.Max(0, time - 300));
        if (!_playback.IsEngineLoaded) _pauseAfterRestart = false;
        if (wasToolsOpen && _phase is PlaybackPhase.Opening or PlaybackPhase.Playing or PlaybackPhase.Paused)
        {
            _toolsOpen = true;
            RefreshUi();
            UpdateToolsButtonUi();
        }
    }

    private void ApplySubtitleStyleUi()
    {
        _syncingSubtitleUi = true;
        try
        {
            SubSizeSmall.IsChecked = _subtitleSize == "Small";
            SubSizeMedium.IsChecked = _subtitleSize == "Medium";
            SubSizeLarge.IsChecked = _subtitleSize == "Large";
            SubSizeXLarge.IsChecked = _subtitleSize == "X-Large";
            SubColorWhite.IsChecked = _subtitleColor == "White";
            SubColorYellow.IsChecked = _subtitleColor == "Yellow";
            SubColorCyan.IsChecked = _subtitleColor == "Cyan";
            SubColorGreen.IsChecked = _subtitleColor == "Green";
            SubOutlineNone.IsChecked = _subtitleOutline == "None";
            SubOutlineThin.IsChecked = _subtitleOutline == "Thin";
            SubOutlineThick.IsChecked = _subtitleOutline == "Thick";
        }
        finally { _syncingSubtitleUi = false; }
        UpdateSubtitleDelayUi();
    }

    private void UpdateSubtitleDelayUi()
    {
        double sec = _subtitleDelayMs / 1000.0;
        SubtitleDelayText.Text = string.Create(CultureInfo.InvariantCulture, $"Delay {sec:+0.0;-0.0;0.0} s");
    }

    private void SubtitleDelay_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        if (tag == "reset") _subtitleDelayMs = 0;
        else if (int.TryParse(tag, NumberStyles.Integer, CultureInfo.InvariantCulture, out int delta)) _subtitleDelayMs = Math.Clamp(_subtitleDelayMs + delta, -10000, 10000);
        _playback.SetSubtitleDelayMs(_subtitleDelayMs);
        UpdateSubtitleDelayUi();
        double sec = _subtitleDelayMs / 1000.0;
        ShowToast(sec == 0 ? "Subtitle delay reset" : string.Create(CultureInfo.InvariantCulture, $"Subtitle delay {sec:+0.00;-0.00;0.00} s"));
    }

    // ---------------------------------------------------------------------
    // Equalizer
    // ---------------------------------------------------------------------

    private void EnsureEqualizerPresetsBuilt()
    {
        if (_eqPresetsBuilt || !_playback.IsEngineLoaded) return;
        var available = _playback.GetEqualizerPresetNames();
        if (available.Length == 0) return;
        EqualizerPresetsPanel.Children.Clear();
        var wanted = PreferredEqPresets.Where(n => available.Any(a => string.Equals(a, n, StringComparison.OrdinalIgnoreCase))).ToList();
        if (wanted.Count == 0) wanted.AddRange(available.Take(8));
        var style = (Style)FindResource("QuickTile");
        foreach (var name in wanted)
        {
            var tile = new ToggleButton
            {
                Style = style,
                Content = name,
                Tag = name,
                Height = 30,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 4, 4),
                ToolTip = "Equalizer preset: " + name
            };
            tile.Checked += EqualizerPreset_Changed;
            tile.Unchecked += EqualizerPreset_Changed;
            EqualizerPresetsPanel.Children.Add(tile);
        }
        _eqPresetsBuilt = true;
        ApplyEqualizerUi();
    }

    private void EqualizerPreset_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingEqUi || sender is not ToggleButton { Tag: string name } tile) return;
        if (tile.IsChecked != true)
        {
            // Clicking the active preset must keep it selected.
            ApplyEqualizerUi();
            return;
        }
        _eqPreset = name;
        if (_playback.TryGetPresetBands(name, out double bass, out double mid, out double treble))
        {
            _eqBass = Math.Clamp(bass, -12.0, 12.0);
            _eqMid = Math.Clamp(mid, -12.0, 12.0);
            _eqTreble = Math.Clamp(treble, -12.0, 12.0);
        }
        ApplyEqualizerChange();
        ShowToast("Equalizer: " + name);
    }

    private void EqBand_ValueChanging(object sender, double fraction)
    {
        if (_syncingEqUi || sender is not SeekBar { Tag: string band }) return;
        double db = Math.Round((Math.Clamp(fraction, 0, 1) - 0.5) * 24.0, 1);
        SetEqBandText(band, db);
    }

    private void EqBand_ValueCommitted(object sender, double fraction)
    {
        if (_syncingEqUi || sender is not SeekBar { Tag: string band }) return;
        double db = Math.Round((Math.Clamp(fraction, 0, 1) - 0.5) * 48.0) / 2.0;
        db = Math.Clamp(db, -12.0, 12.0);
        if (band == "Bass") _eqBass = db;
        else if (band == "Mid") _eqMid = db;
        else _eqTreble = db;
        _eqPreset = "Custom";
        ApplyEqualizerChange();
        ShowToast(string.Create(CultureInfo.InvariantCulture, $"Custom equalizer · {band} {db:+0.0;-0.0;0.0} dB"));
    }

    private void SetEqBandText(string band, double db)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{db:+0.0;-0.0;0.0} dB");
        if (band == "Bass") EqBassText.Text = text;
        else if (band == "Mid") EqMidText.Text = text;
        else EqTrebleText.Text = text;
    }

    private void ApplyEqualizerChange()
    {
        var s = _settingsService.Settings;
        s.EqualizerPreset = _eqPreset;
        s.EqualizerBass = _eqBass;
        s.EqualizerMid = _eqMid;
        s.EqualizerTreble = _eqTreble;
        _playback.ConfigureEqualizer(_eqPreset, _eqBass, _eqMid, _eqTreble);
        _settingsService.Save();
        ApplyEqualizerUi();
        App.Log($"Equalizer: {_eqPreset} bass={_eqBass} mid={_eqMid} treble={_eqTreble}");
    }

    private void ApplyEqualizerUi()
    {
        if (EqualizerCurrentText == null) return;
        EnsureEqualizerPresetsBuilt();
        _syncingEqUi = true;
        try
        {
            foreach (var child in EqualizerPresetsPanel.Children)
            {
                if (child is ToggleButton tile && tile.Tag is string name)
                    tile.IsChecked = string.Equals(name, _eqPreset, StringComparison.OrdinalIgnoreCase);
            }
            EqBassSlider.Value = Math.Clamp(_eqBass / 24.0 + 0.5, 0, 1);
            EqMidSlider.Value = Math.Clamp(_eqMid / 24.0 + 0.5, 0, 1);
            EqTrebleSlider.Value = Math.Clamp(_eqTreble / 24.0 + 0.5, 0, 1);
        }
        finally { _syncingEqUi = false; }
        SetEqBandText("Bass", _eqBass);
        SetEqBandText("Mid", _eqMid);
        SetEqBandText("Treble", _eqTreble);
        EqualizerCurrentText.Text = string.Equals(_eqPreset, "Custom", StringComparison.OrdinalIgnoreCase) ? "Custom" : _eqPreset;
    }

    // ---------------------------------------------------------------------
    // Chapters
    // ---------------------------------------------------------------------

    private void RefreshChaptersUi()
    {
        if (ChaptersPanel == null) return;
        ChaptersPanel.Children.Clear();
        string[] names = Array.Empty<string>();
        int current = -1;
        bool hasEngine = _playback.IsEngineLoaded && _currentItem != null;
        if (!_isClosing && hasEngine)
        {
            names = _playback.GetChapters();
            current = _playback.CurrentChapter;
        }
        _lastShownChapter = current;
        if (names.Length <= 0)
        {
            ChaptersEmpty.Visibility = Visibility.Visible;
            ChaptersEmpty.Text = hasEngine ? "No chapters in this file." : "Play a file with chapters to see them.";
            return;
        }
        ChaptersEmpty.Visibility = Visibility.Collapsed;
        var style = (Style)FindResource("TrackToggle");
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            var button = new ToggleButton
            {
                Style = style,
                Content = string.Create(CultureInfo.InvariantCulture, $"{i + 1:00}   {name}"),
                Tag = i,
                IsChecked = i == current,
                Margin = new Thickness(0, 0, 0, 4),
                Height = 34,
                FontSize = 11.5,
                ToolTip = "Jump to chapter " + (i + 1) + ": " + name
            };
            button.Click += Chapter_Click;
            ChaptersPanel.Children.Add(button);
        }
    }

    private void Chapter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: int index }) return;
        if (!_playback.SetChapter(index))
        {
            ShowToast("Could not jump to that chapter.");
            RefreshChaptersUi();
            return;
        }
        _lastShownChapter = _playback.CurrentChapter;
        int count = _playback.ChapterCount;
        ShowToast(count > 1 ? $"Chapter {index + 1} of {count}" : $"Chapter {index + 1}");
        RefreshChaptersUi();
        RefreshProgress();
        App.Log("Chapter selected: " + (index + 1));
    }

    private void UpdateChapterHighlightIfNeeded()
    {
        if (!_toolsOpen || _currentItem == null || !_playback.IsEngineLoaded) return;
        var now = DateTime.UtcNow;
        if ((now - _lastChapterCheckUtc).TotalMilliseconds < 500) return;
        _lastChapterCheckUtc = now;
        if (_playback.ChapterCount <= 0) return;
        int current = _playback.CurrentChapter;
        if (current == _lastShownChapter) return;
        _lastShownChapter = current;
        foreach (var child in ChaptersPanel.Children)
        {
            if (child is ToggleButton { Tag: int idx } b) b.IsChecked = idx == current;
        }
    }

    // ---------------------------------------------------------------------
    // A-B loop
    // ---------------------------------------------------------------------

    private void AbSetA_Click(object sender, RoutedEventArgs e) => SetLoopPoint(isStart: true);

    private void AbSetB_Click(object sender, RoutedEventArgs e) => SetLoopPoint(isStart: false);

    private void AbClear_Click(object sender, RoutedEventArgs e) => ClearAbLoop();

    private void SetLoopPoint(bool isStart)
    {
        if (_currentItem == null || !_playback.IsEngineLoaded || _phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused))
        {
            ShowToast("Play something first to set a loop point.");
            return;
        }
        long time = Math.Max(0, _playback.TimeMs);
        long len = _playback.LengthMs;
        if (len <= 0)
        {
            ShowToast("This file has no known length yet.");
            return;
        }
        _loopItemPath = _currentItem.FilePath;
        if (isStart)
        {
            _loopA = Math.Min(time, Math.Max(0, len - 500));
            if (_loopB >= 0 && _loopB <= _loopA + 500) _loopB = -1;
            ShowToast("Loop A set at " + MediaCatalog.FormatTime(_loopA));
        }
        else
        {
            if (_loopA < 0)
            {
                ShowToast("Set A first, then set B.");
                return;
            }
            if (time <= _loopA + 500)
            {
                ShowToast("B must be after A. Move forward, then set B.");
                return;
            }
            _loopB = time;
            _lastLoopSeekUtc = DateTime.MinValue;
            ShowToast("A–B loop: " + MediaCatalog.FormatTime(_loopA) + " – " + MediaCatalog.FormatTime(_loopB));
        }
        UpdateAbLoopUi();
        App.Log($"A-B loop: A={_loopA} B={_loopB}");
    }

    private void ClearAbLoop(bool quiet = false)
    {
        bool had = _loopA >= 0 || _loopB >= 0;
        _loopA = -1;
        _loopB = -1;
        _loopItemPath = null;
        UpdateAbLoopUi();
        if (quiet) return;
        ShowToast(had ? "A–B loop cleared" : "No A–B loop to clear");
    }

    private void UpdateAbLoopUi()
    {
        if (AbLoopText == null) return;
        string a = _loopA >= 0 ? MediaCatalog.FormatTime(_loopA) : "—";
        string b = _loopB >= 0 ? MediaCatalog.FormatTime(_loopB) : "—";
        AbLoopText.Text = $"A {a} · B {b}";
        if (AbClearButton != null) AbClearButton.IsEnabled = _loopA >= 0 || _loopB >= 0;
    }

    private void CheckAbLoop(long time)
    {
        if (_loopA < 0 || _loopB < 0 || _loopB <= _loopA) return;
        if (_phase != PlaybackPhase.Playing || !_playback.IsEngineLoaded) return;
        if (_loopItemPath == null || _currentItem == null || !string.Equals(_loopItemPath, _currentItem.FilePath, StringComparison.OrdinalIgnoreCase)) return;
        if ((DateTime.UtcNow - _lastLoopSeekUtc).TotalMilliseconds < 500) return;
        if (time >= _loopB)
        {
            _lastLoopSeekUtc = DateTime.UtcNow;
            _playback.SeekToMs(_loopA);
        }
    }

    // ---------------------------------------------------------------------
    // Sleep timer
    // ---------------------------------------------------------------------

    private void SleepAction_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingSleepUi || sender is not ToggleButton tile) return;
        if (tile.IsChecked != true)
        {
            // One action must always stay selected.
            UpdateSleepUi();
            return;
        }
        _sleepAction = ReferenceEquals(tile, SleepStopOption) ? SleepAction.Stop : SleepAction.Pause;
        UpdateSleepUi();
        if (_sleepMode != SleepTimerMode.None)
            ShowToast(_sleepMode == SleepTimerMode.EndOfFile ? "Sleep timer: stop after the current file" : _sleepAction == SleepAction.Pause ? "Sleep timer: pause playback" : "Sleep timer: stop playback");
    }

    private void SleepDuration_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingSleepUi || sender is not ToggleButton { Tag: string tag } tile) return;
        if (tile.IsChecked != true)
        {
            // Clicking the active duration turns the timer off.
            if (_sleepMode != SleepTimerMode.None)
            {
                ResetSleepTimer();
                UpdateSleepUi();
                ShowToast("Sleep timer off");
            }
            else
            {
                UpdateSleepUi();
            }
            return;
        }
        if (tag == "Off")
        {
            bool wasOn = _sleepMode != SleepTimerMode.None;
            ResetSleepTimer();
            UpdateSleepUi();
            if (wasOn) ShowToast("Sleep timer off");
            return;
        }
        if (tag == "End")
        {
            _sleepMode = SleepTimerMode.EndOfFile;
            _sleepMinutes = 0;
            _sleepTimer.Stop();
            UpdateSleepUi();
            ShowToast("Sleep timer: stop after the current file");
            App.Log("Sleep timer: end of file.");
            return;
        }
        if (int.TryParse(tag, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes) && minutes > 0)
        {
            _sleepMode = SleepTimerMode.Timed;
            _sleepMinutes = minutes;
            _sleepDeadline = DateTime.UtcNow.AddMinutes(minutes);
            _sleepTimer.Stop();
            _sleepTimer.Start();
            UpdateSleepUi();
            ShowToast($"Sleep timer: {(_sleepAction == SleepAction.Pause ? "pause" : "stop")} in {minutes} minutes");
            App.Log($"Sleep timer: {minutes} minutes ({_sleepAction}).");
        }
    }

    private void SleepTimer_Tick(object? sender, EventArgs e)
    {
        if (_sleepMode != SleepTimerMode.Timed)
        {
            _sleepTimer.Stop();
            return;
        }
        if (DateTime.UtcNow >= _sleepDeadline) FireSleepTimer();
        else UpdateSleepUi();
    }

    private void FireSleepTimer()
    {
        var action = _sleepAction;
        ResetSleepTimer();
        UpdateSleepUi();
        if (_phase == PlaybackPhase.Playing)
        {
            if (action == SleepAction.Pause) TogglePlayPause();
            else StopPlaybackByIdle();
            ShowToast(action == SleepAction.Pause ? "Sleep timer: playback paused." : "Sleep timer: playback stopped.");
            App.Log("Sleep timer fired: " + action);
        }
        else
        {
            ShowToast("Sleep timer finished.");
        }
    }

    private void ResetSleepTimer()
    {
        _sleepMode = SleepTimerMode.None;
        _sleepMinutes = 0;
        _sleepTimer.Stop();
    }

    private void UpdateSleepUi()
    {
        if (SleepStatusText == null) return;
        _syncingSleepUi = true;
        try
        {
            SleepPauseOption.IsChecked = _sleepAction == SleepAction.Pause;
            SleepStopOption.IsChecked = _sleepAction == SleepAction.Stop;
            SleepOffOption.IsChecked = _sleepMode == SleepTimerMode.None;
            Sleep15Option.IsChecked = _sleepMode == SleepTimerMode.Timed && _sleepMinutes == 15;
            Sleep30Option.IsChecked = _sleepMode == SleepTimerMode.Timed && _sleepMinutes == 30;
            Sleep45Option.IsChecked = _sleepMode == SleepTimerMode.Timed && _sleepMinutes == 45;
            Sleep60Option.IsChecked = _sleepMode == SleepTimerMode.Timed && _sleepMinutes == 60;
            SleepEndOption.IsChecked = _sleepMode == SleepTimerMode.EndOfFile;
        }
        finally { _syncingSleepUi = false; }
        if (_sleepMode == SleepTimerMode.Timed)
        {
            double remaining = Math.Max(0, (_sleepDeadline - DateTime.UtcNow).TotalMilliseconds);
            SleepStatusText.Text = (_sleepAction == SleepAction.Pause ? "Pauses in " : "Stops in ") + MediaCatalog.FormatTime((long)remaining + 500);
        }
        else if (_sleepMode == SleepTimerMode.EndOfFile)
        {
            SleepStatusText.Text = "After this file";
        }
        else
        {
            SleepStatusText.Text = "Off";
        }
    }

    // ---------------------------------------------------------------------
    // Shortcut sheet, jump to time and media info popups
    // ---------------------------------------------------------------------

    private void CloseSheets()
    {
        if (ShortcutsPopup != null && ShortcutsPopup.IsOpen) ShortcutsPopup.IsOpen = false;
        if (JumpPopup != null && JumpPopup.IsOpen) JumpPopup.IsOpen = false;
        if (MediaInfoPopup != null && MediaInfoPopup.IsOpen) MediaInfoPopup.IsOpen = false;
    }

    private void Shortcuts_Click(object sender, RoutedEventArgs e) => ToggleShortcuts();

    private void ToggleShortcuts()
    {
        if (ShortcutsPopup.IsOpen)
        {
            ShortcutsPopup.IsOpen = false;
            return;
        }
        CloseSheets();
        ThemePopup.IsOpen = false;
        ShortcutsPopup.IsOpen = true;
    }

    private void ShortcutsClose_Click(object sender, RoutedEventArgs e) => ShortcutsPopup.IsOpen = false;

    private void ShortcutsPopup_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.OemQuestion or Key.F1)
        {
            ShortcutsPopup.IsOpen = false;
            e.Handled = true;
        }
    }

    private void Jump_Click(object sender, RoutedEventArgs e) => OpenJump();

    private void OpenJump()
    {
        if (_currentItem == null || !_playback.IsEngineLoaded || _phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused))
        {
            ShowToast("Play something first to jump to a time.");
            return;
        }
        if (_playback.LengthMs <= 0)
        {
            ShowToast("This file has no known length yet.");
            return;
        }
        CloseSheets();
        ThemePopup.IsOpen = false;
        JumpErrorText.Visibility = Visibility.Collapsed;
        JumpInput.Text = MediaCatalog.FormatTime(_playback.TimeMs);
        JumpPopup.IsOpen = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!JumpPopup.IsOpen) return;
            JumpInput.Focus();
        }));
    }

    private void JumpCancel_Click(object sender, RoutedEventArgs e) => JumpPopup.IsOpen = false;

    private void JumpGo_Click(object sender, RoutedEventArgs e) => ConfirmJump();

    private void JumpPopup_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            JumpPopup.IsOpen = false;
            e.Handled = true;
        }
    }

    private void JumpPopup_Closed(object? sender, EventArgs e)
    {
        if (!_isClosing) Focus();
    }

    private void ConfirmJump()
    {
        if (!_playback.IsEngineLoaded)
        {
            JumpPopup.IsOpen = false;
            return;
        }
        if (!TryParseTime(JumpInput.Text, out long ms))
        {
            ShowJumpError("Enter a time like 1:30, 0:45:10, or 90.");
            return;
        }
        long len = _playback.LengthMs;
        if (len <= 0)
        {
            ShowJumpError("This file has no known length yet.");
            return;
        }
        if (ms > len)
        {
            ShowJumpError("That is past the end of the file (" + MediaCatalog.FormatTime(len) + ").");
            return;
        }
        JumpPopup.IsOpen = false;
        if (!_playback.IsSeekable)
        {
            ShowToast("This file cannot be seeked.");
            return;
        }
        _playback.SeekToMs(ms);
        RefreshProgress();
        ShowToast("Jumped to " + MediaCatalog.FormatTime(ms));
        App.Log("Jump to " + ms + " ms");
    }

    private void ShowJumpError(string message)
    {
        JumpErrorText.Text = message;
        JumpErrorText.Visibility = Visibility.Visible;
    }

    private static bool TryParseTime(string? text, out long milliseconds)
    {
        milliseconds = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Split(':', StringSplitOptions.TrimEntries);
        if (parts.Length == 0 || parts.Length > 3) return false;
        long totalSeconds = 0;
        foreach (var part in parts)
        {
            if (part.Length == 0 || part.Length > 6) return false;
            foreach (char c in part) if (c < '0' || c > '9') return false;
            if (!long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out long value)) return false;
            totalSeconds = totalSeconds * 60 + value;
            if (totalSeconds > 359999) return false;
        }
        if (parts.Length >= 2)
        {
            if (!long.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out long sec) || sec >= 60) return false;
            if (parts.Length == 3 && (!long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long mins) || mins >= 60)) return false;
        }
        milliseconds = totalSeconds * 1000;
        return true;
    }

    private void MediaInfo_Click(object sender, RoutedEventArgs e) => OpenMediaInfo();

    private void MediaInfoClose_Click(object sender, RoutedEventArgs e) => MediaInfoPopup.IsOpen = false;

    private void MediaInfoPopup_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            MediaInfoPopup.IsOpen = false;
            e.Handled = true;
        }
    }

    private void OpenMediaInfo()
    {
        var cur = _currentItem;
        if (cur == null || !_playback.IsEngineLoaded || _phase is not (PlaybackPhase.Opening or PlaybackPhase.Playing or PlaybackPhase.Paused))
        {
            ShowToast("Play a file first to see its media info.");
            return;
        }
        RefreshMediaInfo(updateUi: false);

        long duration = _playback.LengthMs > 0 ? _playback.LengthMs : (long)cur.DurationMs;
        MediaInfoSubText.Text = cur.FileName;
        MediaInfoSubText.ToolTip = cur.FilePath;
        MediaInfoPanel.Children.Clear();

        AddMediaInfoSection("FILE");
        AddMediaInfoRow("Name", cur.FileName);
        AddMediaInfoRow("Folder", Path.GetDirectoryName(cur.FilePath) ?? string.Empty);
        AddMediaInfoRow("Format", $"{cur.Extension} · {cur.KindLabel}");
        AddMediaInfoRow("Size", cur.SizeText);

        AddMediaInfoSection("PLAYBACK");
        AddMediaInfoRow("Duration", duration > 0 ? MediaCatalog.FormatTime(duration) : "—");
        string overall = duration > 0 && cur.FileSizeBytes > 0
            ? PlaybackService.FormatBitrate(cur.FileSizeBytes * 8.0 / (duration / 1000.0))
            : "—";
        AddMediaInfoRow("Overall bitrate", overall);
        int chapters = _playback.ChapterCount;
        AddMediaInfoRow("Chapters", chapters > 0 ? chapters.ToString(CultureInfo.InvariantCulture) : "None");

        var streams = _playback.ReadStreamDetails();
        if (streams.Count == 0)
        {
            AddMediaInfoSection("TRACKS");
            AddMediaInfoNote("VLC has not reported track details yet. Try again during playback.");
        }
        else
        {
            int video = 0, audio = 0, sub = 0;
            foreach (var stream in streams)
            {
                string heading = stream.Kind switch
                {
                    "Video" => $"VIDEO {++video}",
                    "Audio" => $"AUDIO {++audio}",
                    _ => $"SUBTITLE {++sub}"
                };
                AddMediaInfoSection(heading);
                AddMediaInfoRow("Codec", stream.Codec);
                AddMediaInfoRow(stream.Kind == "Video" ? "Picture" : stream.Kind == "Audio" ? "Sound" : "Type", stream.Details);
                AddMediaInfoRow("Bitrate", stream.Bitrate);
                AddMediaInfoRow("Language", stream.Language);
                if (!string.IsNullOrWhiteSpace(stream.Name)) AddMediaInfoRow("Title", stream.Name);
            }
        }

        CloseSheets();
        ThemePopup.IsOpen = false;
        MediaInfoPopup.IsOpen = true;
        App.Log("Media info opened for " + cur.FileName);
    }

    private void AddMediaInfoSection(string title)
    {
        MediaInfoPanel.Children.Add(new TextBlock
        {
            Text = title,
            Style = (Style)FindResource("MicroLabel"),
            Margin = new Thickness(2, MediaInfoPanel.Children.Count == 0 ? 0 : 12, 0, 6)
        });
    }

    private void AddMediaInfoRow(string label, string value)
    {
        var row = new Grid { Margin = new Thickness(2, 0, 2, 4) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var labelBlock = new TextBlock { Text = label, FontSize = 11, VerticalAlignment = VerticalAlignment.Top };
        labelBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextTertiaryBrush");
        labelBlock.SetResourceReference(TextBlock.FontFamilyProperty, "GeistFont");
        var valueBlock = new TextBlock { Text = string.IsNullOrWhiteSpace(value) ? "—" : value, FontSize = 12, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Top };
        valueBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        valueBlock.SetResourceReference(TextBlock.FontFamilyProperty, "GeistFont");
        Grid.SetColumn(valueBlock, 1);
        row.Children.Add(labelBlock);
        row.Children.Add(valueBlock);
        MediaInfoPanel.Children.Add(row);
    }

    private void AddMediaInfoNote(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 2, 4) };
        block.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        block.SetResourceReference(TextBlock.FontFamilyProperty, "GeistFont");
        MediaInfoPanel.Children.Add(block);
    }

    // ---------------------------------------------------------------------
    // Mini player
    // ---------------------------------------------------------------------

    private void MiniPlayer_Click(object sender, RoutedEventArgs e) => EnterMiniPlayer();

    private void EnterMiniPlayer()
    {
        var cur = _currentItem;
        if (cur == null || !cur.IsAudio || _phase is not (PlaybackPhase.Playing or PlaybackPhase.Paused or PlaybackPhase.Opening))
        {
            ShowToast("The mini player is for audio playback. Play an audio file first.");
            return;
        }
        if (_miniPlayer == null)
        {
            _miniPlayer = new MiniPlayerWindow();
            _miniPlayer.PlayPauseRequested += (_, _) => TogglePlayPause();
            _miniPlayer.NextRequested += (_, _) => NextItem();
            _miniPlayer.PreviousRequested += (_, _) => PreviousItem();
            _miniPlayer.RestoreRequested += (_, _) => RestoreFromMiniPlayer();
            _miniPlayer.Closing += MiniPlayer_Closing;
        }
        _toolsOpen = false;
        HideSeekPreview();
        ThemePopup.IsOpen = false;
        CloseSheets();
        _miniPlayer.PlaceBottomRight();
        _miniPlayer.Show();
        UpdateMiniPlayerUi();
        _miniPlayer.Activate();
        Hide();
        _beatTimer.Stop();
        App.Log("Mini player opened.");
    }

    private void MiniPlayer_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_restoringFromMini || _isClosing) return;
        e.Cancel = true;
        Dispatcher.BeginInvoke(new Action(RestoreFromMiniPlayer));
    }

    private void RestoreFromMiniPlayer()
    {
        if (_miniPlayer != null)
        {
            var mini = _miniPlayer;
            _miniPlayer = null;
            _restoringFromMini = true;
            try
            {
                mini.Closing -= MiniPlayer_Closing;
                mini.Close();
            }
            catch { /* ignore */ }
            finally { _restoringFromMini = false; }
        }
        if (_isClosing) return;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        VideoView.SyncOverlayVisibility();
        RefreshUi();
        Focus();
        App.Log("Mini player closed; main window restored.");
    }

    private void UpdateMiniPlayerUi()
    {
        var mini = _miniPlayer;
        if (mini == null || !mini.IsVisible) return;
        var cur = _currentItem;
        bool playing = _phase == PlaybackPhase.Playing;
        string meta;
        if (cur == null) meta = "NOTHING PLAYING";
        else
        {
            meta = cur.DurationMs > 0 ? $"{cur.FormatLine} · {cur.DurationText}" : cur.FormatLine;
            if (_phase == PlaybackPhase.Paused) meta += " · PAUSED";
            else if (_phase is PlaybackPhase.Stopped or PlaybackPhase.Ended or PlaybackPhase.Error) meta += " · STOPPED";
        }
        mini.UpdateState(cur?.Title ?? "Nothing playing", meta, cur?.Artwork, cur?.MatrixLabel ?? "AX", playing);
    }

    // ---------------------------------------------------------------------
    // Theme
    // ---------------------------------------------------------------------

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        ApplyThemeChecksUi();
        ThemePopup.IsOpen = true;
    }

    private void ThemeOption_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingThemeChecks) return;
        if (sender is ToggleButton { Tag: string theme })
        {
            ThemePopup.IsOpen = false;
            SetTheme(theme);
        }
    }

    private void ThemeOption_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_syncingThemeChecks) return;
        // Clicking the option that is already active must keep it selected.
        ApplyThemeChecksUi();
    }

    private void ThemePopup_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        ThemePopup.IsOpen = false;
        e.Handled = true;
    }

    private void SetTheme(string theme)
    {
        ThemeManager.Apply(theme);
        _settingsService.Settings.Theme = ThemeManager.CurrentName;
        _settingsService.Save();
        ApplyThemeUi();
        App.Log("Theme set to " + ThemeManager.CurrentName);
    }

    private void ApplyThemeUi()
    {
        bool dark = ThemeManager.IsDark;
        ThemeButtonIcon.Kind = dark ? IconKind.Moon : IconKind.Sun;
        ThemeButtonText.Text = ThemeManager.CurrentName;
        Interop.SetDark(this);
        ApplyThemeChecksUi();
        ApplyAccentChecksUi();
    }

    private void AccentOption_Checked(object sender, RoutedEventArgs e)
    {
        if (_syncingAccentChecks) return;
        if (sender is ToggleButton { Tag: string accent })
        {
            ThemePopup.IsOpen = false;
            SetAccent(accent);
        }
    }

    private void AccentOption_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_syncingAccentChecks) return;
        ApplyAccentChecksUi();
    }

    private void SetAccent(string accent)
    {
        string normalized = ThemeManager.NormalizeAccent(accent);
        ThemeManager.Apply(ThemeManager.CurrentName, normalized);
        _settingsService.Settings.Accent = normalized;
        _settingsService.Save();
        ApplyThemeUi();
        ShowToast("Accent: " + normalized);
        App.Log("Accent set to " + normalized);
    }

    private void ApplyAccentChecksUi()
    {
        _syncingAccentChecks = true;
        try
        {
            RedAccentOption.IsChecked = ThemeManager.CurrentAccent == "Red";
            WhiteAccentOption.IsChecked = ThemeManager.CurrentAccent == "White";
            MonoAccentOption.IsChecked = ThemeManager.CurrentAccent == "Mono";
        }
        finally { _syncingAccentChecks = false; }
        RedAccentCheck.Visibility = ThemeManager.CurrentAccent == "Red" ? Visibility.Visible : Visibility.Collapsed;
        WhiteAccentCheck.Visibility = ThemeManager.CurrentAccent == "White" ? Visibility.Visible : Visibility.Collapsed;
        MonoAccentCheck.Visibility = ThemeManager.CurrentAccent == "Mono" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyThemeChecksUi()
    {
        bool dark = ThemeManager.IsDark;
        _syncingThemeChecks = true;
        try
        {
            LightThemeOption.IsChecked = !dark;
            DarkThemeOption.IsChecked = dark;
        }
        finally
        {
            _syncingThemeChecks = false;
        }
        LightThemeCheck.Visibility = dark ? Visibility.Collapsed : Visibility.Visible;
        DarkThemeCheck.Visibility = dark ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---------------------------------------------------------------------
    // Fullscreen and auto-hide
    // ---------------------------------------------------------------------

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        if (_isFullscreen) ExitFullscreen();
        else EnterFullscreen();
    }

    private void EnterFullscreen()
    {
        if (_isFullscreen || _isClosing) return;
        _isFullscreen = true;
        _switchingFullscreen = true;
        try
        {
            _preFullscreenState = WindowState;
            _preFullscreenBounds = WindowState == WindowState.Normal
                ? new Rect(Left, Top, Width, Height)
                : RestoreBounds;
            _savedChrome = WindowChrome.GetWindowChrome(this);

            _toolsOpen = false;
            _controlsHidden = false;
            TitleBar.Visibility = Visibility.Collapsed;
            TitleRow.Height = new GridLength(0);
            StatusBar.Visibility = Visibility.Collapsed;
            StatusRow.Height = new GridLength(0);
            Sidebar.Visibility = Visibility.Collapsed;
            SidebarColumn.Width = new GridLength(0);
            Inspector.Visibility = Visibility.Collapsed;
            InspectorColumn.Width = new GridLength(0);
            StageHost.Margin = new Thickness(0);
            StageBorder.CornerRadius = new CornerRadius(0);
            StageBorder.BorderThickness = new Thickness(0);
            VideoView.Margin = new Thickness(0);

            WindowChrome.SetWindowChrome(this, null);
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;

            FullscreenIcon.Kind = IconKind.FullscreenExit;
            ToolTipService.SetToolTip(FullscreenButton, "Exit fullscreen (F / Esc)");
            Interop.SetCorners(this, false);
            StageOverlay.Cursor = Cursors.Arrow;
        }
        finally
        {
            _switchingFullscreen = false;
        }
        RefreshUi();
        UpdateResponsiveLayout();
        if (_phase == PlaybackPhase.Playing) RestartAutoHideTimer();
        App.Log("Entered fullscreen.");
    }

    private void ExitFullscreen()
    {
        if (!_isFullscreen || _isClosing) return;
        _isFullscreen = false;
        _controlsHidden = false;
        _autoHideTimer.Stop();
        StageOverlay.Cursor = Cursors.Arrow;
        _switchingFullscreen = true;
        try
        {
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.CanResize;
            if (_savedChrome != null) WindowChrome.SetWindowChrome(this, _savedChrome);

            TitleBar.Visibility = Visibility.Visible;
            TitleRow.Height = new GridLength(56);
            StatusBar.Visibility = Visibility.Visible;
            StatusRow.Height = new GridLength(30);
            Sidebar.Visibility = Visibility.Visible;
            SidebarColumn.Width = new GridLength(236);
            StageHost.Margin = new Thickness(14, 12, 6, 10);
            StageBorder.CornerRadius = new CornerRadius(28);
            StageBorder.BorderThickness = new Thickness(1);
            VideoView.Margin = new Thickness(11);

            FullscreenIcon.Kind = IconKind.Fullscreen;
            ToolTipService.SetToolTip(FullscreenButton, "Fullscreen (F)");

            if (_preFullscreenState == WindowState.Maximized)
            {
                WindowState = WindowState.Maximized;
            }
            else
            {
                WindowState = WindowState.Normal;
                if (!_preFullscreenBounds.IsEmpty && _preFullscreenBounds.Width > 0)
                {
                    Left = _preFullscreenBounds.Left;
                    Top = _preFullscreenBounds.Top;
                    Width = _preFullscreenBounds.Width;
                    Height = _preFullscreenBounds.Height;
                }
            }
            Interop.SetCorners(this, true);
        }
        finally
        {
            _switchingFullscreen = false;
        }
        ApplyResponsiveShell(_preFullscreenState == WindowState.Maximized ? SystemParameters.WorkArea.Width : (_preFullscreenBounds.Width > 0 ? _preFullscreenBounds.Width : Width));
        RefreshUi();
        UpdateResponsiveLayout();
        Focus();
        App.Log("Exited fullscreen.");
    }

    private void RestartAutoHideTimer()
    {
        _autoHideTimer.Stop();
        if (_isFullscreen && _phase == PlaybackPhase.Playing && !_toolsOpen)
        {
            _autoHideTimer.Start();
        }
    }

    private void AutoHideTimer_Tick(object? sender, EventArgs e)
    {
        _autoHideTimer.Stop();
        if (!_isFullscreen || _phase != PlaybackPhase.Playing || _toolsOpen) return;
        _controlsHidden = true;
        StageOverlay.Cursor = Cursors.None;
        RefreshUi();
    }

    private void StageOverlay_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isFullscreen) return;
        if (_controlsHidden)
        {
            _controlsHidden = false;
            StageOverlay.Cursor = Cursors.Arrow;
            RefreshUi();
        }
        if (_phase == PlaybackPhase.Playing && !_toolsOpen) RestartAutoHideTimer();
    }

    private void StageOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        if (source != null && (IsWithin(source, VideoChrome) || IsWithin(source, ToolsDrawer))) return;

        if (e.ClickCount >= 2)
        {
            // A quick double-click first sent a single click. Undo that play/pause toggle so
            // double-click only changes fullscreen.
            if (_phase == PlaybackPhase.Paused && (DateTime.UtcNow - _lastSingleClickToggleUtc).TotalMilliseconds < 750)
            {
                TogglePlayPause();
            }
            ToggleFullscreen();
            e.Handled = true;
            return;
        }

        if (_controlsHidden)
        {
            _controlsHidden = false;
            StageOverlay.Cursor = Cursors.Arrow;
            RefreshUi();
            if (_isFullscreen && _phase == PlaybackPhase.Playing) RestartAutoHideTimer();
            e.Handled = true;
            return;
        }

        if (_phase is PlaybackPhase.Playing or PlaybackPhase.Paused)
        {
            TogglePlayPause();
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------------
    // UI refresh
    // ---------------------------------------------------------------------

    private void UpdateBeatLevel()
    {
        if (_isClosing || _isLiveResizing || _phase != PlaybackPhase.Playing || _currentItem == null || !_currentItem.IsAudio)
        {
            _beatTimer.Stop();
            return;
        }

        float peak = _audioMeter.GetPeak();
        double level;
        if (_audioMeter.HasMeter)
        {
            if (!_meterLogged)
            {
                _meterLogged = true;
                App.Log("Audio beat meter attached to the app audio session.");
            }
            // Program peaks are usually well below full scale; lift them into a useful visual range.
            double lifted = Math.Clamp(peak * 1.9, 0.0, 1.0);
            level = Math.Pow(lifted, 0.72);
        }
        else
        {
            // No readable audio session (for example, no output device): use a soft synthetic pulse.
            _beatClock += 0.04;
            double phase = (_beatClock * 1.9) % 1.0;
            level = 0.12 + 0.88 * Math.Exp(-phase * 5.5);
        }
        StageBeatField.Level = level;
    }

    private void EnsureArtworkAsync(MediaItem item)
    {
        if (!item.IsAudio || item.ArtworkRequested) return;
        item.ArtworkRequested = true;
        string path = item.FilePath;
        var thread = new Thread(() =>
        {
            ImageSource? image = null;
            try
            {
                image = FileArtwork.TryLoadThumbnail(path, 256);
            }
            catch
            {
                // No artwork for this file; the dot-matrix tile stays.
            }
            if (image == null) return;
            Ui(() =>
            {
                item.Artwork = image;
                if (ReferenceEquals(_currentItem, item)) UpdateAudioArtworkUi();
            });
        })
        {
            IsBackground = true,
            Name = "AXOLA artwork"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private void UpdateAudioArtworkUi()
    {
        var cur = _currentItem;
        bool hasArt = cur != null && cur.IsAudio && cur.Artwork != null;
        AudioArtFrame.Visibility = hasArt ? Visibility.Visible : Visibility.Collapsed;
        AudioArtImage.Source = hasArt ? cur!.Artwork : null;
        AudioGlyphFallback.Visibility = hasArt ? Visibility.Collapsed : Visibility.Visible;
        UpdateMiniPlayerUi();
    }

    /// <summary>At narrower widths the inspector folds away so the stage stays usable.</summary>
    private void ApplyResponsiveShell(double windowWidth)
    {
        if (_isFullscreen || _isClosing) return;
        bool showInspector = windowWidth >= 1240;
        Inspector.Visibility = showInspector ? Visibility.Visible : Visibility.Collapsed;
        double target = showInspector ? 308 : 0;
        if (Math.Abs(InspectorColumn.Width.Value - target) > 0.1)
        {
            InspectorColumn.Width = new GridLength(target);
        }
    }

    private void UpdateResponsiveLayout()
    {
        double w = VideoView.ActualWidth;
        bool compact = w > 0 && w < 700;
        NowPlayingMini.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        VolumeBar.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        VolumeText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateEngineUi()
    {
        bool loaded = _playback.IsEngineLoaded;
        bool active = loaded && _phase is PlaybackPhase.Playing or PlaybackPhase.Paused or PlaybackPhase.Opening;
        if (active)
        {
            EngineStatusText.Text = "VLC ENGINE · ACTIVE";
            EngineStatusDot.Fill = Res("AccentBrush");
        }
        else if (loaded)
        {
            EngineStatusText.Text = "VLC ENGINE · READY";
            EngineStatusDot.Fill = Res("TextSecondaryBrush");
        }
        else if (_engineEverLoaded)
        {
            EngineStatusText.Text = "VLC ENGINE · SLEEPING";
            EngineStatusDot.Fill = Res("TextTertiaryBrush");
        }
        else
        {
            EngineStatusText.Text = "VLC ENGINE · IDLE";
            EngineStatusDot.Fill = Res("TextTertiaryBrush");
        }
    }

    private void UpdateToolsButtonUi()
    {
        ToolsButton.Background = _toolsOpen ? Res("TextPrimaryBrush") : Brushes.Transparent;
        ToolsButton.Foreground = _toolsOpen ? Res("InkBrush") : Res("TextPrimaryBrush");
    }

    private void RefreshUi()
    {
        if (_isClosing) return;

        var cur = _currentItem;
        bool hasItem = cur != null;
        bool active = hasItem && _phase is PlaybackPhase.Opening or PlaybackPhase.Playing or PlaybackPhase.Paused;
        bool playing = _phase == PlaybackPhase.Playing;
        bool audioActive = active && cur!.IsAudio;

        bool showEmpty = !hasItem;
        bool showResult = hasItem && _phase is PlaybackPhase.Stopped or PlaybackPhase.Ended or PlaybackPhase.Error;
        bool showAudio = audioActive;
        bool showBackdrop = showEmpty || showResult || showAudio;
        bool showChrome = active && !_controlsHidden;

        EmptyPanel.Visibility = showEmpty ? Visibility.Visible : Visibility.Collapsed;
        ResultPanel.Visibility = showResult ? Visibility.Visible : Visibility.Collapsed;
        AudioPanel.Visibility = showAudio ? Visibility.Visible : Visibility.Collapsed;
        VideoChrome.Visibility = showChrome ? Visibility.Visible : Visibility.Collapsed;
        ToolsDrawer.Visibility = (_toolsOpen && active) ? Visibility.Visible : Visibility.Collapsed;
        StageBackdrop.Visibility = showBackdrop ? Visibility.Visible : Visibility.Collapsed;
        AudioGroove.IsActive = playing && audioActive && !_isLiveResizing;

        bool beatOn = playing && audioActive && !_isLiveResizing;
        StageBeatField.IsActive = beatOn;
        if (beatOn)
        {
            if (!_beatTimer.IsEnabled) _beatTimer.Start();
        }
        else
        {
            if (_beatTimer.IsEnabled) _beatTimer.Stop();
            StageBeatField.Level = 0;
        }
        if (cur != null && cur.IsAudio) EnsureArtworkAsync(cur);
        UpdateAudioArtworkUi();

        PlayPauseIcon.Kind = playing ? IconKind.Pause : IconKind.Play;
        PlayPauseButton.IsEnabled = _phase != PlaybackPhase.Opening && (hasItem || _queue.Count > 0);

        if (cur != null)
        {
            MiniTitleText.Text = cur.Title;
            MiniMetaText.Text = cur.DurationMs > 0 ? $"{cur.FormatLine} · {cur.DurationText}" : cur.FormatLine;
            AudioTileText.Text = cur.MatrixLabel;
            AudioTitleText.Text = cur.Title;
            AudioMetaText.Text = cur.AudioLine.ToUpperInvariant();
        }

        SeekBar.IsEnabled = active && _playback.IsEngineLoaded && _phase is PlaybackPhase.Playing or PlaybackPhase.Paused
                            && _playback.IsSeekable && cur != null && cur.DurationMs > 0;

        // Inspector
        InspectorEmpty.Visibility = hasItem ? Visibility.Collapsed : Visibility.Visible;
        InspectorInfo.Visibility = hasItem ? Visibility.Visible : Visibility.Collapsed;
        if (cur != null)
        {
            InspectorMatrix.Text = cur.MatrixLabel;
            InspectorTitle.Text = cur.Title;
            if (!string.Equals(InspectorPath.Text, cur.FilePath, StringComparison.Ordinal)) InspectorPath.Text = cur.FilePath;
            InspectorFormat.Text = cur.Extension;
            InspectorLength.Text = cur.DurationMs > 0 ? $"{cur.DurationText} · {cur.SizeText}" : $"--:-- · {cur.SizeText}";
            InspectorPicture.Text = cur.PictureInfoText;
            InspectorAudio.Text = string.IsNullOrWhiteSpace(cur.AudioInfoText) ? "—" : cur.AudioInfoText!;
            Title = $"{cur.Title} — AXOLA Media Player";
        }
        else
        {
            Title = "AXOLA Media Player";
        }

        // Tools
        bool activeNow = active && _phase != PlaybackPhase.Opening;
        SnapshotButton.IsEnabled = activeNow && cur != null && cur.IsVideo;
        StopButton.IsEnabled = active || _playback.IsEngineLoaded;
        MiniPlayerButton.IsEnabled = activeNow && cur != null && cur.IsAudio;
        JumpButton.IsEnabled = activeNow;
        MediaInfoButton.IsEnabled = activeNow;
        AbSetAButton.IsEnabled = activeNow;
        AbSetBButton.IsEnabled = activeNow;
        AbClearButton.IsEnabled = _loopA >= 0 || _loopB >= 0;
        UpdateToolsButtonUi();
        UpdateEngineUi();
        UpdateRepeatShuffleUi();
        RefreshProgress();
        UpdateMiniPlayerUi();
    }

    // ---------------------------------------------------------------------
    // Toast and drag/drop
    // ---------------------------------------------------------------------

    private void ShowToast(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || _isClosing) return;
        StageToastText.Text = message;
        StageToast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void Window_DragEnter(object sender, DragEventArgs e) => HandleDragOver(e);
    private void Window_DragOver(object sender, DragEventArgs e) => HandleDragOver(e);
    private void StageOverlay_DragEnter(object sender, DragEventArgs e) => HandleDragOver(e);
    private void StageOverlay_DragOver(object sender, DragEventArgs e) => HandleDragOver(e);

    private void HandleDragOver(DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DragHint.Visibility = Visibility.Visible;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e)
    {
        DragHint.Visibility = Visibility.Collapsed;
    }

    private void StageOverlay_DragLeave(object sender, DragEventArgs e)
    {
        DragHint.Visibility = Visibility.Collapsed;
    }

    private void Window_Drop(object sender, DragEventArgs e) => HandleDrop(e);
    private void StageOverlay_Drop(object sender, DragEventArgs e) => HandleDrop(e);

    private void HandleDrop(DragEventArgs e)
    {
        e.Handled = true;
        DragHint.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            AddDroppedFiles(files);
        }
    }

    // ---------------------------------------------------------------------
    // Visual tree helpers
    // ---------------------------------------------------------------------

    private static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        var current = start;
        while (current != null)
        {
            if (current is T match) return match;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }

    private static bool IsWithin(DependencyObject source, DependencyObject ancestor)
    {
        var current = source;
        while (current != null)
        {
            if (ReferenceEquals(current, ancestor)) return true;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return false;
    }
}
