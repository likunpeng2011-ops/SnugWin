using SnugWin.Core.Touch;
using Xunit;

namespace SnugWin.Core.Tests.Touch;

public sealed class CrossDeskTouchNormalizerTests
{
    [Fact]
    public void AbsoluteMouse_MoveOnlySlide_SynthesizesPressDragAndTimeoutRelease()
    {
        var norm = new CrossDeskTouchNormalizer();

        // 首次大跳动后停顿 -> 识别为绝对鼠标 Finger 模式
        norm.Normalize(new PointerEvent(PointerKind.Move, new PointD(100, 100), 1.0));
        norm.Normalize(new PointerEvent(PointerKind.Move, new PointD(260, 400), 1.4));
        Assert.Equal(CrossDeskTouchNormalizer.FeedKind.Finger, norm.Feed);

        // 连续滑动：仅 Move，不带 LeftDown
        var (in1, pass1) = norm.Normalize(new PointerEvent(PointerKind.Move, new PointD(260, 340), 1.43));
        Assert.False(pass1);
        Assert.Equal(2, in1.Count);
        Assert.Equal(TouchInputKind.Press, in1[0].Kind);
        Assert.Equal(TouchInputKind.Drag, in1[1].Kind);

        // 停手 >= 0.3s 后 Tick 补发 Release
        var tick = norm.Tick(1.80);
        var rel = Assert.Single(tick);
        Assert.Equal(TouchInputKind.Release, rel.Kind);
    }

    [Fact]
    public void RelativeMouse_SamePlaceVotes_StaysCursorAndPassesThrough()
    {
        var norm = new CrossDeskTouchNormalizer();
        var p = new PointD(300, 300);

        norm.Normalize(new PointerEvent(PointerKind.Move, p, 1.0));
        norm.Normalize(new PointerEvent(PointerKind.Move, p, 1.3));
        norm.Normalize(new PointerEvent(PointerKind.Move, p, 1.6));
        var (_, pass) = norm.Normalize(new PointerEvent(PointerKind.Move, p, 1.9));

        Assert.Equal(CrossDeskTouchNormalizer.FeedKind.Cursor, norm.Feed);
        Assert.True(pass);
    }

    [Fact]
    public void DelayedLeftDownWithDpiJitter_RecognizesFingerPressAndMonotonicRelease()
    {
        var norm = new CrossDeskTouchNormalizer();

        norm.Normalize(new PointerEvent(PointerKind.Move, new PointD(200, 300), 1.00));
        // 80ms 延迟 + 2px DPI 舍入抖动
        var (downInputs, passDown) = norm.Normalize(new PointerEvent(PointerKind.LeftDown, new PointD(202, 301), 1.08));
        Assert.False(passDown);
        var press = Assert.Single(downInputs);
        Assert.Equal(TouchInputKind.Press, press.Kind);

        var (dragInputs, passDrag) = norm.Normalize(new PointerEvent(PointerKind.LeftDrag, new PointD(210, 301), 1.15));
        Assert.False(passDrag);
        var drag = Assert.Single(dragInputs);
        Assert.Equal(TouchInputKind.Drag, drag.Kind);

        var (upInputs, passUp) = norm.Normalize(new PointerEvent(PointerKind.LeftUp, new PointD(210, 301), 1.25));
        Assert.False(passUp);
        var rel = Assert.Single(upInputs);
        Assert.Equal(TouchInputKind.Release, rel.Kind);
        Assert.True(rel.TimeSeconds >= drag.TimeSeconds);
    }
}
