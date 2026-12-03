using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using SnugWin.Core.Config;
using SnugWin.Core.PhoneScreen;
using SnugWin.Platform.AutoStart;

namespace SnugWin.App.Settings;

public partial class SettingsWindow : Window
{
    private readonly AppController _controller;
    private readonly PhoneCatalog _catalog;
    private readonly AutoStartService _autoStart = new();
    private bool _initializing = true;

    public SettingsWindow(AppController controller)
    {
        InitializeComponent();
        _controller = controller;

        var jsonPath = Path.Combine(AppContext.BaseDirectory, "assets", "phone-models.json");
        _catalog = File.Exists(jsonPath) ? PhoneCatalog.LoadFromFile(jsonPath) : PhoneCatalog.Empty;

        PhoneModelCombo.ItemsSource = _catalog.Models;
        PhoneModelCombo.DisplayMemberPath = nameof(PhoneModel.Id);
        PhoneModelCombo.SelectedItem = _catalog.FindModel(_controller.Config.Phone.Model ?? string.Empty);

        CustomWidthBox.Text = _controller.Config.Phone.Screen.Width.ToString();
        CustomHeightBox.Text = _controller.Config.Phone.Screen.Height.ToString();

        ZoomStepsCombo.ItemsSource = Enumerable.Range(0, 9).ToList();
        ZoomStepsCombo.SelectedItem = _controller.Config.DefaultZoomSteps;

        TouchCheckBox.IsChecked = _controller.Config.TouchTranslationEnabled;
        LandscapeCheckBox.IsChecked = _controller.Config.IsLandscape;
        AutoCreateCheckBox.IsChecked = _controller.Config.AutoCreateOnPhoneConnect;
        AutoStartCheckBox.IsChecked = _autoStart.IsEnabled();

        var fit = ScreenFit.FromPhone(_controller.Config.Phone.Screen);
        StatusText.Text = $"当前目标竖屏基准：{fit}（含 {_catalog.Models.Count} 款预设机型，CrossDesk 手机端建议选绝对鼠标）";
        _initializing = false;
    }

    private void OnPhoneModelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || PhoneModelCombo.SelectedItem is not PhoneModel model) return;
        _controller.Config.Phone = PhoneChoice.FromModel(model);
        CustomWidthBox.Text = model.Screen.Width.ToString();
        CustomHeightBox.Text = model.Screen.Height.ToString();
        ConfigStore.Save(_controller.Config);
        var fit = ScreenFit.FromPhone(_controller.Config.Phone.Screen);
        StatusText.Text = $"已切换机型：{model.Id} → 基准分辨率 {fit}";
    }

    private void OnApplyCustomClick(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(CustomWidthBox.Text.Trim(), out int w) ||
            !int.TryParse(CustomHeightBox.Text.Trim(), out int h) ||
            PhoneScreenSpec.Custom(w, h) is not { } spec)
        {
            StatusText.Text = "自定义分辨率无效，请输入 1～20000 的正整数。";
            return;
        }

        _initializing = true;
        PhoneModelCombo.SelectedItem = null;
        _initializing = false;

        _controller.Config.Phone = new PhoneChoice(null, spec);
        ConfigStore.Save(_controller.Config);
        var fit = ScreenFit.FromPhone(spec);
        StatusText.Text = $"已应用自定义比例 {spec.Width}×{spec.Height} → 基准 {fit}";
    }

    private void OnZoomChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || ZoomStepsCombo.SelectedItem is not int steps) return;
        _controller.Config.DefaultZoomSteps = steps;
        ConfigStore.Save(_controller.Config);
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _controller.Config.TouchTranslationEnabled = TouchCheckBox.IsChecked == true;
        _controller.Config.AutoCreateOnPhoneConnect = AutoCreateCheckBox.IsChecked == true;
        ConfigStore.Save(_controller.Config);
        _controller.RefreshTouchRegion();
    }

    private async void OnLandscapeChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool landscape = LandscapeCheckBox.IsChecked == true;
        await _controller.SetLandscapeAsync(landscape);
        StatusText.Text = landscape ? "已切换为横屏模式" : "已切换为竖屏模式";
    }

    private void OnAutoStartChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool enable = AutoStartCheckBox.IsChecked == true;
        string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
        if (string.IsNullOrEmpty(exePath)) return;

        bool ok = enable ? _autoStart.EnableAutoStart(exePath) : _autoStart.DisableAutoStart();
        if (!ok)
        {
            _initializing = true;
            AutoStartCheckBox.IsChecked = !enable;
            _initializing = false;
            StatusText.Text = "注册/取消最高权限计划任务失败（需以管理员身份运行一次 SnugWin）。";
        }
        else
        {
            StatusText.Text = enable ? "已开启开机最高权限静默自启" : "已关闭开机自启";
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
