using System.Text;

namespace ChatGptProxy.Core;

public enum LogLevel
{
    Info,
    Success,
    Warn,
    Error,
    Detail
}

public sealed record LogEntry(DateTimeOffset Time, string Text, LogLevel Level);

/// <summary>同时写界面事件与 app.log 的轻量日志。单文件超过 1 MB 时滚动一次。</summary>
public static class AppLog
{
    private const long MaxLogBytes = 1024 * 1024;
    private static readonly object Gate = new();

    public static event Action<LogEntry>? Entry;

    public static string FilePath { get; set; } = AppPaths.LogFile;

    public static void Write(string text, LogLevel level = LogLevel.Info)
    {
        var entry = new LogEntry(DateTimeOffset.Now, text, level);
        try
        {
            Entry?.Invoke(entry);
        }
        catch
        {
            // 界面订阅方异常不能影响主流程
        }

        AppendToFile(entry);
    }

    private static void AppendToFile(LogEntry entry)
    {
        try
        {
            lock (Gate)
            {
                string? directory = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                RotateIfNeeded();
                string line = $"{entry.Time:yyyy-MM-dd HH:mm:ss}  {entry.Text}{Environment.NewLine}";
                File.AppendAllText(FilePath, line, Encoding.UTF8);
            }
        }
        catch
        {
            // 日志失败不影响功能
        }
    }

    private static void RotateIfNeeded()
    {
        var info = new FileInfo(FilePath);
        if (!info.Exists || info.Length < MaxLogBytes)
        {
            return;
        }

        string oldPath = FilePath + ".old";
        try
        {
            File.Delete(oldPath);
        }
        catch
        {
            // 旧日志可能被占用，忽略
        }

        try
        {
            File.Move(FilePath, oldPath);
        }
        catch
        {
            // 移动失败时继续追加，避免丢日志
        }
    }
}
