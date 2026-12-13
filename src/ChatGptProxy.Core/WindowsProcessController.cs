using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ChatGptProxy.Core;

public interface IProcessController
{
    bool IsAnyRunning();

    /// <summary>通过 WMI 读取命令行，判断已运行实例是否带 --proxy-server。</summary>
    bool IsAnyRunningWithProxy();

    void CloseAll(int waitMs);

    void ActivateExisting(InstalledApp app, string proxyUrl);

    void BringWindowToFront(int seconds);
}

[SupportedOSPlatform("windows")]
public sealed class WindowsProcessController : IProcessController
{
    private const string ProcessName = "ChatGPT";

    private readonly IAppActivator _activator;

    public WindowsProcessController(IAppActivator activator)
    {
        _activator = activator;
    }

    public bool IsAnyRunning() => Process.GetProcessesByName(ProcessName).Length > 0;

    public bool IsAnyRunningWithProxy()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name = 'ChatGPT.exe'");

            foreach (ManagementBaseObject item in searcher.Get())
            {
                if (item["CommandLine"] is string commandLine &&
                    commandLine.Contains("--proxy-server", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }
        catch
        {
            // WMI 被策略禁用时按“未带代理”处理，交给重启路径兜底
        }

        return false;
    }

    public void CloseAll(int waitMs)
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
        }

        foreach (Process process in Process.GetProcessesByName("codex"))
        {
            try
            {
                process.Kill();
            }
            catch
            {
                // 忽略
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

        foreach (Process process in Process.GetProcessesByName(ProcessName))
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

        return best;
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
