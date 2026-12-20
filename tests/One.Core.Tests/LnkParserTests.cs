using System.Text;
using One.Core.Detection;

namespace One.Core.Tests;

public class LnkParserTests
{
    /// <summary>Builds a minimal shortcut file the way Windows writes it.</summary>
    private static byte[] BuildLnk(string? localPath, string? args, string? envTarget = null)
    {
        const uint hasLinkInfo = 0x2, hasArgs = 0x20, isUnicode = 0x80, hasExpString = 0x200;
        uint flags = isUnicode;
        if (localPath != null) flags |= hasLinkInfo;
        if (args != null) flags |= hasArgs;
        if (envTarget != null) flags |= hasExpString;

        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(0x4C);
        w.Write(new byte[16]);     // CLSID
        w.Write(flags);
        w.Write(new byte[0x4C - 0x18]);

        if (localPath != null)
        {
            var basePath = Encoding.Latin1.GetBytes(localPath + "\0");
            const int headerSize = 0x1C;
            var volumeOffset = headerSize;
            var volume = new byte[0x11]; // VolumeID with empty label
            BitConverter.GetBytes(0x11).CopyTo(volume, 0);
            var baseOffset = volumeOffset + volume.Length;
            var suffixOffset = baseOffset + basePath.Length;
            var size = suffixOffset + 1;
            w.Write(size);
            w.Write(headerSize);
            w.Write(1);            // VolumeIDAndLocalBasePath
            w.Write(volumeOffset);
            w.Write(baseOffset);
            w.Write(0);            // network
            w.Write(suffixOffset);
            w.Write(volume);
            w.Write(basePath);
            w.Write((byte)0);      // empty suffix
        }
        if (args != null)
        {
            w.Write((ushort)args.Length);
            w.Write(Encoding.Unicode.GetBytes(args));
        }
        if (envTarget != null)
        {
            w.Write(0x314);
            w.Write(0xA0000001);
            var ansi = new byte[260];
            Encoding.Latin1.GetBytes(envTarget).CopyTo(ansi, 0);
            var uni = new byte[520];
            Encoding.Unicode.GetBytes(envTarget).CopyTo(uni, 0);
            w.Write(ansi);
            w.Write(uni);
        }
        w.Write(0); // terminal block
        return ms.ToArray();
    }

    [Fact]
    public void ReadsLocalTargetAndArguments()
    {
        var info = LnkParser.Parse(BuildLnk(@"C:\Program Files (x86)\SimHub\SimHubWPF.exe", "--minimized"));
        Assert.NotNull(info);
        Assert.Equal(@"C:\Program Files (x86)\SimHub\SimHubWPF.exe", info!.TargetPath);
        Assert.Equal("--minimized", info.Arguments);
    }

    [Fact]
    public void ReadsEnvironmentVariableTarget()
    {
        var info = LnkParser.Parse(BuildLnk(null, null, @"%LOCALAPPDATA%\HYMO Auto Installer\HYMO_Auto_Installer.exe"));
        Assert.Equal(@"%LOCALAPPDATA%\HYMO Auto Installer\HYMO_Auto_Installer.exe", info!.TargetPath);
        Assert.Equal("", info.Arguments);
    }

    [Fact]
    public void RejectsGarbage()
    {
        Assert.Null(LnkParser.Parse(new byte[10]));
        Assert.Null(LnkParser.Parse(Encoding.ASCII.GetBytes(new string('x', 200))));
    }
}
