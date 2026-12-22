using One.Core.Detection;
using One.Core.Models;

namespace One.Core.Tests;

public class ScannerTests
{
    private static readonly Catalog Cat = Catalog.LoadBuiltIn();

    [Fact]
    public void BuiltInCatalogLoadsWithUniqueIds()
    {
        Assert.True(Cat.Sims.Count >= 8);
        Assert.True(Cat.Apps.Count >= 30);
        Assert.Equal(Cat.Apps.Count, Cat.Apps.Select(a => a.Id).Distinct().Count());
        Assert.Equal(Cat.Sims.Count, Cat.Sims.Select(a => a.Id).Distinct().Count());
        Assert.All(Cat.Apps.Where(a => a.Website != null), a => Assert.StartsWith("https://", a.Website));
    }

    [Fact]
    public void FindsSteamSimsInSecondLibrary()
    {
        var p = new FakeProbe { SteamPath = "C:/Steam" };
        p.AddFile("C:/Steam/steamapps/libraryfolders.vdf",
            "\"libraryfolders\" { \"0\" { \"path\" \"C:\\\\Steam\" } \"1\" { \"path\" \"D:\\\\Games\" } }");
        p.AddFile("D:\\Games/steamapps/appmanifest_805550.acf",
            "\"AppState\" { \"appid\" \"805550\" \"installdir\" \"Assetto Corsa Competizione\" }");
        p.Dirs.Add("D:/Games/steamapps/common/Assetto Corsa Competizione");
        p.AddFile("D:/Games/steamapps/common/Assetto Corsa Competizione/AC2/Binaries/Win64/AC2-Win64-Shipping.exe");

        var sims = new Scanner(Cat, p).FindSims();

        var acc = Assert.Single(sims);
        Assert.Equal("acc", acc.Definition.Id);
        Assert.EndsWith("AC2-Win64-Shipping.exe", acc.ExePath);
        Assert.Equal("Steam", acc.Source);
    }

    [Fact]
    public void GuessesExeNamesOfNewSimsFromTheGameFolder()
    {
        var p = new FakeProbe { SteamPath = "C:/Steam" };
        p.AddFile("C:/Steam/steamapps/libraryfolders.vdf", "\"libraryfolders\" { \"0\" { \"path\" \"C:\\\\Steam\" } }");
        p.AddFile("C:/Steam/steamapps/appmanifest_3917090.acf",
            "\"AppState\" { \"appid\" \"3917090\" \"installdir\" \"Assetto Corsa Rally\" }");
        const string game = "C:/Steam/steamapps/common/Assetto Corsa Rally";
        p.Dirs.Add(game);
        p.AddFile(game + "/acr.exe");
        p.AddFile(game + "/acr/Binaries/Win64/acr-Win64-Shipping.exe");
        p.AddFile(game + "/Engine/Binaries/Win64/CrashReportClient.exe");
        p.AddFile(game + "/_CommonRedist/vcredist/vc_redist.x64.exe");
        p.AddFile(game + "/EasyAntiCheat/EasyAntiCheat_EOS_Setup.exe");

        var sim = Assert.Single(new Scanner(Cat, p).FindSims());

        Assert.Equal("acrally", sim.Definition.Id);
        Assert.EndsWith("/acr.exe", sim.ExePath!.Replace('\\', '/'));
        Assert.Equal(new[] { "acr", "acr-Win64-Shipping" }, sim.EffectiveProcessNames.OrderBy(n => n));
    }

    [Fact]
    public void FindsIRacingOutsideSteam()
    {
        var p = new FakeProbe();
        p.AddFile("C:/PF86/iRacing/iRacingSim64DX11.exe");
        var sim = Assert.Single(new Scanner(Cat, p).FindSims());
        Assert.Equal("iracing", sim.Definition.Id);
    }

    [Fact]
    public void FindsAppsFromKnownPathShortcutAndProgramList()
    {
        var p = new FakeProbe();
        p.AddFile("C:/PF86/SimHub/SimHubWPF.exe");
        p.Shortcuts.Add(new Shortcut("Garage 61", @"C:\Users\x\AppData\Local\garage61\Update.exe", "--processStart \"Garage61.exe\""));
        p.AddFile(@"C:\Users\x\AppData\Local\garage61\Update.exe");
        p.Shortcuts.Add(new Shortcut("Uninstall Trading Paints", @"C:\TP\unins000.exe", ""));
        p.AddFile("C:/TP/TradingPaints.exe");
        p.Programs.Add(new InstalledProgram("Trading Paints 2.1", @"C:\TP", "\"C:\\TP\\TradingPaints.exe\",0"));

        var apps = new Scanner(Cat, p).FindApps().ToDictionary(a => a.Definition.Id);

        Assert.Equal("SimHubWPF", Assert.Single(apps["simhub"].ProcessNames));
        Assert.Equal("Garage61", Assert.Single(apps["garage61"].ProcessNames));
        Assert.Equal(@"C:\TP\TradingPaints.exe", apps["tradingpaints"].ExePath);
        Assert.Equal(3, apps.Count);
    }

    // The next tests copy what Justin's PC really has.

    [Fact]
    public void FindsTradingPaintsFromInstallFolderWithoutIconOrShortcut()
    {
        var p = new FakeProbe();
        p.Programs.Add(new InstalledProgram("Trading Paints", @"C:\Program Files (x86)\Rhinode LLC\Trading Paints\", null,
            "MsiExec.exe /I{7DD94BA7-5DB1-43C3-8D5E-97F9634E4531}"));
        p.AddFile(@"C:\Program Files (x86)\Rhinode LLC\Trading Paints\Trading Paints.exe");
        p.AddFile(@"C:\Program Files (x86)\Rhinode LLC\Trading Paints\TP Updater.exe");

        var app = Assert.Single(new Scanner(Cat, p).FindApps());
        Assert.Equal("tradingpaints", app.Definition.Id);
        Assert.EndsWith("Trading Paints.exe", app.ExePath.Replace('\\', '/'));
    }

    [Fact]
    public void FindsHymoAutoInstallerAlthoughItIsCalledInstaller()
    {
        var p = new FakeProbe();
        p.Shortcuts.Add(new Shortcut("Uninstall HYMO Auto Installer", @"C:\Users\x\AppData\Local\HYMO Auto Installer\Uninstall.exe", ""));
        p.Shortcuts.Add(new Shortcut("HYMO Auto Installer", @"C:\Users\x\AppData\Local\HYMO Auto Installer\HYMO_Auto_Installer.exe", ""));
        p.AddFile(@"C:\Users\x\AppData\Local\HYMO Auto Installer\HYMO_Auto_Installer.exe");

        var app = Assert.Single(new Scanner(Cat, p).FindApps());
        Assert.Equal("hymo", app.Definition.Id);
        Assert.EndsWith("HYMO_Auto_Installer.exe", app.ExePath);
    }

    [Fact]
    public void FindsGarage61LauncherFromShortcut()
    {
        var p = new FakeProbe();
        p.Shortcuts.Add(new Shortcut("Garage 61 Telemetry Agent", @"C:\Users\x\AppData\Roaming\garage61-install\garage61-launcher.exe", ""));
        p.AddFile(@"C:\Users\x\AppData\Roaming\garage61-install\garage61-launcher.exe");
        var app = Assert.Single(new Scanner(Cat, p).FindApps());
        Assert.Equal("garage61", app.Definition.Id);
    }

    [Fact]
    public void IgnoresAShortcutWhoseAppIsGone()
    {
        var p = new FakeProbe();
        p.Shortcuts.Add(new Shortcut("Garage 61", @"C:\old\garage61-launcher.exe", ""));
        Assert.Empty(new Scanner(Cat, p).FindApps());

        // A leftover shortcut must not hide the one that works.
        p.Shortcuts.Add(new Shortcut("Garage 61", @"C:\new\garage61-launcher.exe", ""));
        p.AddFile(@"C:\new\garage61-launcher.exe");
        Assert.Equal(@"C:\new\garage61-launcher.exe", Assert.Single(new Scanner(Cat, p).FindApps()).ExePath);
    }

    [Fact]
    public void FindsIRacingStandaloneFromProgramList()
    {
        var p = new FakeProbe();
        p.Programs.Add(new InstalledProgram("iRacing.com Race Simulation", @"D:\iRacing\", null, "\"D:\\iRacing\\unins000.exe\""));
        p.AddFile(@"D:\iRacing\iRacingSim64DX11.exe");
        var sim = Assert.Single(new Scanner(Cat, p).FindSims());
        Assert.Equal("iracing", sim.Definition.Id);
        Assert.Contains("iRacingUI", sim.Definition.ProcessNames);
    }

    [Fact]
    public void FindsTodaysRaceLabApps()
    {
        // RaceLab 8 (12-2026): %LOCALAPPDATA%\racelabapps\RacelabApps.exe (launcher) + app-8.8.6\RacelabApps.exe,
        // Start menu shortcut "Pace Engineering GmbH\RacelabApps".
        var p = new FakeProbe();
        p.Shortcuts.Add(new Shortcut("RacelabApps", @"C:\Users\x\AppData\Local\racelabapps\RacelabApps.exe", ""));
        p.AddFile(@"C:\Users\x\AppData\Local\racelabapps\RacelabApps.exe");
        var app = Assert.Single(new Scanner(Cat, p).FindApps());
        Assert.Equal("racelab", app.Definition.Id);
        Assert.Equal("RacelabApps", Assert.Single(app.ProcessNames));

        var q = new FakeProbe();
        q.AddFile(@"C:\Users\x\AppData\Local\racelabapps\RacelabApps.exe");
        q.AddFile(@"C:\Users\x\AppData\Local\racelabapps\app-8.8.6\RacelabApps.exe");
        Assert.Equal("racelab", Assert.Single(new Scanner(Cat, q).FindApps()).Definition.Id);
    }

    [Fact]
    public void StartsSquirrelAppsThroughUpdateExe()
    {
        var p = new FakeProbe();
        p.Programs.Add(new InstalledProgram("RaceLab", null, null, @"C:\Users\x\AppData\Local\racelab\Update.exe --uninstall"));
        p.AddFile(@"C:\Users\x\AppData\Local\racelab\Update.exe");
        p.AddFile(@"C:\Users\x\AppData\Local\racelab\app-2.4.1\RaceLab.exe");

        var app = Assert.Single(new Scanner(Cat, p).FindApps());
        Assert.EndsWith("Update.exe", app.ExePath);
        Assert.Equal("--processStart \"RaceLab.exe\"", app.Arguments);
        Assert.Equal("RaceLab", Assert.Single(app.ProcessNames));
    }

    [Theory]
    [InlineData("\"C:\\x y\\unins000.exe\" /SILENT", @"C:\x y\unins000.exe")]
    [InlineData(@"C:\x\Update.exe --uninstall", @"C:\x\Update.exe")]
    [InlineData("", null)]
    public void ReadsExeFromCommandLine(string cmd, string? expected) => Assert.Equal(expected, Scanner.ExeFromCommandLine(cmd));

    [Theory]
    [InlineData("VRS Telemetry Logger", "VRS", true)]
    [InlineData("NVIDIA Graphics Drivers", "VRS", false)]
    [InlineData("Garage 61", "Garage 61", true)]
    [InlineData("SimHub 9.1", "SimHub", true)]
    public void MatchesWholeWordsOnly(string text, string pattern, bool expected) =>
        Assert.Equal(expected, Scanner.MatchesAny(text, new[] { pattern }));

    [Theory]
    [InlineData("\"C:\\a b\\app.exe\",0", @"C:\a b\app.exe")]
    [InlineData(@"C:\x\app.exe", @"C:\x\app.exe")]
    [InlineData("", null)]
    public void CleansIconPath(string input, string? expected) => Assert.Equal(expected, Scanner.CleanIconPath(input));

    [Fact]
    public void FindsTheFanatecAppInItsProgramFolder()
    {
        // C:\Program Files\Fanatec\FanatecUI\UI\Fanatec.exe (Justin's PC, 12-18); next to it only helper exes.
        var probe = new FakeProbe();
        probe.AddFile("C:/PF/Fanatec/FanatecUI/UI/Fanatec.exe");
        probe.AddFile("C:/PF/Fanatec/FanatecService/Service/FanatecService.exe");
        var apps = new One.Core.Detection.Scanner(Catalog.LoadBuiltIn(), probe).FindApps();
        var fanatec = Assert.Single(apps, a => a.Definition.Id == "fanatec");
        Assert.EndsWith("FanatecUI/UI/Fanatec.exe", fanatec.ExePath.Replace('\\', '/'));
    }
}
