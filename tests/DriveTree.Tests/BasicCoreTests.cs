using System.Globalization;
using DriveTree.Core.Analysis;
using DriveTree.Core.Models;
using DriveTree.Core.Util;

namespace DriveTree.Tests;

internal static class ByteSizeTests
{
    public static void Run()
    {
        var invariant = CultureInfo.InvariantCulture;
        TestRunner.Run("ByteSize formats binary units", () =>
        {
            Check.Equal("0 B", ByteSize.Format(0, invariant), "zero");
            Check.Equal("1,023 B", ByteSize.Format(1023, invariant), "just below KB");
            Check.Equal("1.00 KB", ByteSize.Format(1024, invariant), "one KB");
            Check.Equal("1.50 MB", ByteSize.Format(1024 * 1536, invariant), "1.5 MB");
            Check.Equal("245.3 GB", ByteSize.Format((long)(245.3 * 1024 * 1024 * 1024), invariant), "GB with one decimal");
            Check.Equal("1.02 TB", ByteSize.Format(1024L * 1024 * 1024 * 1024 + 20L * 1024 * 1024 * 1024, invariant), "TB");
            Check.Equal("—", ByteSize.Format(-1, invariant), "negative");
        });

        TestRunner.Run("ByteSize elapsed and share formatting", () =>
        {
            Check.Equal("00:42", ByteSize.FormatElapsed(TimeSpan.FromSeconds(42), invariant), "under a minute");
            Check.Equal("01:05", ByteSize.FormatElapsed(TimeSpan.FromSeconds(65), invariant), "minute");
            Check.Equal("1:01:05", ByteSize.FormatElapsed(TimeSpan.FromSeconds(3665), invariant), "hour");
            Check.Equal("54.3%", ByteSize.FormatShare(0.5432, invariant), "share");
            Check.Equal("0%", ByteSize.FormatShare(0, invariant), "zero share");
        });
    }
}

internal static class ModelTests
{
    public static void Run()
    {
        TestRunner.Run("DirNode aggregates files, folders, aliases and shares", () =>
        {
            var root = new DirNode("C:") { RootPath = @"C:\" };
            var alpha = new DirNode("alpha");
            var beta = new DirNode("beta");
            root.AddDirectory(alpha);
            root.AddDirectory(beta);

            alpha.AddFile(new FileItem("a.bin", 1000, 4096));
            alpha.AddFile(new FileItem("b.bin", 10, 0));
            beta.AddFile(new FileItem("hardlink.bin", 1000, 4096, counted: false));
            // The underlying file is already counted in alpha; beta stays at zero.

            root.Aggregate();
            Check.Equal(4096L, alpha.AllocatedSize, "alpha allocated");
            Check.Equal(1010L, alpha.LogicalSize, "alpha logical");
            Check.Equal(2, alpha.TotalFiles, "alpha files");
            Check.Equal(0L, beta.AllocatedSize, "beta ignores alias");
            Check.Equal(2, root.TotalFiles, "root counts two real files, not the alias");
            Check.Equal(2, root.TotalDirectories, "root descendant folders");
            Check.Equal(4096L, root.AllocatedSize, "root allocated");
            Check.Equal(1010L, root.LogicalSize, "root logical");
            Check.Equal(@"C:\alpha\a.bin", alpha.Files[0].GetFullPath(), "full path");
            Check.Equal(@"C:\beta", beta.GetFullPath(), "folder full path");

            var allocatedRows = root.BuildEntries(SizeMetric.Allocated);
            Check.Equal("alpha", allocatedRows[0].Name, "largest first");
            Check.Near(1.0, allocatedRows[0].Share, 1e-9, "alpha share");
            Check.Near(0.0, allocatedRows[1].Share, 1e-9, "beta share");
            Check.True(root.BuildEntries(SizeMetric.Allocated, includeFiles: false).TrueForAll(e => e.IsDirectory), "folders-only view");

            var logicalRows = alpha.BuildEntries(SizeMetric.Logical);
            Check.Equal("a.bin", logicalRows[0].Name, "logical sort");
            Check.True(beta.BuildEntries(SizeMetric.Allocated).Single(e => e.Name == "hardlink.bin").Note!.Contains("하드 링크"), "alias note");
        });

        TestRunner.Run("DirNode aggregation is repeatable", () =>
        {
            var root = new DirNode("C:") { RootPath = @"C:\" };
            var one = new DirNode("one");
            root.AddDirectory(one);
            one.AddFile(new FileItem("x", 100, 4096));
            root.Aggregate();
            root.Aggregate();
            Check.Equal(4096L, root.AllocatedSize, "no double counting");
            Check.Equal(1, root.TotalFiles, "file count stable");
            Check.Equal(1, root.TotalDirectories, "dir count stable");
        });

        TestRunner.Run("PathUtil normalizes drive roots", () =>
        {
            Check.Equal(@"C:\", PathUtil.TrimTrailingSeparator(@"C:\"), "drive root stays");
            Check.Equal(@"C:\work", PathUtil.TrimTrailingSeparator(@"C:\work\"), "trailing slash removed");
            Check.True(PathUtil.IsDriveRoot(@"C:\"), "drive root detected");
            Check.True(!PathUtil.IsDriveRoot(@"C:\work"), "subfolder is not root");
            Check.Equal(@"\\?\C:\work\file.txt", PathUtil.ToExtendedPath(@"C:\work\file.txt"), "extended local path");
            Check.Equal(@"\\?\UNC\server\share", PathUtil.ToExtendedPath(@"\\server\share"), "extended UNC path");
        });
    }
}

internal static class TreemapLayoutTests
{
    public static void Run()
    {
        TestRunner.Run("Treemap preserves weights, bounds and non-overlap", () =>
        {
            double[] weights = [50, 25, 10, 8, 4, 2, 1];
            var rects = TreemapLayout.Compute(weights, 10, 20, 800, 500);
            Check.Equal(weights.Length, rects.Count, "one rect per weight");
            var totalArea = 800.0 * 500.0;
            var weightSum = weights.Sum();
            var areaSum = 0.0;
            for (var i = 0; i < rects.Count; i++)
            {
                var r = rects[i];
                areaSum += r.Area;
                Check.True(r.X >= 10 - 1e-7 && r.Y >= 20 - 1e-7, $"inside top-left: {r}");
                Check.True(r.X + r.Width <= 810 + 1e-6 && r.Y + r.Height <= 520 + 1e-6, $"inside bottom-right: {r}");
                Check.Near(totalArea * weights[i] / weightSum, r.Area, 1e-4, $"area of {i}");
            }
            Check.Near(totalArea, areaSum, 1e-4, "coverage");

            for (var i = 0; i < rects.Count; i++)
            for (var j = i + 1; j < rects.Count; j++)
            {
                var overlapWidth = Math.Min(rects[i].X + rects[i].Width, rects[j].X + rects[j].Width) - Math.Max(rects[i].X, rects[j].X);
                var overlapHeight = Math.Min(rects[i].Y + rects[i].Height, rects[j].Y + rects[j].Height) - Math.Max(rects[i].Y, rects[j].Y);
                var overlap = Math.Max(0, overlapWidth) * Math.Max(0, overlapHeight);
                Check.True(overlap < 1e-6, $"overlap {i},{j} = {overlap}");
            }
        });

        TestRunner.Run("Treemap handles zero, negative and empty weights", () =>
        {
            var rects = TreemapLayout.Compute([3, 0, -1, 1], 0, 0, 100, 100);
            Check.Equal(4, rects.Count, "count preserved");
            Check.Near(100.0 * 100.0 * 0.75, rects[0].Area, 1e-6, "first area");
            Check.True(rects[1].IsEmpty && rects[2].IsEmpty, "zero/negative produce empty rects");
            Check.Near(2500, rects[3].Area, 1e-6, "last area");
            Check.True(TreemapLayout.Compute([], 0, 0, 10, 10).Count == 0, "empty input");
            Check.True(TreemapLayout.Compute([1, 2], 0, 0, 0, 10).TrueForAll(r => r.IsEmpty), "zero-sized canvas");
        });

        TestRunner.Run("Equal weights form a balanced grid", () =>
        {
            var rects = TreemapLayout.Compute([1, 1, 1, 1], 0, 0, 100, 100);
            Check.True(rects.TrueForAll(r => Math.Abs(r.Area - 2500) < 1e-6), "equal areas");
            Check.True(rects.TrueForAll(r => Math.Abs(r.Width - 50) < 1e-6 && Math.Abs(r.Height - 50) < 1e-6), "2x2 grid");
        });
    }
}
