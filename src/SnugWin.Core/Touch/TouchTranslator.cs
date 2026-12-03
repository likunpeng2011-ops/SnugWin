namespace SnugWin.Core.Touch;

public readonly record struct TouchRegion(RectD Frame, double Scale);

public enum TouchInputKind
{
    Press,
    Drag,
    Release
}

public readonly record struct TouchInput(TouchInputKind Kind, PointD Location, double TimeSeconds);

public abstract record TouchCommand
{
    public sealed record ReplayPress : TouchCommand;
    public sealed record ReplayCurrent : TouchCommand;
    public sealed record RightClick(PointD Location) : TouchCommand;
    public sealed record Scroll(ScrollStep Step) : TouchCommand;
}

public sealed record TouchResponse(bool PassOriginal, IReadOnlyList<TouchCommand> Commands)
{
    public static readonly TouchResponse Pass = new(true, []);
    public static TouchResponse Swallow(params TouchCommand[] commands) => new(false, commands);
}

/// <summary>
/// 手势翻译纯状态机：将远程转发的单指左键操作翻译为手机习惯（滚动、惯性、长按拖选、长按右键）。
/// </summary>
public sealed class TouchTranslator
{
    public const double Slop = 10.0;
    public const double HoldDuration = 0.5;
    internal const double FlingWindow = 0.1;
    internal const double MinFlingSpan = 0.04;
    public const double MaxFlingSpeed = 4000.0;

    private enum Phase
    {
        Idle,
        Pending,
        Scrolling,
        Selecting
    }

    private Phase _phase = Phase.Idle;
    private double _pendingSince;
    private PointD _origin = PointD.Zero;
    private PointD _last = PointD.Zero;
    private readonly List<(double Time, PointD Point)> _samples = [];
    private ScrollWheelAccumulator _wheel;
    private ScrollMomentum? _momentum;
    private double _scale = 1.0;
    private bool _pressStoppedCoast;

    public bool IsCoasting => _momentum.HasValue;

    public TouchResponse Handle(TouchInput input, TouchRegion? region) =>
        input.Kind switch
        {
            TouchInputKind.Press => OnPress(input, region),
            TouchInputKind.Drag => OnDrag(input),
            TouchInputKind.Release => OnRelease(input),
            _ => TouchResponse.Pass
        };

    public ScrollStep? MomentumFrame()
    {
        if (_momentum is not { } m) return null;
        var frame = m.Next();
        if (frame is null)
        {
            _momentum = null;
            return _wheel.Step(0, 0, ScrollPhase.None, MomentumPhase.End, _origin);
        }

        _momentum = m;
        return _wheel.Step(frame.Value.Dx, frame.Value.Dy, ScrollPhase.None, frame.Value.Phase, _origin);
    }

    private TouchResponse OnPress(TouchInput input, TouchRegion? region)
    {
        var stop = StopMomentum();
        if (region is null || !region.Value.Frame.Contains(input.Location))
        {
            _phase = Phase.Idle;
            return new TouchResponse(true, stop);
        }

        _pressStoppedCoast = stop.Count > 0;
        _scale = region.Value.Scale;
        _origin = input.Location;
        _last = input.Location;
        _samples.Clear();
        _samples.Add((input.TimeSeconds, input.Location));
        _phase = Phase.Pending;
        _pendingSince = input.TimeSeconds;
        return new TouchResponse(false, stop);
    }

    private TouchResponse OnDrag(TouchInput input)
    {
        switch (_phase)
        {
            case Phase.Idle:
                return TouchResponse.Pass;

            case Phase.Pending:
                if (input.TimeSeconds - _pendingSince >= HoldDuration)
                {
                    _phase = Phase.Selecting;
                    return TouchResponse.Swallow(new TouchCommand.ReplayPress(), new TouchCommand.ReplayCurrent());
                }

                if (_origin.DistanceTo(input.Location) < Slop * _scale)
                {
                    return TouchResponse.Swallow();
                }

                _phase = Phase.Scrolling;
                var firstStep = AdvanceScroll(input, ScrollPhase.Began);
                return TouchResponse.Swallow(new TouchCommand.Scroll(firstStep));

            case Phase.Scrolling:
                var step = AdvanceScroll(input, ScrollPhase.Changed);
                return TouchResponse.Swallow(new TouchCommand.Scroll(step));

            case Phase.Selecting:
                return TouchResponse.Pass;

            default:
                return TouchResponse.Pass;
        }
    }

    private TouchResponse OnRelease(TouchInput input)
    {
        switch (_phase)
        {
            case Phase.Idle:
                return TouchResponse.Pass;

            case Phase.Pending:
                _phase = Phase.Idle;
                if (input.TimeSeconds - _pendingSince >= HoldDuration)
                {
                    return TouchResponse.Swallow(new TouchCommand.RightClick(_origin));
                }

                if (_pressStoppedCoast)
                {
                    return TouchResponse.Swallow();
                }

                return TouchResponse.Swallow(new TouchCommand.ReplayPress(), new TouchCommand.ReplayCurrent());

            case Phase.Scrolling:
                _phase = Phase.Idle;
                var endStep = AdvanceScroll(input, ScrollPhase.Ended);
                StartMomentum(input.TimeSeconds);
                return TouchResponse.Swallow(new TouchCommand.Scroll(endStep));

            case Phase.Selecting:
                _phase = Phase.Idle;
                return TouchResponse.Pass;

            default:
                return TouchResponse.Pass;
        }
    }

    private ScrollStep AdvanceScroll(TouchInput input, ScrollPhase phase)
    {
        double dx = input.Location.X - _last.X;
        double dy = input.Location.Y - _last.Y;
        _last = input.Location;
        _samples.Add((input.TimeSeconds, input.Location));

        double cutoff = input.TimeSeconds - FlingWindow * 2.0;
        _samples.RemoveAll(s => s.Time < cutoff);

        return _wheel.Step(dx, dy, phase, MomentumPhase.None, _origin);
    }

    private void StartMomentum(double now)
    {
        if (_samples.Count < 2) return;
        var end = _samples[^1];
        double cutoff = now - FlingWindow;
        var start = _samples.FirstOrDefault(s => s.Time >= cutoff);
        if (start == default) start = _samples[0];

        double dt = end.Time - start.Time;
        if (dt < MinFlingSpan) return;

        double vx = (end.Point.X - start.Point.X) / dt;
        double vy = (end.Point.Y - start.Point.Y) / dt;
        double speed = Math.Sqrt(vx * vx + vy * vy);
        double maxSpeed = MaxFlingSpeed * _scale;
        if (speed > maxSpeed && speed > 0)
        {
            double factor = maxSpeed / speed;
            vx *= factor;
            vy *= factor;
        }

        _momentum = ScrollMomentum.TryCreate(vx, vy, _scale);
    }

    private IReadOnlyList<TouchCommand> StopMomentum()
    {
        if (_momentum is null) return [];
        _momentum = null;
        var step = _wheel.Step(0, 0, ScrollPhase.None, MomentumPhase.End, _origin);
        return [new TouchCommand.Scroll(step)];
    }
}
