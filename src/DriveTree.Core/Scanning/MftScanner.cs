using System.Buffers;
using System.ComponentModel;
using System.Runtime.InteropServices;
using DriveTree.Core.Models;
using DriveTree.Core.Util;
using Microsoft.Win32.SafeHandles;

namespace DriveTree.Core.Scanning;

/// <summary>
/// Elevated NTFS scan. Streams $MFT records through the run list decoded from record 0 and hands
/// them to <see cref="MftTreeAssembler"/>. Raw I/O stays here.
/// </summary>
public static class MftScanner
{
    private const long RootRecordNumber = 5;
    private const ulong RootFallbackReference = 0x0005000000000005UL;
    private const int RecordsPerReadBuffer = 4096;
    private const int MaxIssues = 1000;

    public static ScanResult Scan(
        string rootPath,
        IProgress<ScanProgress>? progress,
        CancellationToken cancellationToken,
        DateTimeOffset? startedAt = null)
    {
        if (!OperatingSystem.IsWindows())
            throw new MftScanException("NTFS 빠른 검사는 Windows에서만 사용할 수 있습니다.");

        var normalizedRoot = PathUtil.NormalizeDirectoryPath(rootPath);
        if (!PathUtil.IsDriveRoot(normalizedRoot))
            throw new MftScanException("NTFS 빠른 검사는 드라이브 전체(예: C:\\)에만 사용할 수 있습니다.");

        var driveInfo = new DriveInfo(PathUtil.GetDriveRoot(normalizedRoot));
        if (!driveInfo.IsReady)
            throw new MftScanException("드라이브가 준비되지 않았습니다.");
        if (!string.Equals(driveInfo.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
            throw new MftScanException("NTFS 빠른 검사는 NTFS 볼륨에서만 사용할 수 있습니다.");
        if (driveInfo.DriveType is DriveType.Network or DriveType.CDRom or DriveType.NoRootDirectory)
            throw new MftScanException("이 드라이브 유형은 NTFS 빠른 검사를 지원하지 않습니다.");

        var started = startedAt ?? DateTimeOffset.Now;
        var tracker = new ScanProgressTracker(ScanEngineUsed.NtfsMft, progress, cancellationToken, normalizedRoot);

        try
        {
            using var volume = NtfsNative.OpenVolume(normalizedRoot);
            var volumeData = NtfsNative.GetVolumeData(volume);
            var clusterSize = checked((long)volumeData.BytesPerCluster);
            var sectorSize = checked((int)volumeData.BytesPerSector);
            var recordSize = checked((int)volumeData.BytesPerFileRecordSegment);
            var mftLength = volumeData.MftValidDataLength;

            if (clusterSize < 512 || clusterSize > 2 * 1024 * 1024 ||
                sectorSize < 512 || sectorSize > 65536 ||
                recordSize < 512 || recordSize > 65536 || recordSize % sectorSize != 0 ||
                mftLength <= 0 || volumeData.MftStartLcn < 0)
            {
                throw new MftScanException("NTFS 볼륨 정보가 올바르지 않습니다.");
            }

            var rootReference = NtfsNative.TryGetDirectoryFileId(normalizedRoot);
            if (rootReference == 0)
                rootReference = RootFallbackReference;
            if ((rootReference & 0x0000FFFFFFFFFFFFUL) != (ulong)RootRecordNumber)
                throw new MftScanException("NTFS 루트 폴더 참조 번호를 확인하지 못했습니다.");

            // Record 0 is the $MFT file itself. Its first extent is at MftStartLcn; the mapping
            // pairs in this record describe all extents and therefore the whole table.
            var bootstrap = new byte[recordSize];
            ReadExactly(volume, bootstrap, checked(volumeData.MftStartLcn * clusterSize));
            if (!MftParser.ApplyFixup(bootstrap, sectorSize) ||
                !MftParser.TryReadUnnamedDataRuns(bootstrap, out var runs, out _) ||
                runs.Count == 0)
            {
                throw new MftScanException("$MFT 레코드 0에서 데이터 위치를 읽지 못했습니다.");
            }

            long readableBytes = 0;
            foreach (var run in runs)
            {
                if (run.IsSparse || run.Lcn < 0 || run.ClusterCount <= 0)
                    throw new MftScanException("$MFT의 데이터 위치에 지원하지 않는 구간이 있습니다.");
                readableBytes = checked(readableBytes + run.ClusterCount * clusterSize);
            }
            if (readableBytes < mftLength)
                throw new MftScanException("$MFT 데이터 구간이 파일 목록 길이보다 짧습니다.");

            var assembler = new MftTreeAssembler(normalizedRoot, rootReference, tracker);
            var readBuffer = ArrayPool<byte>.Shared.Rent(RecordsPerReadBuffer * recordSize);
            var carry = new byte[recordSize];
            try
            {
                var remaining = mftLength;
                long recordIndex = 0;
                var carryCount = 0;

                foreach (var run in runs)
                {
                    if (remaining <= 0)
                        break;

                    var runBytes = Math.Min(checked(run.ClusterCount * clusterSize), remaining);
                    var runPhysicalBase = checked(run.Lcn * clusterSize);
                    var runOffset = 0L;

                    while (runBytes > 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var wanted = (int)Math.Min(readBuffer.Length, runBytes);
                        ReadExactly(volume, readBuffer.AsSpan(0, wanted), checked(runPhysicalBase + runOffset));

                        var position = 0;
                        while (position < wanted)
                        {
                            var needed = recordSize - carryCount;
                            var take = Math.Min(needed, wanted - position);
                            Buffer.BlockCopy(readBuffer, position, carry, carryCount, take);
                            carryCount += take;
                            position += take;

                            if (carryCount == recordSize)
                            {
                                assembler.ProcessRecord(carry.AsSpan(0, recordSize), recordIndex, sectorSize);
                                recordIndex++;
                                carryCount = 0;
                            }
                        }

                        runBytes -= wanted;
                        runOffset += wanted;
                        remaining -= wanted;
                        tracker.Report();
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(readBuffer);
            }

            cancellationToken.ThrowIfCancellationRequested();
            tracker.SetStage("공간 크기를 계산하는 중");
            var tree = assembler.Build(cancellationToken);

            var volumeSnapshot = VolumeSnapshot.TryCapture(normalizedRoot);
            var completed = DateTimeOffset.Now;
            var issues = new List<ScanIssue>(1);
            if (tree.InvalidRecords > 0)
                issues.Add(new ScanIssue(normalizedRoot, $"해석하지 못한 MFT 레코드 {tree.InvalidRecords:N0}개", false));

            tracker.Report(force: true);

            return new ScanResult
            {
                Root = tree.Root,
                RootPath = normalizedRoot,
                Engine = ScanEngineUsed.NtfsMft,
                StartedAt = started,
                CompletedAt = completed,
                Duration = completed - started,
                Volume = volumeSnapshot,
                WorkerCount = 1,
                InvalidRecords = tree.InvalidRecords,
                TotalMftRecords = tree.TotalMftRecords,
                MftRuns = runs.Count,
                HardLinkAliases = tree.HardLinkAliases,
                OrphanFiles = tree.OrphanFiles,
                ExcludedFiles = tree.ExcludedFiles,
                ExcludedBytes = tree.ExcludedBytes,
                ReparseDirectories = tree.ReparseDirectories,
                ReparseFiles = tree.ReparseFiles,
                Issues = issues.Take(MaxIssues).ToArray()
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            throw;
        }
        catch (MftScanException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or Win32Exception or OverflowException)
        {
            throw new MftScanException($"NTFS 빠른 검사에 실패했습니다: {ex.Message}", ex);
        }
    }

    private static void ReadExactly(SafeFileHandle handle, Span<byte> destination, long offset)
    {
        var total = 0;
        while (total < destination.Length)
        {
            var read = RandomAccess.Read(handle, destination[total..], offset + total);
            if (read <= 0)
                throw new EndOfStreamException("볼륨에서 예상한 바이트를 읽기 전에 끝났습니다.");
            total += read;
        }
    }
}
