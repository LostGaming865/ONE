using One.Core.Services;

namespace One.Core.Tests;

public class RunningAppsTests
{
    [Fact]
    public void FindsOpenAppsByAnyOfTheirNamesButNotByGenericOnes()
    {
        var snapshot = new List<ProcInfo>
        {
            new(10, 1, "garage61-agent-20261209"),
            new(11, 1, "Update"),
            new(12, 1, "SimHubWPF"),
        };
        var candidates = new[]
        {
            new AppCandidate("garage61", "Garage 61", "garage61", @"C:\g\garage61-launcher.exe",
                RunningApps.NamesFor(@"C:\g\garage61-launcher.exe", new[] { "garage61-agent-20261209" })),
            new AppCandidate("discordish", "Squirrel App", "x", @"C:\s\Update.exe", RunningApps.NamesFor(@"C:\s\Update.exe", null)),
            new AppCandidate("simhub", "SimHub", "simhub", @"C:\SimHub\SimHubWPF.exe", RunningApps.NamesFor(@"C:\SimHub\SimHubWPF.exe", null)),
            new AppCandidate("simhub", "SimHub (duplicate)", "simhub", null, new[] { "SimHubWPF" }),
            new AppCandidate("tp", "Trading Paints", "tradingpaints", null, new[] { "Trading Paints.exe" }),
        };

        var open = RunningApps.Find(candidates, snapshot);

        Assert.Equal(new[] { "Garage 61", "SimHub" }, open.Select(a => a.Name));
    }
}

public class RunningAppsPidTests
{
    [Fact]
    public void PidsOfIncludesChildProcessesButNotOthers()
    {
        var app = new One.Core.Services.AppCandidate("hymo", "HYMO", "hymo", null, new[] { "HYMO_Auto_Installer" });
        var snapshot = new List<One.Core.Services.ProcInfo>
        {
            new(10, 1, "HYMO_Auto_Installer"),
            new(11, 10, "helper"),
            new(12, 11, "grandchild"),
            new(20, 1, "explorer"),
        };
        Assert.Equal(new[] { 10, 11, 12 }, One.Core.Services.RunningApps.PidsOf(app, new One.Core.Services.ProcessTree(snapshot)).OrderBy(x => x));
    }
}
