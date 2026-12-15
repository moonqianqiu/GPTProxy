using GPTProxy.Core;
using Xunit;

namespace GPTProxy.Core.Tests;

public sealed class ShortcutIconTests
{
    [Fact]
    public void ShortcutIconFor_ReturnsNull_WhenAppHasNeitherExeNorAumid()
    {
        ChatGptIconProvider provider = new();

        Assert.Null(provider.ShortcutIconFor(null));
        Assert.Null(provider.ShortcutIconFor(new InstalledApp()));
    }

    [Fact]
    public void ShortcutIconFor_ReturnsNull_WhenExecutableMissing()
    {
        ChatGptIconProvider provider = new();

        string? icon = provider.ShortcutIconFor(new InstalledApp
        {
            ExecutablePath = Path.Combine(Path.GetTempPath(), "not-here-" + Guid.NewGuid().ToString("N") + ".exe")
        });

        Assert.Null(icon);
    }

    [Fact]
    public void ShortcutIconFor_ExtractsIconFromRealExecutable()
    {
        // 需要真正的 Windows API（PrivateExtractIcons + Icon.Save），Linux 上跳过
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string executable = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        Assert.True(File.Exists(executable), "缺少用于测试的系统程序");

        ChatGptIconProvider provider = new();
        string? icon = provider.ShortcutIconFor(new InstalledApp { ExecutablePath = executable });

        Assert.NotNull(icon);
        Assert.True(new FileInfo(icon!).Length > 0, "生成的 ico 不应为空文件");

        // 第二次取的是缓存，不应重复生成
        Assert.Equal(icon, provider.ShortcutIconFor(new InstalledApp { ExecutablePath = executable }));

        File.Delete(icon!);
    }
}