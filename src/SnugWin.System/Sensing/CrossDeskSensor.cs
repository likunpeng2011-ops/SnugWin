using System.Diagnostics;
using SnugWin.Core.Session;

namespace SnugWin.Platform.Sensing;

/// <summary>
/// 采集 CrossDesk Windows 端状态：通过 FileSystemWatcher 监听 %LocalAppData%\CrossDesk\logs\crossdesk.log 增量变化。
/// </summary>
public sealed class CrossDeskSensor : IDisposable
{
    private readonly string _logPath;
    private readonly FileSystemWatcher? _watcher;
    private long _lastLength = -1;
    private bool? _lastSharing;
    private bool _lastRunning;
    private DateTime _lastProcessCheckUtc = DateTime.MinValue;
    private volatile bool _dirty = true;

    public CrossDeskSensor(string? logPath = null)
    {
        _logPath = logPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CrossDesk",
            "logs",
            "crossdesk.log");

        var dir = Path.GetDirectoryName(_logPath);
        var file = Path.GetFileName(_logPath);
        if (!string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(file) && Directory.Exists(dir))
        {
            _watcher = new FileSystemWatcher(dir, file)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            _watcher.Changed += (_, _) => _dirty = true;
            _watcher.Created += (_, _) => _dirty = true;
        }
    }

    public bool IsRunning
    {
        get
        {
            var now = DateTime.UtcNow;
            if (!_dirty && (now - _lastProcessCheckUtc).TotalSeconds < 4.0)
                return _lastRunning;

            _lastProcessCheckUtc = now;
            _lastRunning = Process.GetProcessesByName("CrossDesk").Length > 0 ||
                           Process.GetProcessesByName("crossdesk_session_helper").Length > 0;
            return _lastRunning;
        }
    }

    public UUSignals Sample()
    {
        if (!IsRunning || !File.Exists(_logPath))
        {
            _lastLength = -1;
            _lastSharing = null;
            _dirty = true;
            return new UUSignals(false, ControllerTable.Empty, false);
        }

        if (!_dirty && _lastLength >= 0)
            return new UUSignals(false, ControllerTable.Empty, _lastSharing);

        try
        {
            var info = new FileInfo(_logPath);
            if (info.Length != _lastLength)
            {
                using var fs = new FileStream(_logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (_lastLength < 0 || info.Length < _lastLength)
                {
                    // 首次读取或日志轮转：读取尾部最多 256KB 建立基线
                    if (fs.Length > 262144) fs.Seek(-262144, SeekOrigin.End);
                    _lastSharing = null;
                }
                else
                {
                    // 增量读取新增日志，避免高频采集日志把早前的 SharingBegan 挤出窗口
                    fs.Seek(_lastLength, SeekOrigin.Begin);
                }

                using var sr = new StreamReader(fs);
                var lines = new List<string>();
                while (sr.ReadLine() is { } line)
                    lines.Add(line);

                _lastLength = fs.Position;
                _lastSharing = CrossDeskLogParser.InferSharingActive(lines, _lastSharing);
            }

            _dirty = false;
            return new UUSignals(false, ControllerTable.Empty, _lastSharing);
        }
        catch
        {
            return new UUSignals(false, ControllerTable.Empty, null);
        }
    }

    public void Dispose() => _watcher?.Dispose();
}
