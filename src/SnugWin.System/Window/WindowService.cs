using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SnugWin.Core;
using SnugWin.Core.Abstractions;
using SnugWin.Core.Persistence;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace SnugWin.Platform.Window;

public sealed class WindowService(ISnugLogger? logger = null) : IWindowService
{
    private const uint WmClose = 0x0010;
    private readonly ConcurrentDictionary<int, string> _processNameCache = new();
    private static readonly HashSet<string> ExcludedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "GameViewer",
        "GameViewerServer",
        "GameViewerHealthd",
        "CrossDesk",
        "crossdesk_session_helper",
        "crossdesk_service",
        "crossdesk_updater",
        "SnugWin.App",
        "TextInputHost",
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "SearchHost",
        "ApplicationFrameHost"
    };

    public IReadOnlyList<WindowInfo> ListStandardWindows()
    {
        var results = new List<WindowInfo>();
        PInvoke.EnumWindows((hwnd, _) =>
        {
            var info = TryBuildWindowInfo(hwnd);
            if (info is not null)
                results.Add(info);
            return true;
        }, 0);
        return results;
    }

    public WindowInfo? GetWindow(long handle)
    {
        var hwnd = new HWND((nint)handle);
        if (!PInvoke.IsWindowVisible(hwnd)) return null;
        return TryBuildWindowInfo(hwnd, skipProcessFilter: true);
    }

    public bool MoveAndFit(long handle, RectD targetBounds)
    {
        var hwnd = new HWND((nint)handle);
        if (!PInvoke.IsWindowVisible(hwnd)) return false;

        if (PInvoke.IsZoomed(hwnd) || PInvoke.IsIconic(hwnd))
        {
            PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
        }

        // 补偿 Win11 隐形阴影边框（ExtendedFrameBounds 与 WindowRect 之间的差值）
        var adjusted = CompensateShadowMargins(hwnd, targetBounds);

        bool ok = PInvoke.SetWindowPos(
            hwnd,
            HWND.Null,
            (int)Math.Round(adjusted.X),
            (int)Math.Round(adjusted.Y),
            (int)Math.Round(adjusted.Width),
            (int)Math.Round(adjusted.Height),
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        if (!ok)
        {
            logger?.Warn($"SetWindowPos 失败 HWND={handle} (可能是 UIPI 管理员权限窗口)");
            return false;
        }

        // 跨不同 DPI 显示器移动时，目标进程收到 WM_DPICHANGED 后可能自我缩放（如 150% -> 100% 缩成 2/3 宽），
        // 等待其处理完 DPI 变化后二次对齐一次，确保严丝合缝铺满虚拟屏。
        Thread.Sleep(60);
        adjusted = CompensateShadowMargins(hwnd, targetBounds);
        PInvoke.SetWindowPos(
            hwnd,
            HWND.Null,
            (int)Math.Round(adjusted.X),
            (int)Math.Round(adjusted.Y),
            (int)Math.Round(adjusted.Width),
            (int)Math.Round(adjusted.Height),
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        PInvoke.SetForegroundWindow(hwnd);
        return true;
    }

    public bool RestoreWindow(WindowPlacementRecord record)
    {
        var hwnd = new HWND((nint)record.Handle);
        if (!PInvoke.IsWindowVisible(hwnd)) return false;

        if (PInvoke.IsZoomed(hwnd) || PInvoke.IsIconic(hwnd))
            PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);

        bool ok = PInvoke.SetWindowPos(
            hwnd,
            HWND.Null,
            (int)Math.Round(record.OriginalBounds.X),
            (int)Math.Round(record.OriginalBounds.Y),
            (int)Math.Round(record.OriginalBounds.Width),
            (int)Math.Round(record.OriginalBounds.Height),
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        if (record.WasMaximized)
            PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_MAXIMIZE);
        else if (record.WasMinimized)
            PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_MINIMIZE);

        return ok;
    }

    public bool CloseWindow(long handle)
    {
        var hwnd = new HWND((nint)handle);
        return PInvoke.PostMessage(hwnd, WmClose, 0, 0);
    }

    public bool FocusWindow(long handle)
    {
        var hwnd = new HWND((nint)handle);
        if (PInvoke.IsIconic(hwnd))
            PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
        return PInvoke.SetForegroundWindow(hwnd);
    }

    public bool KillProcess(int processId)
    {
        try
        {
            using var proc = Process.GetProcessById(processId);
            proc.Kill(entireProcessTree: true);
            _processNameCache.TryRemove(processId, out _);
            return true;
        }
        catch (Exception ex)
        {
            logger?.Warn($"强制退出进程 PID={processId} 失败: {ex.Message}");
            return false;
        }
    }

    private WindowInfo? TryBuildWindowInfo(HWND hwnd, bool skipProcessFilter = false)
    {
        if (!PInvoke.IsWindowVisible(hwnd)) return null;

        int exStyle = PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        const int wsExToolWindow = 0x00000080;
        const int wsExNoActivate = 0x08000000;
        if ((exStyle & wsExToolWindow) != 0 || (exStyle & wsExNoActivate) != 0)
            return null;

        if (IsCloaked(hwnd)) return null;

        string title = GetWindowTitle(hwnd);
        if (string.IsNullOrWhiteSpace(title)) return null;

        uint pid;
        unsafe
        {
            PInvoke.GetWindowThreadProcessId(hwnd, &pid);
        }
        if (pid == 0) return null;

        if (!_processNameCache.TryGetValue((int)pid, out var procName))
        {
            try
            {
                using var proc = Process.GetProcessById((int)pid);
                procName = proc.ProcessName;
                if (_processNameCache.Count > 512) _processNameCache.Clear();
                _processNameCache[(int)pid] = procName;
            }
            catch
            {
                return null;
            }
        }

        if (!skipProcessFilter && ExcludedProcesses.Contains(procName))
            return null;

        if (!PInvoke.GetWindowRect(hwnd, out var rect))
            return null;

        var bounds = new RectD(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
        if (bounds.Width < 50 || bounds.Height < 50) return null;

        return new WindowInfo(
            (long)hwnd.Value,
            (int)pid,
            procName,
            title,
            bounds,
            PInvoke.IsZoomed(hwnd),
            PInvoke.IsIconic(hwnd));
    }

    private static unsafe bool IsCloaked(HWND hwnd)
    {
        int cloaked = 0;
        var hr = PInvoke.DwmGetWindowAttribute(
            hwnd,
            DWMWINDOWATTRIBUTE.DWMWA_CLOAKED,
            &cloaked,
            sizeof(int));
        return hr.Succeeded && cloaked != 0;
    }

    private static unsafe RectD CompensateShadowMargins(HWND hwnd, RectD target)
    {
        if (!PInvoke.GetWindowRect(hwnd, out var wr)) return target;
        RECT ext = default;
        var hr = PInvoke.DwmGetWindowAttribute(
            hwnd,
            DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS,
            &ext,
            (uint)sizeof(RECT));
        if (!hr.Succeeded) return target;

        int leftMargin = ext.left - wr.left;
        int topMargin = ext.top - wr.top;
        int rightMargin = wr.right - ext.right;
        int bottomMargin = wr.bottom - ext.bottom;

        return new RectD(
            target.X - leftMargin,
            target.Y - topMargin,
            target.Width + leftMargin + rightMargin,
            target.Height + topMargin + bottomMargin);
    }

    private static unsafe string GetWindowTitle(HWND hwnd)
    {
        int len = PInvoke.GetWindowTextLength(hwnd);
        if (len <= 0) return string.Empty;
        Span<char> buffer = len < 256 ? stackalloc char[len + 1] : new char[len + 1];
        fixed (char* ptr = buffer)
        {
            int copied = PInvoke.GetWindowText(hwnd, ptr, buffer.Length);
            return copied > 0 ? new string(buffer[..copied]) : string.Empty;
        }
    }
}
