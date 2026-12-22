using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Axola.Services;

/// <summary>Small Win32 helpers for rounded window corners and theme-matched window chrome.</summary>
internal static class Interop
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwcpRound = 2;
    private const int DwmwcpDoNotRound = 1;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("psapi.dll")]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    /// <summary>Returns unused pages to the OS after a large engine is released.</summary>
    public static void TrimWorkingSet()
    {
        try
        {
            EmptyWorkingSet(GetCurrentProcess());
        }
        catch
        {
            // Trimming is best effort.
        }
    }

    public static void ApplyModernChrome(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        SetDarkForCurrentTheme(hwnd);
        SetCorners(hwnd, rounded: true);
    }

    /// <summary>Updates the window chrome to match the current theme.</summary>
    public static void SetDark(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) SetDarkForCurrentTheme(hwnd);
    }

    private static void SetDarkForCurrentTheme(IntPtr hwnd)
    {
        SetDark(hwnd, ThemeManager.IsDark);
    }

    public static void SetCorners(Window window, bool rounded)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) SetCorners(hwnd, rounded);
    }

    private static void SetDark(IntPtr hwnd, bool dark)
    {
        try
        {
            int value = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
        }
        catch
        {
            // Older Windows versions ignore this attribute.
        }
    }

    private static void SetCorners(IntPtr hwnd, bool rounded)
    {
        try
        {
            int value = rounded ? DwmwcpRound : DwmwcpDoNotRound;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref value, sizeof(int));
        }
        catch
        {
            // Older Windows versions ignore this attribute.
        }
    }
}
