using System.Threading;
using System.Windows;
using SnugWin.App.Logging;
using SnugWin.App.Tray;

namespace SnugWin.App;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private FileLogger? _logger;
    private AppController? _controller;
    private TrayController? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstanceMutex = new Mutex(true, @"Local\SnugWin.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);
        _logger = new FileLogger();
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            _logger?.Error("未捕获域异常", args.ExceptionObject as Exception);
        DispatcherUnhandledException += (_, args) =>
        {
            _logger?.Error("未捕获 UI 异常", args.Exception);
            args.Handled = true;
        };

        _controller = new AppController(_logger);
        _tray = new TrayController(_controller, _logger);
        _controller.Start();

        if (e.Args.Contains("--preview-phone", StringComparer.OrdinalIgnoreCase))
        {
            _ = _controller.EnsureScreenSafeAsync();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _controller?.Dispose();
        if (_singleInstanceMutex is not null)
        {
            try { _singleInstanceMutex.ReleaseMutex(); } catch { }
            _singleInstanceMutex.Dispose();
        }
        base.OnExit(e);
    }
}
