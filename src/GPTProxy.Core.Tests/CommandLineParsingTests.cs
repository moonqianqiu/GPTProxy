using GPTProxy.Core;
using Xunit;

namespace GPTProxy.Core.Tests;

public sealed class ProxyCommandLineParsingTests
{
    [Theory]
    [InlineData(@"C:\x\ChatGPT.exe --proxy-server=http://127.0.0.1:7897", "http://127.0.0.1:7897")]
    [InlineData(@"C:\x\ChatGPT.exe --proxy-server http://127.0.0.1:7897", "http://127.0.0.1:7897")]
    [InlineData("chatgpt.exe --proxy-server=\"http://127.0.0.1:7897\"", "http://127.0.0.1:7897")]
    [InlineData(@"C:\x\ChatGPT.exe --proxy-server=http://127.0.0.1:7897 --other", "http://127.0.0.1:7897")]
    [InlineData(@"C:\x\ChatGPT.exe", null)]
    [InlineData(@"C:\x\ChatGPT.exe --no-proxy-server", null)]
    [InlineData("", null)]
    public void ExtractProxyUrl_ParsesChromiumFlag(string? commandLine, string? expected)
    {
        Assert.Equal(expected, WindowsProcessController.ExtractProxyUrl(commandLine));
    }
}

public sealed class CommandLineOptionsParsingTests
{
    [Fact]
    public void Parse_ReadsFlagsInAnyOrder()
    {
        CommandLineOptions options = CommandLineOptions.Parse(new[] { "--shot", @"""C:\tmp\a.png""", "--LAUNCH" });

        Assert.True(options.Launch);
        Assert.False(options.Test);
        Assert.Equal(@"C:\tmp\a.png", options.ShotPath);
    }

    [Fact]
    public void Parse_JoinsShotEqualsForm()
    {
        CommandLineOptions options = CommandLineOptions.Parse(new[] { "--shot=C:\\tmp\\b.png" });

        Assert.False(options.Launch);
        Assert.Equal(@"C:\tmp\b.png", options.ShotPath);
    }

    [Fact]
    public void Parse_EmptyShotBecomesNull()
    {
        Assert.Null(CommandLineOptions.Parse(new[] { "--shot=" }).ShotPath);
    }
}
