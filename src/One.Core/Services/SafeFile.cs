using System.Text;

namespace One.Core.Services;

/// <summary>Replaces a file so that a crash or power cut leaves either the old or the new content, never half of it.</summary>
public static class SafeFile
{
    public static void WriteAllText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
            // On the disk before the rename: otherwise a power cut can leave a file full of zeros.
            stream.Flush(flushToDisk: true);
        }
        File.Move(tmp, path, overwrite: true);
    }
}
