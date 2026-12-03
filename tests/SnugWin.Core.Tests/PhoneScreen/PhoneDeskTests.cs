using SnugWin.Core.Abstractions;
using SnugWin.Core.Persistence;
using SnugWin.Core.PhoneScreen;
using Xunit;

namespace SnugWin.Core.Tests.PhoneScreen;

public sealed class PhoneDeskTests
{
    private sealed class FakeDisplayService : IDisplayService
    {
        public DisplayId? CreatedId { get; private set; }
        public int ActiveWidth { get; private set; }
        public ScreenFit? ActiveFit { get; private set; }
        public bool Retired { get; private set; }

        public Task<DisplayId> CreatePhoneDisplayAsync(ScreenFit fit, CancellationToken ct = default)
        {
            CreatedId = new DisplayId("VDD-1");
            ActiveFit = fit;
            ActiveWidth = fit.BaseWidth;
            return Task.FromResult(CreatedId.Value);
        }

        public Task RetirePhoneDisplayAsync(DisplayId id, CancellationToken ct = default)
        {
            Retired = true;
            CreatedId = null;
            return Task.CompletedTask;
        }

        public Task<bool> SetWidthAsync(DisplayId id, int width, ScreenFit fit, CancellationToken ct = default)
        {
            ActiveWidth = width;
            ActiveFit = fit;
            return Task.FromResult(true);
        }

        public Task<bool> ReshapeAsync(DisplayId id, ScreenFit fit, bool landscape = false, CancellationToken ct = default)
        {
            ActiveFit = fit;
            ActiveWidth = fit.BaseWidth;
            return Task.FromResult(true);
        }

        public RectD? GetWorkArea(DisplayId id)
        {
            if (CreatedId is null || ActiveFit is null) return null;
            var s = ActiveFit.SizeForWidth(ActiveWidth);
            return new RectD(2560, 0, s.Width, s.Height);
        }

        public RectD? GetBounds(DisplayId id) => GetWorkArea(id);
    }

    private sealed class FakeWindowService : IWindowService
    {
        public Dictionary<long, WindowInfo> Windows { get; } = new();
        public Dictionary<long, double> MinWidthByHandle { get; } = new();
        public List<WindowPlacementRecord> Restored { get; } = [];

        public IReadOnlyList<WindowInfo> ListStandardWindows() => Windows.Values.ToList();

        public WindowInfo? GetWindow(long handle) => Windows.GetValueOrDefault(handle);

        public bool MoveAndFit(long handle, RectD targetBounds)
        {
            if (!Windows.TryGetValue(handle, out var w)) return false;
            double minW = MinWidthByHandle.GetValueOrDefault(handle, 0);
            double actualW = Math.Max(targetBounds.Width, minW);
            Windows[handle] = w with
            {
                Bounds = new RectD(targetBounds.X, targetBounds.Y, actualW, targetBounds.Height),
                IsMaximized = false,
                IsMinimized = false
            };
            return true;
        }

        public bool RestoreWindow(WindowPlacementRecord record)
        {
            Restored.Add(record);
            if (Windows.TryGetValue(record.Handle, out var w))
            {
                Windows[record.Handle] = w with
                {
                    Bounds = record.OriginalBounds,
                    IsMaximized = record.WasMaximized,
                    IsMinimized = record.WasMinimized
                };
            }
            return true;
        }

        public bool CloseWindow(long handle) => Windows.Remove(handle);
        public bool FocusWindow(long handle) => Windows.ContainsKey(handle);
        public bool KillProcess(int processId) => true;
    }

    private sealed class FakeZoomService : IZoomService
    {
        public List<(long Handle, int Delta)> Adjustments { get; } = [];

        public bool AdjustZoom(long windowHandle, string processName, int stepsDelta)
        {
            Adjustments.Add((windowHandle, stepsDelta));
            return true;
        }
    }

    private sealed class InMemoryRestoreStore : IRestoreStore
    {
        public RestoreState? State { get; set; }
        public bool FailOnSave { get; set; }

        public RestoreState? Load() => State;

        public bool Save(RestoreState state)
        {
            if (FailOnSave) return false;
            State = state;
            return true;
        }

        public void Clear() => State = null;
    }

    [Fact]
    public async Task PlaceWindow_KeepsFixedDisplayResolution_AndRestoresOnRetire()
    {
        var display = new FakeDisplayService();
        var windows = new FakeWindowService();
        var zoom = new FakeZoomService();
        var store = new InMemoryRestoreStore();

        var original = new RectD(100, 100, 800, 600);
        windows.Windows[101] = new WindowInfo(101, 10, "Code", "Program.cs", original, true, false);
        windows.MinWidthByHandle[101] = 650;

        var desk = new PhoneDesk(display, windows, zoom, store);
        await desk.EnsureScreenAsync(ScreenFit.Standard);
        bool ok = await desk.PlaceWindowAsync(101, defaultZoomSteps: 2);

        Assert.True(ok);
        Assert.Equal(ScreenFit.Standard.BaseWidth, display.ActiveWidth);
        Assert.NotNull(store.State?.PlacedWindow);
        Assert.Single(zoom.Adjustments);
        Assert.Equal((101L, 2), zoom.Adjustments[0]);

        await desk.RetireAsync();
        Assert.True(display.Retired);
        Assert.Null(store.State);
        Assert.Equal(original, windows.Windows[101].Bounds);
        Assert.True(windows.Windows[101].IsMaximized);
        Assert.Equal((101L, -2), zoom.Adjustments[1]);
    }

    [Fact]
    public async Task PlaceWindow_AbortsIfRestoreStoreCannotSave()
    {
        var display = new FakeDisplayService();
        var windows = new FakeWindowService();
        var zoom = new FakeZoomService();
        var store = new InMemoryRestoreStore { FailOnSave = true };

        var original = new RectD(100, 100, 800, 600);
        windows.Windows[101] = new WindowInfo(101, 10, "notepad", "note.txt", original, false, false);

        var desk = new PhoneDesk(display, windows, zoom, store);
        await desk.EnsureScreenAsync(ScreenFit.Standard);
        bool ok = await desk.PlaceWindowAsync(101);

        Assert.False(ok);
        Assert.Equal(PhoneDeskNotice.RecordUnwritable, desk.LastNotice);
        Assert.Equal(original, windows.Windows[101].Bounds);
    }

    [Fact]
    public void Recover_RestoresLeftoverRecordFromCrash()
    {
        var display = new FakeDisplayService();
        var windows = new FakeWindowService();
        var zoom = new FakeZoomService();
        var original = new RectD(50, 50, 900, 700);
        windows.Windows[202] = new WindowInfo(202, 20, "WindowsTerminal", "pwsh", new RectD(2560, 0, 540, 922), false, false);

        var store = new InMemoryRestoreStore
        {
            State = new RestoreState
            {
                PlacedWindow = new WindowPlacementRecord(202, 20, "WindowsTerminal", original, false, false, 3)
            }
        };

        var desk = new PhoneDesk(display, windows, zoom, store);
        desk.Recover();

        Assert.Null(store.State);
        Assert.Equal(original, windows.Windows[202].Bounds);
        Assert.Equal((202L, -3), zoom.Adjustments.Single());
    }

    [Fact]
    public async Task ToggleKeyboardAvoidance_ShrinksAndRestoresPlacedWindow()
    {
        var display = new FakeDisplayService();
        var windows = new FakeWindowService();
        var zoom = new FakeZoomService();
        var store = new InMemoryRestoreStore();

        windows.Windows[303] = new WindowInfo(303, 30, "notepad", "note.txt", new RectD(0, 0, 800, 600), false, false);

        var desk = new PhoneDesk(display, windows, zoom, store);
        await desk.EnsureScreenAsync(ScreenFit.Standard);
        await desk.PlaceWindowAsync(303);
        double fullHeight = windows.Windows[303].Bounds.Height;

        Assert.True(desk.ToggleKeyboardAvoidance());
        double shrunkHeight = windows.Windows[303].Bounds.Height;
        Assert.True(shrunkHeight < fullHeight * 0.6);

        Assert.False(desk.ToggleKeyboardAvoidance());
        Assert.Equal(fullHeight, windows.Windows[303].Bounds.Height);
    }

    [Fact]
    public async Task AutoKeyboardAvoidance_TriggersInLowerHalfWithHysteresis()
    {
        var workArea = new RectD(-1440, 0, 1440, 2534);
        // 上半屏光标不触发自动避让
        Assert.False(PhoneDesk.ShouldAutoAvoidKeyboard(workArea, new PointD(-700, 600), currentlyAvoiding: false));
        // 下半屏光标触发自动避让
        Assert.True(PhoneDesk.ShouldAutoAvoidKeyboard(workArea, new PointD(-700, 1800), currentlyAvoiding: false));
        // 进入避让后上移到 40% 高度仍保持避让（迟滞防抖）
        Assert.True(PhoneDesk.ShouldAutoAvoidKeyboard(workArea, new PointD(-700, 1000), currentlyAvoiding: true));
        // 光标离开屏幕或消失后取消避让
        Assert.False(PhoneDesk.ShouldAutoAvoidKeyboard(workArea, null, currentlyAvoiding: true));

        var display = new FakeDisplayService();
        var windows = new FakeWindowService();
        var zoom = new FakeZoomService();
        var store = new InMemoryRestoreStore();
        windows.Windows[404] = new WindowInfo(404, 40, "WeChat", "WeChat", new RectD(0, 0, 800, 600), false, false);

        var desk = new PhoneDesk(display, windows, zoom, store);
        await desk.EnsureScreenAsync(ScreenFit.Standard);
        await desk.PlaceWindowAsync(404);
        double fullHeight = windows.Windows[404].Bounds.Height;

        Assert.True(desk.SetAutoKeyboardAvoidance(true));
        Assert.True(desk.KeyboardAvoidanceActive);
        Assert.True(windows.Windows[404].Bounds.Height < fullHeight * 0.6);

        Assert.True(desk.SetAutoKeyboardAvoidance(false));
        Assert.False(desk.KeyboardAvoidanceActive);
        Assert.Equal(fullHeight, windows.Windows[404].Bounds.Height);
    }

    [Fact]
    public async Task TryFollowPopup_BringsSameProcessExternalDialogIntoPhoneScreen()
    {
        var display = new FakeDisplayService();
        var windows = new FakeWindowService();
        var zoom = new FakeZoomService();
        var store = new InMemoryRestoreStore();

        windows.Windows[501] = new WindowInfo(501, 55, "WeChat", "WeChat", new RectD(0, 0, 800, 600), false, false);
        windows.Windows[502] = new WindowInfo(502, 55, "WeChat", "ImagePreview", new RectD(100, 100, 400, 300), false, false);
        windows.Windows[503] = new WindowInfo(503, 99, "OtherApp", "Other", new RectD(100, 100, 400, 300), false, false);

        var desk = new PhoneDesk(display, windows, zoom, store);
        await desk.EnsureScreenAsync(ScreenFit.Standard);
        await desk.PlaceWindowAsync(501);

        Assert.True(desk.TryFollowPopup(502));
        Assert.True(windows.Windows[502].Bounds.X >= 2560);
        Assert.False(desk.TryFollowPopup(503));
    }

    [Fact]
    public async Task PutBackManualDragged_SwitchPrev_AndSnapBackIfDrifted()
    {
        var display = new FakeDisplayService();
        var windows = new FakeWindowService();
        var zoom = new FakeZoomService();
        var store = new InMemoryRestoreStore();

        windows.Windows[601] = new WindowInfo(601, 61, "notepad", "A", new RectD(0, 0, 800, 600), false, false);
        windows.Windows[602] = new WindowInfo(602, 62, "notepad", "B", new RectD(0, 0, 800, 600), false, false);
        windows.Windows[603] = new WindowInfo(603, 63, "notepad", "ManualDragged", new RectD(2600, 50, 400, 500), false, false);

        var desk = new PhoneDesk(display, windows, zoom, store);
        await desk.EnsureScreenAsync(ScreenFit.Standard);

        // 手动拖入第 3 屏的窗口也能被放回主屏
        Assert.True(await desk.PutBackPlacedAsync());
        Assert.True(windows.Windows[603].Bounds.X < 2560);

        // 最近应用快切
        await desk.PlaceWindowAsync(601);
        await desk.PlaceWindowAsync(602);
        Assert.True(await desk.SwitchToPreviousAsync());
        Assert.Equal(601, desk.Placed?.Handle);

        // 意外拖歪后自动吸附回位
        windows.Windows[601] = windows.Windows[601] with { Bounds = new RectD(2700, 200, 540, 900) };
        Assert.True(desk.SnapBackIfDrifted(601));
        Assert.Equal(2560, windows.Windows[601].Bounds.X);
    }
}
