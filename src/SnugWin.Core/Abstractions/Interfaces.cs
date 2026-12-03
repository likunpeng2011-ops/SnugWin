using SnugWin.Core.Persistence;
using SnugWin.Core.PhoneScreen;

namespace SnugWin.Core.Abstractions;

public readonly record struct DisplayId(string Value);

public sealed record WindowInfo(
    long Handle,
    int ProcessId,
    string ProcessName,
    string Title,
    RectD Bounds,
    bool IsMaximized,
    bool IsMinimized);

public interface IDisplayService
{
    Task<DisplayId> CreatePhoneDisplayAsync(ScreenFit fit, CancellationToken ct = default);
    Task RetirePhoneDisplayAsync(DisplayId id, CancellationToken ct = default);
    Task<bool> SetWidthAsync(DisplayId id, int width, ScreenFit fit, CancellationToken ct = default);
    Task<bool> ReshapeAsync(DisplayId id, ScreenFit fit, bool landscape = false, CancellationToken ct = default);
    RectD? GetWorkArea(DisplayId id);
    RectD? GetBounds(DisplayId id);
}

public interface IWindowService
{
    IReadOnlyList<WindowInfo> ListStandardWindows();
    WindowInfo? GetWindow(long handle);
    bool MoveAndFit(long handle, RectD targetBounds);
    bool RestoreWindow(WindowPlacementRecord record);
    bool CloseWindow(long handle);
    bool FocusWindow(long handle);
    bool KillProcess(int processId);
}

public interface IZoomService
{
    bool AdjustZoom(long windowHandle, string processName, int stepsDelta);
}

public interface IRestoreStore
{
    RestoreState? Load();
    bool Save(RestoreState state);
    void Clear();
}

public interface ISnugLogger
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? ex = null);
}
