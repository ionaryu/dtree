namespace DriveTree.Core.Models;

public enum ScanEngineKind
{
    /// <summary>Use NTFS MFT when running elevated on an NTFS volume root; otherwise scan folders.</summary>
    Auto,
    NtfsMft,
    Directory
}

public enum ScanEngineUsed
{
    NtfsMft,
    Directory
}

public sealed class ScanRequest
{
    public string RootPath { get; set; } = @"C:\";

    public ScanEngineKind Engine { get; set; } = ScanEngineKind.Auto;

    /// <summary>Zero selects a sensible number of directory workers.</summary>
    public int WorkerCount { get; set; }

    /// <summary>Count files with the same NTFS file ID only once across the tree.</summary>
    public bool DeduplicateHardLinks { get; set; } = true;

    public ScanRequest Clone() => new()
    {
        RootPath = RootPath,
        Engine = Engine,
        WorkerCount = WorkerCount,
        DeduplicateHardLinks = DeduplicateHardLinks
    };
}

/// <summary>Throttled progress snapshot. Counts are cumulative for the current scan.</summary>
public sealed record ScanProgress(
    ScanEngineUsed Engine,
    string Stage,
    long Files,
    long Directories,
    long Bytes,
    string CurrentPath,
    TimeSpan Elapsed,
    bool IsFinal = false)
{
    public string EngineName => Engine == ScanEngineUsed.NtfsMft ? "NTFS 빠른 검사" : "폴더 탐색";
}

public sealed record ScanIssue(string Path, string Message, bool AccessDenied)
{
    public string Reason => AccessDenied ? "접근 거부" : Message;
}

/// <summary>Result of one scan. Totals in <see cref="Root"/> exclude access-denied folders and NTFS metadata.</summary>
public sealed class ScanResult
{
    public required DirNode Root { get; init; }

    public required string RootPath { get; init; }

    public required ScanEngineUsed Engine { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required DateTimeOffset CompletedAt { get; init; }

    public required TimeSpan Duration { get; init; }

    public VolumeSnapshot? Volume { get; init; }

    public int WorkerCount { get; init; }

    public long AccessDeniedDirectories { get; init; }

    public long UnreadableDirectories { get; init; }

    public long SkippedDirectories => AccessDeniedDirectories + UnreadableDirectories;

    public long ReparseDirectories { get; init; }

    public long ReparseFiles { get; init; }

    /// <summary>Number of additional hard link directory entries that were not counted again.</summary>
    public long HardLinkAliases { get; init; }

    public long InvalidRecords { get; init; }

    public long TotalMftRecords { get; init; }

    /// <summary>File bytes attached to NTFS metadata or to folders detached from the scan root.</summary>
    public long ExcludedBytes { get; init; }

    public long ExcludedFiles { get; init; }

    public long OrphanFiles { get; init; }

    public long MftRuns { get; init; }

    public string? FallbackReason { get; init; }

    public IReadOnlyList<ScanIssue> Issues { get; init; } = [];

    public long ScannedAllocatedBytes => Root.AllocatedSize;

    public long ScannedLogicalBytes => Root.LogicalSize;

    public long UsedBytes => Volume?.UsedBytes ?? 0;

    public long FreeBytes => Volume?.FreeBytes ?? 0;

    public long TotalBytes => Volume?.TotalBytes ?? 0;

    public double UsedFraction => Volume?.UsedFraction ?? 0;

    public double CoverageOfUsed => UsedBytes > 0 ? ScannedAllocatedBytes / (double)UsedBytes : 0;

    public long DifferenceFromUsed => Math.Max(0, UsedBytes - ScannedAllocatedBytes);

    public bool IsPartial => AccessDeniedDirectories > 0 || UnreadableDirectories > 0 || InvalidRecords > 0;

    public string EngineName => Engine == ScanEngineUsed.NtfsMft ? "NTFS 빠른 검사" : "폴더 탐색";
}

public sealed class MftScanException : IOException
{
    public MftScanException(string message) : base(message)
    {
    }

    public MftScanException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
