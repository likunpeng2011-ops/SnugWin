using SnugWin.Core.Session;
using Xunit;

namespace SnugWin.Core.Tests.Session;

public sealed class CrossDeskLogParserTests
{
    [Fact]
    public void ParsesLifecycleLinesAndInfersSharingState()
    {
        var lines = new[]
        {
            "[2026-11-25 14:06:21.344] [crossdesk] [info] Logger initialized",
            "[2026-11-25 14:06:22.100] [crossdesk] [info] [screen_sharing_power.cpp:42] Requested display and system idle-sleep inhibition for screen sharing",
            "[2026-11-25 14:06:30.200] [crossdesk] [info] [session_device_manager.cpp:98] Last remote controller disconnected; count=0",
            "[2026-11-25 14:06:35.500] [crossdesk] [info] [screen_sharing_power.cpp:60] Released screen sharing power inhibitors"
        };

        Assert.Equal(CrossDeskEventKind.Started, CrossDeskLogParser.ParseLine(lines[0]));
        Assert.Equal(CrossDeskEventKind.SharingBegan, CrossDeskLogParser.ParseLine(lines[1]));
        Assert.Equal(CrossDeskEventKind.LastControllerLeft, CrossDeskLogParser.ParseLine(lines[2]));
        Assert.Equal(CrossDeskEventKind.SharingEnded, CrossDeskLogParser.ParseLine(lines[3]));

        Assert.True(CrossDeskLogParser.InferSharingActive(lines[..2]));
        Assert.False(CrossDeskLogParser.InferSharingActive(lines));
    }

    [Fact]
    public void ParsesIncrementalGeometryAndCleanupLines()
    {
        var lines = new[]
        {
            "[2026-11-25 14:22:25.506] [crossdesk] [info] [mouse_controller.cpp:40] Windows mouse display geometry updated: displays=3",
            "[2026-11-26 13:56:11.065] [crossdesk] [info] [connection_runtime.cpp:377] Background leave connection"
        };

        Assert.Equal(CrossDeskEventKind.SharingBegan, CrossDeskLogParser.ParseLine(lines[0]));
        Assert.Equal(CrossDeskEventKind.SharingEnded, CrossDeskLogParser.ParseLine(lines[1]));
        Assert.True(CrossDeskLogParser.InferSharingActive(lines[..1]));
        Assert.False(CrossDeskLogParser.InferSharingActive(lines[1..], initial: true));
    }
}
