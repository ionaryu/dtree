using DriveTree.Core.Util;

namespace DriveTree.Core.Models;

/// <summary>One row in a folder listing, shared by the list, treemap and detail panel.</summary>
public sealed class EntryView
{
    public required string Name { get; init; }

    public DirNode? Directory { get; init; }

    public FileItem? File { get; init; }

    public bool IsDirectory => Directory is not null;

    public long AllocatedSize { get; init; }

    public long LogicalSize { get; init; }

    /// <summary>Fraction of the parent folder's total, using the metric that built this row.</summary>
    public double Share { get; init; }

    /// <summary>Explanatory label for hard links, reparse points and virtual folders.</summary>
    public string? Note { get; init; }

    public bool IsHardLinkAlias => File is { Counted: false };

    public bool IsReparsePoint => Directory?.IsReparsePoint == true || File?.IsReparsePoint == true;

    public bool IsSynthetic => Directory?.IsSynthetic == true || File?.Parent?.IsSynthetic == true;

    public bool CanOpenInExplorer => !IsSynthetic;

    public long GetSize(SizeMetric metric) => metric == SizeMetric.Allocated ? AllocatedSize : LogicalSize;

    public string GetFullPath() => PathUtil.GetEntryPath(this);
}
