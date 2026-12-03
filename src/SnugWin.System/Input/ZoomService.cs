using SnugWin.Core.Abstractions;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace SnugWin.Platform.Input;

public sealed class ZoomService(ISnugLogger? logger = null) : IZoomService
{
    private const ushort VkControl = 0x11;
    private const ushort VkOemPlus = 0xBB;
    private const ushort VkOemMinus = 0xBD;

    public bool AdjustZoom(long windowHandle, string processName, int stepsDelta)
    {
        if (stepsDelta == 0) return true;

        var hwnd = new HWND((nint)windowHandle);
        if (!PInvoke.SetForegroundWindow(hwnd))
        {
            logger?.Warn($"字号调整前无法前置窗口 {processName} (HWND={windowHandle})");
            return false;
        }

        Thread.Sleep(50);
        ushort key = stepsDelta > 0 ? VkOemPlus : VkOemMinus;
        int count = Math.Abs(stepsDelta);
        for (int i = 0; i < count; i++)
        {
            SendCtrlKeyCombo(key);
            Thread.Sleep(20);
        }
        return true;
    }

    private static unsafe void SendCtrlKeyCombo(ushort vk)
    {
        Span<INPUT> inputs =
        [
            KeyInput(VkControl, 0),
            KeyInput(vk, 0),
            KeyInput(vk, KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP),
            KeyInput(VkControl, KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP)
        ];
        PInvoke.SendInput(inputs, sizeof(INPUT));
    }

    private static INPUT KeyInput(ushort vk, KEYBD_EVENT_FLAGS flags) => new()
    {
        type = INPUT_TYPE.INPUT_KEYBOARD,
        Anonymous = new INPUT._Anonymous_e__Union
        {
            ki = new KEYBDINPUT
            {
                wVk = (VIRTUAL_KEY)vk,
                dwFlags = flags
            }
        }
    };
}
