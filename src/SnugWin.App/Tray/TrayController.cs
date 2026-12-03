using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using SnugWin.App.Logging;
using SnugWin.App.PhoneUI;
using SnugWin.App.Settings;

namespace SnugWin.App.Tray;

public sealed class TrayController : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly AppController _controller;
    private readonly FileLogger _logger;
    private SettingsWindow? _settingsWindow;
    private PhoneHomeWindow? _phoneHomeWindow;

    public TrayController(AppController controller, FileLogger logger)
    {
        _controller = controller;
        _logger = logger;
        _controller.StateChanged += OnControllerStateChanged;

        var menu = new ContextMenuStrip();
        menu.Items.Add("打开设置", null, (_, _) => ShowSettings());
        menu.Items.Add("回到 App 资源库", null, async (_, _) => await _controller.ShowListAsync());
        menu.Items.Add("将当前应用放回主屏", null, async (_, _) => await _controller.PutBackAsync());
        menu.Items.Add("切换键盘半屏避让", null, async (_, _) => await _controller.ToggleKeyboardAvoidanceAsync());
        menu.Items.Add("手动开启手机屏", null, async (_, _) => await _controller.EnsureScreenSafeAsync());
        menu.Items.Add("关闭手机屏并还原窗口", null, async (_, _) => await _controller.RetireScreenSafeAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("打开日志目录", null, (_, _) => Process.Start("explorer.exe", _logger.LogDirectory));
        menu.Items.Add("退出 SnugWin", null, (_, _) => System.Windows.Application.Current.Shutdown());

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "SnugWin - CrossDesk 手机工作区",
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.DoubleClick += (_, _) => ShowSettings();
    }

    private void OnControllerStateChanged()
    {
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                SyncPhoneWindows();
            }
            catch (Exception ex)
            {
                _logger.Error("SyncPhoneWindows 异常", ex);
            }
        });
    }

    private void SyncPhoneWindows()
    {
        var displayId = _controller.Desk.ActiveDisplay;
        if (displayId is null)
        {
            _phoneHomeWindow?.Hide();
            return;
        }

        var workArea = _controller.DisplayService.GetWorkArea(displayId.Value);
        _logger.Info($"SyncPhoneWindows: display={displayId.Value.Value}, workArea={workArea}");
        if (workArea is null) return;

        _phoneHomeWindow ??= new PhoneHomeWindow(_controller);

        var effectiveArea = _controller.Desk.EffectiveWorkArea(workArea.Value);
        if (_controller.Desk.ListVisible)
        {
            _phoneHomeWindow.ShowOnBounds(effectiveArea);
        }
        else
        {
            _phoneHomeWindow.Hide();
        }
    }

    public void ShowSettings()
    {
        if (_settingsWindow is null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(_controller);
            _settingsWindow.Show();
        }
        else
        {
            _settingsWindow.Activate();
        }
    }

    public void Dispose()
    {
        _controller.StateChanged -= OnControllerStateChanged;
        _phoneHomeWindow?.Close();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}
