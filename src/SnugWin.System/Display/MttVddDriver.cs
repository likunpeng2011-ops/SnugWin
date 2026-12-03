using System.Xml.Linq;
using SnugWin.Core.Abstractions;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace SnugWin.Platform.Display;

/// <summary>
/// 对接已安装的 Virtual-Display-Driver (MttVDD)：
/// 直接复用驱动挂载的虚拟显示器，并通过标准 Win32 ChangeDisplaySettingsEx 挂载/摘除桌面拓扑。
/// 注意：不向 MttVDD 命名管道发送未定界指令，避免触发 WUDFHost.exe (0xc0000409) 驱动宿主崩溃。
/// </summary>
public sealed class MttVddDriver(ISnugLogger? logger = null) : IVirtualDisplayDriver
{
    public Task<string> AddVirtualDisplayAsync(int widthPx, int heightPx, CancellationToken ct = default)
    {
        TryEnsurePortraitResolutionInConfig(widthPx, heightPx);

        var (attached, all) = SnapshotDisplays();
        var vdd = FindVddDevice(attached) ?? FindVddDevice(all);

        if (vdd is null)
        {
            throw new InvalidOperationException(
                "未检测到 Virtual Display Driver 虚拟屏，请确认已安装 MttVDD 且 vdd_settings.xml 中 monitors/count >= 1。");
        }

        logger?.Info($"MttVDD 已定位虚拟显示器：{vdd}（当前已挂载={attached.ContainsKey(vdd)}）");
        return Task.FromResult(vdd);
    }

    public unsafe Task RemoveVirtualDisplayAsync(string deviceName, CancellationToken ct = default)
    {
        // 通过标准 Win32 空分辨率模式从桌面拓扑摘除虚拟屏，避免非远控期间影响主/副屏输入法与鼠标边界，
        // 同时不触碰 MttVDD 命名管道以防 WUDFHost 崩溃。
        var dm = new DEVMODEW
        {
            dmSize = (ushort)sizeof(DEVMODEW),
            dmFields = DEVMODE_FIELD_FLAGS.DM_POSITION | DEVMODE_FIELD_FLAGS.DM_PELSWIDTH | DEVMODE_FIELD_FLAGS.DM_PELSHEIGHT,
            dmPelsWidth = 0,
            dmPelsHeight = 0
        };
        dm.Anonymous1.Anonymous2.dmPosition = new Windows.Win32.Foundation.POINTL { x = 0, y = 0 };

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

        logger?.Info($"已从桌面拓扑摘除虚拟手机屏 {deviceName} (stage={stage}, commit={commit})");
        return Task.CompletedTask;
    }

    private static string? FindVddDevice(Dictionary<string, string> displays) =>
        displays.FirstOrDefault(kv =>
            kv.Value.Contains("Virtual Display Driver", StringComparison.OrdinalIgnoreCase) ||
            kv.Value.Contains("MttVDD", StringComparison.OrdinalIgnoreCase)).Key;

    private static unsafe (Dictionary<string, string> Attached, Dictionary<string, string> All) SnapshotDisplays()
    {
        var attached = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        uint index = 0;
        var dd = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };

        while (PInvoke.EnumDisplayDevices(null, index++, ref dd, 0))
        {
            const uint attachedToDesktop = 0x00000001;
            string name = dd.DeviceName.ToString();
            string desc = dd.DeviceString.ToString();
            all[name] = desc;
            if ((dd.StateFlags & attachedToDesktop) != 0)
            {
                attached[name] = desc;
            }
            dd = new DISPLAY_DEVICEW { cb = (uint)sizeof(DISPLAY_DEVICEW) };
        }

        return (attached, all);
    }

    private void TryEnsurePortraitResolutionInConfig(int widthPx, int heightPx)
    {
        if (widthPx <= 0 || heightPx <= 0) return;

        const string configPath = @"C:\VirtualDisplayDriver\vdd_settings.xml";
        if (!File.Exists(configPath)) return;

        try
        {
            var doc = XDocument.Load(configPath);
            var resolutions = doc.Root?.Element("resolutions");
            if (resolutions is null) return;

            bool exists = resolutions.Elements("resolution").Any(r =>
                int.TryParse(r.Element("width")?.Value, out int w) &&
                int.TryParse(r.Element("height")?.Value, out int h) &&
                w == widthPx && h == heightPx);

            if (exists) return;

            resolutions.Add(new XElement("resolution",
                new XElement("width", widthPx),
                new XElement("height", heightPx),
                new XElement("refresh_rate", 60)));
            doc.Save(configPath);
            logger?.Info($"已向 vdd_settings.xml 自动补充竖屏分辨率 {widthPx}x{heightPx}");
        }
        catch (Exception ex)
        {
            logger?.Warn($"补充 vdd_settings.xml 分辨率失败（将使用现有最接近档位）: {ex.Message}");
        }
    }
}
