namespace GPTProxy.Core;

/// <summary>本工具的设置、快照与日志都放在 GPTProxy.exe 所在目录，便于整体搬移。</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } = ResolveDataDirectory();

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string SnapshotFile => Path.Combine(DataDirectory, "environment-snapshot.json");

    public static string LogFile => Path.Combine(DataDirectory, "app.log");

    public static string DesktopShortcutName => "PChatGPT.lnk";

    /// <summary>随程序释放的快捷方式图标；换个文件名可以避开资源管理器的旧图标缓存。</summary>
    public static string ShortcutIconFile => Path.Combine(DataDirectory, "PChatGPT.ico");

    public static string DesktopFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public static string DesktopShortcut => Path.Combine(DesktopFolder, DesktopShortcutName);

    /// <summary>改名之前用过的快捷方式名，创建/移除时顺带清掉，避免桌面上留两个入口。</summary>
    public static IReadOnlyList<string> LegacyDesktopShortcutNames { get; } = new[]
    {
        "ChatGPT（代理）.lnk",
        "GPTProxy（本地代理）.lnk",
        "ChatGPT 代理助手（本地代理）.lnk"
    };

    /// <summary>旧版本释放过的图标文件名，顺手清掉，避免程序目录里堆着没用的 ico。</summary>
    public static IReadOnlyList<string> LegacyIconFiles { get; } = new[]
    {
        Path.Combine(DataDirectory, "chatgpt-icon.ico")
    };

    /// <summary>当前进程的可执行文件（框架依赖发布时是 apphost 的 exe）。</summary>
    public static string ExecutablePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "GPTProxy.exe");

    private static string ResolveDataDirectory() =>
        Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
}
