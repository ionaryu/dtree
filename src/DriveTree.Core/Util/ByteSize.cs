using System.Globalization;

namespace DriveTree.Core.Util;

/// <summary>Windows-style binary size formatting (1 KB = 1024 bytes).</summary>
public static class ByteSize
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];

    public static string Format(long bytes, IFormatProvider? provider = null)
    {
        if (bytes < 0)
            return "—";
        if (bytes < 1024)
            return bytes.ToString("N0", provider ?? CultureInfo.CurrentCulture) + " B";

        var value = (double)bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var format = value >= 10 ? "0.#" : "0.00";
        return value.ToString(format, provider ?? CultureInfo.CurrentCulture) + " " + Units[unit];
    }

    public static string FormatElapsed(TimeSpan elapsed, IFormatProvider? provider = null)
    {
        if (elapsed < TimeSpan.Zero)
            elapsed = TimeSpan.Zero;
        return elapsed.TotalHours >= 1
            ? string.Format(provider ?? CultureInfo.CurrentCulture, "{0}:{1:00}:{2:00}", (int)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds)
            : string.Format(provider ?? CultureInfo.CurrentCulture, "{0:00}:{1:00}", (int)elapsed.TotalMinutes, elapsed.Seconds);
    }

    public static string FormatShare(double fraction, IFormatProvider? provider = null)
    {
        if (double.IsNaN(fraction) || fraction <= 0)
            return "0%";
        var percent = fraction * 100;
        var format = percent >= 10 ? "0.#" : "0.0#";
        return percent.ToString(format, provider ?? CultureInfo.CurrentCulture) + "%";
    }
}
