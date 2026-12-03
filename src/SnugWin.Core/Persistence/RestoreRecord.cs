using System.Text.Json;
using SnugWin.Core.Abstractions;

namespace SnugWin.Core.Persistence;

public sealed record WindowPlacementRecord(
    long Handle,
    int ProcessId,
    string ProcessName,
    RectD OriginalBounds,
    bool WasMaximized,
    bool WasMinimized,
    int ZoomStepsApplied);

public sealed class RestoreState
{
    public WindowPlacementRecord? PlacedWindow { get; set; }
}

public sealed class JsonRestoreStore(string filePath) : IRestoreStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public RestoreState? Load()
    {
        if (!File.Exists(filePath)) return null;
        try
        {
            var json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<RestoreState>(json);
        }
        catch
        {
            return null;
        }
    }

    public bool Save(RestoreState state)
    {
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(filePath, json);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Clear()
    {
        if (File.Exists(filePath))
            File.Delete(filePath);
    }
}
