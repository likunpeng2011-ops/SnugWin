using System.IO;
using SnugWin.Core;
using SnugWin.Core.Abstractions;
using SnugWin.Core.Config;
using SnugWin.Core.Persistence;
using SnugWin.Core.PhoneScreen;
using SnugWin.Core.Session;
using SnugWin.Platform.Display;
using SnugWin.Platform.Input;
using SnugWin.Platform.Sensing;
using SnugWin.Platform.Touch;
using SnugWin.Platform.Window;

namespace SnugWin.App;

public sealed class AppController : IDisposable
{
    private readonly ISnugLogger _logger;
    private readonly CrossDeskSensor _crossDeskSensor;
    private readonly WinEventWatcher _winEvents;
    private readonly RemoteSession _session;
    private readonly PhoneDesk _desk;
    private readonly TouchTap _touchTap;
    private readonly IWindowService _windowService;
    private readonly IDisplayService _displayService;
    private readonly System.Threading.Timer _pollTimer;
    private readonly SemaphoreSlim _deskLock = new(1, 1);
    private int _pollRunning;
    private DateTimeOffset _lastListNotify = DateTimeOffset.MinValue;

    public AppConfig Config { get; }
    public PhoneDesk Desk => _desk;
    public IWindowService WindowService => _windowService;
    public IDisplayService DisplayService => _displayService;
    public event Action? StateChanged;
    public event Action? WindowListChanged;

    public AppController(ISnugLogger logger, IVirtualDisplayDriver? vddDriver = null)
    {
        _logger = logger;
        Config = ConfigStore.Load();
        _crossDeskSensor = new CrossDeskSensor();
        _winEvents = new WinEventWatcher();
        _session = new RemoteSession(logger);
        _windowService = new WindowService(logger);
        _displayService = new PhoneDisplayService(vddDriver ?? new MttVddDriver(logger), logger);
        var zoomService = new ZoomService(logger);

        string dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnugWin");
        var restoreStore = new JsonRestoreStore(Path.Combine(dataDir, "phone-screen.json"));

        _desk = new PhoneDesk(_displayService, _windowService, zoomService, restoreStore, logger);
        _touchTap = new TouchTap(logger);

        _pollTimer = new System.Threading.Timer(_ => OnPollTick(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start()
    {
        _logger.Info("SnugWin 启动，检查异常退出还原记录");
        _desk.Recover();
        // 启动时自动挂载隔离在主屏左侧的虚拟第 3 屏并固定 App 资源库首页，避免断连后需手动开启
        _ = EnsureScreenSafeAsync(manual: true);

        _winEvents.WindowShown += hwnd => _ = HandleWindowShownAsync(hwnd);
        _winEvents.WindowMoved += hwnd => _ = HandleWindowMovedAsync(hwnd);
        _winEvents.WindowClosedOrMinimized += hwnd => _ = HandleWindowClosedOrMinimizedAsync(hwnd);
        _winEvents.WindowTopologyChanged += OnWindowTopologyChanged;
        _winEvents.Start();

        PhoneUI.AppCatalogService.PrewarmInBackground();

        // 低频兜底定时器（2s）用于 CrossDesk 会话状态校验
        _pollTimer.Change(2000, 2000);
    }

    private async Task HandleWindowClosedOrMinimizedAsync(long hwnd)
    {
        if (_desk.Placed?.Handle != hwnd || _desk.ListVisible)
            return;

        await _deskLock.WaitAsync();
        try
        {
            if (_desk.Placed?.Handle != hwnd || _desk.ListVisible)
                return;

            var info = _windowService.GetWindow(hwnd);
            if (info is null || info.IsMinimized)
            {
                if (info is null)
                    await _desk.PutBackPlacedAsync();
                else
                    await _desk.ShowListAsync();

                if (_desk.ActiveDisplay is { } id)
                    UpdateTouchRegion(id);
                StateChanged?.Invoke();
            }
        }
        finally
        {
            _deskLock.Release();
        }
    }

    private async Task HandleWindowMovedAsync(long hwnd)
    {
        if (_desk.Placed?.Handle != hwnd || _desk.ListVisible || _desk.KeyboardAvoidanceActive)
            return;

        await _deskLock.WaitAsync();
        try
        {
            _desk.SnapBackIfDrifted(hwnd);
        }
        finally
        {
            _deskLock.Release();
        }
    }

    private void OnWindowTopologyChanged()
    {
        var now = DateTimeOffset.UtcNow;
        if ((now - _lastListNotify).TotalSeconds < 1.0) return;
        _lastListNotify = now;
        WindowListChanged?.Invoke();
    }

    private async Task HandleWindowShownAsync(long hwnd)
    {
        if (_desk.ActiveDisplay is null || _desk.ListVisible) return;
        await _deskLock.WaitAsync();
        try
        {
            _desk.TryFollowPopup(hwnd);
        }
        catch (Exception ex)
        {
            _logger.Warn($"弹窗跟随异常: {ex.Message}");
        }
        finally
        {
            _deskLock.Release();
        }
    }

    private void OnPollTick()
    {
        if (Interlocked.CompareExchange(ref _pollRunning, 1, 0) != 0)
            return;

        try
        {
            var now = DateTimeOffset.UtcNow;
            var signals = _crossDeskSensor.Sample();
            var transitions = _session.Update(signals, now);

            foreach (var tr in transitions)
            {
                if (tr is SessionTransition.Began && _desk.ActiveDisplay is null && !_desk.Dismissed)
                {
                    _ = EnsureScreenSafeAsync(manual: true);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error("轮询状态异常", ex);
        }
        finally
        {
            Volatile.Write(ref _pollRunning, 0);
        }
    }

    public async Task EnsureScreenSafeAsync(bool manual = true)
    {
        await _deskLock.WaitAsync();
        try
        {
            _session.NoteSelfInducedChange(DateTimeOffset.UtcNow);
            var fit = ScreenFit.FromPhone(Config.Phone.Screen);
            if (await _desk.EnsureScreenAsync(fit) && _desk.ActiveDisplay is { } id)
            {
                UpdateTouchRegion(id);
                StateChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            _logger.Error("创建虚拟手机屏失败", ex);
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task RetireScreenSafeAsync()
    {
        await _deskLock.WaitAsync();
        try
        {
            _session.NoteSelfInducedChange(DateTimeOffset.UtcNow);
            _touchTap.SetRegion(null);
            _touchTap.Stop();
            await _desk.RetireAsync();
            StateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            _logger.Error("撤除虚拟手机屏失败", ex);
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task<bool> PlaceWindowAsync(long handle)
    {
        await _deskLock.WaitAsync();
        try
        {
            int zoomSteps = Config.DefaultZoomSteps;
            var target = _windowService.GetWindow(handle);
            if (target is not null && Config.AppZoomSteps.TryGetValue(target.ProcessName, out int remembered))
            {
                zoomSteps = remembered;
            }

            bool ok = await _desk.PlaceWindowAsync(handle, zoomSteps);
            if (ok && _desk.ActiveDisplay is { } id)
            {
                if (target is not null && !Config.AppZoomSteps.ContainsKey(target.ProcessName))
                {
                    Config.AppZoomSteps[target.ProcessName] = zoomSteps;
                    ConfigStore.Save(Config);
                }
                UpdateTouchRegion(id);
            }
            StateChanged?.Invoke();
            return ok;
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task<bool> SwitchToPreviousAsync()
    {
        await _deskLock.WaitAsync();
        try
        {
            bool ok = await _desk.SwitchToPreviousAsync();
            if (ok && _desk.ActiveDisplay is { } id)
            {
                UpdateTouchRegion(id);
            }
            StateChanged?.Invoke();
            return ok;
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task PutBackAsync()
    {
        await _deskLock.WaitAsync();
        try
        {
            await _desk.PutBackPlacedAsync();
            if (_desk.ActiveDisplay is { } id)
            {
                UpdateTouchRegion(id);
            }
            StateChanged?.Invoke();
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task SetLandscapeAsync(bool landscape)
    {
        await _deskLock.WaitAsync();
        try
        {
            Config.IsLandscape = landscape;
            ConfigStore.Save(Config);
            if (_desk.ActiveDisplay is { } id)
            {
                _session.NoteSelfInducedChange(DateTimeOffset.UtcNow);
                var fit = ScreenFit.FromPhone(Config.Phone.Screen);
                await _displayService.ReshapeAsync(id, fit, landscape);
                UpdateTouchRegion(id);
                StateChanged?.Invoke();
            }
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task ToggleKeyboardAvoidanceAsync()
    {
        await _deskLock.WaitAsync();
        try
        {
            _desk.ToggleKeyboardAvoidance();
            StateChanged?.Invoke();
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task SetAutoKeyboardAvoidanceAsync(bool active)
    {
        await _deskLock.WaitAsync();
        try
        {
            if (_desk.SetAutoKeyboardAvoidance(active))
            {
                StateChanged?.Invoke();
            }
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task ShowListAsync()
    {
        await _deskLock.WaitAsync();
        try
        {
            await _desk.ShowListAsync();
            if (_desk.ActiveDisplay is { } id)
            {
                UpdateTouchRegion(id);
            }
            StateChanged?.Invoke();
        }
        finally
        {
            _deskLock.Release();
        }
    }

    public async Task LaunchAndPlaceAsync(SnugWin.App.PhoneUI.InstalledAppEntry entry)
    {
        var beforeHandles = _windowService.ListStandardWindows().Select(w => w.Handle).ToHashSet();
        if (!SnugWin.App.PhoneUI.AppCatalogService.LaunchApp(entry)) return;

        for (int i = 0; i < 30; i++)
        {
            await Task.Delay(250);
            var newlyOpened = _windowService.ListStandardWindows()
                .FirstOrDefault(w => !beforeHandles.Contains(w.Handle));
            if (newlyOpened is not null)
            {
                await PlaceWindowAsync(newlyOpened.Handle);
                return;
            }
        }
    }

    public void RefreshTouchRegion()
    {
        if (_desk.ActiveDisplay is { } id)
        {
            UpdateTouchRegion(id);
        }
        else
        {
            _touchTap.SetRegion(null);
            _touchTap.Stop();
        }
    }

    private void UpdateTouchRegion(DisplayId id)
    {
        // App 资源库首页显示期间暂停拦截重放，确保 CrossDesk 开启隐私屏时也能直接点击打开应用
        if (!Config.TouchTranslationEnabled || _desk.ListVisible)
        {
            _touchTap.SetRegion(null);
            _touchTap.Stop();
            return;
        }
        _touchTap.Start();
        var bounds = _displayService.GetBounds(id);
        _touchTap.SetRegion(bounds is { } b ? ScreenFit.CreateTouchRegion(b) : null, TouchTapMode.CrossDesk);
    }

    public void Dispose()
    {
        _pollTimer.Dispose();
        _winEvents.Dispose();
        _crossDeskSensor.Dispose();
        _touchTap.Dispose();
        _desk.RetireAsync().GetAwaiter().GetResult();
        _deskLock.Dispose();
    }
}
