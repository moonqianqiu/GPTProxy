using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Drawing = System.Drawing;

namespace GPTProxy.Core;

public interface IIconProvider
{
    /// <summary>返回一份指向 ChatGPT 图标的 .ico 路径；取不到时返回 null，调用方回退到本程序图标。</summary>
    string? ShortcutIconFor(InstalledApp? app);
}

/// <summary>
/// 从用户已安装的 ChatGPT 里取图标，转存成本程序目录下的一份 .ico，
/// 这样桌面快捷方式显示的是 ChatGPT 的图标，而不用把对方的图标打包进仓库。
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ChatGptIconProvider : IIconProvider
{
    private const int ExtractSize = 64;

    private const int SIIGBFIconOnly = 0x4;

    private const int SIIGBFBiggerSizeOk = 0x1;

    private string? _cachedSource;
    private string? _cachedFile;

    public string? ShortcutIconFor(InstalledApp? app)
    {
        string? executable = app?.ExecutablePath;
        string? aumid = app?.Aumid;
        if (string.IsNullOrEmpty(executable) && string.IsNullOrEmpty(aumid))
        {
            return null;
        }

        string cacheKey = aumid ?? executable!;

        if (_cachedSource == cacheKey && _cachedFile is not null && File.Exists(_cachedFile))
        {
            return _cachedFile;
        }

        try
        {
            using Drawing.Icon? icon = Extract(executable) ?? ExtractFromPackage(aumid);
            if (icon is null)
            {
                return null;
            }

            using (FileStream stream = File.Create(AppPaths.ShortcutIconFile))
            {
                icon.Save(stream);
            }

            _cachedSource = cacheKey;
            _cachedFile = AppPaths.ShortcutIconFile;
            return _cachedFile;
        }
        catch (Exception ex)
        {
            AppLog.Write("提取 ChatGPT 图标失败，快捷方式改用本程序图标：" + ex.Message, LogLevel.Warn);
            return null;
        }
    }

    private static Drawing.Icon? Extract(string? executable)
    {
        if (string.IsNullOrEmpty(executable))
        {
            return null;
        }

        // 打包版的 exe 在 WindowsApps 下，普通账号常常读不到，失败就交给下面按包取图标
        if (!File.Exists(executable))
        {
            return null;
        }

        // 先按指定尺寸取（桌面图标比 32 大，直接拿大图更清晰），失败再退回关联图标。
        var handles = new IntPtr[1];
        var ids = new uint[1];
        uint count = PrivateExtractIcons(executable, 0, ExtractSize, ExtractSize, handles, ids, 1, 0);
        if (count > 0 && handles[0] != IntPtr.Zero)
        {
            try
            {
                return (Drawing.Icon)Drawing.Icon.FromHandle(handles[0]).Clone();
            }
            finally
            {
                DestroyIcon(handles[0]);
            }
        }

        try
        {
            return Drawing.Icon.ExtractAssociatedIcon(executable);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// MSIX 应用的图标由系统按 AUMID 统一提供，走 Shell 拿不受安装目录权限影响。
    /// </summary>
    private static Drawing.Icon? ExtractFromPackage(string? aumid)
    {
        if (string.IsNullOrEmpty(aumid))
        {
            return null;
        }

        Guid iid = typeof(IShellItemImageFactory).GUID;
        SHCreateItemFromParsingName($@"shell:AppsFolder\{aumid}", IntPtr.Zero, ref iid,
            out IShellItemImageFactory factory);
        try
        {
            factory.GetImage(new IconSize(ExtractSize, ExtractSize),
                SIIGBFIconOnly | SIIGBFBiggerSizeOk, out IntPtr bitmap);
            if (bitmap == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                using var image = Drawing.Bitmap.FromHbitmap(bitmap);
                IntPtr handle = image.GetHicon();
                try
                {
                    return (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone();
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
            finally
            {
                DeleteObject(bitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        void GetImage(IconSize size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct IconSize
    {
        public IconSize(int cx, int cy)
        {
            Cx = cx;
            Cy = cy;
        }

        public readonly int Cx;

        public readonly int Cy;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        string path, IntPtr bindContext, ref Guid iid, out IShellItemImageFactory factory);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint PrivateExtractIcons(
        string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint count, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool DeleteObject(IntPtr handle);
}