using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SnugWin.Core;
using SnugWin.Core.Abstractions;
using SnugWin.Core.PhoneScreen;
using TinyPinyin;

namespace SnugWin.App.PhoneUI;

public partial class PhoneHomeWindow : Window
{
    private readonly AppController _controller;
    private IReadOnlyList<WindowInfo> _allWindows = [];
    private IReadOnlyList<InstalledAppEntry> _allApps = [];
    private string _lastWindowsSignature = string.Empty;
    private bool _showingAllApps;
    private bool _appsLoaded;
    private System.Windows.Point? _touchDownPoint;

    public PhoneHomeWindow(AppController controller)
    {
        InitializeComponent();
        _controller = controller;
        _controller.WindowListChanged += () =>
        {
            if (IsVisible && !_showingAllApps)
            {
                Dispatcher.InvokeAsync(async () => await RefreshListAsync());
            }
        };
        IsVisibleChanged += async (_, _) =>
        {
            if (IsVisible && !_showingAllApps)
            {
                await RefreshListAsync();
            }
        };
    }

    public async Task RefreshListAsync()
    {
        var windows = await Task.Run(() => _controller.WindowService.ListStandardWindows());
        string signature = string.Join("|", windows.Select(w => $"{w.Handle}:{w.Title}"));
        if (signature == _lastWindowsSignature) return;

        _lastWindowsSignature = signature;
        _allWindows = windows;
        ApplyFilter();
    }

    private async Task EnsureAppsLoadedAsync()
    {
        if (_appsLoaded) return;
        _appsLoaded = true;
        _allApps = await Task.Run(AppCatalogService.GetOrScanStartMenuApps);
        ApplyFilter();
    }

    public void ShowOnBounds(RectD bounds)
    {
        // PerMonitorV2 进程下使用物理主屏尺寸判断，避免与 WinForms 逻辑坐标混用
        int primaryW = GetSystemMetrics(0 /* SM_CXSCREEN */);
        int primaryH = GetSystemMetrics(1 /* SM_CYSCREEN */);
        if (bounds.X >= 0 && bounds.X < primaryW &&
            bounds.Y >= 0 && bounds.Y < primaryH)
        {
            return;
        }

        if (!IsVisible) Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        NativeWindowMove(hwnd, (int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height);

        uint windowDpi = GetDpiForWindow(hwnd);
        double dpiScale = windowDpi > 0 ? windowDpi / 96.0 : VisualTreeHelper.GetDpi(this).DpiScaleX;
        double logicalWidth = bounds.Width / Math.Max(1.0, dpiScale);
        double factor = Math.Clamp(logicalWidth / ScreenFit.DesignWidth, 1.0, 2.2);
        UiScale.ScaleX = factor;
        UiScale.ScaleY = factor;

        OrientationButton.Content = _controller.Config.IsLandscape ? "竖屏" : "横屏";
        _ = RefreshListAsync();
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private static void NativeWindowMove(IntPtr hwnd, int x, int y, int w, int h)
    {
        SetWindowPos(hwnd, new IntPtr(-1), x, y, w, h, 0x0010);
        SetWindowPos(hwnd, new IntPtr(-2), x, y, w, h, 0x0010 | 0x0001 | 0x0002);
    }

    private void ApplyFilter()
    {
        string query = SearchBox.Text.Trim();
        if (_showingAllApps)
        {
            AllAppsList.ItemsSource = string.IsNullOrEmpty(query)
                ? _allApps
                : _allApps.Where(a => Matches(a.Name, query)).ToList();
        }
        else
        {
            WindowList.ItemsSource = string.IsNullOrEmpty(query)
                ? _allWindows
                : _allWindows.Where(w => Matches(w.ProcessName, query) || Matches(w.Title, query)).ToList();
        }
    }

    private static bool Matches(string text, string query)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (text.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;

        string pinyin = PinyinHelper.GetPinyin(text, string.Empty);
        if (pinyin.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;

        string initials = string.Concat(text.Select(c =>
            PinyinHelper.IsChinese(c) ? PinyinHelper.GetPinyin(c)[0] : c));
        return initials.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private async void OnTabRunningClick(object sender, RoutedEventArgs e)
    {
        _showingAllApps = false;
        WindowList.Visibility = Visibility.Visible;
        AllAppsList.Visibility = Visibility.Collapsed;
        TabRunningBtn.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x3A, 0x3C));
        TabRunningBtn.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0xF5, 0xF7));
        TabAllBtn.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1C, 0x1C, 0x1E));
        TabAllBtn.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xAE, 0xAE, 0xB2));
        await RefreshListAsync();
    }

    private async void OnTabAllClick(object sender, RoutedEventArgs e)
    {
        _showingAllApps = true;
        WindowList.Visibility = Visibility.Collapsed;
        AllAppsList.Visibility = Visibility.Visible;
        TabAllBtn.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3A, 0x3A, 0x3C));
        TabAllBtn.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF5, 0xF5, 0xF7));
        TabRunningBtn.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x1C, 0x1C, 0x1E));
        TabRunningBtn.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xAE, 0xAE, 0xB2));
        await EnsureAppsLoadedAsync();
        ApplyFilter();
    }

    private async void OnWindowSelected(object sender, SelectionChangedEventArgs e)
    {
        if (WindowList.SelectedItem is not WindowInfo info) return;
        WindowList.SelectedItem = null;
        await PlaceWithNoticeAsync(info.Handle);
    }

    private async Task PlaceWithNoticeAsync(long handle)
    {
        bool ok = await _controller.PlaceWindowAsync(handle);
        if (!ok && _controller.Desk.LastNotice == PhoneDeskNotice.WindowUnresponsive)
        {
            NoticeBanner.Text = "无法移动该窗口：目标程序可能是管理员权限，请开启「开机以最高权限静默自启」或以管理员身份运行 SnugWin。";
            NoticeBanner.Visibility = Visibility.Visible;
        }
        else
        {
            NoticeBanner.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnCloseWindowClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is System.Windows.Controls.Button { Tag: long handle })
        {
            _controller.WindowService.CloseWindow(handle);
            await Task.Delay(300);
            _lastWindowsSignature = string.Empty;
            await RefreshListAsync();
        }
    }

    private async void OnAppSelected(object sender, SelectionChangedEventArgs e)
    {
        if (AllAppsList.SelectedItem is not InstalledAppEntry app) return;
        AllAppsList.SelectedItem = null;
        await _controller.LaunchAndPlaceAsync(app);
    }

    private void OnListPreviewTouchDown(object sender, TouchEventArgs e)
    {
        if (sender is IInputElement el)
            _touchDownPoint = e.GetTouchPoint(el).Position;
    }

    private async void OnListPreviewTouchUp(object sender, TouchEventArgs e)
    {
        if (_touchDownPoint is not { } start || sender is not FrameworkElement root)
            return;
        _touchDownPoint = null;

        var end = e.GetTouchPoint(root).Position;
        if ((end - start).Length > 18) return;

        var hit = VisualTreeHelper.HitTest(root, end)?.VisualHit;
        while (hit is not null && hit is not ListBoxItem)
            hit = VisualTreeHelper.GetParent(hit);

        if (hit is not ListBoxItem item) return;

        if (item.DataContext is WindowInfo win)
        {
            e.Handled = true;
            await PlaceWithNoticeAsync(win.Handle);
        }
        else if (item.DataContext is InstalledAppEntry app)
        {
            e.Handled = true;
            await _controller.LaunchAndPlaceAsync(app);
        }
    }

    private async void OnToggleOrientationClick(object sender, RoutedEventArgs e)
    {
        await _controller.SetLandscapeAsync(!_controller.Config.IsLandscape);
    }

    private async void OnDismissClick(object sender, RoutedEventArgs e)
    {
        await _controller.RetireScreenSafeAsync();
        Hide();
    }
}
