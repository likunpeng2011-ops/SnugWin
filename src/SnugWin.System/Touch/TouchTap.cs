using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SnugWin.Core;
using SnugWin.Core.Abstractions;
using SnugWin.Core.Touch;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace SnugWin.Platform.Touch;

public enum TouchTapMode
{
    Direct,
    CrossDesk
}

/// <summary>
/// 在独立高优先级线程挂载 WH_MOUSE_LL 钩子，仅接管落入手机屏区域内的鼠标事件。
/// </summary>
public sealed class TouchTap : IDisposable
{
    private const uint LlmhfInjected = 0x00000001;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmMouseMove = 0x0200;
    private const uint WmQuit = 0x0012;
    private const ulong MiWpSignatureMask = 0xFFFFFF00;
    private const ulong MiWpSignature = 0xFF515700;
    private static readonly nuint SelfTag = new(0x534E5547); // "SNUG"
    private int _touchLogCount;
    private int _clickLogCount;

    private readonly TouchTranslator _translator = new();
    private readonly CrossDeskTouchNormalizer _crossDeskNormalizer = new();
    private readonly ISnugLogger? _logger;
    private readonly object _regionLock = new();
    private TouchRegion? _region;
    private TouchTapMode _mode = TouchTapMode.Direct;
    private bool _leftButtonDown;

    private Thread? _hookThread;
    private uint _hookThreadId;
    private HHOOK _hookHandle;
    private HOOKPROC? _hookProcDelegate;
    private Timer? _momentumTimer;
    private BlockingCollection<(IReadOnlyList<TouchCommand> Commands, int X, int Y)>? _injectQueue;
    private Thread? _injectThread;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public TouchTap(ISnugLogger? logger = null)
    {
        _logger = logger;
    }

    public void SetRegion(TouchRegion? region, TouchTapMode mode = TouchTapMode.Direct)
    {
        lock (_regionLock)
        {
            _region = region;
            _mode = mode;
            if (region is null)
                _leftButtonDown = false;
        }
    }

    public void Start()
    {
        if (_hookThread is not null) return;

        _injectQueue = new BlockingCollection<(IReadOnlyList<TouchCommand> Commands, int X, int Y)>(boundedCapacity: 256);
        _injectThread = new Thread(RunInjectLoop)
        {
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
            Name = "SnugWin-InputInjector"
        };
        _injectThread.Start();

        using var ready = new ManualResetEventSlim(false);
        _hookThread = new Thread(() =>
        {
            _hookThreadId = PInvoke.GetCurrentThreadId();
            _hookProcDelegate = HookCallback;

            _hookHandle = PInvoke.SetWindowsHookEx(
                WINDOWS_HOOK_ID.WH_MOUSE_LL,
                _hookProcDelegate,
                HINSTANCE.Null,
                0);

            if (_hookHandle.Value == 0)
            {
                _logger?.Error("安装 WH_MOUSE_LL 鼠标钩子失败");
            }
            else
            {
                _logger?.Info("已挂载 WH_MOUSE_LL 手势翻译钩子");
            }
            ready.Set();

            while (PInvoke.GetMessage(out var msg, HWND.Null, 0, 0) > 0)
            {
                PInvoke.TranslateMessage(msg);
                PInvoke.DispatchMessage(msg);
            }

            if (_hookHandle.Value != 0)
            {
                PInvoke.UnhookWindowsHookEx(_hookHandle);
                _hookHandle = default;
            }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.Highest,
            Name = "SnugWin-TouchTap"
        };
        _hookThread.Start();
        ready.Wait();

        _momentumTimer = new Timer(_ => OnMomentumTick(), null, 16, 16);
    }

    private unsafe LRESULT HookCallback(int nCode, WPARAM wParam, LPARAM lParam)
    {
        if (nCode < 0)
            return PInvoke.CallNextHookEx(null, nCode, wParam, lParam);

        try
        {
            var info = (MSLLHOOKSTRUCT*)lParam.Value;
            if (info->dwExtraInfo == SelfTag)
                return PInvoke.CallNextHookEx(null, nCode, wParam, lParam);

            if (((ulong)info->dwExtraInfo & MiWpSignatureMask) == MiWpSignature)
            {
                if (Interlocked.Increment(ref _touchLogCount) <= 5)
                    _logger?.Info($"检测到 Windows 原生触控事件，直接放行 (msg=0x{(uint)wParam.Value:X}, extra=0x{(ulong)info->dwExtraInfo:X})");
                return PInvoke.CallNextHookEx(null, nCode, wParam, lParam);
            }

            uint msg = (uint)wParam.Value;
            if (msg is not (WmLButtonDown or WmMouseMove or WmLButtonUp))
                return PInvoke.CallNextHookEx(null, nCode, wParam, lParam);

            if (msg == WmLButtonDown && Interlocked.Increment(ref _clickLogCount) <= 5)
                _logger?.Info($"Hook 收到左键按下 (mode={_mode}, pt=({info->pt.X},{info->pt.Y}), flags=0x{info->flags:X}, extra=0x{(ulong)info->dwExtraInfo:X})");

            TouchRegion? region;
            TouchTapMode mode;
            lock (_regionLock)
            {
                region = _region;
                mode = _mode;
            }

            if (region is null)
                return PInvoke.CallNextHookEx(null, nCode, wParam, lParam);

            double now = _clock.Elapsed.TotalSeconds;
            var pt = new PointD(info->pt.X, info->pt.Y);
            bool passOriginal = true;
            var commands = new List<TouchCommand>();

            if (mode == TouchTapMode.CrossDesk)
            {
                if (!region.Value.Frame.Contains(pt))
                {
                    // 若用户在手机屏内按下并拖出屏外松开，必须复位 _leftButtonDown 与状态机，防止永久卡死
                    if (msg == WmLButtonUp && _leftButtonDown)
                    {
                        _leftButtonDown = false;
                        lock (_translator)
                        {
                            var (inputs, _) = _crossDeskNormalizer.Normalize(new PointerEvent(PointerKind.LeftUp, pt, now));
                            foreach (var inp in inputs)
                            {
                                var r = _translator.Handle(inp, region);
                                if (r.Commands.Count > 0) commands.AddRange(r.Commands);
                            }
                        }
                        if (commands.Count > 0)
                            EnqueueCommands(commands, info->pt.X, info->pt.Y);
                    }
                    return PInvoke.CallNextHookEx(null, nCode, wParam, lParam);
                }

                PointerKind pKind;
                if (msg == WmLButtonDown)
                {
                    _leftButtonDown = true;
                    pKind = PointerKind.LeftDown;
                }
                else if (msg == WmLButtonUp)
                {
                    _leftButtonDown = false;
                    pKind = PointerKind.LeftUp;
                }
                else
                {
                    pKind = _leftButtonDown ? PointerKind.LeftDrag : PointerKind.Move;
                }

                lock (_translator)
                {
                    var (inputs, passNorm) = _crossDeskNormalizer.Normalize(new PointerEvent(pKind, pt, now));
                    passOriginal = passNorm;
                    foreach (var inp in inputs)
                    {
                        var r = _translator.Handle(inp, region);
                        passOriginal &= r.PassOriginal;
                        if (r.Commands.Count > 0) commands.AddRange(r.Commands);
                    }
                }
            }
            else
            {
                TouchInputKind kind = msg switch
                {
                    WmLButtonDown => TouchInputKind.Press,
                    WmLButtonUp => TouchInputKind.Release,
                    _ => TouchInputKind.Drag
                };

                var input = new TouchInput(kind, pt, now);
                lock (_translator)
                {
                    var response = _translator.Handle(input, region);
                    passOriginal = response.PassOriginal;
                    if (response.Commands.Count > 0) commands.AddRange(response.Commands);
                }
            }

            if (commands.Count > 0)
            {
                EnqueueCommands(commands, info->pt.X, info->pt.Y);
            }

            return passOriginal
                ? PInvoke.CallNextHookEx(null, nCode, wParam, lParam)
                : new LRESULT(1);
        }
        catch
        {
            return PInvoke.CallNextHookEx(null, nCode, wParam, lParam);
        }
    }

    private void OnMomentumTick()
    {
        TouchRegion? region;
        TouchTapMode mode;
        lock (_regionLock)
        {
            region = _region;
            mode = _mode;
        }

        ScrollStep? step = null;
        var extraCommands = new List<TouchCommand>();
        lock (_translator)
        {
            if (mode == TouchTapMode.CrossDesk && region is not null)
            {
                var ticks = _crossDeskNormalizer.Tick(_clock.Elapsed.TotalSeconds);
                foreach (var inp in ticks)
                {
                    var res = _translator.Handle(inp, region);
                    if (res.Commands.Count > 0) extraCommands.AddRange(res.Commands);
                }
            }
            if (_translator.IsCoasting)
                step = _translator.MomentumFrame();
        }

        if (step is { } s)
        {
            extraCommands.Add(new TouchCommand.Scroll(s));
        }
        if (extraCommands.Count > 0)
        {
            EnqueueCommands(extraCommands, 0, 0);
        }
    }

    private void EnqueueCommands(IReadOnlyList<TouchCommand> commands, int x, int y)
    {
        var q = _injectQueue;
        if (q is null || q.IsAddingCompleted) return;
        try
        {
            q.TryAdd((commands, x, y));
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    private void RunInjectLoop()
    {
        var q = _injectQueue;
        if (q is null) return;
        foreach (var item in q.GetConsumingEnumerable())
        {
            ExecuteCommands(item.Commands, item.X, item.Y);
        }
    }

    private static void ExecuteCommands(IReadOnlyList<TouchCommand> commands, int x, int y)
    {
        foreach (var cmd in commands)
        {
            switch (cmd)
            {
                case TouchCommand.ReplayPress:
                    EmitMouseButton(MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTDOWN, x, y);
                    break;
                case TouchCommand.ReplayCurrent:
                    EmitMouseButton(MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTUP, x, y);
                    break;
                case TouchCommand.RightClick rc:
                    EmitMouseButton(MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTDOWN, (int)rc.Location.X, (int)rc.Location.Y);
                    EmitMouseButton(MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTUP, (int)rc.Location.X, (int)rc.Location.Y);
                    break;
                case TouchCommand.Scroll sc:
                    EmitScroll(sc.Step);
                    break;
            }
        }
    }

    private static void EmitScroll(ScrollStep step)
    {
        if (step.PixelsY == 0 && step.PixelsX == 0) return;

        // Windows 垂直滚轮正值向上、负值向下，像素增量缩放为高精度小步长
        if (step.PixelsY != 0)
        {
            int wheelDelta = step.PixelsY * 3;
            SendMouseInput(MOUSE_EVENT_FLAGS.MOUSEEVENTF_WHEEL, (uint)wheelDelta);
        }
        if (step.PixelsX != 0)
        {
            int hWheelDelta = -step.PixelsX * 3;
            SendMouseInput(MOUSE_EVENT_FLAGS.MOUSEEVENTF_HWHEEL, (uint)hWheelDelta);
        }
    }

    private static void EmitMouseButton(MOUSE_EVENT_FLAGS flags, int x, int y)
    {
        PInvoke.SetCursorPos(x, y);
        SendMouseInput(flags, 0);
    }

    private static unsafe void SendMouseInput(MOUSE_EVENT_FLAGS flags, uint mouseData)
    {
        var input = new INPUT
        {
            type = INPUT_TYPE.INPUT_MOUSE,
            Anonymous = new INPUT._Anonymous_e__Union
            {
                mi = new MOUSEINPUT
                {
                    dwFlags = flags,
                    mouseData = mouseData,
                    dwExtraInfo = SelfTag
                }
            }
        };
        PInvoke.SendInput(new Span<INPUT>(&input, 1), sizeof(INPUT));
    }

    public void Stop()
    {
        _momentumTimer?.Dispose();
        _momentumTimer = null;

        if (_hookThreadId != 0)
        {
            PInvoke.PostThreadMessage(_hookThreadId, WmQuit, 0, 0);
            _hookThread?.Join(1000);
            _hookThread = null;
            _hookThreadId = 0;
        }

        if (_injectQueue is not null)
        {
            _injectQueue.CompleteAdding();
            _injectThread?.Join(500);
            _injectQueue.Dispose();
            _injectQueue = null;
            _injectThread = null;
        }
    }

    public void Dispose() => Stop();
}
