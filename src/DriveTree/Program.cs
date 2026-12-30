using DriveTree.Core.Analysis;
using DriveTree.Core.Models;
using DriveTree.Core.Scanning;
using DriveTree.Services;
using DriveTree.UI;

namespace DriveTree;

internal sealed record LaunchOptions(
    string? ScanRoot,
    ScanEngineKind? Engine,
    string? HeadlessScanPath = null,
    string? ExportPath = null);

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var options = ParseArguments(args);

        // Script-friendly mode: --scan <folder> --export <report.json>. No window is created.
        if (!string.IsNullOrWhiteSpace(options.HeadlessScanPath) && !string.IsNullOrWhiteSpace(options.ExportPath))
            return RunHeadless(options);

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        try
        {
            Application.SetDefaultFont(new Font(Theme.UiFamily, 9.5f, FontStyle.Regular, GraphicsUnit.Point));
        }
        catch
        {
            // The framework default remains usable if a preferred font family disappears.
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            AppLog.Error("UI thread exception", e.Exception);
            MessageBox.Show(
                "예상하지 못한 오류가 발생했습니다.\n\n" + e.Exception.Message + "\n\n자세한 내용은 로그에 기록했습니다.\n" + AppLog.LogPath,
                "DriveTree",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
                AppLog.Error("Unhandled exception", exception);
        };

        var settings = AppSettings.Load();
        Application.Run(new MainForm(options, settings));
        return 0;
    }

    private static int RunHeadless(LaunchOptions options)
    {
        var exportPath = options.ExportPath!;
        try
        {
            var fullExport = Path.GetFullPath(exportPath);
            var directory = Path.GetDirectoryName(fullExport);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var result = ScanService.Scan(new ScanRequest
            {
                RootPath = options.HeadlessScanPath!,
                Engine = options.Engine ?? ScanEngineKind.Auto
            });
            ReportExporter.WriteJson(result, fullExport);
            AppLog.Info($"Headless scan complete: root={result.RootPath} engine={result.Engine} " +
                        $"files={result.Root.TotalFiles} folders={result.Root.TotalDirectories} " +
                        $"allocated={result.Root.AllocatedSize} partial={result.IsPartial} output={fullExport}");
            return 0;
        }
        catch (Exception ex)
        {
            AppLog.Error($"Headless scan failed for {options.HeadlessScanPath}", ex);
            try
            {
                File.WriteAllText(exportPath + ".error.txt", ex.ToString());
            }
            catch
            {
                // The exit code still reports failure when the error note cannot be written.
            }
            return 1;
        }
    }

    private static LaunchOptions ParseArguments(string[] args)
    {
        string? scanRoot = null;
        string? headlessScan = null;
        string? exportPath = null;
        ScanEngineKind? engine = null;

        for (var i = 0; i < args.Length; i++)
        {
            var argument = args[i];
            if (argument.Equals("--scan-root", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                scanRoot = args[++i];
                continue;
            }

            if (argument.Equals("--scan", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                headlessScan = args[++i];
                continue;
            }

            if (argument.Equals("--export", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                exportPath = args[++i];
                continue;
            }

            if (argument.Equals("--engine", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                engine = args[++i].Trim().ToLowerInvariant() switch
                {
                    "directory" or "folder" or "dir" => ScanEngineKind.Directory,
                    "mft" or "ntfs" => ScanEngineKind.NtfsMft,
                    "auto" => null,
                    _ => engine
                };
            }
        }

        return new LaunchOptions(scanRoot, engine, headlessScan, exportPath);
    }
}
