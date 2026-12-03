namespace SnugWin.Core.Session;

public enum CrossDeskEventKind
{
    Started,
    SharingBegan,
    SharingEnded,
    LastControllerLeft
}

/// <summary>
/// 解析 CrossDesk spdlog 日志中的关键会话事件。
/// </summary>
public static class CrossDeskLogParser
{
    public const string StartedPhrase = "Logger initialized";
    public const string SharingBeganPhrase = "Requested display and system idle-sleep inhibition for screen sharing";
    public const string SharingEndedPhrase = "Released screen sharing power inhibitors";
    public const string LastControllerLeftPhrase = "Last remote controller disconnected;";
    public const string BackgroundLeavePhrase = "Background leave connection";
    public const string SessionCleanupPhrase = "Session cleanup completed";
    public const string MouseGeometryUpdatedPhrase = "Windows mouse display geometry updated:";
    public const string DxgiSlotPrefix = "DXGI: session display slot=";

    public static CrossDeskEventKind? ParseLine(ReadOnlySpan<char> line)
    {
        if (line.IsEmpty || line[0] != '[') return null;
        int closeBracket = line.IndexOf(']');
        if (closeBracket < 0) return null;

        var rest = line[(closeBracket + 1)..];
        const string loggerTag = " [crossdesk] [";
        if (!rest.StartsWith(loggerTag, StringComparison.Ordinal)) return null;
        rest = rest[loggerTag.Length..];

        int levelEnd = rest.IndexOf("] ", StringComparison.Ordinal);
        if (levelEnd < 0) return null;
        rest = rest[(levelEnd + 2)..];

        if (!rest.IsEmpty && rest[0] == '[')
        {
            int srcEnd = rest.IndexOf("] ", StringComparison.Ordinal);
            if (srcEnd >= 0) rest = rest[(srcEnd + 2)..];
        }

        if (rest.SequenceEqual(StartedPhrase)) return CrossDeskEventKind.Started;
        if (rest.SequenceEqual(SharingBeganPhrase)) return CrossDeskEventKind.SharingBegan;
        if (rest.StartsWith(MouseGeometryUpdatedPhrase, StringComparison.Ordinal)) return CrossDeskEventKind.SharingBegan;
        if (rest.StartsWith(DxgiSlotPrefix, StringComparison.Ordinal)) return CrossDeskEventKind.SharingBegan;
        if (rest.SequenceEqual(SharingEndedPhrase)) return CrossDeskEventKind.SharingEnded;
        if (rest.SequenceEqual(BackgroundLeavePhrase)) return CrossDeskEventKind.SharingEnded;
        if (rest.StartsWith(SessionCleanupPhrase, StringComparison.Ordinal)) return CrossDeskEventKind.SharingEnded;
        if (rest.StartsWith(LastControllerLeftPhrase, StringComparison.Ordinal)) return CrossDeskEventKind.LastControllerLeft;

        return null;
    }

    public static bool? InferSharingActive(IEnumerable<string> lines, bool? initial = null)
    {
        bool? active = initial;
        foreach (var line in lines)
        {
            switch (ParseLine(line))
            {
                case CrossDeskEventKind.Started:
                case CrossDeskEventKind.SharingEnded:
                case CrossDeskEventKind.LastControllerLeft:
                    active = false;
                    break;
                case CrossDeskEventKind.SharingBegan:
                    active = true;
                    break;
            }
        }
        return active;
    }
}
