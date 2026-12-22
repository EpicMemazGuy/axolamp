using LibVLCSharp.Shared;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace LibVLCSharp.WPF
{
    [TemplatePart(Name = PART_PlayerView, Type = typeof(VideoSurface))]
    public class VideoView : ContentControl, IVideoView, IDisposable
    {
        private const string PART_PlayerView = "PART_PlayerView";

        public VideoView()
        {
            DefaultStyleKey = typeof(VideoView);
        }

        public static readonly DependencyProperty MediaPlayerProperty = DependencyProperty.Register(nameof(MediaPlayer),
                typeof(MediaPlayer),
                typeof(VideoView),
                new PropertyMetadata(null, OnMediaPlayerChanged));

        public MediaPlayer MediaPlayer
        {
            get { return GetValue(MediaPlayerProperty) as MediaPlayer; }
            set { SetValue(MediaPlayerProperty, value); }
        }

        private static void OnMediaPlayerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var view = (VideoView)d;
            if (e.OldValue is MediaPlayer oldMediaPlayer)
            {
                try { oldMediaPlayer.Hwnd = IntPtr.Zero; } catch { /* VLC may already be gone */ }
            }
            if (e.NewValue != null)
            {
                view.AttachPlayerHwnd();
            }
        }

        /// <summary>AXOLA addition: keyboard events from the overlay window, so shortcuts work while its controls have focus.</summary>
        public event EventHandler<KeyEventArgs> OverlayPreviewKeyDown;

        /// <summary>AXOLA addition: shows the overlay again after the host window was hidden and shown.</summary>
        public void SyncOverlayVisibility()
        {
            try { ForegroundWindow?.EnsureShown(); } catch { /* window may be closing */ }
        }

        private bool IsDesignMode => (bool)DesignerProperties.IsInDesignModeProperty.GetMetadata(typeof(DependencyObject)).DefaultValue;
        private ForegroundWindow ForegroundWindow { get; set; }
        private VideoSurface Surface { get; set; }
        private bool IsUpdatingContent { get; set; }
        private UIElement ViewContent { get; set; }
        private IntPtr Hwnd { get; set; }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            if (!IsDesignMode)
            {
                Surface = Template.FindName(PART_PlayerView, this) as VideoSurface;
                if (Surface != null)
                {
                    Surface.HandleCreated += (_, _) => AttachPlayerHwnd();
                    ForegroundWindow = new ForegroundWindow(Surface)
                    {
                        Content = ViewContent
                    };
                    ForegroundWindow.PreviewKeyDownRelay += (_, e) => OverlayPreviewKeyDown?.Invoke(this, e);
                }

                AttachPlayerHwnd();
                if (Hwnd == IntPtr.Zero)
                {
                    Trace.WriteLine("HWND is not ready yet, waiting for the video surface...");
                }
            }
        }

        private void AttachPlayerHwnd()
        {
            if (IsDesignMode || Surface == null) return;
            IntPtr hwnd = Surface.SurfaceHandle;
            if (hwnd == IntPtr.Zero) return;
            Hwnd = hwnd;
            var player = MediaPlayer;
            if (player != null)
            {
                try { player.Hwnd = hwnd; } catch { /* player is disposed */ }
            }
        }

        protected override void OnContentChanged(object oldContent, object newContent)
        {
            base.OnContentChanged(oldContent, newContent);

            if (IsDesignMode || IsUpdatingContent)
            {
                return;
            }

            IsUpdatingContent = true;
            try
            {
                Content = null;
            }
            finally
            {
                IsUpdatingContent = false;
            }

            ViewContent = newContent as UIElement;
            if (ForegroundWindow != null)
            {
                ForegroundWindow.Content = ViewContent;
            }
        }

        #region IDisposable Support

        bool disposedValue;
        protected virtual void Dispose(bool disposing)
        {
            if (!disposedValue)
            {
                if (disposing)
                {
                    var player = MediaPlayer;
                    if (player != null)
                    {
                        try { player.Hwnd = IntPtr.Zero; } catch { /* best effort */ }
                    }
                }

                ViewContent = null;
                ForegroundWindow = null;
                Surface = null;

                disposedValue = true;
            }
        }

        public void Dispose()
        {
            Dispose(true);
        }

        #endregion
    }
}
