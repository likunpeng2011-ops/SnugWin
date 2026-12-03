using SnugWin.Core.Abstractions;
using SnugWin.Core.Persistence;

namespace SnugWin.Core.PhoneScreen;

public enum PhoneDeskNotice
{
    None,
    WindowGone,
    WindowUnresponsive,
    RecordUnwritable,
    ScreenNotReady,
    Reshaped,
    ReshapeFailed
}

/// <summary>
/// 手机屏核心调度器：管理建屏、放窗（先记账再移动、最小宽度自适应换档）、字号联动、异常恢复与撤屏还原。
/// </summary>
public sealed class PhoneDesk(
    IDisplayService displayService,
    IWindowService windowService,
    IZoomService zoomService,
    IRestoreStore restoreStore,
    ISnugLogger? logger = null)
{
    public const double KeyboardVisibleHeightFraction = 0.54;

    public DisplayId? ActiveDisplay { get; private set; }
    public ScreenFit CurrentFit { get; private set; } = ScreenFit.Standard;
    public int CurrentWidth { get; private set; } = ScreenFit.Standard.BaseWidth;
    public WindowPlacementRecord? Placed { get; private set; }
    public bool ListVisible { get; private set; } = true;
    public bool KeyboardAvoidanceActive => _manualKeyboardAvoidance ?? _autoKeyboardAvoidance;
    public bool Dismissed { get; private set; }
    public PhoneDeskNotice LastNotice { get; private set; } = PhoneDeskNotice.None;
    public IReadOnlyList<long> RecentHandles => _recentHandles;

    private bool _autoKeyboardAvoidance;
    private bool? _manualKeyboardAvoidance;
    private bool _suppressSnapBack;
    private readonly List<long> _recentHandles = [];

    public void Recover()
    {
        var saved = restoreStore.Load();
        if (saved?.PlacedWindow is not { } record) return;

        logger?.Info($"检测到未清理的还原记录，尝试恢复窗口 {record.ProcessName} (HWND={record.Handle})");
        if (record.ZoomStepsApplied != 0 && ZoomBook.IsZoomable(record.ProcessName))
        {
            zoomService.AdjustZoom(record.Handle, record.ProcessName, -record.ZoomStepsApplied);
        }

        windowService.RestoreWindow(record);
        restoreStore.Clear();
    }

    public async Task<bool> EnsureScreenAsync(ScreenFit fit, CancellationToken ct = default)
    {
        if (Dismissed) return false;
        if (ActiveDisplay is not null) return true;

        CurrentFit = fit;
        CurrentWidth = fit.BaseWidth;
        ActiveDisplay = await displayService.CreatePhoneDisplayAsync(fit, ct);
        ListVisible = true;
        return true;
    }

    public async Task<bool> PlaceWindowAsync(long handle, int defaultZoomSteps = 2, CancellationToken ct = default)
    {
        LastNotice = PhoneDeskNotice.None;
        if (ActiveDisplay is not { } displayId)
        {
            LastNotice = PhoneDeskNotice.ScreenNotReady;
            return false;
        }

        if (Placed is not null && Placed.Handle != handle)
        {
            await PutBackPlacedAsync(ct);
        }

        var info = windowService.GetWindow(handle);
        if (info is null)
        {
            LastNotice = PhoneDeskNotice.WindowGone;
            return false;
        }

        if (CurrentWidth != CurrentFit.BaseWidth)
        {
            await displayService.SetWidthAsync(displayId, CurrentFit.BaseWidth, CurrentFit, ct);
            CurrentWidth = CurrentFit.BaseWidth;
        }

        var area = displayService.GetWorkArea(displayId);
        if (area is null)
        {
            LastNotice = PhoneDeskNotice.ScreenNotReady;
            return false;
        }

        var targetArea = ReserveHomeBar(EffectiveWorkArea(area.Value), CurrentWidth);
        int zoomSteps = ZoomBook.IsZoomable(info.ProcessName)
            ? ZoomBook.GetSteps(info.ProcessName, defaultZoomSteps)
            : 0;

        var record = new WindowPlacementRecord(
            info.Handle,
            info.ProcessId,
            info.ProcessName,
            info.Bounds,
            info.IsMaximized,
            info.IsMinimized,
            zoomSteps);

        if (!restoreStore.Save(new RestoreState { PlacedWindow = record }))
        {
            LastNotice = PhoneDeskNotice.RecordUnwritable;
            logger?.Warn("还原记录写入失败，中止移动窗口");
            return false;
        }

        if (!windowService.MoveAndFit(handle, targetArea))
        {
            restoreStore.Clear();
            LastNotice = PhoneDeskNotice.WindowUnresponsive;
            return false;
        }

        if (zoomSteps != 0)
        {
            zoomService.AdjustZoom(handle, info.ProcessName, zoomSteps);
        }

        Placed = record;
        ListVisible = false;
        _manualKeyboardAvoidance = null;
        _autoKeyboardAvoidance = false;
        _recentHandles.Remove(handle);
        _recentHandles.Insert(0, handle);
        if (_recentHandles.Count > 5) _recentHandles.RemoveAt(5);
        return true;
    }

    public Task ShowListAsync(CancellationToken ct = default)
    {
        ListVisible = true;
        _manualKeyboardAvoidance = null;
        _autoKeyboardAvoidance = false;
        return Task.CompletedTask;
    }

    public Task<bool> PutBackPlacedAsync(CancellationToken ct = default)
    {
        if (Placed is { } record)
        {
            if (record.ZoomStepsApplied != 0 && ZoomBook.IsZoomable(record.ProcessName))
            {
                zoomService.AdjustZoom(record.Handle, record.ProcessName, -record.ZoomStepsApplied);
            }

            bool ok = windowService.RestoreWindow(record);
            if (ok || windowService.GetWindow(record.Handle) is null)
            {
                restoreStore.Clear();
                Placed = null;
                ListVisible = true;
                return Task.FromResult(true);
            }

            LastNotice = PhoneDeskNotice.WindowUnresponsive;
            return Task.FromResult(false);
        }

        // 兼容手动拖入第 3 屏的窗口：将中心落在虚拟屏内的标准窗口移回主屏
        if (ActiveDisplay is { } displayId && displayService.GetBounds(displayId) is { } phoneBounds)
        {
            var onPhone = windowService.ListStandardWindows()
                .Where(w => phoneBounds.Contains(new PointD(w.Bounds.X + w.Bounds.Width / 2.0, w.Bounds.Y + w.Bounds.Height / 2.0)))
                .ToList();

            foreach (var win in onPhone)
            {
                double w = Math.Min(win.Bounds.Width, 1200);
                double h = Math.Min(win.Bounds.Height, 800);
                windowService.MoveAndFit(win.Handle, new RectD(120, 80, w, h));
            }
        }

        ListVisible = true;
        return Task.FromResult(true);
    }

    public async Task<bool> SwitchToPreviousAsync(CancellationToken ct = default)
    {
        long current = Placed?.Handle ?? 0;
        foreach (var h in _recentHandles.ToList())
        {
            if (h == current) continue;
            if (windowService.GetWindow(h) is not null)
                return await PlaceWindowAsync(h, ct: ct);
            _recentHandles.Remove(h);
        }
        return false;
    }

    public bool SnapBackIfDrifted(long hwnd)
    {
        if (_suppressSnapBack ||
            KeyboardAvoidanceActive ||
            ListVisible ||
            ActiveDisplay is not { } displayId ||
            Placed is not { } placed ||
            hwnd != placed.Handle)
        {
            return false;
        }

        if (displayService.GetWorkArea(displayId) is not { } area)
            return false;

        var info = windowService.GetWindow(placed.Handle);
        if (info is null)
        {
            restoreStore.Clear();
            Placed = null;
            ListVisible = true;
            return false;
        }

        var target = ReserveHomeBar(area, CurrentWidth);
        if (Math.Abs(info.Bounds.X - target.X) <= 24 && Math.Abs(info.Bounds.Y - target.Y) <= 24)
            return false;

        return windowService.MoveAndFit(placed.Handle, target);
    }

    public async Task RetireAsync(bool markDismissed = false, CancellationToken ct = default)
    {
        if (markDismissed) Dismissed = true;
        await PutBackPlacedAsync(ct);

        if (ActiveDisplay is { } displayId)
        {
            await displayService.RetirePhoneDisplayAsync(displayId, ct);
            ActiveDisplay = null;
            ListVisible = true;
            _manualKeyboardAvoidance = null;
            _autoKeyboardAvoidance = false;
        }
    }

    public bool ToggleKeyboardAvoidance()
    {
        bool next = !KeyboardAvoidanceActive;
        _manualKeyboardAvoidance = next;
        ApplyKeyboardAvoidanceLayout();
        return next;
    }

    public bool SetAutoKeyboardAvoidance(bool active)
    {
        if (_manualKeyboardAvoidance is not null || _autoKeyboardAvoidance == active)
            return false;

        _autoKeyboardAvoidance = active;
        ApplyKeyboardAvoidanceLayout();
        return true;
    }

    public static bool ShouldAutoAvoidKeyboard(RectD fullWorkArea, PointD? caretScreenPt, bool currentlyAvoiding)
    {
        if (caretScreenPt is not { } pt || !fullWorkArea.Contains(pt))
            return false;

        // 进入避让阈值：光标位于下半屏（>50%）；保持避让阈值：上移后仍保持，直到光标回到最顶部或离开输入框
        double ratio = currentlyAvoiding ? 0.15 : 0.50;
        return pt.Y >= fullWorkArea.Y + fullWorkArea.Height * ratio;
    }

    private void ApplyKeyboardAvoidanceLayout()
    {
        if (ActiveDisplay is not { } displayId ||
            Placed is not { } record ||
            ListVisible ||
            displayService.GetWorkArea(displayId) is not { } area)
            return;

        _suppressSnapBack = true;
        try
        {
            var target = ReserveHomeBar(EffectiveWorkArea(area), CurrentWidth);
            windowService.MoveAndFit(record.Handle, target);

            // 若窗口因最小高度受限无法收缩到上半屏，则整体向上平移，把底部输入区顶到键盘上方
            if (KeyboardAvoidanceActive &&
                windowService.GetWindow(record.Handle) is { } actual &&
                actual.Bounds.Height > target.Height + 12)
            {
                double panY = target.Bottom - actual.Bounds.Height;
                windowService.MoveAndFit(record.Handle, new RectD(target.X, panY, target.Width, actual.Bounds.Height));
            }
        }
        finally
        {
            _suppressSnapBack = false;
        }
    }

    public bool TryFollowPopup(long hwnd)
    {
        if (ActiveDisplay is not { } displayId || Placed is not { } placed || ListVisible)
            return false;
        if (hwnd == placed.Handle)
            return false;

        var info = windowService.GetWindow(hwnd);
        if (info is null || info.ProcessId != placed.ProcessId)
            return false;

        if (displayService.GetWorkArea(displayId) is not { } area)
            return false;

        var center = new PointD(
            info.Bounds.X + info.Bounds.Width / 2.0,
            info.Bounds.Y + info.Bounds.Height / 2.0);
        if (area.Contains(center))
            return false;

        var usable = ReserveHomeBar(EffectiveWorkArea(area), CurrentWidth);
        double w = Math.Min(info.Bounds.Width, usable.Width);
        double h = Math.Min(info.Bounds.Height, usable.Height);
        double x = usable.X + (usable.Width - w) / 2.0;
        double y = usable.Y + (usable.Height - h) / 2.0;
        logger?.Info($"检测到子窗口/弹窗 {info.Title} 落在外部屏幕，自动拉回手机屏");
        return windowService.MoveAndFit(hwnd, new RectD(x, y, w, h));
    }

    public RectD EffectiveWorkArea(RectD workArea)
    {
        if (!KeyboardAvoidanceActive) return workArea;
        double h = Math.Max(200, Math.Round(workArea.Height * KeyboardVisibleHeightFraction));
        return new RectD(workArea.X, workArea.Y, workArea.Width, h);
    }

    public void ResetDismissed() => Dismissed = false;

    public static RectD ReserveHomeBar(RectD workArea, int screenWidth) => workArea;
}
