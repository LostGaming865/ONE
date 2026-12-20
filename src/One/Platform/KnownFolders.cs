using System.Runtime.InteropServices;

namespace One.Platform;

/// <summary>Folders Windows lets the user move (e.g. Downloads to another drive).</summary>
public static class KnownFolders
{
    private static readonly Guid DownloadsId = new("374DE290-123F-4565-9164-39C4925E467B"); // FOLDERID_Downloads

    /// <summary>The user's real Downloads folder, also when it was moved; null when Windows can't tell.</summary>
    public static string? Downloads()
    {
        try
        {
            if (SHGetKnownFolderPath(DownloadsId, 0, IntPtr.Zero, out var path) != 0)
            {
                if (path != IntPtr.Zero) Marshal.FreeCoTaskMem(path);
                return null;
            }
            try
            {
                var result = Marshal.PtrToStringUni(path);
                return string.IsNullOrWhiteSpace(result) ? null : result;
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
}
