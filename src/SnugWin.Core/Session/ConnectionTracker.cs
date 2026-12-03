using SnugWin.Core.Abstractions;

namespace SnugWin.Core.Session;

public sealed class ConnectionTracker(ISnugLogger? logger = null)
{
    public static readonly TimeSpan DisconnectDebounce = TimeSpan.FromSeconds(1.5);
    public static readonly TimeSpan QuietWindow = TimeSpan.FromSeconds(5);

    public bool IsConnected { get; private set; }
    public IReadOnlyList<string> Controllers { get; private set; } = [];

    private DateTimeOffset? _lastPresentAt;
    private DateTimeOffset? _quietUntil;

    public void NoteSelfInducedChange(DateTimeOffset now)
    {
        var until = now + QuietWindow;
        if (_quietUntil is null || until > _quietUntil.Value)
            _quietUntil = until;
    }

    public ConnectionEvent? Update(UUSignals signals, DateTimeOffset now)
    {
        var names = signals.Controllers.Names;
        if (signals.IsPresent)
            _lastPresentAt = now;

        if (!IsConnected)
        {
            if (!signals.IsPresent) return null;
            IsConnected = true;
            Controllers = names;
            logger?.Info($"检测到 CrossDesk 连入（{signals}）");
            return new ConnectionEvent.Connected(Controllers);
        }

        if (signals.IsPresent)
        {
            if (names.Count == 0 || new HashSet<string>(names).SetEquals(Controllers))
                return null;

            Controllers = names;
            logger?.Info($"控制端变为 {string.Join("、", names)}（{signals}）");
            return new ConnectionEvent.ControllersChanged(names);
        }

        if (_lastPresentAt is null ||
            now - _lastPresentAt.Value <= DisconnectDebounce ||
            !QuietPassed(now))
        {
            return null;
        }

        logger?.Info($"检测到 CrossDesk 断开（{signals}）");
        IsConnected = false;
        Controllers = [];
        return new ConnectionEvent.Disconnected();
    }

    private bool QuietPassed(DateTimeOffset now) =>
        _quietUntil is null || now > _quietUntil.Value;
}
