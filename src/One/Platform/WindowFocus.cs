using System.Diagnostics;
using System.Runtime.InteropServices;

namespace One.Platform;

/// <summary>Brings an app's window to the front.</summary>
public static class WindowFocus
{
    /// <summary>
    /// Shows the first visible main window of any process with one of the names.
    /// Returns false when none of them has a window (e.g. the app only sits in the tray).
    /// </summary>
    public static bool BringToFront(IEnumerable<string> processNames)
    {
        foreach (var name in processNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Process[] processes;
            try { processes = Process.GetProcessesByName(name); }
            catch { continue; }
            foreach (var p in processes)
            {
                using (p)
                {
                    IntPtr hwnd;
                    try { hwnd = p.MainWindowHandle; }
                    catch { continue; }
                    if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) && !IsIconic(hwnd)) continue;
                    ShowWindowAsync(hwnd, IsIconic(hwnd) ? SwRestore : SwShow);
                    SetForegroundWindow(hwnd);
                    return true;
                }
            }
        }
        return false;
    }

    private const int SwShow = 5;
    private const int SwRestore = 9;

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
}
