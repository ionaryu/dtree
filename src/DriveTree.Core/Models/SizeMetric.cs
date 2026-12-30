namespace DriveTree.Core.Models;

/// <summary>Which size is used when ranking and comparing folders.</summary>
public enum SizeMetric
{
    /// <summary>Bytes occupied on the volume (logical-to-disk size for MFT scans).</summary>
    Allocated,

    /// <summary>Logical file length.</summary>
    Logical
}
