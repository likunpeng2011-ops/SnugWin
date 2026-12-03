using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnugWin.App.PhoneUI;

public sealed record InstalledAppEntry(string Name, string ShortcutPath, ImageSource? Icon);

public static class AppCatalogService
{
    private static readonly ConcurrentDictionary<string, ImageSource?> IconCache = new(StringComparer.OrdinalIgnoreCase);
    private static volatile IReadOnlyList<InstalledAppEntry>? _cachedApps;

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    public static void PrewarmInBackground()
    {
        if (_cachedApps is not null) return;
        _ = Task.Run(() => _cachedApps ??= ScanStartMenuApps());
    }

    public static IReadOnlyList<InstalledAppEntry> GetOrScanStartMenuApps() =>
        _cachedApps ??= ScanStartMenuApps();

    public static IReadOnlyList<InstalledAppEntry> ScanStartMenuApps()
    {
        var dirs = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs)
        };

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var apps = new List<InstalledAppEntry>();

        foreach (var dir in dirs)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

            foreach (var lnk in Directory.EnumerateFiles(dir, "*.lnk", SearchOption.AllDirectories))
            {
                string name = Path.GetFileNameWithoutExtension(lnk);
                if (name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("卸载", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("GameViewer", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("SnugWin", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (seen.Add(name))
                    apps.Add(new InstalledAppEntry(name, lnk, GetCachedIcon(lnk)));
            }
        }

        return apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static ImageSource? GetCachedIcon(string shortcutPath)
    {
        return IconCache.GetOrAdd(shortcutPath, path =>
        {
            try
            {
                using var icon = Icon.ExtractAssociatedIcon(path);
                if (icon is null) return null;
                var bmp = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                bmp.Freeze(); // 跨线程安全且零拷贝渲染
                return bmp;
            }
            catch
            {
                return null;
            }
        });
    }

    public static bool LaunchApp(InstalledAppEntry entry)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = entry.ShortcutPath,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
