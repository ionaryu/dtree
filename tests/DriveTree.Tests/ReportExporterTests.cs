using System.Text.Json;
using DriveTree.Core.Analysis;
using DriveTree.Core.Models;
using DriveTree.Core.Scanning;

namespace DriveTree.Tests;

internal static class ReportExporterTests
{
    public static void Run()
    {
        TestRunner.Run("JSON report contains summary and full tree", () =>
        {
            var result = BuildFixture();
            var path = Path.Combine(Path.GetTempPath(), "DriveTreeReport-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                ReportExporter.WriteJson(result, path);
                using var document = JsonDocument.Parse(File.ReadAllBytes(path));
                var root = document.RootElement;
                Check.Equal("DriveTree", root.GetProperty("tool").GetString(), "tool name");
                Check.Equal("Directory", root.GetProperty("engine").GetString(), "engine");
                Check.Equal(2, root.GetProperty("summary").GetProperty("files").GetInt32(), "file count");
                Check.Equal(16384L, root.GetProperty("summary").GetProperty("allocatedBytes").GetInt64(), "allocated bytes");
                Check.Equal(2, root.GetProperty("summary").GetProperty("folders").GetInt32(), "folder count");
                Check.True(root.GetProperty("summary").GetProperty("isPartial").GetBoolean(), "partial flag");

                var tree = root.GetProperty("tree");
                Check.Equal("C:\\가상", tree.GetProperty("path").GetString(), "root path");
                var folders = tree.GetProperty("folders");
                Check.Equal(1, folders.GetArrayLength(), "one direct folder in JSON");
                var sub = folders.EnumerateArray().Single(f => f.GetProperty("name").GetString() == "sub,dir");
                Check.Equal(1, sub.GetProperty("folders").GetArrayLength(), "nested folder in JSON");
                Check.Equal(1, sub.GetProperty("fileCount").GetInt32(), "nested counted file total");
                Check.Equal(1, sub.GetProperty("folderCount").GetInt32(), "nested folder total");
                var subSub = sub.GetProperty("folders")[0];
                Check.Equal(1, subSub.GetProperty("files").GetArrayLength(), "nested file included");
                Check.Equal(1, subSub.GetProperty("fileCount").GetInt32(), "fileCount is the numeric count");
                Check.Equal(0, subSub.GetProperty("folderCount").GetInt32(), "folderCount is the numeric count");
                Check.Equal("한글 파일.txt", subSub.GetProperty("files")[0].GetProperty("name").GetString(), "Korean filename survives");
                Check.Equal(1, tree.GetProperty("files").GetArrayLength(), "root-level file included");
                Check.Equal(1, root.GetProperty("issues").GetArrayLength(), "one issue exported");
                Check.Equal(@"C:\가상\secret", root.GetProperty("issues")[0].GetProperty("path").GetString(), "issue path");
            }
            finally
            {
                TryDelete(path);
            }
        });

        TestRunner.Run("CSV report quotes paths and lists folders", () =>
        {
            var result = BuildFixture();
            var path = Path.Combine(Path.GetTempPath(), "DriveTreeReport-" + Guid.NewGuid().ToString("N") + ".csv");
            try
            {
                ReportExporter.WriteCsv(result, path);
                var bytes = File.ReadAllBytes(path);
                Check.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 BOM for Excel");
                var lines = File.ReadAllLines(path);
                Check.Equal("Path,AllocatedBytes,LogicalBytes,CountedFiles,Subfolders,Synthetic,ReparsePoint", lines[0], "header");
                Check.Equal(4, lines.Length, "header plus three folders");
                Check.True(lines.Any(l => l.StartsWith("\"C:\\가상\\sub,dir\"", StringComparison.Ordinal)), "comma path quoted");
                Check.True(lines.Any(l => l.StartsWith("\"C:\\가상\\sub,dir\\nested\",", StringComparison.Ordinal)), "nested folder listed and quoted");
            }
            finally
            {
                TryDelete(path);
            }
        });
    }

    private static ScanResult BuildFixture()
    {
        var root = new DirNode("가상") { RootPath = @"C:\가상" };
        var sub = new DirNode("sub,dir");
        var nested = new DirNode("nested");
        root.AddDirectory(sub);
        sub.AddDirectory(nested);
        root.AddFile(new FileItem("root.bin", 4000, 4096));
        nested.AddFile(new FileItem("한글 파일.txt", 12_000, 12_288));
        root.Aggregate();

        return new ScanResult
        {
            Root = root,
            RootPath = @"C:\가상",
            Engine = ScanEngineUsed.Directory,
            StartedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            CompletedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 7, TimeSpan.Zero),
            Duration = TimeSpan.FromSeconds(2),
            AccessDeniedDirectories = 1,
            Issues = [new ScanIssue(@"C:\가상\secret", "관리자 권한이 없어 읽지 못했습니다.", true)]
        };
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Temp file cleanup must not hide a test result.
        }
    }
}
