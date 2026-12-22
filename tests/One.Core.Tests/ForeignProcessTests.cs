using One.Core.Models;
using One.Core.Services;

namespace One.Core.Tests;

/// <summary>A sim or a browser that an app started is its child process, but it does not belong to the app.</summary>
public class ForeignProcessTests
{
    private static readonly WatchedSim Ac = new("ac", "Assetto Corsa", new[] { "acs" });
    private static readonly WatchedSim IRacing = new("iracing", "iRacing", new[] { "iRacingSim64DX11" });
    private static readonly HashSet<string> SimNames = new(StringComparer.OrdinalIgnoreCase) { "acs", "iRacingSim64DX11" };

    private readonly FakeHost _host = new();
    private readonly Settings _settings = new();
    private readonly List<LaunchEvent> _events = new();
    private readonly List<string> _learned = new();

    private LaunchManager Manager()
    {
        var lm = new LaunchManager(_host, id => _settings.ProfileFor(id), () => TimeSpan.Zero,
            closeAlreadyRunning: () => true, simNames: () => SimNames);
        lm.Event += _events.Add;
        lm.Learned += l => _learned.AddRange(l.Names);
        return lm;
    }

    private static AppEntry App(string name, params string[] processNames) =>
        new() { Name = name, ExePath = $@"C:\apps\{name}.exe", ProcessNames = processNames.ToList() };

    [Fact]
    public async Task ABrowserTheAppOpenedStaysOpenAndIsNotLearned()
    {
        _host.Behaviors["garage61"] = (h, pid) =>
        {
            var browser = h.Add("chrome", parent: pid);
            h.Add("chrome", parent: browser);
            h.Add("garage61-agent", parent: pid);
            return pid;
        };
        _settings.ProfileFor("iracing").Add(App("garage61"));
        var lm = Manager();

        await lm.OnSimStartedAsync(IRacing);
        lm.Refresh(_host.Snapshot());
        await lm.OnSimStoppedAsync(IRacing);

        Assert.True(_host.IsRunning("chrome"));
        Assert.False(_host.IsRunning("garage61"));
        Assert.False(_host.IsRunning("garage61-agent"));
        Assert.DoesNotContain("chrome", _learned);
        Assert.Contains("garage61-agent", _learned);
    }

    [Fact]
    public async Task ASimTheAppStartedIsNeverClosedWithTheApp()
    {
        // Content Manager was already open and started Assetto Corsa; another sim's profile uses it, too.
        var cm = _host.Add("Content Manager");
        _host.Add("acs", parent: cm);
        _settings.ProfileFor("iracing").Add(App("Content Manager"));
        var lm = Manager();

        await lm.OnSimStartedAsync(IRacing);
        lm.Refresh(_host.Snapshot());
        await lm.OnSimStoppedAsync(IRacing);

        Assert.True(_host.IsRunning("acs"));
        Assert.False(_host.IsRunning("Content Manager"));
    }

    [Fact]
    public async Task AnAppIsStartedEvenIfASimWasOnceLearnedAsItsProcess()
    {
        // Settings from an older ONE, which learned "acs" for Content Manager and "chrome" for Garage 61.
        _host.Add("acs");
        _host.Add("chrome");
        _settings.ProfileFor("ac").Add(App("Content Manager", "Content Manager", "acs"));
        _settings.ProfileFor("ac").Add(App("garage61", "garage61", "chrome", "taskkill"));
        var lm = Manager();

        await lm.OnSimStartedAsync(Ac);

        Assert.Equal(new[] { "Content Manager", "garage61" }, _host.Started.OrderBy(x => x));
        await lm.OnSimStoppedAsync(Ac);
        Assert.True(_host.IsRunning("acs"));
        Assert.True(_host.IsRunning("chrome"));
    }

    [Fact]
    public async Task ABrowserAddedToTheProfileItselfIsClosed()
    {
        _settings.ProfileFor("iracing").Add(App("chrome"));
        var lm = Manager();
        await lm.OnSimStartedAsync(IRacing);
        await lm.OnSimStoppedAsync(IRacing);
        Assert.False(_host.IsRunning("chrome"));
    }

    [Fact]
    public void TheRightBarDoesNotCountThemAsTheApp()
    {
        const string exe = @"C:\cm\Content Manager.exe";
        var names = RunningApps.NamesFor(exe, new[] { "acs", "chrome", "taskkill", "cm-helper" }, SimNames);
        Assert.Equal(new[] { "cm-helper", "Content Manager" }, names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));

        var app = new AppCandidate("cm", "Content Manager", null, exe, names);
        var tree = new ProcessTree(new ProcInfo[]
        {
            new(10, 1, "Content Manager"), new(11, 10, "acs"), new(12, 11, "acs-helper"), new(13, 10, "msedge"), new(14, 10, "cm-helper"),
        });
        Assert.Equal(new[] { 10, 14 }, RunningApps.PidsOf(app, tree, SimNames).OrderBy(x => x));
    }
}
