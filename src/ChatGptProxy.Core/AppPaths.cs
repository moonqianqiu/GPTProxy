namespace ChatGptProxy.Core;

/// <summary>本工具的设置、快照与日志都放在 ChatGptProxy.exe 所在目录，便于整体搬移。</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } = ResolveDataDirectory();

    /// <summary>旧版本的数据目录，仅用于一次性迁移，不再写入。</summary>
    public static string LegacyDataDirectory { get; } = Path.Combine(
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
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "ChatGptProxy.exe");

    /// <summary>把旧版 %LOCALAPPDATA%\ChatGptProxy 中的设置与快照搬过来，只迁移一次。</summary>
    public static void MigrateLegacyData()
    {
        if (string.Equals(DataDirectory, LegacyDataDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string marker = Path.Combine(DataDirectory, ".legacy-data-migrated");
        if (File.Exists(marker))
        {
            return;
        }

        MoveIfMissing("settings.json");
        MoveIfMissing("environment-snapshot.json");

        try
        {
            File.WriteAllText(marker, DateTimeOffset.Now.ToString("O"));
        }
        catch
        {
            // 标记写不了时下次会再尝试，不影响本次使用
        }
    }

    private static string ResolveDataDirectory() =>
        Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

    private static void MoveIfMissing(string fileName)
    {
        try
        {
            string source = Path.Combine(LegacyDataDirectory, fileName);
            string destination = Path.Combine(DataDirectory, fileName);
            if (!File.Exists(source) || File.Exists(destination))
            {
                return;
            }

            Directory.CreateDirectory(DataDirectory);
            try
            {
                File.Move(source, destination);
            }
            catch
            {
                // 跨卷或占用时退回复制，旧文件保留但不会再被迁移
                File.Copy(source, destination);
            }
        }
        catch
        {
            // 迁移失败不影响新目录正常使用
        }
    }
}
