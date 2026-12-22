using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Axola.Controls;
using Axola.Services;

namespace Axola;

/// <summary>Small always-on-top window for audio playback. It talks to the main window through events.</summary>
public partial class MiniPlayerWindow : Window
{
    public event EventHandler? PlayPauseRequested;
    public event EventHandler? NextRequested;
    public event EventHandler? PreviousRequested;
    public event EventHandler? RestoreRequested;

    public MiniPlayerWindow()
    {
        InitializeComponent();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        Interop.ApplyModernChrome(this);
    }

    /// <summary>Places the window near the bottom-right corner of the desktop work area.</summary>
    public void PlaceBottomRight()
    {
        var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, area.Right - Width - 20);
        Top = Math.Max(area.Top, area.Bottom - Height - 20);
    }

    public void UpdateState(string title, string meta, ImageSource? artwork, string matrix, bool isPlaying)
    {
        TitleText.Text = string.IsNullOrWhiteSpace(title) ? "Nothing playing" : title;
        MetaText.Text = meta;
        MatrixText.Text = string.IsNullOrWhiteSpace(matrix) ? "AX" : matrix;
        bool hasArt = artwork != null;
        ArtImage.Source = artwork;
        ArtImage.Visibility = hasArt ? Visibility.Visible : Visibility.Collapsed;
        GlyphFallback.Visibility = hasArt ? Visibility.Collapsed : Visibility.Visible;
        PlayPauseIcon.Kind = isPlaying ? IconKind.Pause : IconKind.Play;
        ToolTipService.SetToolTip(MiniPlayPauseButton, isPlaying ? "Pause (Space)" : "Play (Space)");
        Title = TitleText.Text + " — AXOLA Mini Player";
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e) => PlayPauseRequested?.Invoke(this, EventArgs.Empty);

    private void Next_Click(object sender, RoutedEventArgs e) => NextRequested?.Invoke(this, EventArgs.Empty);

    private void Previous_Click(object sender, RoutedEventArgs e) => PreviousRequested?.Invoke(this, EventArgs.Empty);

    private void Restore_Click(object sender, RoutedEventArgs e) => RestoreRequested?.Invoke(this, EventArgs.Empty);

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            RestoreRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (e.LeftButton != MouseButtonState.Pressed) return;
        try { DragMove(); } catch { /* ignore */ }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Space:
            case Key.MediaPlayPause:
                PlayPauseRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;
            case Key.N:
            case Key.MediaNextTrack:
                NextRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;
            case Key.P:
            case Key.MediaPreviousTrack:
                PreviousRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;
            case Key.Escape:
                RestoreRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                break;
        }
    }
}
