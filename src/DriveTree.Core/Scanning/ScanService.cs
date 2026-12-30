using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.Core.Scanning;

/// <summary>Chooses between the NTFS MFT path and folder traversal, with a safe automatic fallback.</summary>
public static class ScanService
{
    private const double MaxMftErrorFraction = 0.15;

    public static bool CanUseMft(string rootPath, bool? isElevated = null)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            var normalized = PathUtil.TrimTrailingSeparator(Path.GetFullPath(rootPath.Trim().Trim('"')));
            if (!PathUtil.IsDriveRoot(normalized))
                return false;
            if (!(isElevated ?? Elevation.IsElevated()))
                return false;

            var drive = new DriveInfo(PathUtil.GetDriveRoot(normalized));
            if (!drive.IsReady || !string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
                return false;
            return drive.DriveType is DriveType.Fixed or DriveType.Removable;
        }
        catch
        {
            return false;
        }
    }

    public static ScanResult Scan(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normalizedRoot = PathUtil.NormalizeDirectoryPath(request.RootPath);
        var started = DateTimeOffset.Now;

        if (request.Engine == ScanEngineKind.Directory)
            return DirectoryScanner.Scan(normalizedRoot, request, progress, cancellationToken, started);

        var canUseMft = CanUseMft(normalizedRoot);
        if (request.Engine == ScanEngineKind.NtfsMft && !canUseMft)
        {
            throw new MftScanException(
                "NTFS 빠른 검사는 관리자 권한으로 실행한 NTFS 드라이브 전체에서만 사용할 수 있습니다. " +
                "폴더 탐색을 사용하거나 관리자 권한으로 다시 실행하세요.");
        }

        string? fallbackReason = null;
        if (canUseMft)
        {
            try
            {
                var mftResult = MftScanner.Scan(normalizedRoot, progress, cancellationToken, started);
                if (IsMftResultPlausible(mftResult, out var reason))
                    return mftResult;

                fallbackReason = reason;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or MftScanException)
            {
                if (request.Engine == ScanEngineKind.NtfsMft)
                {
                    if (ex is MftScanException)
                        throw;
                    throw new MftScanException(ex.Message, ex);
                }

                fallbackReason = ex is UnauthorizedAccessException
                    ? "관리자 권한이 없어 NTFS 빠른 검사를 사용하지 못했습니다."
                    : ex.Message;
            }
        }

        return DirectoryScanner.Scan(normalizedRoot, request, progress, cancellationToken, started, fallbackReason);
    }

    /// <summary>
    /// MFT accounting excludes NTFS metadata and directory index allocations, so a small shortfall
    /// against the volume's used bytes is expected. A large gap means the tree is incomplete or wrong.
    /// </summary>
    public static bool IsMftResultPlausible(ScanResult result, out string reason)
    {
        reason = string.Empty;
        var used = result.Volume?.UsedBytes ?? 0;
        if (used <= 0)
            return true;

        var accounted = (double)result.Root.AllocatedSize + result.ExcludedBytes;
        var error = Math.Abs(accounted - used) / used;
        if (error <= MaxMftErrorFraction)
            return true;

        reason = $"MFT 검사 합계가 볼륨 사용량과 크게 달라 폴더 탐색으로 다시 검사했습니다. " +
                 $"(계산 {ByteSize.Format((long)accounted)}, 볼륨 사용 {ByteSize.Format(used)})";
        return false;
    }
}
