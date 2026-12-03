using SnugWin.Core.Abstractions;

namespace SnugWin.Core.Session;

public abstract record SessionTransition
{
    public sealed record Began(IReadOnlyList<string> Controllers) : SessionTransition;
    public sealed record Resumed(IReadOnlyList<string> Controllers) : SessionTransition;
    public sealed record ControllersChanged(IReadOnlyList<string> Controllers) : SessionTransition;
    public sealed record Interrupted : SessionTransition;
    public sealed record Ended : SessionTransition;
}

public sealed class RemoteSession(ISnugLogger? logger = null)
{
    private readonly ConnectionTracker _tracker = new(logger);
    private readonly SessionEpisode _episode = new();
    private List<string> _group = [];
    private readonly Dictionary<string, DateTimeOffset> _departed = new();

    public bool IsConnected => _tracker.IsConnected;
    public IReadOnlyList<string> Controllers => _tracker.Controllers;
    public bool InEpisode => _episode.IsActive;
    public DateTimeOffset? EpisodeBeganAt { get; private set; }

    public IReadOnlyList<string> EpisodeControllers(DateTimeOffset now)
    {
        var lingering = _departed
            .Where(kv => now - kv.Value <= SessionEpisode.ReconnectWindow)
            .Select(kv => kv.Key)
            .OrderBy(k => k, StringComparer.Ordinal);
        return _group.Concat(lingering).ToList();
    }

    public IReadOnlyList<SessionTransition> Update(UUSignals signals, DateTimeOffset now)
    {
        var transitions = new List<SessionTransition>();

        if (_episode.Advance(now) == EpisodeChange.Ended)
        {
            transitions.Add(new SessionTransition.Ended());
            _group.Clear();
            _departed.Clear();
            EpisodeBeganAt = null;
        }

        switch (_tracker.Update(signals, now))
        {
            case ConnectionEvent.Connected connected:
                if (_episode.Connected(now) == EpisodeChange.Began)
                {
                    EpisodeBeganAt = now;
                    _group = [.. connected.Controllers];
                    _departed.Clear();
                    transitions.Add(new SessionTransition.Began(connected.Controllers));
                }
                else
                {
                    if (connected.Controllers.Count > 0)
                        Regroup(connected.Controllers, now);
                    transitions.Add(new SessionTransition.Resumed(connected.Controllers));
                }
                break;

            case ConnectionEvent.ControllersChanged changed:
                Regroup(changed.Controllers, now);
                transitions.Add(new SessionTransition.ControllersChanged(changed.Controllers));
                break;

            case ConnectionEvent.Disconnected:
                if (_episode.Disconnected(now) == EpisodeChange.Interrupted)
                    transitions.Add(new SessionTransition.Interrupted());
                break;
        }

        return transitions;
    }

    public void NoteSelfInducedChange(DateTimeOffset now) => _tracker.NoteSelfInducedChange(now);

    private void Regroup(IReadOnlyList<string> names, DateTimeOffset now)
    {
        foreach (var old in _group)
        {
            if (!names.Contains(old))
                _departed[old] = now;
        }
        foreach (var current in names)
        {
            _departed.Remove(current);
        }
        _group = [.. names];
    }
}
