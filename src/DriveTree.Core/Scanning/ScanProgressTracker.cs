using System.Diagnostics;
using DriveTree.Core.Models;

namespace DriveTree.Core.Scanning;

/// <summary>Thread-safe counters with throttled progress callbacks shared by both scan engines.</summary>
internal sealed class ScanProgressTracker
{
    private readonly IProgress<ScanProgress>? _progress;
    private readonly ScanEngineUsed _engine;
    private readonly CancellationToken _cancellationToken;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private long _files;
    private long _directories;
    private long _bytes;
    private long _lastReportTicks;
    private string _currentPath = string.Empty;
    private string _stage;

    public ScanProgressTracker(
        ScanEngineUsed engine,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken,
        string? initialPath = null)
    {
        _engine = engine;
        _progress = progress;
        _cancellationToken = cancellationToken;
        _currentPath = initialPath ?? string.Empty;
        _stage = engine == ScanEngineUsed.NtfsMft ? "NTFS 파일 목록을 읽는 중" : "폴더를 탐색하는 중";
    }

    public TimeSpan Elapsed => _clock.Elapsed;

    public long Files => Interlocked.Read(ref _files);

    public long Directories => Interlocked.Read(ref _directories);

    public long Bytes => Interlocked.Read(ref _bytes);

    public void SetStage(string stage) => Volatile.Write(ref _stage, stage);

    public void AddFiles(long count, long bytes)
    {
        Interlocked.Add(ref _files, count);
        Interlocked.Add(ref _bytes, bytes);
    }

    public void AddDirectories(long count = 1) => Interlocked.Add(ref _directories, count);

    public void AddBytes(long bytes) => Interlocked.Add(ref _bytes, bytes);

    public void SetCurrentPath(string path)
    {
        Volatile.Write(ref _currentPath, path);
        Report();
    }

    public void Report(bool force = false)
    {
        if (_progress is null)
            return;

        var now = _clock.ElapsedTicks;
        var last = Volatile.Read(ref _lastReportTicks);
        if (!force)
        {
            var elapsedSinceLast = (now - last) * 1000.0 / Stopwatch.Frequency;
            if (elapsedSinceLast < 140)
                return;
        }

        if (Interlocked.CompareExchange(ref _lastReportTicks, now, last) != last)
            return;

        _cancellationToken.ThrowIfCancellationRequested();
        _progress.Report(new ScanProgress(
            _engine,
            Volatile.Read(ref _stage) ?? string.Empty,
            Files,
            Directories,
            Bytes,
            Volatile.Read(ref _currentPath) ?? string.Empty,
            _clock.Elapsed,
            force));
    }

}
