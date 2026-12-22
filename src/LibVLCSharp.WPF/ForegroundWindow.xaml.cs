using LibVLCSharp.Shared;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace LibVLCSharp.WPF
{
    internal partial class ForegroundWindow : Window
    {
        Window _wndhost;
        readonly FrameworkElement _bckgnd;
        UIElement _content;
        readonly Point _zeroPoint = new Point(0, 0);
        IntPtr _overlayHandle;
        int _lastX = int.MinValue;
        int _lastY = int.MinValue;
        int _lastWidth = int.MinValue;
        int _lastHeight = int.MinValue;

        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpNoOwnerZOrder = 0x0200;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        internal new UIElement Content
        {
            get => _content;
            set
            {
                _content = value;
                PART_Content.Children.Clear();
                if (_content != null)
                {
                    PART_Content.Children.Add(_content);
                }
            }
        }

        /// <summary>AXOLA addition: lets the host window handle keyboard shortcuts while this overlay has focus.</summary>
        internal event EventHandler<KeyEventArgs> PreviewKeyDownRelay;

        internal ForegroundWindow(FrameworkElement background)
        {
            InitializeComponent();
            PreviewKeyDown += (_, e) => PreviewKeyDownRelay?.Invoke(this, e);

            _bckgnd = background;
            _bckgnd.Loaded += Background_Loaded;
            _bckgnd.Unloaded += Background_Unloaded;
        }

        void Background_Unloaded(object sender, RoutedEventArgs e)
        {
            _wndhost.Closing -= Wndhost_Closing;
            _wndhost.SizeChanged -= Wndhost_SizeChanged;
            _wndhost.LocationChanged -= Wndhost_LocationChanged;
            _wndhost.StateChanged -= Wndhost_StateChanged;
            _bckgnd.SizeChanged -= Bckgnd_SizeChanged;

            _overlayHandle = IntPtr.Zero;
            _lastX = int.MinValue;
            Hide();
        }

        void Background_Loaded(object sender, RoutedEventArgs e)
        {
            _wndhost = GetWindow(_bckgnd);
            Trace.Assert(_wndhost != null);

            Owner = _wndhost;

            _wndhost.Closing += Wndhost_Closing;
            _wndhost.SizeChanged += Wndhost_SizeChanged;
            _wndhost.LocationChanged += Wndhost_LocationChanged;
            _wndhost.StateChanged += Wndhost_StateChanged;
            // AXOLA addition: the video host can change size without the main window changing size
            // (for example when the side panels fold away). Track it directly.
            _bckgnd.SizeChanged += Bckgnd_SizeChanged;

            try
            {
                SyncBounds();
                Show();
                _overlayHandle = new WindowInteropHelper(this).Handle;
                SyncBounds();
                _wndhost.Focus();
            }
            catch
            {
                Hide();
                throw new VLCException("Unable to create WPF Window in VideoView.");
            }
        }

        void Wndhost_LocationChanged(object sender, EventArgs e) => SyncBounds();

        void Wndhost_SizeChanged(object sender, SizeChangedEventArgs e) => SyncBounds();

        void Wndhost_StateChanged(object sender, EventArgs e) => SyncBounds();

        void Bckgnd_SizeChanged(object sender, SizeChangedEventArgs e) => SyncBounds();

        /// <summary>AXOLA addition: re-shows this owned overlay after the main window was hidden and shown.</summary>
        internal void EnsureShown()
        {
            if (_wndhost == null || !IsLoaded) return;
            if (!IsVisible) Show();
            _lastX = int.MinValue;
            _lastY = int.MinValue;
            SyncBounds();
        }

        void SyncBounds()
        {
            if (_wndhost == null || _bckgnd == null || !IsLoaded) return;
            try
            {
                var topLeft = _bckgnd.PointToScreen(_zeroPoint);
                var bottomRight = _bckgnd.PointToScreen(new Point(_bckgnd.ActualWidth, _bckgnd.ActualHeight));
                int width = Math.Max(0, (int)Math.Round(bottomRight.X - topLeft.X));
                int height = Math.Max(0, (int)Math.Round(bottomRight.Y - topLeft.Y));
                if (width <= 0 || height <= 0) return;

                if (_overlayHandle != IntPtr.Zero)
                {
                    // AXOLA addition: move and resize the overlay directly in screen pixels.
                    // WPF's Left/Top/Width/Height properties update asynchronously, which made
                    // interactive window resizing lag behind the video stage.
                    int x = (int)Math.Round(topLeft.X);
                    int y = (int)Math.Round(topLeft.Y);
                    if (x == _lastX && y == _lastY && width == _lastWidth && height == _lastHeight) return;
                    if (SetWindowPos(_overlayHandle, IntPtr.Zero, x, y, width, height,
                            SwpNoZOrder | SwpNoActivate | SwpNoOwnerZOrder))
                    {
                        _lastX = x;
                        _lastY = y;
                        _lastWidth = width;
                        _lastHeight = height;
                    }
                    return;
                }

                // Before the overlay HWND exists, use WPF window properties.
                var source = PresentationSource.FromVisual(_wndhost);
                if (source?.CompositionTarget == null) return;
                var dip = source.CompositionTarget.TransformFromDevice.Transform(topLeft);
                Left = dip.X;
                Top = dip.Y;
                var sizeDip = source.CompositionTarget.TransformFromDevice.Transform(new Vector(width, height));
                Width = Math.Max(0, sizeDip.X);
                Height = Math.Max(0, sizeDip.Y);
            }
            catch
            {
                // The window can be closing while these events arrive.
            }
        }

        void Wndhost_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            Close();
        }
    }
}
