using System.Diagnostics;
using SnugWin.Core.Abstractions;

namespace SnugWin.Platform.AutoStart;

/// <summary>
/// 通过 Windows 任务计划程序注册“登录时以最高权限静默启动”，解决 UIPI 权限隔离且免弹 UAC。
/// </summary>
public sealed class AutoStartService(ISnugLogger? logger = null)
{
    private const string TaskName = "SnugWinAutoStart";

    public bool EnableAutoStart(string exePath)
    {
        string args = $"/Create /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\"\" /SC ONLOGON /RL HIGHEST /F";
        return RunSchtasks(args);
    }

    public bool DisableAutoStart()
    {
        string args = $"/Delete /TN \"{TaskName}\" /F";
        return RunSchtasks(args);
    }

    public bool IsEnabled()
    {
        string args = $"/Query /TN \"{TaskName}\"";
        return RunSchtasks(args);
    }

    private bool RunSchtasks(string arguments)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            proc?.WaitForExit(5000);
            return proc?.ExitCode == 0;
        }
        catch (Exception ex)
        {
            logger?.Warn($"schtasks 执行失败: {ex.Message}");
            return false;
        }
    }
}
