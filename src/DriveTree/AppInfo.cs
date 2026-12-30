namespace DriveTree;

internal static class AppInfo
{
    public static string Version { get; } = ResolveVersion();

    private static string ResolveVersion()
    {
        var version = typeof(AppInfo).Assembly.GetName().Version;
        return version is null ? "1.0.0" : version.ToString(3);
    }
}
