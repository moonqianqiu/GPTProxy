using GPTProxy.Core;
using Xunit;

namespace GPTProxy.Core.Tests;

public sealed class ShortcutIconTests
{
    [Fact]
    public void ShortcutIcon_ReleasesBundledIconToDisk()
    {
        string path = AppPaths.ShortcutIconFile;
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        BundledShortcutIcon provider = new();
        string? icon = provider.ShortcutIcon();

        Assert.Equal(path, icon);
        Assert.True(File.Exists(path), "图标应释放到程序目录");
        Assert.True(new FileInfo(path).Length > 1000, "多尺寸 ico 不应是个空壳");

        // 第二次走缓存，不重复写
        Assert.Equal(icon, provider.ShortcutIcon());
    }

    [Fact]
    public void ShortcutIcon_ReplacesStaleFileFromOlderVersion()
    {
        string path = AppPaths.ShortcutIconFile;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });

        BundledShortcutIcon provider = new();
        Assert.Equal(path, provider.ShortcutIcon());

        // 旧版本留下的图标尺寸不对，应被内置的多尺寸图标覆盖
        Assert.True(new FileInfo(path).Length > 1000);
    }

    [Fact]
    public void ShortcutIcon_LeavesUpToDateFileUntouched()
    {
        string path = AppPaths.ShortcutIconFile;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        new BundledShortcutIcon().ShortcutIcon();
        DateTime stamp = File.GetLastWriteTimeUtc(path);

        new BundledShortcutIcon().ShortcutIcon();

        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
    }
}