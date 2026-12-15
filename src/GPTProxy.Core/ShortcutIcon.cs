namespace GPTProxy.Core;

public interface IIconProvider
{
    /// <summary>返回桌面快捷方式用的 .ico 文件路径；拿不到时返回 null，调用方回退到本程序图标。</summary>
    string? ShortcutIcon();
}

/// <summary>
/// 快捷方式图标用内置的 ChatGPT 标识（多尺寸 ico 作为嵌入资源），
/// 需要时释放到程序目录，不依赖本机安装的 ChatGPT，也不在运行时绘制。
/// </summary>
public sealed class BundledShortcutIcon : IIconProvider
{
    private const string ResourceName = "GPTProxy.Core.Assets.ChatGpt.ico";

    private bool _written;

    private static void RemoveLegacyIcons()
    {
        foreach (string file in AppPaths.LegacyIconFiles)
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch
            {
                // 删不掉就算了，不影响快捷方式
            }
        }
    }

    public string? ShortcutIcon()
    {
        if (_written)
        {
            return AppPaths.ShortcutIconFile;
        }

        try
        {
            using Stream? resource = typeof(BundledShortcutIcon).Assembly
                .GetManifestResourceStream(ResourceName);
            if (resource is null)
            {
                AppLog.Write("找不到内置图标资源，快捷方式改用本程序图标", LogLevel.Warn);
                return null;
            }

            using MemoryStream buffer = new();
            resource.CopyTo(buffer);
            byte[] bytes = buffer.ToArray();

            // 程序目录里可能还躺着旧版本释放的图标（比如上一版从 exe 抠出来的模糊 64px），
            // 长度不一致就按内置的重写一遍。
            var existing = new FileInfo(AppPaths.ShortcutIconFile);
            if (!existing.Exists || existing.Length != bytes.Length)
            {
                File.WriteAllBytes(AppPaths.ShortcutIconFile, bytes);
            }

            _written = true;
            RemoveLegacyIcons();
            return AppPaths.ShortcutIconFile;
        }
        catch (Exception ex)
        {
            AppLog.Write("写入快捷方式图标失败：" + ex.Message, LogLevel.Warn);
            return null;
        }
    }
}