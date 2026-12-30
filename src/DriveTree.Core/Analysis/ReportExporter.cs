using System.Globalization;
using System.Text;
using System.Text.Json;
using DriveTree.Core.Models;

namespace DriveTree.Core.Analysis;

/// <summary>Writes scan results for later inspection. JSON contains files; CSV lists folders.</summary>
public static class ReportExporter
{
    public static void WriteJson(ScanResult result, string path)
    {
        ArgumentNullException.ThrowIfNull(result);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024);
        using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartObject();
        writer.WriteString("tool", "DriveTree");
        writer.WriteString("formatVersion", "1");
        writer.WriteString("generatedAt", DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture));
        writer.WriteString("rootPath", result.RootPath);
        writer.WriteString("engine", result.Engine.ToString());
        writer.WriteString("engineName", result.EngineName);
        writer.WriteNumber("durationSeconds", Math.Round(result.Duration.TotalSeconds, 3));

        writer.WritePropertyName("volume");
        if (result.Volume is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStartObject();
            writer.WriteString("rootPath", result.Volume.RootPath);
            writer.WriteString("label", result.Volume.Label);
            writer.WriteString("format", result.Volume.Format);
            writer.WriteNumber("totalBytes", result.Volume.TotalBytes);
            writer.WriteNumber("usedBytes", result.Volume.UsedBytes);
            writer.WriteNumber("freeBytes", result.Volume.FreeBytes);
            writer.WriteNumber("availableFreeBytes", result.Volume.AvailableFreeBytes);
            writer.WriteEndObject();
        }

        writer.WriteStartObject("summary");
        writer.WriteNumber("allocatedBytes", result.Root.AllocatedSize);
        writer.WriteNumber("logicalBytes", result.Root.LogicalSize);
        writer.WriteNumber("files", result.Root.TotalFiles);
        writer.WriteNumber("folders", result.Root.TotalDirectories);
        writer.WriteNumber("usedBytes", result.UsedBytes);
        writer.WriteNumber("totalBytes", result.TotalBytes);
        writer.WriteNumber("freeBytes", result.FreeBytes);
        writer.WriteNumber("coverageOfUsed", Math.Round(result.CoverageOfUsed, 6));
        writer.WriteNumber("accessDeniedDirectories", result.AccessDeniedDirectories);
        writer.WriteNumber("unreadableDirectories", result.UnreadableDirectories);
        writer.WriteNumber("reparseDirectories", result.ReparseDirectories);
        writer.WriteNumber("reparseFiles", result.ReparseFiles);
        writer.WriteNumber("hardLinkAliases", result.HardLinkAliases);
        writer.WriteNumber("orphanFiles", result.OrphanFiles);
        writer.WriteNumber("excludedFiles", result.ExcludedFiles);
        writer.WriteNumber("excludedBytes", result.ExcludedBytes);
        writer.WriteNumber("invalidRecords", result.InvalidRecords);
        writer.WriteBoolean("isPartial", result.IsPartial);
        writer.WriteString("fallbackReason", result.FallbackReason);
        writer.WriteEndObject();

        writer.WriteStartArray("issues");
        foreach (var issue in result.Issues)
        {
            writer.WriteStartObject();
            writer.WriteString("path", issue.Path);
            writer.WriteString("reason", issue.Reason);
            writer.WriteBoolean("accessDenied", issue.AccessDenied);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WritePropertyName("tree");
        WriteNode(writer, result.Root);
        writer.WriteEndObject();
    }

    public static void WriteCsv(ScanResult result, string path)
    {
        ArgumentNullException.ThrowIfNull(result);
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.WriteLine("Path,AllocatedBytes,LogicalBytes,CountedFiles,Subfolders,Synthetic,ReparsePoint");
        WriteCsvFolder(writer, result.Root);
    }

    private static void WriteCsvFolder(StreamWriter writer, DirNode node)
    {
        writer.Write(Csv(node.GetFullPath()));
        writer.Write(',');
        writer.Write(node.AllocatedSize.ToString(CultureInfo.InvariantCulture));
        writer.Write(',');
        writer.Write(node.LogicalSize.ToString(CultureInfo.InvariantCulture));
        writer.Write(',');
        writer.Write(node.TotalFiles.ToString(CultureInfo.InvariantCulture));
        writer.Write(',');
        writer.Write(node.TotalDirectories.ToString(CultureInfo.InvariantCulture));
        writer.Write(',');
        writer.Write(node.IsSynthetic ? "true" : "false");
        writer.Write(',');
        writer.WriteLine(node.IsReparsePoint ? "true" : "false");

        foreach (var child in node.Directories)
            WriteCsvFolder(writer, child);
    }

    private static string Csv(string value)
    {
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0)
            return value;
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static void WriteNode(Utf8JsonWriter writer, DirNode node)
    {
        writer.WriteStartObject();
        writer.WriteString("name", node.Name);
        writer.WriteString("path", node.GetFullPath());
        writer.WriteNumber("allocatedBytes", node.AllocatedSize);
        writer.WriteNumber("logicalBytes", node.LogicalSize);
        writer.WriteNumber("fileCount", node.TotalFiles);
        writer.WriteNumber("folderCount", node.TotalDirectories);
        if (node.IsSynthetic)
            writer.WriteBoolean("synthetic", true);
        if (node.IsReparsePoint)
            writer.WriteBoolean("reparsePoint", true);

        writer.WriteStartArray("folders");
        foreach (var child in node.Directories)
            WriteNode(writer, child);
        writer.WriteEndArray();

        writer.WriteStartArray("files");
        foreach (var file in node.Files)
        {
            writer.WriteStartObject();
            writer.WriteString("name", file.Name);
            writer.WriteNumber("allocatedBytes", file.AllocatedSize);
            writer.WriteNumber("logicalBytes", file.LogicalSize);
            if (!file.Counted)
                writer.WriteBoolean("hardLinkAlias", true);
            if (file.IsReparsePoint)
                writer.WriteBoolean("reparsePoint", true);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
