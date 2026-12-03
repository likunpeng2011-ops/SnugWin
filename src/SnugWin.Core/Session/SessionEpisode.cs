namespace SnugWin.Core.Session;

public enum EpisodeChange
{
    Began,
    Resumed,
    Interrupted,
    Ended
}

public sealed class SessionEpisode
{
    public static readonly TimeSpan ReconnectWindow = TimeSpan.FromSeconds(15);

    private enum Phase
    {
        Idle,
        Live,
        Interrupted
    }

    private Phase _phase = Phase.Idle;
    private DateTimeOffset _interruptedSince;

    public bool IsActive => _phase != Phase.Idle;

    public EpisodeChange Connected(DateTimeOffset now)
    {
        if (Advance(now) == EpisodeChange.Ended)
            return Began();

        if (_phase == Phase.Idle)
            return Began();

        _phase = Phase.Live;
        return EpisodeChange.Resumed;
    }

    public EpisodeChange? Disconnected(DateTimeOffset now)
    {
        if (_phase != Phase.Live) return null;
        _phase = Phase.Interrupted;
        _interruptedSince = now;
        return EpisodeChange.Interrupted;
    }

    public EpisodeChange? Advance(DateTimeOffset now)
    {
        if (_phase != Phase.Interrupted) return null;
        if (now - _interruptedSince <= ReconnectWindow) return null;

        _phase = Phase.Idle;
        return EpisodeChange.Ended;
    }

    private EpisodeChange Began()
    {
        _phase = Phase.Live;
        return EpisodeChange.Began;
    }
}
