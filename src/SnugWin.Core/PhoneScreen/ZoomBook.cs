namespace SnugWin.Core.PhoneScreen;

public static class ZoomBook
{
    public const int MinSteps = -4;
    public const int MaxSteps = 8;

    private static readonly HashSet<string> ZoomableProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal",
        "wt",
        "Code",
        "Cursor",
        "Zed",
        "mintty",
        "cmd",
        "powershell",
        "pwsh",
        "ConEmu64",
        "WezTerm-gui"
    };

    private readonly static Dictionary<string, int> Memory = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsZoomable(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        var clean = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName[..^4]
            : processName;
        return ZoomableProcesses.Contains(clean);
    }

    public static int GetSteps(string processName, int defaultSteps) =>
        Memory.TryGetValue(processName, out var steps)
            ? Math.Clamp(steps, MinSteps, MaxSteps)
            : Math.Clamp(defaultSteps, MinSteps, MaxSteps);

    public static void SetSteps(string processName, int steps) =>
        Memory[processName] = Math.Clamp(steps, MinSteps, MaxSteps);
}
