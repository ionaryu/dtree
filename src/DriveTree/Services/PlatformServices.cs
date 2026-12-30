using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DriveTree.Services;

internal enum ElevationLaunchResult
{
    Started,
    Cancelled,
    Failed
}

internal static class ShellService
{
    public static string? OpenFolder(string path)
    {
        if (!Directory.Exists(path))
            return "폴더를 찾을 수 없습니다.";

        return StartExplorer($"\"{path}\"");
    }

    public static string? RevealFile(string path)
    {
        if (!File.Exists(path))
            return "파일을 찾을 수 없습니다.";

        return StartExplorer($"/select,\"{path}\"");
    }

    private static string? StartExplorer(string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", arguments)
            {
                UseShellExecute = true
            });
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return ex.Message;
        }
    }
}

internal static class ElevationService
{
    private static readonly char[] SpecialShellChars = [' ', '\t', '\n', '\v', '"'];

    public static ElevationLaunchResult TryRestartElevated(string targetPath, out string? error)
    {
        error = null;
        try
        {
            var processPath = Environment.ProcessPath ?? Application.ExecutablePath;
            var arguments = string.Empty;

            // When launched as "dotnet DriveTree.dll" during development, elevation needs the DLL too.
            if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            {
                var assemblyPath = Application.ExecutablePath;
                arguments = QuoteArgument(assemblyPath) + " ";
            }

            arguments += "--scan-root " + QuoteArgument(targetPath);

            var startInfo = new ProcessStartInfo(processPath)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = arguments,
                WorkingDirectory = AppContext.BaseDirectory
            };

            Process.Start(startInfo);
            return ElevationLaunchResult.Started;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return ElevationLaunchResult.Cancelled;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            error = ex.Message;
            return ElevationLaunchResult.Failed;
        }
    }

    /// <summary>Quotes one argument for CreateProcess-style command-line parsing.</summary>
    private static string QuoteArgument(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny(SpecialShellChars) < 0)
            return argument;

        var builder = new System.Text.StringBuilder();
        builder.Append('"');
        var backslashes = 0;
        foreach (var character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
            {
                builder.Append('\\', backslashes * 2 + 1);
                builder.Append('"');
                backslashes = 0;
                continue;
            }

            if (backslashes > 0)
            {
                builder.Append('\\', backslashes);
                backslashes = 0;
            }

            builder.Append(character);
        }

        if (backslashes > 0)
            builder.Append('\\', backslashes * 2);
        builder.Append('"');
        return builder.ToString();
    }
}

internal static class DwmChrome
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void Apply(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            return;

        try
        {
            var dark = 1;
            _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            {
                var rounded = 2; // DWMWCP_ROUND
                _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref rounded, sizeof(int));

                var caption = ToColorRef(UI.Theme.Navy);
                _ = DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref caption, sizeof(int));
                var text = ToColorRef(Color.White);
                _ = DwmSetWindowAttribute(handle, DwmwaTextColor, ref text, sizeof(int));
            }
        }
        catch
        {
            // DWM theming is cosmetic and differs across Windows builds.
        }
    }

    private static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);
}

internal static class AppLog
{
    public static string LogPath => Path.Combine(AppSettings.DataDirectory, "DriveTree.log");

    public static void Error(string context, Exception exception)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.DataDirectory);
            File.AppendAllText(LogPath, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {context}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never crash the UI.
        }
    }

    public static void Info(string message)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.DataDirectory);
            File.AppendAllText(LogPath, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never crash the UI.
        }
    }
}
