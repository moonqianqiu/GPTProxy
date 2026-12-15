using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GPTProxy.Core;

public interface IProcessController
{
    bool IsAnyRunning();

    /// <summary>读取已运行 ChatGPT 进程命令行里的 --proxy-server 地址（每个进程一条）。</summary>
    IReadOnlyList<string> GetRunningProxyUrls();

    /// <summary>关闭 ChatGPT；只结束 installPath 内的辅助进程（如 codex），不动用户自己的同名程序。</summary>
    void CloseAll(int waitMs, string? installPath = null);

    void ActivateExisting(InstalledApp app, string proxyUrl);

    void BringWindowToFront(int seconds);
}

[SupportedOSPlatform("windows")]
public sealed class WindowsProcessController : IProcessController
{
    private const string ProcessName = "ChatGPT";
    private const string ProxyFlag = "--proxy-server";

    private readonly IAppActivator _activator;

    public WindowsProcessController(IAppActivator activator)
    {
        _activator = activator;
    }

    public bool IsAnyRunning()
    {
        Process[] processes = Process.GetProcessesByName(ProcessName);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            DisposeAll(processes);
        }
    }

    public IReadOnlyList<string> GetRunningProxyUrls()
    {
        var urls = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT CommandLine FROM Win32_Process WHERE Name = 'ChatGPT.exe'");
            using ManagementObjectCollection results = searcher.Get();

            foreach (ManagementBaseObject item in results)
            {
                using (item)
                {
                    if (ExtractProxyUrl(item["CommandLine"] as string) is { } url &&
                        !urls.Contains(url, StringComparer.OrdinalIgnoreCase))
                    {
                        urls.Add(url);
                    }
                }
            }
        }
        catch
        {
            // WMI 被策略禁用时按“未带代理”处理，交给重启路径兜底
        }

        return urls;
    }

    /// <summary>从命令行提取 --proxy-server 的值，兼容 `--proxy-server=url` 与 `--proxy-server url`。</summary>
    public static string? ExtractProxyUrl(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return null;
        }

        int index = commandLine.IndexOf(ProxyFlag, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return null;
        }

        int cursor = index + ProxyFlag.Length;
        while (cursor < commandLine.Length && char.IsWhiteSpace(commandLine[cursor]))
        {
            cursor++;
        }

        if (cursor < commandLine.Length && commandLine[cursor] == '=')
        {
            cursor++;
            while (cursor < commandLine.Length && char.IsWhiteSpace(commandLine[cursor]))
            {
                cursor++;
            }
        }

        if (cursor < commandLine.Length && commandLine[cursor] == '"' && ++cursor >= commandLine.Length)
        {
            return null;
        }

        int start = cursor;
        while (cursor < commandLine.Length && !char.IsWhiteSpace(commandLine[cursor]) && commandLine[cursor] != '"')
        {
            cursor++;
        }

        string value = commandLine[start..cursor].Trim();
        return value.Length == 0 ? null : value;
    }

    public void CloseAll(int waitMs, string? installPath = null)
    {
        foreach (Process process in Process.GetProcessesByName(ProcessName))
        {
            try
            {
                process.CloseMainWindow();
            }
            catch
            {
                // 忽略单个进程失败
            }
            finally
            {
                process.Dispose();
            }
        }

        DateTime deadline = DateTime.UtcNow.AddMilliseconds(waitMs);
        while (DateTime.UtcNow < deadline && IsAnyRunning())
        {
            Thread.Sleep(200);
        }

        foreach (Process process in Process.GetProcessesByName(ProcessName))
        {
            try
            {
                process.Kill();
            }
            catch
            {
                // 权限不足时忽略
            }
            finally
            {
                process.Dispose();
            }
        }

        // 只清理 ChatGPT 安装目录内的辅助进程，避免误杀用户自己的同名程序（例如 codex CLI）。
        if (!string.IsNullOrEmpty(installPath))
        {
            foreach (Process process in Process.GetProcessesByName("codex"))
            {
                try
                {
                    string? path = process.MainModule?.FileName;
                    if (path is not null && path.StartsWith(installPath, StringComparison.OrdinalIgnoreCase))
                    {
                        process.Kill();
                    }
                }
                catch
                {
                    // 读不到路径就不动它
                }
                finally
                {
                    process.Dispose();
                }
            }
        }

        Thread.Sleep(400);
    }

    public void ActivateExisting(InstalledApp app, string proxyUrl)
    {
        if (app.IsPackaged && !string.IsNullOrEmpty(app.Aumid))
        {
            try
            {
                _activator.Activate(app.Aumid, "--proxy-server=" + proxyUrl);
            }
            catch
            {
                // 激活失败时直接尝试置前窗口
            }
        }

        BringWindowToFront(6);
    }

    public void BringWindowToFront(int seconds)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            IntPtr window = FindBestWindow();
            if (window != IntPtr.Zero)
            {
                if (NativeMethods.IsIconic(window))
                {
                    NativeMethods.ShowWindow(window, NativeMethods.SwRestore);
                }

                NativeMethods.SetForegroundWindow(window);
                return;
            }

            Thread.Sleep(250);
        }
    }

    /// <summary>可见且面积最大的主窗口，避免选中隐藏的辅助窗口。</summary>
    private static IntPtr FindBestWindow()
    {
        IntPtr best = IntPtr.Zero;
        int bestArea = 0;

        Process[] processes = Process.GetProcessesByName(ProcessName);
        try
        {
            foreach (Process process in processes)
            {
                try
                {
                    IntPtr handle = process.MainWindowHandle;
                    if (handle == IntPtr.Zero || !NativeMethods.IsWindowVisible(handle))
                    {
                        continue;
                    }

                    if (!NativeMethods.GetWindowRect(handle, out NativeMethods.Rect rect))
                    {
                        continue;
                    }

                    int area = (rect.Right - rect.Left) * (rect.Bottom - rect.Top);
                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = handle;
                    }
                }
                catch
                {
                    // 进程可能已退出
                }
            }
        }
        finally
        {
            DisposeAll(processes);
        }

        return best;
    }

    private static void DisposeAll(IEnumerable<Process> processes)
    {
        foreach (Process process in processes)
        {
            process.Dispose();
        }
    }

    private static class NativeMethods
    {
        public const int SwRestore = 9;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int cmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
    }
}
