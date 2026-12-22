using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace LibVLCSharp.WPF
{
    /// <summary>
    /// Minimal native child window that VLC renders into. It replaces WindowsFormsHost so the
    /// player does not load Windows Forms just to host the video surface.
    /// </summary>
    public sealed class VideoSurface : HwndHost
    {
        private const int WsChild = 0x40000000;
        private const int WsVisible = 0x10000000;
        private const int WsClipChildren = 0x02000000;
        private const int WsClipSiblings = 0x04000000;
        private const int WmEraseBkgnd = 0x0014;

        private IntPtr _hwnd;

        internal event EventHandler HandleCreated;

        internal IntPtr SurfaceHandle => _hwnd;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowExW(
            int exStyle, string className, string windowName, int style,
            int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyWindow(IntPtr hwnd);

        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
        {
            _hwnd = CreateWindowExW(
                0, "static", string.Empty,
                WsChild | WsVisible | WsClipChildren | WsClipSiblings,
                0, 0, 1, 1,
                hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero)
            {
                throw new InvalidOperationException("Could not create the video surface window.");
            }
            HandleCreated?.Invoke(this, EventArgs.Empty);
            return new HandleRef(this, _hwnd);
        }

        protected override void DestroyWindowCore(HandleRef hwnd)
        {
            if (hwnd.Handle != IntPtr.Zero)
            {
                DestroyWindow(hwnd.Handle);
            }
            _hwnd = IntPtr.Zero;
        }

        protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Keep VLC's surface black; never let the default static control paint its background.
            if (msg == WmEraseBkgnd)
            {
                handled = true;
                return new IntPtr(1);
            }
            return base.WndProc(hwnd, msg, wParam, lParam, ref handled);
        }
    }
}
