using SnugWin.Core.Touch;
using Xunit;

namespace SnugWin.Core.Tests.Touch;

public sealed class TouchTranslatorTests
{
    private static readonly TouchRegion Region = new(new RectD(0, 0, 540, 950), 1.0);

    [Fact]
    public void OutsideRegion_PassesOriginalThrough()
    {
        var t = new TouchTranslator();
        var res = t.Handle(new TouchInput(TouchInputKind.Press, new PointD(600, 100), 1.0), Region);
        Assert.True(res.PassOriginal);
        Assert.Empty(res.Commands);
    }

    [Fact]
    public void QuickTap_ReplaysPressAndRelease()
    {
        var t = new TouchTranslator();
        var p = new PointD(100, 200);
        var r1 = t.Handle(new TouchInput(TouchInputKind.Press, p, 1.0), Region);
        Assert.False(r1.PassOriginal);
        Assert.Empty(r1.Commands);

        var r2 = t.Handle(new TouchInput(TouchInputKind.Release, p, 1.1), Region);
        Assert.False(r2.PassOriginal);
        Assert.Equal(2, r2.Commands.Count);
        Assert.IsType<TouchCommand.ReplayPress>(r2.Commands[0]);
        Assert.IsType<TouchCommand.ReplayCurrent>(r2.Commands[1]);
    }

    [Fact]
    public void LongPressRelease_EmitsRightClick()
    {
        var t = new TouchTranslator();
        var p = new PointD(100, 200);
        t.Handle(new TouchInput(TouchInputKind.Press, p, 1.0), Region);
        var res = t.Handle(new TouchInput(TouchInputKind.Release, p, 1.55), Region);
        Assert.False(res.PassOriginal);
        var rc = Assert.IsType<TouchCommand.RightClick>(Assert.Single(res.Commands));
        Assert.Equal(p, rc.Location);
    }

    [Fact]
    public void LongPressThenDrag_EntersSelectingMode()
    {
        var t = new TouchTranslator();
        var p = new PointD(100, 200);
        t.Handle(new TouchInput(TouchInputKind.Press, p, 1.0), Region);
        var res = t.Handle(new TouchInput(TouchInputKind.Drag, new PointD(130, 200), 1.55), Region);
        Assert.False(res.PassOriginal);
        Assert.Equal(2, res.Commands.Count);
        Assert.IsType<TouchCommand.ReplayPress>(res.Commands[0]);
        Assert.IsType<TouchCommand.ReplayCurrent>(res.Commands[1]);

        var nextDrag = t.Handle(new TouchInput(TouchInputKind.Drag, new PointD(160, 200), 1.6), Region);
        Assert.True(nextDrag.PassOriginal);
    }

    [Fact]
    public void DragPastSlop_ScrollsAndCoasts_AndTapStopsCoastWithoutClick()
    {
        var t = new TouchTranslator();
        t.Handle(new TouchInput(TouchInputKind.Press, new PointD(200, 500), 1.00), Region);
        var r1 = t.Handle(new TouchInput(TouchInputKind.Drag, new PointD(200, 450), 1.03), Region);
        var scroll1 = Assert.IsType<TouchCommand.Scroll>(Assert.Single(r1.Commands));
        Assert.Equal(ScrollPhase.Began, scroll1.Step.Phase);
        Assert.Equal(-50, scroll1.Step.PixelsY);

        var r2 = t.Handle(new TouchInput(TouchInputKind.Drag, new PointD(200, 380), 1.06), Region);
        var scroll2 = Assert.IsType<TouchCommand.Scroll>(Assert.Single(r2.Commands));
        Assert.Equal(ScrollPhase.Changed, scroll2.Step.Phase);

        var r3 = t.Handle(new TouchInput(TouchInputKind.Release, new PointD(200, 380), 1.07), Region);
        var scroll3 = Assert.IsType<TouchCommand.Scroll>(Assert.Single(r3.Commands));
        Assert.Equal(ScrollPhase.Ended, scroll3.Step.Phase);
        Assert.True(t.IsCoasting);

        var frame = t.MomentumFrame();
        Assert.NotNull(frame);
        Assert.Equal(MomentumPhase.Begin, frame.Value.Momentum);

        // Tap while coasting stops momentum and swallows click
        var tapPress = t.Handle(new TouchInput(TouchInputKind.Press, new PointD(200, 380), 1.15), Region);
        Assert.False(t.IsCoasting);
        Assert.Single(tapPress.Commands);

        var tapRelease = t.Handle(new TouchInput(TouchInputKind.Release, new PointD(200, 380), 1.20), Region);
        Assert.False(tapRelease.PassOriginal);
        Assert.Empty(tapRelease.Commands);
    }

    [Fact]
    public void ScaledRegion_ScalesSlopThreshold()
    {
        var scaled = new TouchRegion(new RectD(0, 0, 1080, 1900), 2.0);
        var t = new TouchTranslator();
        t.Handle(new TouchInput(TouchInputKind.Press, new PointD(100, 100), 1.0), scaled);
        // 15px movement is > 10 but < 20 (10 * 2.0), so still pending
        var drag = t.Handle(new TouchInput(TouchInputKind.Drag, new PointD(115, 100), 1.05), scaled);
        Assert.Empty(drag.Commands);
    }
}
