using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using DriveTree.Core.Models;
using DriveTree.Core.Util;
using Microsoft.Win32.SafeHandles;

namespace DriveTree.Core.Scanning;

/// <summary>
/// Parallel folder scan using FILE_ID_BOTH_DIR_INFO. Windows returns the real allocation size and
/// NTFS file ID in the same buffer, so hard links are counted once without opening each file.
/// </summary>
public static class DirectoryScanner
{
    private const int BufferSize = 64 * 1024;
    private const int NameOffset = 104;
    private const int LogicalOffset = 40;
    private const int AllocatedOffset = 48;
    private const int AttributesOffset = 56;
    private const int NameLengthOffset = 60;
    private const int FileIdOffset = 96;
    private const int MaxIssues = 1000;
    private const int ErrorNoMoreFiles = 18;

    public static ScanResult Scan(
        string rootPath,
        ScanRequest request,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken,
        DateTimeOffset? startedAt = null,
        string? fallbackReason = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalizedRoot = PathUtil.NormalizeDirectoryPath(rootPath);
        var started = startedAt ?? DateTimeOffset.Now;
        var tracker = new ScanProgressTracker(ScanEngineUsed.Directory, progress, cancellationToken, normalizedRoot);

        var root = new DirNode(PathUtil.GetDisplayName(normalizedRoot))
        {
            RootPath = normalizedRoot
        };

        var workerCount = request.WorkerCount > 0
            ? Math.Clamp(request.WorkerCount, 1, 32)
            : Math.Clamp(Environment.ProcessorCount, 2, 8);

        var queue = new ConcurrentQueue<DirNode>();
        queue.Enqueue(root);
        long pending = 1;

        var seenFileIds = request.DeduplicateHardLinks ? new ConcurrentDictionary<ulong, byte>() : null;
        var issues = new List<ScanIssue>();
        var issueGate = new object();
        long accessDenied = 0;
        long unreadable = 0;
        long reparseDirectories = 0;
        long reparseFiles = 0;
        long hardLinkAliases = 0;

        void RecordFailure(string path, int error, bool openingDirectory)
        {
            var access = error == 5;
            if (access)
                Interlocked.Increment(ref accessDenied);
            else
                Interlocked.Increment(ref unreadable);

            var message = access
                ? "관리자 권한이 없어 읽지 못했습니다."
                : error == 1337
                    ? "Windows가 올바르지 않은 폴더 항목을 반환했습니다."
                    : openingDirectory
                        ? $"폴더를 열지 못했습니다: {new Win32Exception(error).Message} ({error})"
                        : $"폴더 내용을 읽지 못했습니다: {new Win32Exception(error).Message} ({error})";

            lock (issueGate)
            {
                if (issues.Count < MaxIssues)
                    issues.Add(new ScanIssue(path, message, access));
            }
        }

        void WorkerLoop()
        {
            var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (queue.TryDequeue(out var directory))
                    {
                        var finished = false;
                        try
                        {
                            EnumerateDirectory(
                                directory,
                                buffer,
                                seenFileIds,
                                tracker,
                                cancellationToken,
                                ref reparseDirectories,
                                ref reparseFiles,
                                ref hardLinkAliases,
                                queue,
                                ref pending,
                                RecordFailure);
                        }
                        catch (OperationCanceledException)
                        {
                            return;
                        }
                        catch (Exception ex)
                        {
                            lock (issueGate)
                            {
                                if (issues.Count < MaxIssues)
                                    issues.Add(new ScanIssue(directory.GetFullPath(), $"예기치 않은 오류: {ex.Message}", false));
                            }
                            Interlocked.Increment(ref unreadable);
                        }
                        finally
                        {
                            if (Interlocked.Decrement(ref pending) == 0)
                                finished = true;
                        }
                        if (finished)
                            break;
                    }
                    else
                    {
                        if (Volatile.Read(ref pending) == 0)
                            break;
                        Thread.Sleep(1);
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        unsafe void EnumerateDirectory(
            DirNode directory,
            byte[] buffer,
            ConcurrentDictionary<ulong, byte>? fileIds,
            ScanProgressTracker scanTracker,
            CancellationToken token,
            ref long reparseDirs,
            ref long reparseFiles,
            ref long aliases,
            ConcurrentQueue<DirNode> workQueue,
            ref long workPending,
            Action<string, int, bool> onFailure)
        {
            var directoryPath = directory.GetFullPath();
            scanTracker.SetCurrentPath(directoryPath);
            token.ThrowIfCancellationRequested();

            using var handle = DirectoryNative.CreateFileW(
                PathUtil.ToExtendedPath(directoryPath),
                DirectoryNative.FileListDirectory,
                DirectoryNative.ShareReadWriteDelete,
                IntPtr.Zero,
                DirectoryNative.OpenExisting,
                DirectoryNative.FileFlagBackupSemantics,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                onFailure(directoryPath, Marshal.GetLastWin32Error(), true);
                return;
            }

            fixed (byte* raw = buffer)
            {
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    if (!DirectoryNative.GetFileInformationByHandleEx(
                            handle,
                            DirectoryNative.FileIdBothDirectoryInfo,
                            raw,
                            BufferSize))
                    {
                        var error = Marshal.GetLastWin32Error();
                        if (error != ErrorNoMoreFiles)
                            onFailure(directoryPath, error, false);
                        break;
                    }

                    var batch = new ReadOnlySpan<byte>(raw, BufferSize);
                    if (!ProcessBatch(
                            batch,
                            directory,
                            fileIds,
                            scanTracker,
                            token,
                            ref reparseDirs,
                            ref reparseFiles,
                            ref aliases,
                            workQueue,
                            ref workPending))
                    {
                        onFailure(directoryPath, 1337, false);
                        break;
                    }

                    scanTracker.SetCurrentPath(directoryPath);
                }
            }
        }

        var tasks = new Task[workerCount];
        for (var i = 0; i < workerCount; i++)
        {
            tasks[i] = Task.Factory.StartNew(
                WorkerLoop,
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        try
        {
            Task.WaitAll(tasks);
        }
        catch (AggregateException aggregate)
        {
            var flattened = aggregate.Flatten();
            var cancellation = flattened.InnerExceptions.OfType<OperationCanceledException>().FirstOrDefault();
            if (cancellation is not null)
                throw cancellation;
            throw flattened.InnerExceptions[0];
        }

        cancellationToken.ThrowIfCancellationRequested();

        root.Aggregate();
        tracker.SetStage("검사 결과를 정리하는 중");
        tracker.SetCurrentPath(normalizedRoot);

        var completed = DateTimeOffset.Now;
        var volume = VolumeSnapshot.TryCapture(normalizedRoot);

        ScanIssue[] issueSnapshot;
        lock (issueGate)
        {
            issueSnapshot = issues
                .OrderByDescending(static i => i.AccessDenied)
                .ThenBy(static i => i.Path, StringComparer.OrdinalIgnoreCase)
                .Take(MaxIssues)
                .ToArray();
        }

        tracker.Report(force: true);

        return new ScanResult
        {
            Root = root,
            RootPath = normalizedRoot,
            Engine = ScanEngineUsed.Directory,
            StartedAt = started,
            CompletedAt = completed,
            Duration = completed - started,
            Volume = volume,
            WorkerCount = workerCount,
            AccessDeniedDirectories = Interlocked.Read(ref accessDenied),
            UnreadableDirectories = Interlocked.Read(ref unreadable),
            ReparseDirectories = Interlocked.Read(ref reparseDirectories),
            ReparseFiles = Interlocked.Read(ref reparseFiles),
            HardLinkAliases = Interlocked.Read(ref hardLinkAliases),
            Issues = issueSnapshot,
            FallbackReason = fallbackReason
        };
    }

    private static bool ProcessBatch(
        ReadOnlySpan<byte> batch,
        DirNode directory,
        ConcurrentDictionary<ulong, byte>? seenFileIds,
        ScanProgressTracker tracker,
        CancellationToken cancellationToken,
        ref long reparseDirectories,
        ref long reparseFiles,
        ref long hardLinkAliases,
        ConcurrentQueue<DirNode> queue,
        ref long pending)
    {
        var offset = 0;
        var capacity = batch.Length;

        while (offset + NameOffset <= capacity)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var entry = batch[offset..];
            var next = BinaryPrimitives.ReadInt32LittleEndian(entry);
            var nameLength = BinaryPrimitives.ReadInt32LittleEndian(entry[NameLengthOffset..]);
            if (nameLength <= 0 || (nameLength & 1) != 0 || NameOffset + nameLength > capacity - offset)
                return false;

            if (next != 0 && (next < NameOffset || (next & 7) != 0 || offset + next > capacity))
                return false;

            var attributes = (FileAttributes)BinaryPrimitives.ReadUInt32LittleEndian(entry[AttributesOffset..]);
            var name = Encoding.Unicode.GetString(entry.Slice(NameOffset, nameLength));

            if (name is not ("." or ".."))
            {
                var isDirectory = (attributes & FileAttributes.Directory) != 0;
                var isReparse = (attributes & FileAttributes.ReparsePoint) != 0;
                var fileId = BinaryPrimitives.ReadUInt64LittleEndian(entry[FileIdOffset..]);

                if (isDirectory)
                {
                    var child = new DirNode(name) { IsReparsePoint = isReparse };
                    directory.AddDirectory(child);
                    tracker.AddDirectories();

                    if (isReparse)
                    {
                        Interlocked.Increment(ref reparseDirectories);
                    }
                    else
                    {
                        queue.Enqueue(child);
                        Interlocked.Increment(ref pending);
                    }
                }
                else
                {
                    var logical = Math.Max(0, BinaryPrimitives.ReadInt64LittleEndian(entry[LogicalOffset..]));
                    var allocated = Math.Max(0, BinaryPrimitives.ReadInt64LittleEndian(entry[AllocatedOffset..]));

                    if (isReparse)
                    {
                        // A file symlink stores only its link metadata here; following it could double count.
                        directory.AddFile(new FileItem(name, 0, 0, attributes, counted: true));
                        Interlocked.Increment(ref reparseFiles);
                        tracker.AddFiles(1, 0);
                    }
                    else
                    {
                        var counted = true;
                        if (seenFileIds is not null && fileId != 0 && !seenFileIds.TryAdd(fileId, 0))
                        {
                            counted = false;
                            Interlocked.Increment(ref hardLinkAliases);
                        }

                        directory.AddFile(new FileItem(name, logical, allocated, attributes, counted));
                        tracker.AddFiles(1, counted ? allocated : 0);
                    }
                }
            }

            if (next == 0)
                break;
            offset += next;
        }

        return true;
    }
}

internal static unsafe class DirectoryNative
{
    public const uint FileListDirectory = 0x00000001;
    public const uint ShareReadWriteDelete = 0x00000007;
    public const uint OpenExisting = 3;
    public const uint FileFlagBackupSemantics = 0x02000000;
    public const int FileIdBothDirectoryInfo = 10;

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetFileInformationByHandleEx(
        SafeFileHandle hFile,
        int fileInformationClass,
        byte* lpFileInformation,
        uint dwBufferSize);
}
