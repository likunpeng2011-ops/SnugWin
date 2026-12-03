using SnugWin.Core.Session;
using Xunit;

namespace SnugWin.Core.Tests.Session;

public sealed class RemoteSessionTests
{
    private static readonly UUSignals PhonePresent = new(
        OverlayVisible: true,
        Controllers: new ControllerTable([new ControllerEntry("Pixel 9", ControllerKind.Phone)]),
        CaptureActive: true);

    private static readonly UUSignals Absent = new(
        OverlayVisible: false,
        Controllers: ControllerTable.Empty,
        CaptureActive: false);

    [Fact]
    public void ConnectsImmediately_DebouncesDisconnect_AndResumesWithin15s()
    {
        var session = new RemoteSession();
        var t0 = new DateTimeOffset(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);

        var t1 = session.Update(PhonePresent, t0);
        Assert.IsType<SessionTransition.Began>(Assert.Single(t1));
        Assert.True(session.IsConnected);

        // Absent for 1.0s (< 1.5s debounce) -> stays connected
        Assert.Empty(session.Update(Absent, t0.AddSeconds(1.0)));
        Assert.True(session.IsConnected);

        // Absent for 1.6s (> 1.5s debounce) -> interrupted
        var t2 = session.Update(Absent, t0.AddSeconds(1.6));
        Assert.IsType<SessionTransition.Interrupted>(Assert.Single(t2));
        Assert.False(session.IsConnected);
        Assert.True(session.InEpisode);

        // Reconnects within 15s -> resumed
        var t3 = session.Update(PhonePresent, t0.AddSeconds(10.0));
        Assert.IsType<SessionTransition.Resumed>(Assert.Single(t3));
        Assert.True(session.IsConnected);
    }

    [Fact]
    public void QuietWindow_PreventsFalseDisconnectDuringScreenTopologyChange()
    {
        var session = new RemoteSession();
        var t0 = new DateTimeOffset(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);

        session.Update(PhonePresent, t0);
        session.NoteSelfInducedChange(t0);

        // Even after 2.0s (> 1.5s debounce), still within 5s quiet window -> no disconnect
        Assert.Empty(session.Update(Absent, t0.AddSeconds(2.0)));
        Assert.True(session.IsConnected);

        // After 5.1s -> disconnects
        var t2 = session.Update(Absent, t0.AddSeconds(5.1));
        Assert.IsType<SessionTransition.Interrupted>(Assert.Single(t2));

        // After another 15.1s -> episode ends
        var t3 = session.Update(Absent, t0.AddSeconds(20.3));
        Assert.IsType<SessionTransition.Ended>(Assert.Single(t3));
        Assert.False(session.InEpisode);
    }
}
