namespace ChatGptProxy.Core;

/// <summary>本工具用到的所有本地路径，集中在 %LOCALAPPDATA%\ChatGptProxy。</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ChatGptProxy");

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string SnapshotFile => Path.Combine(DataDirectory, "environment-snapshot.json");

    public static string LogFile => Path.Combine(DataDirectory, "app.log");

    public static string DesktopShortcutName => "ChatGPT（本地代理）.lnk";

    public static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        DesktopShortcutName);

    /// <summary>当前进程的可执行文件（框架依赖发布时是 apphost 的 exe）。</summary>
    public static string ExecutablePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ChatGptProxy.App.exe");
}
