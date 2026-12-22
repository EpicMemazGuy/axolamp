using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Axola.Services;

/// <summary>
/// Reads embedded cover art (or a shell thumbnail) for a local media file.
/// Uses the Windows shell thumbnail provider, so it works offline and supports
/// the usual MP3, FLAC, M4A, and OGG artwork formats.
/// </summary>
public static class FileArtwork
{
    private static readonly Guid IidShellItemImageFactory = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [Flags]
    private enum ShellImageFlags
    {
        ResizeToFit = 0x00,
        BiggerSizeOk = 0x01,
        MemoryOnly = 0x02,
        IconOnly = 0x04,
        ThumbnailOnly = 0x08,
        InCacheOnly = 0x10,
        CropToSquare = 0x20,
        WideThumbnails = 0x40,
        IconBackground = 0x80,
        ScaleUp = 0x100
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, ShellImageFlags flags, out IntPtr bitmapHandle);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        string path,
        IntPtr bindContext,
        ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? factory);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    /// <summary>
    /// Returns embedded cover art or a real thumbnail for the file, or null if the file has none.
    /// The returned image is frozen and can be used on the UI thread.
    /// </summary>
    public static ImageSource? TryLoadThumbnail(string path, int size = 256)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            Guid iid = IidShellItemImageFactory;
            int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory);
            if (hr != 0 || factory == null) return null;
            try
            {
                hr = factory.GetImage(
                    new NativeSize { Width = size, Height = size },
                    ShellImageFlags.ThumbnailOnly | ShellImageFlags.BiggerSizeOk | ShellImageFlags.ResizeToFit,
                    out bitmap);
                if (hr != 0 || bitmap == IntPtr.Zero) return null;

                var source = Imaging.CreateBitmapSourceFromHBitmap(
                    bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch
        {
            return null;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        }
    }
}
