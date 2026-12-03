namespace SnugWin.Core.Touch;

public enum PointerKind
{
    Move,
    LeftDown,
    LeftDrag,
    LeftUp
}

public readonly record struct PointerEvent(PointerKind Kind, PointD Location, double TimeSeconds);

/// <summary>
/// 将 CrossDesk「绝对鼠标」注入的鼠标事件整理为标准手指 TouchInput：
/// - 移动+左键按下(&lt;=20ms)：点击或长按（客户端已等 0.35s）
/// - 仅 Move（无按键）：合成单指滑动，停顿 >=0.3s 或跨跳落点自动补 Release
/// - 连续同点起手识别为「相对鼠标」时不合成滑动，原样放行
/// </summary>
public sealed class CrossDeskTouchNormalizer
{
    public enum FeedKind
    {
        Unknown,
        Finger,
        Cursor
    }

    public const double ClientHoldDelay = 0.35;
    public const double TouchMoveLead = 0.02;
    public const double ClickMoveLead = 0.15;
    public const double ClickJitter = 4.0;
    public const double SlideEnd = 0.30;
    public const double LandingGap = 0.15;
    public const double LandingJump = 80.0;
    public const double PauseGap = 0.06;
    public const double GestureGap = 0.25;
    public const double VoteWindow = 10.0;
    public const double SamePlace = 0.5;
    public const int CursorVotesRequired = 3;

    public FeedKind Feed { get; private set; } = FeedKind.Unknown;

    private int _cursorRun;
    private bool _hasFingerPress;
    private bool _hasVirtualPress;
    private double _holdTimeBoost;
    private PointerEvent? _slide;
    private PointerEvent? _paused;
    private PointerEvent? _candidate;
    private PointerEvent? _last;

    public IReadOnlyList<TouchInput> Tick(double now)
    {
        var inputs = new List<TouchInput>();
        if (_paused is { } p && now >= p.TimeSeconds + TouchMoveLead)
        {
            _paused = null;
            _slide = p;
            inputs.Add(new TouchInput(TouchInputKind.Drag, p.Location, p.TimeSeconds));
        }

        if (_slide is { } s && now >= s.TimeSeconds + SlideEnd)
        {
            _slide = null;
            inputs.Add(new TouchInput(TouchInputKind.Release, s.Location, s.TimeSeconds));
        }
        return inputs;
    }

    public (IReadOnlyList<TouchInput> Inputs, bool PassOriginal) Normalize(PointerEvent ev)
    {
        var inputs = SettlePaused(ev);
        Vote(ev);

        switch (ev.Kind)
        {
            case PointerKind.Move:
                var moveRes = OnMove(ev, inputs);
                _last = ev;
                return moveRes;

            case PointerKind.LeftDown:
                if (_slide is { } s)
                {
                    inputs.Add(new TouchInput(TouchInputKind.Release, s.Location, ev.TimeSeconds));
                    _slide = null;
                }
                _candidate = null;
                _holdTimeBoost = 0;

                if (_last is { Kind: PointerKind.Move } l &&
                    l.Location.DistanceTo(ev.Location) <= ClickJitter &&
                    ev.TimeSeconds - l.TimeSeconds <= ClickMoveLead)
                {
                    _hasFingerPress = true;
                    _hasVirtualPress = false;
                    // CrossDesk 客户端长按会先等 0.35s 再发 leftDown，此处保留真实按下时间，TouchTranslator 0.5s 判定自然衔接
                    inputs.Add(new TouchInput(TouchInputKind.Press, ev.Location, ev.TimeSeconds));
                    _last = ev;
                    return (inputs, false);
                }

                _hasFingerPress = false;
                _hasVirtualPress = true;
                _last = ev;
                return (inputs, true);

            case PointerKind.LeftDrag:
                _last = ev;
                if (!_hasFingerPress) return (inputs, _hasVirtualPress || Feed != FeedKind.Finger);
                // 收到 LeftDrag 说明客户端已确认长按，补足时间差让 TouchTranslator 立即进入 Selecting，并保持后续时间戳单调递增
                _holdTimeBoost = ClientHoldDelay;
                inputs.Add(new TouchInput(TouchInputKind.Drag, ev.Location, ev.TimeSeconds + _holdTimeBoost));
                return (inputs, false);

            case PointerKind.LeftUp:
                _last = ev;
                if (_hasFingerPress)
                {
                    _hasFingerPress = false;
                    double upTime = ev.TimeSeconds + _holdTimeBoost;
                    _holdTimeBoost = 0;
                    inputs.Add(new TouchInput(TouchInputKind.Release, ev.Location, upTime));
                    return (inputs, false);
                }
                _hasVirtualPress = false;
                _holdTimeBoost = 0;
                return (inputs, true);

            default:
                _last = ev;
                return (inputs, true);
        }
    }

    private (IReadOnlyList<TouchInput> Inputs, bool PassOriginal) OnMove(PointerEvent ev, List<TouchInput> before)
    {
        _hasFingerPress = false;
        _hasVirtualPress = false;

        if (Feed != FeedKind.Finger)
        {
            _slide = null;
            _candidate = null;
            return (before, true);
        }

        if (_slide is { } s)
        {
            if (IsLanded(ev, s))
            {
                before.Add(new TouchInput(TouchInputKind.Release, s.Location, ev.TimeSeconds));
                _slide = null;
                _candidate = ev;
                return (before, false);
            }

            if (ev.TimeSeconds - s.TimeSeconds >= PauseGap)
            {
                _paused = ev;
                before.Add(new TouchInput(TouchInputKind.Drag, s.Location, ev.TimeSeconds));
                return (before, false);
            }

            _slide = ev;
            before.Add(new TouchInput(TouchInputKind.Drag, ev.Location, ev.TimeSeconds));
            return (before, false);
        }

        if (_candidate is { } c && ev.TimeSeconds - c.TimeSeconds < SlideEnd && !IsLanded(ev, c))
        {
            _candidate = null;
            _slide = ev;
            before.Add(new TouchInput(TouchInputKind.Press, c.Location, c.TimeSeconds));
            before.Add(new TouchInput(TouchInputKind.Drag, ev.Location, ev.TimeSeconds));
            return (before, false);
        }

        _candidate = ev;
        return (before, false);
    }

    private List<TouchInput> SettlePaused(PointerEvent ev)
    {
        var list = new List<TouchInput>();
        if (_paused is not { } p) return list;
        _paused = null;

        if (ev.Kind == PointerKind.LeftDown &&
            p.Location.DistanceTo(ev.Location) <= ClickJitter &&
            ev.TimeSeconds - p.TimeSeconds <= ClickMoveLead)
        {
            return list;
        }

        _slide = p;
        list.Add(new TouchInput(TouchInputKind.Drag, p.Location, p.TimeSeconds));
        return list;
    }

    private void Vote(PointerEvent ev)
    {
        if (ev.Kind != PointerKind.Move || _hasFingerPress || _slide is not null || _last is not { } l)
            return;

        double gap = ev.TimeSeconds - l.TimeSeconds;
        if (gap < GestureGap || gap > VoteWindow) return;

        double d = l.Location.DistanceTo(ev.Location);
        if (d <= SamePlace)
        {
            _cursorRun++;
            if (_cursorRun >= CursorVotesRequired) Feed = FeedKind.Cursor;
        }
        else
        {
            _cursorRun = 0;
            if (d >= LandingJump) Feed = FeedKind.Finger;
        }
    }

    private static bool IsLanded(PointerEvent ev, PointerEvent prev) =>
        ev.TimeSeconds - prev.TimeSeconds >= LandingGap &&
        ev.Location.DistanceTo(prev.Location) >= LandingJump;
}
