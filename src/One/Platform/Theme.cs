using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace One.Platform;

/// <summary>Follows the Windows "app mode" (light/dark) for the title bar and the web view background.</summary>
public static class Theme
{
    public static bool IsDark { get; private set; }

    /// <summary>Reads the Windows setting. Returns true when it changed.</summary>
    public static bool Refresh()
    {
        var dark = WindowsUsesDarkApps();
        var changed = dark != IsDark;
        IsDark = dark;
        return changed;
    }

    public static bool WindowsUsesDarkApps()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The web UI's canvas (Linear "void" #08090a), so there is no white flash while loading.
    /// The UI follows Linear's design language, which is dark only.</summary>
    public static System.Drawing.Color Background => System.Drawing.Color.FromArgb(8, 9, 10);

    /// <summary>Makes the Windows title bar match the theme (Windows 10 20H1+ / 11).</summary>
    public static void ApplyTitleBar(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        var value = 1; // dark title bar, matches the dark-only UI
        try { DwmSetWindowAttribute(hwnd, 20, ref value, sizeof(int)); } catch { /* older Windows */ }
        var round = 2; // DWMWCP_ROUND: keep Windows 11's round corners with the own title bar
        try { DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int)); } catch { /* Windows 10 */ }
    }

    /// <summary>How far a maximized frameless window reaches past the screen, in WPF units.</summary>
    public static Thickness MaximizedInset(Window window)
    {
        const int SM_CXSIZEFRAME = 32, SM_CYSIZEFRAME = 33, SM_CXPADDEDBORDER = 92;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        var padded = GetSystemMetrics(SM_CXPADDEDBORDER);
        var x = (GetSystemMetrics(SM_CXSIZEFRAME) + padded) / dpi.DpiScaleX;
        var y = (GetSystemMetrics(SM_CYSIZEFRAME) + padded) / dpi.DpiScaleY;
        return new Thickness(x, y, x, y);
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
