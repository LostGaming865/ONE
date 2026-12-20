using One.Core.Services;
using Xunit;

namespace One.Core.Tests;

public class UsageMeterTests
{
    private DateTimeOffset _now = new(2026, 12, 18, 20, 0, 0, TimeSpan.Zero);
    private readonly Dictionary<int, ProcUsage> _procs = new();

    private UsageMeter NewMeter() => new(() => _procs, cores: 4, clock: () => _now);

    private static AppCandidate App(string key, params string[] names) => new(key, key, key, null, names);

    private static readonly ProcInfo[] Snapshot =
    {
        new(10, 1, "garage61"), new(11, 10, "garage61-helper"), // child process
        new(20, 1, "SimHubWPF"),
        new(30, 1, "iRacingSim64DX11"),
        new(40, 1, "explorer"),
    };

    private void Set(int pid, double cpuSeconds, long mb) => _procs[pid] = new ProcUsage(TimeSpan.FromSeconds(cpuSeconds), mb * 1024 * 1024);

    [Fact]
    public void MeasuresCpuOfAppsWithTheirChildProcessesLikeTaskManager()
    {
        var meter = NewMeter();
        var apps = new[] { App("garage61", "garage61"), App("simhub", "SimHubWPF") };
        var sims = new[] { App("iracing", "iRacingSim64DX11") };
        Set(10, 1, 100); Set(11, 1, 50); Set(20, 5, 300); Set(30, 100, 4000); Set(40, 9, 80);

        var first = meter.Measure(apps, sims, Snapshot);
        Assert.False(first.Ready);
        Assert.Equal(450, first.AppsMemoryBytes / 1024 / 1024);

        _now += TimeSpan.FromSeconds(2);
        // In 2 s on 4 cores (8 s of CPU in all): garage61 + helper used 0.4 s, SimHub 0.8 s, iRacing 4 s.
        Set(10, 1.2, 110); Set(11, 1.2, 50); Set(20, 5.8, 300); Set(30, 104, 4100); Set(40, 12, 80);
        var r = meter.Measure(apps, sims, Snapshot);

        Assert.True(r.Ready);
        Assert.Equal("simhub", r.Apps[0].Key); // busiest first
        Assert.Equal(10, r.Apps[0].CpuPercent, 3);
        var g61 = r.Apps.Single(a => a.Key == "garage61");
        Assert.Equal(5, g61.CpuPercent, 3);
        Assert.Equal(2, g61.Processes);
        Assert.Equal(15, r.AppsCpuPercent, 3);
        Assert.Equal(460, r.AppsMemoryBytes / 1024 / 1024);
        Assert.Equal(50, r.Sims.Single().CpuPercent, 3);
    }

    [Fact]
    public void ClosedAppsAndUnreadableProcessesAreLeftOut()
    {
        var meter = NewMeter();
        Set(20, 1, 300); // garage61 (pid 10) can't be read, e.g. protected process
        var r = meter.Measure(new[] { App("garage61", "garage61"), App("simhub", "SimHubWPF"), App("crewchief", "CrewChiefV4") },
            Array.Empty<AppCandidate>(), Snapshot);
        Assert.Equal(new[] { "simhub" }, r.Apps.Select(a => a.Key));
    }

    [Fact]
    public void ResetStartsOverAndANewProcessCountsFromItsFirstMeasurement()
    {
        var meter = NewMeter();
        var apps = new[] { App("simhub", "SimHubWPF") };
        Set(20, 1, 300);
        meter.Measure(apps, Array.Empty<AppCandidate>(), Snapshot);
        meter.Reset();
        _now += TimeSpan.FromMinutes(10);
        Set(20, 400, 300);
        Assert.False(meter.Measure(apps, Array.Empty<AppCandidate>(), Snapshot).Ready);

        _now += TimeSpan.FromSeconds(2);
        Set(20, 400, 300);
        Set(10, 50, 100); // garage61 just opened: its earlier CPU time is not this interval's
        var r = meter.Measure(new[] { App("simhub", "SimHubWPF"), App("garage61", "garage61") }, Array.Empty<AppCandidate>(), Snapshot);
        Assert.Equal(0, r.AppsCpuPercent, 3);
    }

    [Fact]
    public void AProcessCountsOnceEvenIfTwoEntriesMatchIt()
    {
        var meter = NewMeter();
        Set(30, 1, 4000);
        var r = meter.Measure(new[] { App("iracing-ui", "iRacingSim64DX11") }, new[] { App("iracing", "iRacingSim64DX11") }, Snapshot);
        Assert.Empty(r.Apps);
        Assert.Single(r.Sims);
    }

    [Fact]
    public void OneListedLastKeepsOnlyItsOwnChildProcesses()
    {
        var meter = NewMeter();
        var snapshot = new ProcInfo[]
        {
            new(5, 1, "ONE"), new(6, 5, "msedgewebview2"), new(7, 6, "msedgewebview2"),
            new(20, 5, "SimHubWPF"), // started by ONE, so a child of it
        };
        Set(5, 1, 60); Set(6, 1, 90); Set(7, 1, 70); Set(20, 1, 300);
        var r = meter.Measure(new[] { App("simhub", "SimHubWPF"), App("one", "ONE") }, Array.Empty<AppCandidate>(), snapshot);
        var one = r.Apps.Single(a => a.Key == "one");
        Assert.Equal(3, one.Processes);
        Assert.Equal(220, one.MemoryBytes / 1024 / 1024);
        Assert.Equal(300, r.Apps.Single(a => a.Key == "simhub").MemoryBytes / 1024 / 1024);
    }

    [Theory]
    [InlineData(0.04, "0.0 %")]
    [InlineData(4.25, "4.3 %")]
    [InlineData(12.6, "13 %")]
    public void FormatsCpu(double value, string text) => Assert.Equal(text, UsageMeter.FormatCpu(value));

    [Theory]
    [InlineData(300L * 1024 * 1024, "300 MB")]
    [InlineData(1536L * 1024 * 1024, "1.5 GB")]
    public void FormatsMemory(long value, string text) => Assert.Equal(text, UsageMeter.FormatMemory(value));
}
