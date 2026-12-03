namespace SnugWin.Core.Session;

public enum ControllerKind
{
    Unknown,
    Phone,
    Tablet,
    Desktop
}

public sealed record ControllerEntry(string Name, ControllerKind Kind);

public sealed record ControllerTable(IReadOnlyList<ControllerEntry> Entries)
{
    public static readonly ControllerTable Empty = new([]);

    public IReadOnlyList<string> Names => Entries.Select(e => e.Name).ToList();

    public bool HasNonDesktop => Entries.Any(e => e.Kind is ControllerKind.Phone or ControllerKind.Tablet);
    public bool OnlyDesktop => Entries.Count > 0 && Entries.All(e => e.Kind == ControllerKind.Desktop);
}

public sealed record UUSignals(
    bool OverlayVisible,
    ControllerTable Controllers,
    bool? CaptureActive)
{
    public bool IsPresent => OverlayVisible || Controllers.Entries.Count > 0 || CaptureActive == true;

    public override string ToString()
    {
        string capture = CaptureActive switch
        {
            true => "是",
            false => "否",
            null => "未知"
        };
        return $"overlay={(OverlayVisible ? "是" : "否")} 控制端=[{string.Join(",", Controllers.Names)}] capture={capture}";
    }
}

public abstract record ConnectionEvent
{
    public sealed record Connected(IReadOnlyList<string> Controllers) : ConnectionEvent;
    public sealed record ControllersChanged(IReadOnlyList<string> Controllers) : ConnectionEvent;
    public sealed record Disconnected : ConnectionEvent;
}
