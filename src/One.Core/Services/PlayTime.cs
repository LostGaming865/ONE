using System.Globalization;
using System.Text.Json;
using One.Core.Models;

namespace One.Core.Services;

/// <summary>What ONE knows about the time spent in one sim.</summary>
public sealed class PlayRecord
{
    /// <summary>All play time, in seconds.</summary>
    public double Seconds { get; set; }
    public int Sessions { get; set; }
    public DateTimeOffset? FirstPlayed { get; set; }
    public DateTimeOffset? LastPlayed { get; set; }
    /// <summary>Seconds per local day ("yyyy-MM-dd"), for "last two weeks".</summary>
    public Dictionary<string, double> Days { get; set; } = new(StringComparer.Ordinal);
}

public sealed class PlayTimeData
{
    public Dictionary<string, PlayRecord> Sims { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Play time of one sim, ready to show.</summary>
/// <param name="Session">Play time of the running session up to <paramref name="SessionCheckpoint"/> (sleep not counted).</param>
public sealed record PlayStats(
    TimeSpan Total, TimeSpan LastTwoWeeks, int Sessions, DateTimeOffset? LastPlayed, DateTimeOffset? PlayingSince,
    TimeSpan Session = default, DateTimeOffset? SessionCheckpoint = null);

/// <summary>
/// Counts how long each sim runs, like Steam's play time. Time is added in small steps on every
/// poll of the process list, so a crash or power cut loses at most the last minute. A gap longer
/// than <see cref="MaxGap"/> between two steps (sleep, hibernation) is not counted.
/// </summary>
public sealed class PlayTimeTracker
{
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(1);

    private readonly string _path;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _gate = new();
    /// <summary>A running session: when it started, the last step, and the play time counted so far.</summary>
    private sealed class Session
    {
        public required DateTimeOffset Since { get; init; }
        public required DateTimeOffset Checkpoint { get; set; }
        public TimeSpan Counted { get; set; }
    }

    private readonly Dictionary<string, Session> _active = new(StringComparer.OrdinalIgnoreCase);
    private PlayTimeData _data;
    private DateTimeOffset _lastSave;

    public PlayTimeTracker(string? path = null, Func<DateTimeOffset>? clock = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ONE", "playtime.json");
        _now = clock ?? (() => DateTimeOffset.Now);
        _data = Load(_path);
        _lastSave = _now();
    }

    /// <summary>Raised when an error happens while saving (the app logs it).</summary>
    public event Action<Exception>? Error;

    public void Started(string simId)
    {
        lock (_gate)
        {
            if (_active.ContainsKey(simId)) return;
            var now = _now();
            _active[simId] = new Session { Since = now, Checkpoint = now };
            var r = RecordFor(simId);
            r.Sessions++;
            r.FirstPlayed ??= now;
            r.LastPlayed = now;
            SaveLocked(now);
        }
    }

    /// <summary>
    /// Ends a session. Returns its play time (the same time the statistics count, so time the PC
    /// was asleep is left out), or null when no session was open.
    /// </summary>
    public TimeSpan? Stopped(string simId)
    {
        lock (_gate)
        {
            if (!_active.TryGetValue(simId, out var active)) return null;
            var now = _now();
            Account(simId, now);
            _active.Remove(simId);
            SaveLocked(now);
            return active.Counted;
        }
    }

    /// <summary>Adds the time since the last step to every running sim. Returns true when it saved.</summary>
    public bool Tick()
    {
        lock (_gate)
        {
            if (_active.Count == 0) return false;
            var now = _now();
            foreach (var id in _active.Keys.ToList()) Account(id, now);
            if (now - _lastSave < SaveEvery) return false;
            SaveLocked(now);
            return true;
        }
    }

    /// <summary>Ends every running session, e.g. when ONE quits.</summary>
    public void StopAll()
    {
        lock (_gate)
        {
            if (_active.Count == 0) return;
            var now = _now();
            foreach (var id in _active.Keys.ToList()) Account(id, now);
            _active.Clear();
            SaveLocked(now);
        }
    }

    public PlayStats StatsFor(string simId)
    {
        lock (_gate)
        {
            var running = _active.TryGetValue(simId, out var active);
            var since = running ? active!.Since : (DateTimeOffset?)null;
            var session = running ? active!.Counted : TimeSpan.Zero;
            var checkpoint = running ? active!.Checkpoint : (DateTimeOffset?)null;
            if (!_data.Sims.TryGetValue(simId, out var r))
                return new PlayStats(TimeSpan.Zero, TimeSpan.Zero, 0, null, since, session, checkpoint);
            var from = _now().Date.AddDays(-13); // today and the 13 days before it
            double recent = 0;
            foreach (var (day, seconds) in r.Days)
            {
                if (DateTime.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    && d >= from) recent += seconds;
            }
            return new PlayStats(TimeSpan.FromSeconds(r.Seconds), TimeSpan.FromSeconds(recent), r.Sessions, r.LastPlayed, since,
                session, checkpoint);
        }
    }

    private void Account(string simId, DateTimeOffset now)
    {
        var session = _active[simId];
        var gap = now - session.Checkpoint;
        session.Checkpoint = now;
        if (gap <= TimeSpan.Zero || gap > MaxGap) return;
        session.Counted += gap;
        var r = RecordFor(simId);
        r.Seconds += gap.TotalSeconds;
        var day = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        r.Days[day] = r.Days.GetValueOrDefault(day) + gap.TotalSeconds;
        r.LastPlayed = now;
    }

    private PlayRecord RecordFor(string simId)
    {
        if (!_data.Sims.TryGetValue(simId, out var r)) _data.Sims[simId] = r = new PlayRecord();
        return r;
    }

    private void SaveLocked(DateTimeOffset now)
    {
        _lastSave = now;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_data, Catalog.JsonOptions));
            File.Move(tmp, _path, overwrite: true);
        }
        catch (Exception e)
        {
            Error?.Invoke(e);
        }
    }

    private static PlayTimeData Load(string path)
    {
        if (!File.Exists(path)) return new PlayTimeData();
        try
        {
            var data = JsonSerializer.Deserialize<PlayTimeData>(File.ReadAllText(path), Catalog.JsonOptions) ?? new PlayTimeData();
            data.Sims = new Dictionary<string, PlayRecord>(data.Sims, StringComparer.OrdinalIgnoreCase);
            return data;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            // Never lose the hours for good: keep the broken file next to the new one.
            try { File.Copy(path, path + ".broken", overwrite: true); } catch (IOException) { }
            return new PlayTimeData();
        }
    }
}
