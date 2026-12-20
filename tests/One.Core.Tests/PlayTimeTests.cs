using One.Core.Services;
using Xunit;

namespace One.Core.Tests;

public class PlayTimeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "one-playtime-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = new(2026, 12, 18, 20, 0, 0, TimeSpan.FromHours(1));

    private string FilePath => Path.Combine(_dir, "playtime.json");
    private PlayTimeTracker NewTracker() => new(FilePath, () => _now);

    /// <summary>Moves the clock in poll-sized steps, like the 2 s process poll does.</summary>
    private void Play(PlayTimeTracker t, TimeSpan length)
    {
        var end = _now + length;
        while (_now < end)
        {
            _now += TimeSpan.FromSeconds(2);
            t.Tick();
        }
    }

    [Fact]
    public void CountsASessionAndKeepsItAfterARestart()
    {
        var t = NewTracker();
        t.Started("iracing");
        Play(t, TimeSpan.FromMinutes(90));
        Assert.Equal(TimeSpan.FromMinutes(90), t.Stopped("iracing"));

        var again = NewTracker().StatsFor("IRACING");
        Assert.Equal(90, again.Total.TotalMinutes, 3);
        Assert.Equal(1, again.Sessions);
        Assert.Equal(_now, again.LastPlayed);
        Assert.Null(again.PlayingSince);
    }

    [Fact]
    public void SavesWhilePlayingSoACrashLosesAtMostAMinute()
    {
        var t = NewTracker();
        t.Started("acc");
        Play(t, TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(30));
        // No Stopped: ONE was killed. The file still has the first 10 minutes.
        var after = NewTracker().StatsFor("acc");
        Assert.InRange(after.Total.TotalMinutes, 9.5, 10.5);
    }

    [Fact]
    public void DoesNotCountTimeThePcWasAsleep()
    {
        var t = NewTracker();
        t.Started("ac");
        Play(t, TimeSpan.FromMinutes(5));
        _now += TimeSpan.FromHours(8); // sleep
        t.Tick();
        Play(t, TimeSpan.FromMinutes(5));
        Assert.Equal(10, t.StatsFor("ac").Session.TotalMinutes, 3); // "Playing now" while it runs
        var duration = t.Stopped("ac");
        Assert.Equal(TimeSpan.FromMinutes(10), duration);            // the log says the same
        Assert.Equal(10, t.StatsFor("ac").Total.TotalMinutes, 3);
    }

    [Fact]
    public void LastTwoWeeksOnlyHoldsRecentDays()
    {
        var t = NewTracker();
        t.Started("lmu");
        Play(t, TimeSpan.FromHours(2));
        t.Stopped("lmu");
        _now += TimeSpan.FromDays(20);
        t.Started("lmu");
        Play(t, TimeSpan.FromHours(1));

        var s = t.StatsFor("lmu");
        Assert.Equal(3, s.Total.TotalHours, 3);
        Assert.Equal(1, s.LastTwoWeeks.TotalHours, 3);
        Assert.Equal(2, s.Sessions);
        Assert.NotNull(s.PlayingSince);
    }

    [Fact]
    public void StartingTwiceIsOneSessionAndStopAllEndsEverything()
    {
        var t = NewTracker();
        t.Started("ams2");
        t.Started("ams2");
        t.Started("acevo");
        Play(t, TimeSpan.FromMinutes(1));
        t.StopAll();
        Assert.Null(t.Stopped("ams2"));
        Assert.Equal(1, t.StatsFor("ams2").Sessions);
        Assert.Equal(1, NewTracker().StatsFor("acevo").Total.TotalMinutes, 3);
    }

    [Fact]
    public void ABrokenFileIsKeptAndDoesNotStopTracking()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ not json");
        var t = NewTracker();
        Assert.Equal(TimeSpan.Zero, t.StatsFor("iracing").Total);
        Assert.True(File.Exists(FilePath + ".broken"));
        t.Started("iracing");
        Assert.Equal(1, NewTracker().StatsFor("iracing").Sessions);
    }

    [Fact]
    public void UnknownSimHasNoTime()
    {
        var s = NewTracker().StatsFor("nothing");
        Assert.Equal(TimeSpan.Zero, s.Total);
        Assert.Null(s.LastPlayed);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }
}
