namespace ChatGptProxy.Core;

/// <summary>本工具的设置、快照与日志都放在 ChatGptProxy.exe 所在目录，便于整体搬移。</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } = ResolveDataDirectory();

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string SnapshotFile => Path.Combine(DataDirectory, "environment-snapshot.json");

    public static string LogFile => Path.Combine(DataDirectory, "app.log");

    public static string DesktopShortcutName => "ChatGPT（本地代理）.lnk";

    public static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        DesktopShortcutName);

    /// <summary>当前进程的可执行文件（框架依赖发布时是 apphost 的 exe）。</summary>
    public static string ExecutablePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ChatGptProxy.exe");

    private static string ResolveDataDirectory() =>
        Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
}
