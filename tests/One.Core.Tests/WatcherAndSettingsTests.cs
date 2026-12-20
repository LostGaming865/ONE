using One.Core.Models;
using One.Core.Services;

namespace One.Core.Tests;

public class WatcherAndSettingsTests
{
    [Fact]
    public void WatcherReportsStartAndStopOnce()
    {
        var host = new FakeHost();
        using var w = new SimWatcher(host);
        w.SetSims(new[] { new WatchedSim("ac", "Assetto Corsa", new[] { "acs.exe", "acs_x86" }) });
        var log = new List<string>();
        w.SimStarted += s => log.Add("start " + s.Id);
        w.SimStopped += s => log.Add("stop " + s.Id);

        w.Poll();
        var pid = host.Add("acs");
        w.Poll();
        w.Poll();
        host.Kill(pid);
        w.Poll();

        Assert.Equal(new[] { "start ac", "stop ac" }, log);
    }

    [Fact]
    public void AFailingListenerDoesNotStopTheWatcher()
    {
        // Poll runs on a timer thread: an exception escaping it would end the whole app.
        var host = new FakeHost();
        using var w = new SimWatcher(host);
        w.SetSims(new[] { new WatchedSim("ac", "Assetto Corsa", new[] { "acs" }) });
        var errors = new List<Exception>();
        var log = new List<string>();
        w.Error += errors.Add;
        w.Polled += _ => throw new InvalidOperationException("listener broke");
        w.Polled += _ => log.Add("polled");
        w.SimStarted += _ => throw new InvalidOperationException("start listener broke");
        w.SimStarted += s => log.Add("start " + s.Id);

        host.Add("acs");
        w.Poll();
        w.Poll();

        Assert.Equal(new[] { "polled", "start ac", "polled" }, log);
        Assert.Equal(3, errors.Count);
    }

    [Fact]
    public void ProcessListErrorsAreReported()
    {
        var host = new FakeHost { FailSnapshot = true };
        using var w = new SimWatcher(host);
        var errors = new List<Exception>();
        w.Error += errors.Add;
        w.Poll();
        Assert.Single(errors);
    }

    [Fact]
    public void DelayIsKeptInARange()
    {
        Assert.Equal(600, new AppEntry { DelaySeconds = 100_000 }.DelaySeconds);
        Assert.Equal(0, new AppEntry { DelaySeconds = -5 }.DelaySeconds);
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var store = new SettingsStore(path);
            var s = new Settings { StartWithWindows = false };
            s.ProfileFor("iRacing").Add(new AppEntry { Name = "Garage 61", ExePath = @"C:\g\Garage61.exe", DelaySeconds = 5 });
            store.Save(s);

            var loaded = store.Load();
            Assert.False(loaded.StartWithWindows);
            var e = Assert.Single(loaded.ProfileFor("iracing"));
            Assert.Equal(5, e.DelaySeconds);
            Assert.Equal("Garage61", Assert.Single(e.EffectiveProcessNames));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void BrokenSettingsFileStartsFresh()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        File.WriteAllText(path, "{ not json");
        try
        {
            var loaded = new SettingsStore(path).Load();
            Assert.Empty(loaded.Profiles);
            Assert.True(File.Exists(path + ".broken"));
        }
        finally { File.Delete(path); File.Delete(path + ".broken"); }
    }
}
