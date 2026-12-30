using DriveTree.Core.Util;

namespace DriveTree.Core.Models;

/// <summary>Drive capacity values captured when a scan finishes.</summary>
public sealed record VolumeSnapshot(
    string RootPath,
    string Label,
    string Format,
    long TotalBytes,
    long FreeBytes,
    long AvailableFreeBytes)
{
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);

    public double UsedFraction => TotalBytes > 0 ? (double)UsedBytes / TotalBytes : 0;

    public string DriveLetter => PathUtil.GetDriveLetter(RootPath);

    public string DisplayName
    {
        get
        {
            var drive = DriveLetter + ":";
            return string.IsNullOrWhiteSpace(Label) ? drive : $"{drive}  {Label}";
        }
    }

    public static VolumeSnapshot? TryCapture(string path)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        try
        {
            var root = PathUtil.GetDriveRoot(path);
            var drive = new DriveInfo(root);
            if (!drive.IsReady || drive.TotalSize <= 0)
                return null;

            var label = string.Empty;
            var format = string.Empty;
            try
            {
                label = drive.VolumeLabel;
            }
            catch
            {
                // Some volumes do not expose a label; capacity is still useful.
            }

            try
            {
                format = drive.DriveFormat;
            }
            catch
            {
                // Keep capacity working when the format cannot be read.
            }

            return new VolumeSnapshot(
                root,
                label,
                format,
                drive.TotalSize,
                drive.TotalFreeSpace,
                drive.AvailableFreeSpace);
        }
        catch
        {
            return null;
        }
    }
}
