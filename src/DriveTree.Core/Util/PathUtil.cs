using System.Text;
using DriveTree.Core.Models;

namespace DriveTree.Core.Util;

/// <summary>Path helpers that keep drive roots such as <c>C:\</c> well formed.</summary>
public static class PathUtil
{
    public static string NormalizeDirectoryPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("A folder path is required.", nameof(path));

        var full = Path.GetFullPath(path.Trim().Trim('"'));
        if (!Directory.Exists(full))
            throw new DirectoryNotFoundException($"폴더를 찾을 수 없습니다: {full}");

        return TrimTrailingSeparator(full);
    }

    /// <summary>Returns <c>C:\</c> for a drive root and keeps no trailing slash elsewhere.</summary>
    public static string TrimTrailingSeparator(string fullPath)
    {
        if (fullPath.Length <= 3)
            return fullPath;

        var trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
    }

    public static bool IsDriveRoot(string path)
    {
        var normalized = TrimTrailingSeparator(path);
        return normalized.Length >= 2 && normalized[1] == ':' &&
               (normalized.Length == 2 || (normalized.Length == 3 && normalized[2] == '\\'));
    }

    public static string GetDriveRoot(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(root))
            throw new ArgumentException("드라이브 문자를 확인할 수 없는 경로입니다.", nameof(path));
        return root;
    }

    public static string GetDriveLetter(string path)
    {
        var root = GetDriveRoot(path);
        return root.TrimEnd('\\', ':');
    }

    public static string Combine(string directory, string name)
    {
        if (directory.EndsWith(Path.DirectorySeparatorChar) || directory.EndsWith(Path.AltDirectorySeparatorChar))
            return directory + name;
        return directory + Path.DirectorySeparatorChar + name;
    }

    /// <summary>Adds the Win32 extended prefix so paths longer than MAX_PATH can be opened.</summary>
    public static string ToExtendedPath(string fullPath)
    {
        if (fullPath.StartsWith(@"\\?\", StringComparison.Ordinal))
            return fullPath;
        if (fullPath.StartsWith(@"\\", StringComparison.Ordinal))
            return @"\\?\UNC\" + fullPath[2..];
        return @"\\?\" + fullPath;
    }

    public static string GetDisplayName(string path)
    {
        if (IsDriveRoot(path))
            return GetDriveLetter(path) + ":";

        var trimmed = TrimTrailingSeparator(Path.GetFullPath(path));
        var leaf = Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(leaf) ? trimmed : leaf;
    }

    public static string GetDirectoryPath(DirNode node) => node.GetFullPath();

    public static string GetEntryPath(EntryView entry)
    {
        if (entry.Directory is not null)
            return entry.Directory.GetFullPath();
        return entry.File?.GetFullPath() ?? string.Empty;
    }

    internal static string BuildPath(string[] segments, string rootPath)
    {
        var builder = new StringBuilder(rootPath);
        for (var i = segments.Length - 1; i >= 0; i--)
        {
            if (builder.Length > 0 &&
                builder[^1] != Path.DirectorySeparatorChar &&
                builder[^1] != Path.AltDirectorySeparatorChar)
                builder.Append(Path.DirectorySeparatorChar);
            builder.Append(segments[i]);
        }
        return builder.ToString();
    }
}
