using One.Core.Models;
using One.Core.Services;

namespace One.Core.Tests;

public class LaunchManagerTests
{
    private static readonly WatchedSim IRacing = new("iracing", "iRacing", new[] { "iRacingSim64DX11" });
    private static readonly WatchedSim Acc = new("acc", "ACC", new[] { "AC2-Win64-Shipping" });

    private static AppEntry App(string name, bool close = true) =>
        new() { Name = name, ExePath = $@"C:\apps\{name}.exe", CloseOnExit = close };

    private sealed class Rig
    {
        public FakeHost Host { get; } = new();
        public Settings Settings { get; } = new();
        public DateTime Now { get; set; } = new(2026, 1, 1);
        public LaunchManager Lm { get; }
        public List<LaunchEvent> Events { get; } = new();
        public List<LearnedNames> Learned { get; } = new();

        public Rig()
        {
            Lm = new LaunchManager(Host, id => Settings.ProfileFor(id), () => TimeSpan.Zero, () => Now);
            Lm.Event += Events.Add;
            Lm.Learned += Learned.Add;
        }

        public void Tick() => Lm.Refresh(Host.Snapshot());
    }

    [Fact]
    public async Task StartsAndClosesProfileApps()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").AddRange(new[] { App("Garage61"), App("TradingPaints"), App("Disabled") });
        r.Settings.ProfileFor("iracing")[2].Enabled = false;

        await r.Lm.OnSimStartedAsync(IRacing);
        Assert.Equal(new[] { "Garage61", "TradingPaints" }, r.Host.Started.OrderBy(x => x));

        await r.Lm.OnSimStoppedAsync(IRacing);
        Assert.False(r.Host.IsRunning("Garage61"));
        Assert.False(r.Host.IsRunning("TradingPaints"));
    }

    [Fact]
    public async Task ClosesWhatALauncherStartedEvenAfterTheLauncherExited()
    {
        var r = new Rig();
        // garage61-launcher starts the agent (which starts a helper) and exits right away.
        r.Host.Behaviors["garage61-launcher"] = (h, pid) =>
        {
            var agent = h.Add("garage61-agent", parent: pid);
            h.Add("garage61-agent", parent: agent);
            h.Kill(pid);
            return pid;
        };
        r.Settings.ProfileFor("iracing").Add(App("garage61-launcher"));

        await r.Lm.OnSimStartedAsync(IRacing);
        r.Tick();
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.False(r.Host.IsRunning("garage61-agent"));
        Assert.Equal(2, r.Host.Closed.Count);
        Assert.Contains(r.Learned, l => l.Names.Contains("garage61-agent"));
    }

    [Fact]
    public async Task FindsChildrenEvenWithoutATickBeforeStop()
    {
        var r = new Rig();
        r.Host.Behaviors["launcher"] = (h, pid) => { h.Add("agent", parent: pid); h.Kill(pid); return pid; };
        r.Settings.ProfileFor("iracing").Add(App("launcher"));

        await r.Lm.OnSimStartedAsync(IRacing);
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.False(r.Host.IsRunning("agent"));
    }

    [Fact]
    public async Task NeverClosesProcessesThatExistedBefore()
    {
        var r = new Rig();
        var unrelated = r.Host.Add("chrome");
        r.Settings.ProfileFor("iracing").Add(App("TradingPaints"));

        await r.Lm.OnSimStartedAsync(IRacing);
        // Pretend the unrelated process looks like a child (e.g. pid reuse confusion).
        r.Host.Procs[r.Host.Procs.FindIndex(p => p.Pid == unrelated)] = new ProcInfo(unrelated, r.Host.Procs.Last().Pid, "chrome");
        r.Tick();
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.True(r.Host.IsRunning("chrome"));
    }

    [Fact]
    public async Task ForgetsEndedProcessesAfterAWhileSoReusedPidsAreSafe()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("launcher"));
        await r.Lm.OnSimStartedAsync(IRacing);
        var launcherPid = r.Host.Procs.Single(p => p.Name == "launcher").Pid;
        r.Host.Kill(launcherPid);
        r.Tick();
        r.Now = r.Now.AddMinutes(5);
        r.Tick();

        // Windows hands the old pid to an unrelated program, which starts a child.
        r.Host.Procs.Add(new ProcInfo(launcherPid, 1, "notepad"));
        r.Host.Add("notepad-child", parent: launcherPid);
        r.Tick();
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.True(r.Host.IsRunning("notepad"));
        Assert.True(r.Host.IsRunning("notepad-child"));
    }

    [Fact]
    public async Task FindsAppsStartedThroughAWindowsTaskByName()
    {
        var r = new Rig();
        r.Host.StartIndirectly = true;
        var admin = App("simdaemon");
        admin.RunElevated = true;
        r.Settings.ProfileFor("iracing").Add(admin);
        r.Host.Add("notepad");

        await r.Lm.OnSimStartedAsync(IRacing);
        r.Host.Add("simdaemon", parent: 4); // started by the task scheduler, not by ONE
        r.Tick();
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.False(r.Host.IsRunning("simdaemon"));
        Assert.True(r.Host.IsRunning("notepad"));
    }

    [Fact]
    public async Task ClosesAppsThatWereAlreadyRunningWhenAskedTo()
    {
        var host = new FakeHost();
        var settings = new Settings();
        var events = new List<LaunchEvent>();
        var lm = new LaunchManager(host, id => settings.ProfileFor(id), () => TimeSpan.Zero, closeAlreadyRunning: () => true);
        lm.Event += events.Add;
        var hymo = App("HYMO_Auto_Installer");
        settings.ProfileFor("iracing").AddRange(new[] { hymo, App("Garage61") });
        var running = host.Add("HYMO_Auto_Installer");
        host.Add("HYMO_Helper", parent: running);
        host.Add("notepad");

        await lm.OnSimStartedAsync(IRacing);
        Assert.Equal(new[] { "Garage61" }, host.Started); // not started twice
        Assert.Contains(events, e => e.Kind == LaunchEventKind.Adopted && e.AppName == "HYMO_Auto_Installer");

        await lm.OnSimStoppedAsync(IRacing);
        Assert.False(host.IsRunning("HYMO_Auto_Installer"));
        Assert.False(host.IsRunning("HYMO_Helper"));
        Assert.False(host.IsRunning("Garage61"));
        Assert.True(host.IsRunning("notepad"));
    }

    [Fact]
    public async Task LeavesAppsOpenThatWereAlreadyRunning()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("SimHubWPF"));
        r.Host.Add("SimHubWPF");

        await r.Lm.OnSimStartedAsync(IRacing);
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.Empty(r.Host.Started);
        Assert.Empty(r.Host.Closed);
        Assert.Contains(r.Events, e => e.Kind == LaunchEventKind.AlreadyRunning);
    }

    [Fact]
    public async Task KeepsAppsWithCloseOnExitOff()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("PitHouse", close: false));

        await r.Lm.OnSimStartedAsync(IRacing);
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.Single(r.Host.Started);
        Assert.Empty(r.Host.Closed);
        Assert.Contains(r.Events, e => e.Kind == LaunchEventKind.KeptOpen);
    }

    [Fact]
    public async Task SharedAppClosesOnlyAfterLastSimEnds()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("CrewChiefV4"));
        r.Settings.ProfileFor("acc").Add(App("CrewChiefV4"));

        await r.Lm.OnSimStartedAsync(IRacing);
        await r.Lm.OnSimStartedAsync(Acc);
        Assert.Single(r.Host.Started);

        await r.Lm.OnSimStoppedAsync(IRacing);
        Assert.True(r.Host.IsRunning("CrewChiefV4"));

        await r.Lm.OnSimStoppedAsync(Acc);
        Assert.False(r.Host.IsRunning("CrewChiefV4"));
    }

    [Fact]
    public async Task UserClosedAppHimselfIsReportedNotKilled()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("TradingPaints"));
        await r.Lm.OnSimStartedAsync(IRacing);
        r.Host.Procs.Clear();

        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.Empty(r.Host.Closed);
        Assert.Contains(r.Events, e => e.Kind == LaunchEventKind.AlreadyClosed);
    }

    [Fact]
    public async Task DelayedStartIsCancelledWhenSimEndsFirst()
    {
        var r = new Rig();
        var app = App("Slow");
        app.DelaySeconds = 2;
        r.Settings.ProfileFor("iracing").Add(app);

        var starting = r.Lm.OnSimStartedAsync(IRacing);
        await r.Lm.OnSimStoppedAsync(IRacing);
        await starting;

        Assert.Empty(r.Host.Started);
    }

    [Fact]
    public async Task ReportsFailedStart()
    {
        var host = new ThrowingHost();
        var settings = new Settings();
        settings.ProfileFor("iracing").Add(App("Missing"));
        var lm = new LaunchManager(host, id => settings.ProfileFor(id), () => TimeSpan.Zero);
        var events = new List<LaunchEvent>();
        lm.Event += events.Add;

        await lm.OnSimStartedAsync(IRacing);

        var e = Assert.Single(events);
        Assert.Equal(LaunchEventKind.Failed, e.Kind);
    }

    [Fact]
    public async Task ReportsAnUnreadableProcessListInsteadOfThrowing()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("Garage61"));
        r.Host.FailSnapshot = true;

        await r.Lm.OnSimStartedAsync(IRacing); // must not throw: nobody waits for this task

        var e = Assert.Single(r.Events);
        Assert.Equal(LaunchEventKind.Failed, e.Kind);
        Assert.Empty(r.Host.Started);
    }

    // ---- Code review 12-2026 -------------------------------------------------

    [Fact]
    public async Task APidReusedSoonAfterTheLauncherEndedIsNotOurs()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("launcher"));
        await r.Lm.OnSimStartedAsync(IRacing);
        var launcherPid = r.Host.Procs.Single(p => p.Name == "launcher").Pid;
        r.Host.Kill(launcherPid);
        r.Tick();
        r.Now = r.Now.AddSeconds(5); // still remembered as an ended parent

        // Windows hands the old pid to an unrelated program, which starts a child.
        r.Host.Procs.Add(new ProcInfo(launcherPid, 1, "notepad", r.Host.NextStartTime()));
        r.Host.Add("notepad-child", parent: launcherPid);
        r.Tick();
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.True(r.Host.IsRunning("notepad"));
        Assert.True(r.Host.IsRunning("notepad-child"));
        Assert.Empty(r.Host.Closed);
    }

    [Fact]
    public async Task APidReusedBySameNamedProgramIsToldApartByStartTime()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("helper"));
        await r.Lm.OnSimStartedAsync(IRacing);
        r.Tick();
        var pid = r.Host.Procs.Single(p => p.Name == "helper").Pid;
        r.Host.Kill(pid);
        r.Tick();
        // Same id, same name, but started later: another process.
        r.Host.Procs.Add(new ProcInfo(pid, 1, "helper", r.Host.NextStartTime()));
        r.Tick();
        await r.Lm.OnSimStoppedAsync(IRacing);

        Assert.Empty(r.Host.Closed);
        Assert.Contains(r.Events, e => e.Kind == LaunchEventKind.AlreadyClosed);
    }

    [Fact]
    public async Task SharedAppStartedDuringAnotherSimsDelayStaysOpenAndStartsOnce()
    {
        var r = new Rig();
        var forAcc = App("SimHubWPF");
        forAcc.DelaySeconds = 1;
        r.Settings.ProfileFor("acc").Add(forAcc);
        r.Settings.ProfileFor("iracing").Add(App("SimHubWPF"));

        var acc = r.Lm.OnSimStartedAsync(Acc);       // waits 1 s for SimHub
        await r.Lm.OnSimStartedAsync(IRacing);        // starts SimHub now
        await r.Lm.OnSimStoppedAsync(IRacing);        // ACC still needs it
        Assert.True(r.Host.IsRunning("SimHubWPF"));
        Assert.Empty(r.Host.Closed);

        await acc;
        Assert.Single(r.Host.Started);
        await r.Lm.OnSimStoppedAsync(Acc);
        Assert.False(r.Host.IsRunning("SimHubWPF"));
        Assert.Single(r.Host.Closed);
    }

    [Fact]
    public async Task SecondSimJoinsARunningSharedAppRightAwayDespiteItsDelay()
    {
        var r = new Rig();
        var forAcc = App("SimHubWPF");
        forAcc.DelaySeconds = 30;
        r.Settings.ProfileFor("iracing").Add(App("SimHubWPF"));
        r.Settings.ProfileFor("acc").Add(forAcc);

        await r.Lm.OnSimStartedAsync(IRacing);
        await r.Lm.OnSimStartedAsync(Acc);   // returns at once: SimHub runs already
        await r.Lm.OnSimStoppedAsync(IRacing);
        Assert.True(r.Host.IsRunning("SimHubWPF"));

        await r.Lm.OnSimStoppedAsync(Acc);
        Assert.Single(r.Host.Started);
        Assert.False(r.Host.IsRunning("SimHubWPF"));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task KeepOpenWinsForSharedApps(bool iracingFirst, bool iracingStopsFirst)
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("SimHubWPF", close: true));
        r.Settings.ProfileFor("acc").Add(App("SimHubWPF", close: false));
        foreach (var sim in iracingFirst ? new[] { IRacing, Acc } : new[] { Acc, IRacing }) await r.Lm.OnSimStartedAsync(sim);
        foreach (var sim in iracingStopsFirst ? new[] { IRacing, Acc } : new[] { Acc, IRacing }) await r.Lm.OnSimStoppedAsync(sim);

        Assert.True(r.Host.IsRunning("SimHubWPF"));
        Assert.Empty(r.Host.Closed);
    }

    [Fact]
    public async Task SharedAppSetToCloseInBothProfilesClosesAtTheLastStopOnly()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("SimHubWPF"));
        r.Settings.ProfileFor("acc").Add(App("SimHubWPF"));
        await r.Lm.OnSimStartedAsync(IRacing);
        await r.Lm.OnSimStartedAsync(Acc);
        await r.Lm.OnSimStoppedAsync(Acc);
        Assert.Empty(r.Host.Closed);
        await r.Lm.OnSimStoppedAsync(IRacing);
        Assert.Single(r.Host.Closed);
    }

    [Fact]
    public async Task UnreadableProcessListAtStopLeavesNoStaleOwner()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("Garage61"));
        await r.Lm.OnSimStartedAsync(IRacing);
        r.Host.FailSnapshot = true;
        await r.Lm.OnSimStoppedAsync(IRacing); // must not throw
        r.Host.FailSnapshot = false;
        Assert.Contains(r.Events, e => e.Kind == LaunchEventKind.Failed);

        // The user closes the app, then starts the sim again: ONE must start it again.
        r.Host.Kill(r.Host.Procs.Single(p => p.Name == "Garage61").Pid);
        await r.Lm.OnSimStartedAsync(IRacing);
        Assert.Equal(2, r.Host.Started.Count);
        Assert.True(r.Host.IsRunning("Garage61"));
        r.Tick(); // the old close must not hit the new app
        Assert.True(r.Host.IsRunning("Garage61"));
    }

    [Fact]
    public async Task UnreadableProcessListAtStopKeepsARunningAppForTheNextStart()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("Garage61"));
        await r.Lm.OnSimStartedAsync(IRacing);
        r.Host.FailSnapshot = true;
        await r.Lm.OnSimStoppedAsync(IRacing);
        r.Host.FailSnapshot = false;

        await r.Lm.OnSimStartedAsync(IRacing); // app still runs: not started twice
        r.Tick();
        Assert.Single(r.Host.Started);
        Assert.True(r.Host.IsRunning("Garage61"));
        await r.Lm.OnSimStoppedAsync(IRacing);
        Assert.False(r.Host.IsRunning("Garage61"));
    }

    [Fact]
    public async Task UnreadableProcessListAtStopClosesTheAppAtTheNextCheck()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("Garage61"));
        await r.Lm.OnSimStartedAsync(IRacing);
        r.Host.FailSnapshot = true;
        await r.Lm.OnSimStoppedAsync(IRacing);
        Assert.True(r.Host.IsRunning("Garage61"));

        r.Host.FailSnapshot = false;
        r.Tick();
        Assert.False(r.Host.IsRunning("Garage61"));
    }

    [Fact]
    public async Task RestartWhileClosingStartsTheAppAgainAfterTheClose()
    {
        var r = new Rig();
        r.Settings.ProfileFor("iracing").Add(App("Garage61"));
        await r.Lm.OnSimStartedAsync(IRacing);
        r.Host.CloseGate = new TaskCompletionSource();

        var stopping = r.Lm.OnSimStoppedAsync(IRacing);   // closing, waits at the gate
        var starting = r.Lm.OnSimStartedAsync(IRacing);   // the sim is back
        Assert.False(starting.IsCompleted);
        r.Host.CloseGate.SetResult();
        await stopping;
        await starting;

        Assert.Equal(2, r.Host.Started.Count);
        Assert.True(r.Host.IsRunning("Garage61"));
    }

    [Fact]
    public async Task ProfileChangesApplyFromTheNextSession()
    {
        var r = new Rig();
        var entry = App("Garage61");
        r.Settings.ProfileFor("iracing").Add(entry);

        await r.Lm.OnSimStartedAsync(IRacing);
        entry.CloseOnExit = false; // changed during the race
        await r.Lm.OnSimStoppedAsync(IRacing);
        Assert.False(r.Host.IsRunning("Garage61")); // this session: still "close"

        await r.Lm.OnSimStartedAsync(IRacing);
        await r.Lm.OnSimStoppedAsync(IRacing);
        Assert.True(r.Host.IsRunning("Garage61")); // next session: "keep open"
    }

    private sealed class ThrowingHost : IProcessHost
    {
        public IReadOnlyList<ProcInfo> Snapshot() => Array.Empty<ProcInfo>();
        public int? Start(AppEntry app) => throw new FileNotFoundException("not found");
        public Task CloseAsync(AppEntry app, IReadOnlyCollection<ProcInfo> processes, TimeSpan grace, CancellationToken token) => Task.CompletedTask;
    }
}
