using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace ChatGptProxy.Core.Env;

/// <summary>用户级环境变量的读写抽象，便于单测替换。</summary>
public interface IEnvironmentStore
{
    string? Get(string name);

    void Set(string name, string value);

    void Delete(string name);

    /// <summary>广播 WM_SETTINGCHANGE，让之后新启动的进程读到新值。</summary>
    void Broadcast();
}

[SupportedOSPlatform("windows")]
public sealed class RegistryEnvironmentStore : IEnvironmentStore
{
    private const string EnvironmentKeyPath = "Environment";

    public string? Get(string name)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(EnvironmentKeyPath);
            return key?.GetValue(name) as string;
        }
        catch
        {
            return null;
        }
    }

    public void Set(string name, string value)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(EnvironmentKeyPath, writable: true);
        key.SetValue(name, value, RegistryValueKind.String);
    }

    public void Delete(string name)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(EnvironmentKeyPath, writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
        }
        catch
        {
            // 值不存在或权限不足时忽略
        }
    }

    public void Broadcast()
    {
        try
        {
            NativeMethods.SendMessageTimeout(
                new IntPtr(0xffff), 0x001A, IntPtr.Zero, "Environment",
                0x0002, 1000, out _);
        }
        catch
        {
            // 广播失败不影响已写入的值，新进程登录后仍会读取
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint msg, IntPtr wParam, string lParam,
            uint flags, uint timeout, out IntPtr result);
    }
}
