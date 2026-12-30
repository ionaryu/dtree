using DriveTree.Core.Util;

namespace DriveTree.Core.Models;

/// <summary>A file entry attached to a folder. Multiple entries may share one NTFS file ID (hard links).</summary>
public sealed class FileItem
{
    public FileItem(
        string name,
        long logicalSize,
        long allocatedSize,
        FileAttributes attributes = FileAttributes.Normal,
        bool counted = true)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        LogicalSize = Math.Max(0, logicalSize);
        AllocatedSize = Math.Max(0, allocatedSize);
        Attributes = attributes;
        Counted = counted;
    }

    public string Name { get; }

    public DirNode? Parent { get; internal set; }

    public long LogicalSize { get; }

    /// <summary>Bytes on disk. For MFT scans this is the file's actual cluster allocation.</summary>
    public long AllocatedSize { get; }

    public FileAttributes Attributes { get; }

    /// <summary>
    /// False for an additional hard link to a file already counted elsewhere. The item is still listed,
    /// but folder totals include the underlying file only once.
    /// </summary>
    public bool Counted { get; }

    public bool IsReparsePoint => (Attributes & FileAttributes.ReparsePoint) != 0;

    public string GetFullPath()
    {
        if (Parent is null)
            return Name;
        return PathUtil.Combine(Parent.GetFullPath(), Name);
    }
}
