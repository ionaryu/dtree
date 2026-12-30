using DriveTree.Core.Util;

namespace DriveTree.Core.Models;

/// <summary>A folder in the scanned tree. Folders know their inclusive totals after <see cref="Aggregate"/>.</summary>
public sealed class DirNode
{
    public DirNode(string name = "")
    {
        Name = name ?? string.Empty;
    }

    public string Name { get; set; }

    public DirNode? Parent { get; private set; }

    /// <summary>Absolute path of the scan root. Only meaningful on the root node.</summary>
    public string RootPath { get; set; } = string.Empty;

    public List<DirNode> Directories { get; } = [];

    public List<FileItem> Files { get; } = [];

    /// <summary>Inclusive allocated bytes of the folder and everything below it.</summary>
    public long AllocatedSize { get; internal set; }

    /// <summary>Inclusive logical bytes of the folder and everything below it.</summary>
    public long LogicalSize { get; internal set; }

    /// <summary>Inclusive number of counted files below this folder.</summary>
    public int TotalFiles { get; internal set; }

    /// <summary>Inclusive number of descendant folders (the folder itself is not counted).</summary>
    public int TotalDirectories { get; internal set; }

    public bool IsReparsePoint { get; set; }

    /// <summary>True for virtual buckets such as files whose parent folder could not be resolved.</summary>
    public bool IsSynthetic { get; set; }

    /// <summary>MFT file reference number (sequence in the high 16 bits), or a directory file ID.</summary>
    public ulong FileId { get; internal set; }

    public bool IsRoot => Parent is null;

    public int DirectFileCount
    {
        get
        {
            var count = 0;
            foreach (var file in Files)
            {
                if (file.Counted)
                    count++;
            }
            return count;
        }
    }

    public long GetSize(SizeMetric metric) => metric == SizeMetric.Allocated ? AllocatedSize : LogicalSize;

    public void AddDirectory(DirNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (child.Parent is not null)
            throw new InvalidOperationException("The folder already belongs to a parent.");
        child.Parent = this;
        Directories.Add(child);
    }

    public void AddFile(FileItem file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Parent is not null)
            throw new InvalidOperationException("The file already belongs to a folder.");
        file.Parent = this;
        Files.Add(file);
    }

    public string GetFullPath()
    {
        if (Parent is null)
            return string.IsNullOrEmpty(RootPath) ? Name : RootPath;

        var segments = new List<string>();
        var current = this;
        while (current.Parent is not null)
        {
            segments.Add(current.Name);
            current = current.Parent;
        }

        var root = string.IsNullOrEmpty(current.RootPath) ? current.Name : current.RootPath;
        return PathUtil.BuildPath(segments.ToArray(), root);
    }

    /// <summary>Recomputes inclusive sizes and counts for this folder and all descendants.</summary>
    public void Aggregate()
    {
        var order = new List<DirNode>();
        var stack = new Stack<DirNode>();
        stack.Push(this);

        while (stack.Count > 0)
        {
            var node = stack.Pop();
            order.Add(node);
            foreach (var child in node.Directories)
                stack.Push(child);
        }

        for (var i = order.Count - 1; i >= 0; i--)
        {
            var node = order[i];
            long allocated = 0;
            long logical = 0;
            var files = 0;

            foreach (var file in node.Files)
            {
                if (!file.Counted)
                    continue;
                allocated += file.AllocatedSize;
                logical += file.LogicalSize;
                files++;
            }

            var directories = 0;
            foreach (var child in node.Directories)
            {
                allocated += child.AllocatedSize;
                logical += child.LogicalSize;
                files += child.TotalFiles;
                directories += 1 + child.TotalDirectories;
            }

            node.AllocatedSize = allocated;
            node.LogicalSize = logical;
            node.TotalFiles = files;
            node.TotalDirectories = directories;
        }
    }

    /// <summary>Builds the sorted row model shown for this folder.</summary>
    public List<EntryView> BuildEntries(SizeMetric metric, bool includeFiles = true)
    {
        var total = GetSize(metric);
        var entries = new List<EntryView>(Directories.Count + (includeFiles ? Files.Count : 0));

        foreach (var directory in Directories)
        {
            var size = directory.GetSize(metric);
            entries.Add(new EntryView
            {
                Name = directory.Name,
                Directory = directory,
                AllocatedSize = directory.AllocatedSize,
                LogicalSize = directory.LogicalSize,
                Share = total > 0 ? Math.Max(0, size) / (double)total : 0,
                Note = directory.IsSynthetic
                    ? "연결 정보가 없는 항목"
                    : directory.IsReparsePoint ? "정션/심볼릭 링크 · 내부를 탐색하지 않음" : null
            });
        }

        if (includeFiles)
        {
            foreach (var file in Files)
            {
                var size = metric == SizeMetric.Allocated ? file.AllocatedSize : file.LogicalSize;
                entries.Add(new EntryView
                {
                    Name = file.Name,
                    File = file,
                    AllocatedSize = file.AllocatedSize,
                    LogicalSize = file.LogicalSize,
                    Share = total > 0 ? Math.Max(0, size) / (double)total : 0,
                    Note = !file.Counted
                        ? "하드 링크 · 총합에는 한 번만 반영"
                        : IsSynthetic
                            ? "가상 폴더의 항목 · 실제 경로 없음"
                            : file.IsReparsePoint ? "심볼릭 링크 · 대상은 포함하지 않음" : null
                });
            }
        }

        entries.Sort((a, b) =>
        {
            var bySize = b.GetSize(metric).CompareTo(a.GetSize(metric));
            if (bySize != 0)
                return bySize;
            var byKind = b.IsDirectory.CompareTo(a.IsDirectory);
            if (byKind != 0)
                return byKind;
            return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
        });

        return entries;
    }
}
