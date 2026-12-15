using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GPTProxy.Core;

public interface IShortcutService
{
    /// <summary>只在桌面创建/更新本工具自己的启动器，不接管任何系统快捷方式。</summary>
    void EnsureDesktopShortcut(string executablePath, string arguments);

    /// <summary>仅当桌面快捷方式指向本程序时才删除。</summary>
    void DeleteDesktopShortcutIfOurs();

    bool DesktopShortcutExists { get; }

    /// <summary>桌面快捷方式存在且指向本程序。</summary>
    bool OwnsDesktopShortcut { get; }
}

[SupportedOSPlatform("windows")]
public sealed class ShellShortcutService : IShortcutService
{
    public bool DesktopShortcutExists => File.Exists(AppPaths.DesktopShortcut);

    public bool OwnsDesktopShortcut => File.Exists(AppPaths.DesktopShortcut) &&
                                       PointsTo(AppPaths.ExecutablePath);

    public void EnsureDesktopShortcut(string executablePath, string arguments)
    {
        if (PointsTo(executablePath) && File.Exists(AppPaths.DesktopShortcut))
        {
            return;
        }

        object? shell = CreateShell();
        try
        {
            object? shortcut = shell.GetType().InvokeMember(
                "CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { AppPaths.DesktopShortcut });
            if (shortcut is null)
            {
                throw new InvalidOperationException("创建快捷方式失败");
            }

            Type type = shortcut.GetType();
            type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { executablePath });
            type.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
            type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { executablePath });
            type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut,
                new object[] { Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory });
            type.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut,
                new object[] { "以本地代理启动 ChatGPT（无需系统代理/TUN）" });
            type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);

            Marshal.ReleaseComObject(shortcut);
        }
        finally
        {
            if (shell is not null && Marshal.IsComObject(shell))
            {
                Marshal.ReleaseComObject(shell);
            }
        }
    }

    public void DeleteDesktopShortcutIfOurs()
    {
        try
        {
            if (File.Exists(AppPaths.DesktopShortcut) &&
                PointsTo(AppPaths.ExecutablePath))
            {
                File.Delete(AppPaths.DesktopShortcut);
            }
        }
        catch
        {
            // 快捷方式被占用时忽略，用户可手动删除
        }
    }

    private static bool PointsTo(string executablePath)
    {
        try
        {
            if (!File.Exists(AppPaths.DesktopShortcut))
            {
                return false;
            }

            object? shell = CreateShell();
            try
            {
                object? shortcut = shell.GetType().InvokeMember(
                    "CreateShortcut", BindingFlags.InvokeMethod, null, shell,
                    new object[] { AppPaths.DesktopShortcut });
                if (shortcut is null)
                {
                    return false;
                }

                object? target = shortcut.GetType().InvokeMember(
                    "TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                Marshal.ReleaseComObject(shortcut);

                return string.Equals(target as string, executablePath, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                if (shell is not null && Marshal.IsComObject(shell))
                {
                    Marshal.ReleaseComObject(shell);
                }
            }
        }
        catch
        {
            return false;
        }
    }

    private static object CreateShell()
    {
        Type? type = Type.GetTypeFromProgID("WScript.Shell");
        if (type is null)
        {
            throw new InvalidOperationException("无法创建 WScript.Shell");
        }

        return Activator.CreateInstance(type)
               ?? throw new InvalidOperationException("无法创建 WScript.Shell 实例");
    }
}
