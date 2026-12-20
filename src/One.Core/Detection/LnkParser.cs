using System.Text;

namespace One.Core.Detection;

/// <summary>
/// Reads the target of a Windows shortcut (.lnk) straight from the file (MS-SHLLINK format),
/// without COM. Handles normal shortcuts and per-user app shortcuts that store
/// their target with environment variables (e.g. %LOCALAPPDATA%\...).
/// </summary>
public static class LnkParser
{
    private const uint HasLinkTargetIdList = 0x1;
    private const uint HasLinkInfo = 0x2;
    private const uint HasName = 0x4;
    private const uint HasRelativePath = 0x8;
    private const uint HasWorkingDir = 0x10;
    private const uint HasArguments = 0x20;
    private const uint HasIconLocation = 0x40;
    private const uint IsUnicode = 0x80;
    private const uint EnvironmentBlockSignature = 0xA0000001;

    public sealed record LnkInfo(string? TargetPath, string? RelativePath, string? WorkingDir, string Arguments);

    public static LnkInfo? Parse(byte[] data)
    {
        try { return ParseCore(data); }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or EndOfStreamException) { return null; }
    }

    private static LnkInfo? ParseCore(byte[] d)
    {
        if (d.Length < 0x4C || BitConverter.ToUInt32(d, 0) != 0x4C) return null;
        var flags = BitConverter.ToUInt32(d, 0x14);
        var pos = 0x4C;

        if ((flags & HasLinkTargetIdList) != 0)
            pos += 2 + BitConverter.ToUInt16(d, pos);

        string? target = null;
        if ((flags & HasLinkInfo) != 0)
        {
            var start = pos;
            var size = (int)BitConverter.ToUInt32(d, start);
            var headerSize = BitConverter.ToUInt32(d, start + 4);
            var infoFlags = BitConverter.ToUInt32(d, start + 8);
            if ((infoFlags & 1) != 0) // VolumeIDAndLocalBasePath
            {
                var baseOff = (int)BitConverter.ToUInt32(d, start + 16);
                var suffixOff = (int)BitConverter.ToUInt32(d, start + 24);
                string basePath, suffix;
                if (headerSize >= 0x24)
                {
                    var baseU = (int)BitConverter.ToUInt32(d, start + 28);
                    var suffixU = (int)BitConverter.ToUInt32(d, start + 32);
                    basePath = baseU > 0 ? ReadUnicodeZ(d, start + baseU) : ReadAnsiZ(d, start + baseOff);
                    suffix = suffixU > 0 ? ReadUnicodeZ(d, start + suffixU) : ReadAnsiZ(d, start + suffixOff);
                }
                else
                {
                    basePath = ReadAnsiZ(d, start + baseOff);
                    suffix = ReadAnsiZ(d, start + suffixOff);
                }
                target = basePath + suffix;
            }
            pos = start + size;
        }

        var unicode = (flags & IsUnicode) != 0;
        string? Next(uint flag) => (flags & flag) != 0 ? ReadCounted(d, ref pos, unicode) : null;
        Next(HasName);
        var relative = Next(HasRelativePath);
        var workingDir = Next(HasWorkingDir);
        var args = Next(HasArguments) ?? "";
        Next(HasIconLocation);

        // Extra data blocks: look for the environment-variable target.
        while (pos + 8 <= d.Length)
        {
            var blockSize = (int)BitConverter.ToUInt32(d, pos);
            if (blockSize < 8 || pos + blockSize > d.Length) break;
            var sig = BitConverter.ToUInt32(d, pos + 4);
            if (sig == EnvironmentBlockSignature && blockSize >= 8 + 260 + 520)
            {
                var envTarget = ReadUnicodeZ(d, pos + 8 + 260, 520);
                if (string.IsNullOrEmpty(envTarget)) envTarget = ReadAnsiZ(d, pos + 8, 260);
                if (string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(envTarget)) target = envTarget;
            }
            pos += blockSize;
        }

        return new LnkInfo(string.IsNullOrEmpty(target) ? null : target, relative, workingDir, args);
    }

    private static string ReadCounted(byte[] d, ref int pos, bool unicode)
    {
        var count = BitConverter.ToUInt16(d, pos);
        pos += 2;
        var bytes = unicode ? count * 2 : count;
        if (pos + bytes > d.Length) throw new EndOfStreamException();
        var s = unicode ? Encoding.Unicode.GetString(d, pos, bytes) : Encoding.Latin1.GetString(d, pos, bytes);
        pos += bytes;
        return s;
    }

    private static string ReadAnsiZ(byte[] d, int pos, int max = int.MaxValue)
    {
        var end = pos;
        while (end < d.Length && end - pos < max && d[end] != 0) end++;
        return Encoding.Latin1.GetString(d, pos, end - pos);
    }

    private static string ReadUnicodeZ(byte[] d, int pos, int maxBytes = int.MaxValue)
    {
        var end = pos;
        while (end + 1 < d.Length && end - pos < maxBytes && (d[end] != 0 || d[end + 1] != 0)) end += 2;
        return Encoding.Unicode.GetString(d, pos, end - pos);
    }
}
