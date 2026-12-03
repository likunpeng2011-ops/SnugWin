using SnugWin.Core;
using SnugWin.Core.Abstractions;
using SnugWin.Core.PhoneScreen;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace SnugWin.Platform.Display;

/// <summary>
/// 虚拟显示器驱动控制抽象（对接 Virtual-Display-Driver / Parsec VDD 等 IddCx 驱动）。
/// </summary>
public interface IVirtualDisplayDriver
{
    Task<string> AddVirtualDisplayAsync(int widthPx, int heightPx, CancellationToken ct = default);
    Task RemoveVirtualDisplayAsync(string deviceName, CancellationToken ct = default);
}

public sealed class PhoneDisplayService(
    IVirtualDisplayDriver driver,
    ISnugLogger? logger = null) : IDisplayService
{
    public async Task<DisplayId> CreatePhoneDisplayAsync(ScreenFit fit, CancellationToken ct = default)
    {
        var baseSize = fit.SizeForWidth(fit.BaseWidth);
        int widthPx = (int)baseSize.Width * 2;
        int heightPx = (int)baseSize.Height * 2;

        string deviceName = await driver.AddVirtualDisplayAsync(widthPx, heightPx, ct);

        // 先按默认分辨率挂载到主屏左侧隔离区，确保后续能准确查询虚拟屏的实际 DPI 缩放
        var initialMode = PickBestPortraitMode(deviceName, (uint)widthPx, fit.Ratio, (uint)widthPx, (uint)heightPx);
        ChangeResolutionAndPosition(deviceName, initialMode.Width, initialMode.Height);

        double dpiScale = QueryDpiScale(deviceName);

        // 在 175% 缩放下，1080px 物理宽度仅约 617 逻辑像素，常见桌面应用最小宽度会溢出；
        // 自动优先选用 1440px+ 档位（逻辑宽 ~823+），保证清晰度与完整显示兼得。
        uint desiredWidth = dpiScale is >= 1.5 and < 1.9 ? 1440u : (uint)widthPx;
        var (targetW, targetH) = PickBestPortraitMode(deviceName, desiredWidth, fit.Ratio, (uint)widthPx, (uint)heightPx);

        bool switched = (targetW == initialMode.Width && targetH == initialMode.Height)
            || ChangeResolutionAndPosition(deviceName, targetW, targetH);
        logger?.Info($"已创建虚拟手机屏 {deviceName} ({targetW}x{targetH}, 隔离位置X=-{targetW}, DPI={dpiScale:F2}x, 切换结果={switched})");
        return new DisplayId(deviceName);
    }

    public async Task RetirePhoneDisplayAsync(DisplayId id, CancellationToken ct = default)
    {
        await driver.RemoveVirtualDisplayAsync(id.Value, ct);
        logger?.Info($"已撤除虚拟手机屏 {id.Value}");
    }

    public Task<bool> SetWidthAsync(DisplayId id, int width, ScreenFit fit, CancellationToken ct = default)
    {
        string targetDevice = ResolveActiveVddDevice(id.Value) ?? id.Value;
        double dpiScale = QueryDpiScale(targetDevice);
        var size = fit.SizeForWidth(width);

        // 基于实际起始物理宽度（175% 下为 1440px，200% 下为 BaseWidth*2）等比放大，避免换档时反而缩窄
        double basePhysicalWidth = dpiScale is >= 1.5 and < 1.9 ? 1440.0 : fit.BaseWidth * 2.0;
        uint desiredWidthPx = (uint)Math.Ceiling(basePhysicalWidth * ((double)width / fit.BaseWidth));

        // 若是向上换档（width > BaseWidth），强制要求比当前实际物理宽度更宽，绝不反向缩窄
        if (width > fit.BaseWidth && QueryMonitorRect(targetDevice, workAreaOnly: false) is { } currentBounds)
        {
            desiredWidthPx = Math.Max(desiredWidthPx, (uint)currentBounds.Width + 1);
        }

        var (targetW, targetH) = PickBestPortraitMode(
            targetDevice,
            desiredWidthPx,
            fit.Ratio,
            desiredWidthPx,
            (uint)Math.Round(desiredWidthPx * fit.Ratio));

        bool ok = ChangeResolutionAndPosition(targetDevice, targetW, targetH);
        if (!ok)
            logger?.Warn($"切换虚拟屏 {targetDevice} 分辨率至 {targetW}x{targetH} 失败");
        else
            logger?.Info($"已切换虚拟屏 {targetDevice} 分辨率至 {targetW}x{targetH} (DPI={dpiScale:F2}x)");

        return Task.FromResult(ok);
    }

    public Task<bool> ReshapeAsync(DisplayId id, ScreenFit fit, bool landscape = false, CancellationToken ct = default)
    {
        if (!landscape)
            return SetWidthAsync(id, fit.BaseWidth, fit, ct);

        string targetDevice = ResolveActiveVddDevice(id.Value) ?? id.Value;
        var modes = EnumerateModes(targetDevice, landscape: true);
        var match = modes.FirstOrDefault(m => m.Width >= 2000);
        if (match == default) match = modes.FirstOrDefault();
        if (match == default)
        {
            logger?.Warn($"虚拟屏 {targetDevice} 未找到横屏分辨率（需在 vdd_settings.xml 中配置如 2534x1440）");
            return Task.FromResult(false);
        }

        bool ok = ChangeResolutionAndPosition(targetDevice, match.Width, match.Height);
        logger?.Info($"虚拟屏 {targetDevice} 切换为横屏 {match.Width}x{match.Height} (结果={ok})");
        return Task.FromResult(ok);
    }

    public RectD? GetWorkArea(DisplayId id) => QueryMonitorRect(ResolveActiveVddDevice(id.Value) ?? id.Value, workAreaOnly: true);

    public RectD? GetBounds(DisplayId id) => QueryMonitorRect(ResolveActiveVddDevice(id.Value) ?? id.Value, workAreaOnly: false);

    private static (uint Width, uint Height) PickBestPortraitMode(
        string deviceName,
        uint minWidthPx,
        double targetRatio,
        uint fallbackW,
        uint fallbackH)
    {
        var modes = EnumerateModes(deviceName, landscape: false);
        if (modes.Count == 0) return (fallbackW, fallbackH);

        var match = modes
            .Where(m => m.Width >= minWidthPx)
            .OrderBy(m => m.Width)
            .ThenBy(m => Math.Abs((double)m.Height / m.Width - targetRatio))
            .FirstOrDefault();

        if (match != default) return match;
        return modes.OrderByDescending(m => m.Width).First();
    }

    private static unsafe List<(uint Width, uint Height)> EnumerateModes(string deviceName, bool landscape)
    {
        var seen = new HashSet<(uint, uint)>();
        var list = new List<(uint, uint)>();
        uint modeNum = 0;
        var dm = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };

        while (PInvoke.EnumDisplaySettings(deviceName, (ENUM_DISPLAY_SETTINGS_MODE)modeNum++, ref dm))
        {
            bool matchOrientation = landscape
                ? dm.dmPelsWidth > dm.dmPelsHeight && dm.dmPelsHeight >= 1000
                : dm.dmPelsHeight > dm.dmPelsWidth && dm.dmPelsWidth >= 1000;

            if (matchOrientation)
            {
                var key = (dm.dmPelsWidth, dm.dmPelsHeight);
                if (seen.Add(key))
                    list.Add(key);
            }
            dm = new DEVMODEW { dmSize = (ushort)sizeof(DEVMODEW) };
        }

        return list;
    }

    private static unsafe double QueryDpiScale(string deviceName)
    {
        double scale = 2.0;
        PInvoke.EnumDisplayMonitors(default(HDC), (RECT?)null, (hMonitor, _, _, _) =>
        {
            var mi = new MONITORINFOEXW();
            mi.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
            if (PInvoke.GetMonitorInfo(hMonitor, (MONITORINFO*)&mi))
            {
                string name = mi.szDevice.ToString();
                if (string.Equals(name, deviceName, StringComparison.OrdinalIgnoreCase))
                {
                    if (PInvoke.GetDpiForMonitor(hMonitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out uint dpiX, out _).Succeeded && dpiX > 0)
                    {
                        scale = dpiX / 96.0;
                    }
                    return false;
                }
            }
            return true;
        }, 0);
        return scale;
    }

    private static unsafe string? ResolveActiveVddDevice(string preferredName)
    {
        string? vddFallback = null;
        uint index = 0;
        var dd = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };
        while (PInvoke.EnumDisplayDevices(null, index++, ref dd, 0))
        {
            const uint attachedToDesktop = 0x00000001;
            if ((dd.StateFlags & attachedToDesktop) != 0)
            {
                string name = dd.DeviceName.ToString();
                if (string.Equals(name, preferredName, StringComparison.OrdinalIgnoreCase))
                    return name;
                string desc = dd.DeviceString.ToString();
                if (desc.Contains("Virtual Display Driver", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("MttVDD", StringComparison.OrdinalIgnoreCase))
                {
                    vddFallback = name;
                }
            }
            dd = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };
        }
        return vddFallback;
    }

    private static unsafe bool ChangeResolutionAndPosition(string deviceName, uint widthPx, uint heightPx)
    {
        // 将虚拟屏放置在主屏左上方隔离区（X = -widthPx, Y = 0），避开副屏右侧/下方 DPI 溢出象限，
        // 防止第 2 屏上非 Per-Monitor V2 应用的输入法候选框坐标越界后落入虚拟第 3 屏。
        var dm = new DEVMODEW
        {
            dmSize = (ushort)sizeof(DEVMODEW),
            dmFields = DEVMODE_FIELD_FLAGS.DM_POSITION |
                       DEVMODE_FIELD_FLAGS.DM_PELSWIDTH |
                       DEVMODE_FIELD_FLAGS.DM_PELSHEIGHT,
            dmPelsWidth = widthPx,
            dmPelsHeight = heightPx
        };
        dm.Anonymous1.Anonymous2.dmPosition = new POINTL { x = -(int)widthPx, y = 0 };

        var stage = PInvoke.ChangeDisplaySettingsEx(
            deviceName,
            dm,
            CDS_TYPE.CDS_UPDATEREGISTRY | CDS_TYPE.CDS_NORESET,
            null);
        var commit = PInvoke.ChangeDisplaySettingsEx(
            null,
            (DEVMODEW?)null,
            CDS_TYPE.CDS_RESET,
            null);
        return stage == DISP_CHANGE.DISP_CHANGE_SUCCESSFUL && commit == DISP_CHANGE.DISP_CHANGE_SUCCESSFUL;
    }

    private static unsafe RectD? QueryMonitorRect(string deviceName, bool workAreaOnly)
    {
        RectD? found = null;
        PInvoke.EnumDisplayMonitors(default(HDC), (RECT?)null, (hMonitor, _, _, _) =>
        {
            var mi = new MONITORINFOEXW();
            mi.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
            if (PInvoke.GetMonitorInfo(hMonitor, (MONITORINFO*)&mi))
            {
                string name = mi.szDevice.ToString();
                if (string.Equals(name, deviceName, StringComparison.OrdinalIgnoreCase))
                {
                    var r = workAreaOnly ? mi.monitorInfo.rcWork : mi.monitorInfo.rcMonitor;
                    found = new RectD(r.left, r.top, r.right - r.left, r.bottom - r.top);
                    return false;
                }
            }
            return true;
        }, 0);

        return found;
    }
}
