using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GPTProxy.Core;

public interface IShortcutService
{
    /// <summary>只在桌面创建/更新本工具自己的启动器，不接管任何系统快捷方式。</summary>
    void EnsureDesktopShortcut(string executablePath, string arguments, string? iconPath);

    /// <summary>仅当桌面快捷方式指向本程序时才删除；顺带清掉改名之前留下的旧快捷方式。</summary>
    void DeleteDesktopShortcutIfOurs();

    /// <summary>快捷方式已存在但图标不是期望的那份时，只更新图标，不新建、不改变指向。</summary>
    void RefreshIconIfNeeded(string executablePath, string? iconPath);

    bool DesktopShortcutExists { get; }

    /// <summary>桌面快捷方式存在且指向本程序。</summary>
    bool OwnsDesktopShortcut { get; }
}

[SupportedOSPlatform("windows")]
public sealed class ShellShortcutService : IShortcutService
{
    private const string Description = "以本地代理启动 ChatGPT（无需系统代理/TUN）";

    public bool DesktopShortcutExists => File.Exists(AppPaths.DesktopShortcut);

    public bool OwnsDesktopShortcut => PointsTo(AppPaths.DesktopShortcut, AppPaths.ExecutablePath);

    public void EnsureDesktopShortcut(string executablePath, string arguments, string? iconPath)
    {
        // 改名之前创建的快捷方式会留在桌面上，先清掉，避免出现两个入口
        DeleteLegacyShortcuts(executablePath);

        string icon = string.IsNullOrEmpty(iconPath) ? executablePath : iconPath!;

        if (PointsTo(AppPaths.DesktopShortcut, executablePath) && IconIs(AppPaths.DesktopShortcut, icon))
        {
            return;
        }

        WithShortcut(AppPaths.DesktopShortcut, shortcut =>
        {
            Type type = shortcut.GetType();
            type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { executablePath });
            type.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
            type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { icon });
            type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut,
                new object[] { Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory });
            type.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { Description });
            type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        });
    }

    public void DeleteDesktopShortcutIfOurs()
    {
        TryDelete(AppPaths.DesktopShortcut, AppPaths.ExecutablePath);
        DeleteLegacyShortcuts(AppPaths.ExecutablePath);
    }

    public void RefreshIconIfNeeded(string executablePath, string? iconPath)
    {
        if (string.IsNullOrEmpty(iconPath) ||
            !File.Exists(AppPaths.DesktopShortcut) ||
            IconIs(AppPaths.DesktopShortcut, iconPath!))
        {
            return;
        }

        if (!PointsTo(AppPaths.DesktopShortcut, executablePath))
        {
            return;
        }

        try
        {
            WithShortcut(AppPaths.DesktopShortcut, shortcut =>
            {
                shortcut.GetType().InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut,
                    new object[] { iconPath! });
                shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            });
        }
        catch (Exception ex)
        {
            AppLog.Write("刷新快捷方式图标失败：" + ex.Message, LogLevel.Detail);
        }
    }

    private static void DeleteLegacyShortcuts(string executablePath)
    {
        foreach (string name in AppPaths.LegacyDesktopShortcutNames)
        {
            TryDelete(Path.Combine(AppPaths.DesktopFolder, name), executablePath);
        }
    }

    private static void TryDelete(string shortcutPath, string executablePath)
    {
        try
        {
            if (PointsTo(shortcutPath, executablePath))
            {
                File.Delete(shortcutPath);
            }
        }
        catch
        {
            // 快捷方式被占用时忽略，用户可手动删除
        }
    }

    private static bool PointsTo(string shortcutPath, string executablePath)
    {
        if (!File.Exists(shortcutPath))
        {
            return false;
        }

        try
        {
            return WithShortcut(shortcutPath, shortcut =>
            {
                object? target = shortcut.GetType().InvokeMember(
                    "TargetPath", BindingFlags.GetProperty, null, shortcut, null);
                return string.Equals(target as string, executablePath, StringComparison.OrdinalIgnoreCase);
            });
        }
        catch
        {
            return false;
        }
    }

    private static bool IconIs(string shortcutPath, string iconPath)
    {
        try
        {
            string? location = WithShortcut(shortcutPath, shortcut => shortcut.GetType().InvokeMember(
                "IconLocation", BindingFlags.GetProperty, null, shortcut, null) as string);

            if (string.IsNullOrEmpty(location))
            {
                return false;
            }

            // IconLocation 形如 "C:\path\x.ico,0"，比较时去掉索引
            string trimmed = location!.Split(',')[0].Trim().Trim('"');
            return string.Equals(trimmed, iconPath, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void WithShortcut(string path, Action<object> work) =>
        WithShortcut<object?>(path, shortcut =>
        {
            work(shortcut);
            return null;
        });

    /// <summary>打开指定快捷方式文件并交给回调，用完自动释放 COM 对象。</summary>
    private static T WithShortcut<T>(string path, Func<object, T> work)
    {
        object shell = CreateShell();
        try
        {
            object shortcut = shell.GetType().InvokeMember(
                "CreateShortcut", BindingFlags.InvokeMethod, null, shell,
                new object[] { path })
                ?? throw new InvalidOperationException("创建快捷方式失败");

            try
            {
                return work(shortcut);
            }
            finally
            {
                Marshal.ReleaseComObject(shortcut);
            }
        }
        finally
        {
            if (Marshal.IsComObject(shell))
            {
                Marshal.ReleaseComObject(shell);
            }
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