using DriveTree.Core.Models;
using DriveTree.Core.Scanning;

namespace DriveTree.Tests;

internal static class ScanServiceTests
{
    public static void Run()
    {
        TestRunner.Run("ScanService MFT eligibility requires NTFS drive root and elevation", () =>
        {
            Check.True(ScanService.CanUseMft(@"C:\", isElevated: true), "elevated C: is eligible on this NTFS machine");
            Check.True(!ScanService.CanUseMft(@"C:\", isElevated: false), "standard user is not eligible");
            Check.True(!ScanService.CanUseMft(@"C:\Windows", isElevated: true), "subfolder is not a volume root");
            Check.True(!ScanService.CanUseMft(@"Z:\NoSuchDrive", isElevated: true), "missing drive is not eligible");
        });

        TestRunner.Run("ScanService auto mode falls back to folder scan for a subfolder", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "DriveTreeService-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllBytes(Path.Combine(root, "a.bin"), new byte[4096]);
                var result = ScanService.Scan(new ScanRequest { RootPath = root, Engine = ScanEngineKind.Auto });
                Check.Equal(ScanEngineUsed.Directory, result.Engine, "engine");
                Check.Equal(4096L, result.Root.LogicalSize, "logical size");
                Check.True(result.Root.AllocatedSize >= 4096, "allocated size");
                Check.True(result.FallbackReason is null, "no fallback reason needed for a non-eligible target");
            }
            finally
            {
                try
                {
                    Directory.Delete(root, recursive: true);
                }
                catch
                {
                    // Temp cleanup only.
                }
            }
        });

        TestRunner.Run("ScanService explicit MFT mode explains when it cannot run", () =>
        {
            Check.Throws<MftScanException>(
                () => ScanService.Scan(new ScanRequest { RootPath = Path.GetTempPath(), Engine = ScanEngineKind.NtfsMft }),
                "explicit MFT on a folder");
        });

        TestRunner.Run("MFT plausibility gate catches a large mismatch with volume usage", () =>
        {
            var good = BuildResult(scannedAllocated: 9000, excluded: 500, used: 10_000);
            Check.True(ScanService.IsMftResultPlausible(good, out _), "5% gap accepted");

            var bad = BuildResult(scannedAllocated: 5000, excluded: 0, used: 10_000);
            Check.True(!ScanService.IsMftResultPlausible(bad, out var reason), "50% gap rejected");
            Check.True(reason.Length > 0, "rejection explains the decision");
        });
    }

    private static ScanResult BuildResult(long scannedAllocated, long excluded, long used)
    {
        var root = new DirNode("C:") { RootPath = @"C:\" };
        root.AddFile(new FileItem("data.bin", scannedAllocated, scannedAllocated));
        root.Aggregate();
        var volume = new VolumeSnapshot(@"C:\", "Test", "NTFS", used + 1000, 1000, 1000);
        return new ScanResult
        {
            Root = root,
            RootPath = @"C:\",
            Engine = ScanEngineUsed.NtfsMft,
            StartedAt = DateTimeOffset.Now,
            CompletedAt = DateTimeOffset.Now,
            Duration = TimeSpan.FromSeconds(1),
            Volume = volume,
            ExcludedBytes = excluded
        };
    }
}
