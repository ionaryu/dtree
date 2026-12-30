using System.ComponentModel;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.Core.Scanning;

internal sealed class MftTreeData
{
    public required DirNode Root { get; init; }
    public long TotalMftRecords { get; init; }
    public long InvalidRecords { get; init; }
    public long HardLinkAliases { get; init; }
    public long OrphanFiles { get; init; }
    public long ExcludedFiles { get; init; }
    public long ExcludedBytes { get; init; }
    public long ReparseDirectories { get; init; }
    public long ReparseFiles { get; init; }
}

/// <summary>
/// Pure tree-building half of the NTFS scan. Records are supplied by <see cref="MftScanner"/> in
/// production and by synthetic byte buffers in tests. Nothing here touches a real volume.
/// </summary>
internal sealed class MftTreeAssembler
{
    private const long RootRecordNumber = 5;

    private readonly record struct ExtensionData(long Logical, long Allocated, bool HasData);

    private sealed class DirectoryBuild
    {
        public required DirNode Node { get; init; }
        public required ulong ParentReference { get; init; }
        public required long RecordNumber { get; init; }
        public bool IsSystem { get; init; }
        public bool Reachable { get; set; }
    }

    private sealed class PendingFile
    {
        public required ulong Frn { get; init; }
        public required long RecordNumber { get; init; }
        public required List<MftNameLink> Links { get; init; }
        public required FileAttributes Attributes { get; init; }
        public required bool HasData { get; init; }
        public required long LogicalSize { get; init; }
        public required long AllocatedSize { get; init; }
    }

    private readonly ScanProgressTracker _tracker;
    private readonly DirNode _root;
    private readonly DirectoryBuild _rootBuild;
    private readonly Dictionary<long, DirectoryBuild> _directories = [];
    private readonly List<PendingFile> _pendingFiles = [];
    private readonly Dictionary<ulong, ExtensionData> _extensionData = [];

    private long _invalidRecords;
    private long _totalMftRecords;

    public MftTreeAssembler(string rootPath, ulong rootReference, ScanProgressTracker tracker)
    {
        _tracker = tracker;
        _root = new DirNode(PathUtil.GetDisplayName(rootPath))
        {
            RootPath = rootPath,
            FileId = rootReference
        };
        _rootBuild = new DirectoryBuild
        {
            Node = _root,
            ParentReference = 0,
            RecordNumber = RootRecordNumber,
            Reachable = true
        };
        _directories[RootRecordNumber] = _rootBuild;
    }

    public long ProcessedRecords { get; private set; }

    /// <summary>Applies fixups in place and consumes one MFT record slot.</summary>
    public void ProcessRecord(Span<byte> record, long recordNumber, int sectorSize)
    {
        ProcessedRecords++;

        if (record.Length < 0x30 || record[0] != (byte)'F' || record[1] != (byte)'I' || record[2] != (byte)'L' || record[3] != (byte)'E')
            return; // unallocated slot or zero-filled tail of the table

        if (!MftParser.ApplyFixup(record, sectorSize))
        {
            _invalidRecords++;
            return;
        }

        if (!MftParser.TryParse(record, recordNumber, out var parsed) || parsed is null)
        {
            // A record with the FILE signature and the in-use bit set but unreadable attributes is damaged.
            var flags = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(record[0x16..]);
            if ((flags & 0x0001) != 0)
                _invalidRecords++;
            return;
        }

        _totalMftRecords++;

        if (parsed.IsExtension)
        {
            if (parsed.HasUnnamedData)
                _extensionData[parsed.BaseRecordReference] = new ExtensionData(parsed.LogicalSize, parsed.AllocatedSize, true);
            return;
        }

        if (parsed.IsDirectory)
        {
            if (recordNumber == RootRecordNumber)
                return;

            var nameLink = SelectDirectoryLink(parsed);
            if (nameLink is null)
                return;

            var node = new DirNode(nameLink.Value.Name)
            {
                FileId = MakeFrn(recordNumber, parsed.Sequence),
                IsReparsePoint = parsed.IsReparsePoint
            };
            _directories[recordNumber] = new DirectoryBuild
            {
                Node = node,
                ParentReference = nameLink.Value.ParentReference,
                RecordNumber = recordNumber,
                IsSystem = recordNumber < 24
            };
            _tracker.AddDirectories();
            return;
        }

        var links = SelectFileLinks(parsed.Names);
        if (links.Count > 0)
        {
            _pendingFiles.Add(new PendingFile
            {
                Frn = MakeFrn(recordNumber, parsed.Sequence),
                RecordNumber = recordNumber,
                Links = links,
                Attributes = (FileAttributes)parsed.FileAttributes,
                HasData = parsed.HasUnnamedData,
                LogicalSize = parsed.LogicalSize,
                AllocatedSize = parsed.AllocatedSize
            });
        }

        _tracker.AddFiles(1, parsed.HasUnnamedData ? parsed.AllocatedSize : 0);
    }

    public MftTreeData Build(CancellationToken cancellationToken = default)
    {
        WireDirectories();

        long hardLinkAliases = 0;
        long orphanFiles = 0;
        long excludedFiles = 0;
        long excludedBytes = 0;
        long reparseFiles = 0;

        DirNode? orphanBucket = null;
        foreach (var file in _pendingFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var logical = file.LogicalSize;
            var allocated = file.AllocatedSize;
            var hasData = file.HasData;
            if (!hasData && _extensionData.TryGetValue(file.Frn, out var extension))
            {
                logical = extension.Logical;
                allocated = extension.Allocated;
                hasData = extension.HasData;
            }

            if (!hasData)
            {
                logical = 0;
                allocated = 0;
            }

            // Records 0..23 are NTFS metafiles ($MFT, $LogFile, $Bitmap, $Secure, ...).
            if (file.RecordNumber < 24)
            {
                excludedFiles++;
                excludedBytes += allocated;
                continue;
            }

            var reachable = new List<(DirNode Parent, MftNameLink Link)>(file.Links.Count);
            var hasUnresolvedParent = false;

            foreach (var link in file.Links)
            {
                var parentRecord = ParentRecordNumber(link.ParentReference);
                if (!_directories.TryGetValue(parentRecord, out var parentBuild) ||
                    parentBuild.Node.FileId != link.ParentReference)
                {
                    hasUnresolvedParent = true;
                    continue;
                }

                if (!parentBuild.Reachable || parentBuild.IsSystem || parentBuild.Node.IsReparsePoint)
                    continue;

                reachable.Add((parentBuild.Node, link));
            }

            if (reachable.Count > 0)
            {
                for (var i = 0; i < reachable.Count; i++)
                {
                    var (parent, link) = reachable[i];
                    var counted = i == 0;
                    parent.AddFile(new FileItem(link.Name, logical, allocated, file.Attributes, counted));
                    if (!counted)
                        hardLinkAliases++;
                    if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                        reparseFiles++;
                }
            }
            else if (hasUnresolvedParent)
            {
                orphanBucket ??= CreateOrphanBucket(_root);
                var first = file.Links[0];
                orphanBucket.AddFile(new FileItem(first.Name, logical, allocated, file.Attributes, counted: true));
                orphanFiles++;
                if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                    reparseFiles++;
            }
            else
            {
                // The parent exists but is metadata, a reparse point, or otherwise detached.
                excludedFiles++;
                excludedBytes += allocated;
            }
        }

        if (orphanBucket is { Files.Count: 0 })
            _root.Directories.Remove(orphanBucket);

        _root.Aggregate();

        long reparseDirectories = 0;
        foreach (var build in _directories.Values)
        {
            if (build.Reachable && build.Node.IsReparsePoint && !ReferenceEquals(build.Node, _root))
                reparseDirectories++;
        }

        return new MftTreeData
        {
            Root = _root,
            TotalMftRecords = _totalMftRecords,
            InvalidRecords = _invalidRecords,
            HardLinkAliases = hardLinkAliases,
            OrphanFiles = orphanFiles,
            ExcludedFiles = excludedFiles,
            ExcludedBytes = excludedBytes,
            ReparseDirectories = reparseDirectories,
            ReparseFiles = reparseFiles
        };
    }

    private static ulong MakeFrn(long recordNumber, ushort sequence) =>
        ((ulong)sequence << 48) | ((ulong)recordNumber & 0x0000FFFFFFFFFFFFUL);

    private static MftNameLink? SelectDirectoryLink(ParsedMftRecord parsed)
    {
        MftNameLink? best = null;
        var bestPriority = -1;
        foreach (var link in parsed.Names)
        {
            var priority = link.Namespace switch
            {
                1 or 3 => 2,
                0 => 1,
                _ => 0
            };
            if (priority > bestPriority)
            {
                best = link;
                bestPriority = priority;
            }
        }
        return best;
    }

    private static List<MftNameLink> SelectFileLinks(List<MftNameLink> names)
    {
        if (names.Count == 0)
            return [];

        HashSet<ulong>? parentsWithLongName = null;
        foreach (var name in names)
        {
            if (name.Namespace == 2)
                continue;
            parentsWithLongName ??= [];
            parentsWithLongName.Add(name.ParentReference);
        }

        if (parentsWithLongName is null)
            return [.. names];

        var result = new List<MftNameLink>(names.Count);
        foreach (var name in names)
        {
            // A DOS-only 8.3 alias of a name that also has a long entry is not a separate link.
            if (name.Namespace == 2 && parentsWithLongName.Contains(name.ParentReference))
                continue;
            result.Add(name);
        }
        return result;
    }

    private void WireDirectories()
    {
        foreach (var build in _directories.Values)
        {
            if (ReferenceEquals(build, _rootBuild) || build.IsSystem)
                continue;
            if (!_directories.TryGetValue(ParentRecordNumber(build.ParentReference), out var parent))
                continue;
            if (ReferenceEquals(parent, build) || parent.Node.FileId != build.ParentReference)
                continue;
            if (parent.IsSystem || parent.Node.IsReparsePoint)
                continue;

            parent.Node.AddDirectory(build.Node);
        }

        // A directory reference is live only if its whole chain reaches the volume root.
        var stack = new Stack<DirectoryBuild>();
        stack.Push(_rootBuild);
        while (stack.Count > 0)
        {
            var build = stack.Pop();
            foreach (var child in build.Node.Directories)
            {
                var childRecord = (long)(child.FileId & 0x0000FFFFFFFFFFFFUL);
                if (!_directories.TryGetValue(childRecord, out var childBuild) || childBuild.Reachable)
                    continue;
                childBuild.Reachable = true;
                stack.Push(childBuild);
            }
        }
    }

    private static DirNode CreateOrphanBucket(DirNode root)
    {
        var bucket = new DirNode("연결 정보가 없는 항목") { IsSynthetic = true };
        root.AddDirectory(bucket);
        return bucket;
    }

    private static long ParentRecordNumber(ulong parentReference) =>
        (long)(parentReference & 0x0000FFFFFFFFFFFFUL);
}
