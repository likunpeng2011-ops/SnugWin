using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;

namespace SnugWin.Platform.Window;

/// <summary>
/// 基于 Win32 SetWinEventHook 的事件驱动监听器：
/// 监听前台切换、窗口显示/销毁以及输入光标（Caret）位置变化，替代高频定时器轮询。
/// </summary>
public sealed class WinEventWatcher : IDisposable
{
    private const uint EventSystemForeground = 0x0003;
    private const uint EventSystemMinimizeStart = 0x0016;
    private const uint EventObjectDestroy = 0x8001;
    private const uint EventObjectShow = 0x8002;
    private const uint EventObjectHide = 0x8003;
    private const uint EventObjectLocationChange = 0x800B;
    private const int ObjidWindow = 0;
    private const uint WmQuit = 0x0012;

    private Thread? _thread;
    private uint _threadId;
    private HWINEVENTHOOK _hookHandle;
    private WINEVENTPROC? _procDelegate;

    public event Action<long>? WindowShown;
    public event Action<long>? WindowMoved;
    public event Action<long>? WindowClosedOrMinimized;
    public event Action? WindowTopologyChanged;

    public void Start()
    {
        if (_thread is not null) return;

        using var ready = new ManualResetEventSlim(false);
        _thread = new Thread(() =>
        {
            _threadId = PInvoke.GetCurrentThreadId();
            _procDelegate = OnWinEvent;
            _hookHandle = PInvoke.SetWinEventHook(
                EventSystemForeground,
                EventObjectLocationChange,
                HINSTANCE.Null,
                _procDelegate,
                0,
                0,
                0);
            ready.Set();

            while (PInvoke.GetMessage(out var msg, HWND.Null, 0, 0) > 0)
            {
                PInvoke.TranslateMessage(msg);
                PInvoke.DispatchMessage(msg);
            }

            if (_hookHandle.Value != 0)
            {
                PInvoke.UnhookWinEvent(_hookHandle);
                _hookHandle = default;
            }
        })
        {
            IsBackground = true,
            Name = "SnugWin-WinEvents"
        };
        _thread.Start();
        ready.Wait();
    }

    private void OnWinEvent(
        HWINEVENTHOOK hWinEventHook,
        uint eventType,
        HWND hwnd,
        int idObject,
        int idChild,
        uint idEventThread,
        uint dwmsEventTime)
    {
        try
        {
            if (idObject == ObjidWindow && idChild == 0 && hwnd != HWND.Null)
            {
                if (eventType == EventObjectShow)
                {
                    WindowShown?.Invoke((long)hwnd.Value);
                    WindowTopologyChanged?.Invoke();
                }
                else if (eventType == EventObjectLocationChange)
                {
                    WindowMoved?.Invoke((long)hwnd.Value);
                }
                else if (eventType is EventSystemMinimizeStart or EventObjectDestroy or EventObjectHide)
                {
                    WindowClosedOrMinimized?.Invoke((long)hwnd.Value);
                    if (eventType != EventObjectLocationChange)
                        WindowTopologyChanged?.Invoke();
                }
            }
        }
        catch
        {
            // 钩子回调中忽略非致命异常，防止消息泵中断
        }
    }

    public void Dispose()
    {
        if (_threadId != 0)
        {
            PInvoke.PostThreadMessage(_threadId, WmQuit, 0, 0);
            _thread?.Join(800);
            _thread = null;
            _threadId = 0;
        }
    }
}
