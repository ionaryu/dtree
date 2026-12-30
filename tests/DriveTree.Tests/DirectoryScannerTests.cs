using System.Diagnostics;
using System.Runtime.InteropServices;
using DriveTree.Core.Models;
using DriveTree.Core.Scanning;

namespace DriveTree.Tests;

internal static class DirectoryScannerTests
{
    public static void Run()
    {
        TestRunner.Run("Directory scanner counts real files, deduplicates hard links and skips junctions", () =>
        {
            var root = CreateTempRoot();
            string? junction = null;
            try
            {
                var alpha = Path.Combine(root, "alpha");
                var beta = Path.Combine(root, "beta");
                var gamma = Path.Combine(root, "gamma");
                Directory.CreateDirectory(alpha);
                Directory.CreateDirectory(beta);
                Directory.CreateDirectory(gamma);

                WriteFile(Path.Combine(alpha, "big.bin"), 100_000, 17);
                WriteFile(Path.Combine(beta, "small.txt"), 13, 3);
                WriteFile(Path.Combine(gamma, "empty.bin"), 0, 0);

                var hardLink = Path.Combine(beta, "hardlink.bin");
                Check.True(CreateHardLinkW(hardLink, Path.Combine(alpha, "big.bin"), IntPtr.Zero), "hard link created");

                junction = Path.Combine(root, "linkdir");
                var junctionCreated = CreateJunction(junction, alpha);

                var progressEvents = new List<ScanProgress>();
                var progress = new CallbackProgress<ScanProgress>(progressEvents.Add);
                var request = new ScanRequest
                {
                    RootPath = root,
                    Engine = ScanEngineKind.Directory,
                    WorkerCount = 3
                };

                var result = ScanService.Scan(request, progress, CancellationToken.None);

                Check.Equal(ScanEngineUsed.Directory, result.Engine, "engine");
                Check.Equal(100_013L, result.Root.LogicalSize, "logical bytes count the shared file once");
                Check.Equal(3, result.Root.TotalFiles, "big file, small file and empty file");
                Check.Equal(1L, result.HardLinkAliases, "one alias");
                Check.True(result.Root.AllocatedSize >= 100_013, "allocated at least logical");
                Check.Equal(result.Root.AllocatedSize, result.Root.Directories.Where(d => d.Name != "linkdir").Sum(d => d.AllocatedSize), "folder allocations sum to root");
                Check.Equal(0L, result.AccessDeniedDirectories, "no denied folders in temp");
                Check.Equal(0L, result.UnreadableDirectories, "no unreadable folders in temp");
                Check.True(result.Volume is not null, "volume snapshot");
                Check.True(!result.IsPartial, "complete scan");
                Check.True(progressEvents.Count > 0, "progress reported");
                Check.True(progressEvents[^1].IsFinal, "final progress flag");
                Check.True(progressEvents.Any(e => e.Files >= 3), "file progress updates");

                var alphaNode = result.Root.Directories.Single(d => d.Name == "alpha");
                var betaNode = result.Root.Directories.Single(d => d.Name == "beta");
                Check.Equal(2, alphaNode.TotalFiles + betaNode.TotalFiles, "shared pair counted once, small file once");
                Check.Equal(1, alphaNode.Files.Concat(betaNode.Files).Count(f => f.Name == "big.bin"), "big file entry exists once");
                Check.Equal(1, alphaNode.Files.Concat(betaNode.Files).Count(f => f.Name == "hardlink.bin"), "hard link entry exists once");
                Check.True(alphaNode.Files.Concat(betaNode.Files).Count(f => f.Name == "hardlink.bin" && !f.Counted) == 1, "hardlink alias flagged");

                var rows = result.Root.BuildEntries(SizeMetric.Allocated);
                Check.True(rows.First(r => r.IsDirectory).Share > 0.9, "big folder dominates");

                if (junctionCreated)
                {
                    var linkNode = result.Root.Directories.Single(d => d.Name == "linkdir");
                    Check.True(linkNode.IsReparsePoint, "junction flagged");
                    Check.Equal(0, linkNode.Directories.Count + linkNode.Files.Count, "junction content is not traversed");
                    Check.Equal(0L, linkNode.AllocatedSize, "junction does not add target bytes again");
                    Check.True(result.ReparseDirectories >= 1, "reparse count");
                    Check.Equal(4, result.Root.TotalDirectories, "junction is still listed");
                }
                else
                {
                    Check.Equal(3, result.Root.TotalDirectories, "three folders without junction support");
                }
            }
            finally
            {
                Cleanup(root, junction);
            }
        });

        TestRunner.Run("Directory scanner handles an empty folder", () =>
        {
            var root = CreateTempRoot();
            try
            {
                var result = ScanService.Scan(new ScanRequest { RootPath = root, Engine = ScanEngineKind.Directory });
                Check.Equal(0, result.Root.TotalFiles, "no files");
                Check.Equal(0, result.Root.TotalDirectories, "no folders");
                Check.Equal(0L, result.Root.AllocatedSize, "zero bytes");
                Check.Equal(0, result.Root.BuildEntries(SizeMetric.Allocated).Count, "no rows");
                Check.True(!result.IsPartial, "empty is not partial");
            }
            finally
            {
                Cleanup(root, null);
            }
        });

        TestRunner.Run("Directory scanner honors a pre-cancelled token", () =>
        {
            var root = CreateTempRoot();
            try
            {
                using var cts = new CancellationTokenSource();
                cts.Cancel();
                Check.Throws<OperationCanceledException>(
                    () => ScanService.Scan(new ScanRequest { RootPath = root, Engine = ScanEngineKind.Directory }, null, cts.Token),
                    "cancelled scan");
            }
            finally
            {
                Cleanup(root, null);
            }
        });

        TestRunner.Run("Directory scanner reaches deep and long paths", () =>
        {
            var root = CreateTempRoot();
            try
            {
                var current = root;
                for (var i = 0; i < 14; i++)
                {
                    current = Path.Combine(current, "level-" + i);
                }
                Directory.CreateDirectory(current);
                WriteFile(Path.Combine(current, "leaf.bin"), 2048, 2);

                var result = ScanService.Scan(new ScanRequest { RootPath = root, Engine = ScanEngineKind.Directory });
                Check.Equal(1, result.Root.TotalFiles, "one leaf file");
                Check.Equal(14, result.Root.TotalDirectories, "fourteen nested folders");
                Check.Equal(2048L, result.Root.LogicalSize, "leaf size");
                Check.Equal(0L, result.UnreadableDirectories, "no unreadable folders");
            }
            finally
            {
                Cleanup(root, null);
            }
        });
    }

    private static string CreateTempRoot()
    {
        var path = Path.Combine(Path.GetTempPath(), "DriveTreeTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void WriteFile(string path, int length, byte seed)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = new byte[length];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)(seed + i * 31);
        File.WriteAllBytes(path, bytes);
    }

    private static bool CreateJunction(string link, string target)
    {
        try
        {
            var info = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(info);
            if (process is null)
                return false;
            process.WaitForExit(5000);
            return process.ExitCode == 0 && Directory.Exists(link);
        }
        catch
        {
            return false;
        }
    }

    private static void Cleanup(string root, string? junction)
    {
        try
        {
            if (junction is not null && Directory.Exists(junction))
                Directory.Delete(junction, recursive: false);
        }
        catch
        {
            // Best-effort junction removal before deleting the temp tree.
        }

        try
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
        catch
        {
            // A leftover temp folder is harmless; never fail a test result during cleanup.
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
}

internal sealed class CallbackProgress<T> : IProgress<T>
{
    private readonly Action<T> _callback;

    public CallbackProgress(Action<T> callback) => _callback = callback;

    public void Report(T value) => _callback(value);
}
