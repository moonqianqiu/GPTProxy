using GPTProxy.Core;
using Xunit;

namespace GPTProxy.Core.Tests;

public sealed class ProxyEndpointTests
{
    [Fact]
    public void TryCreate_AcceptsNormalValues()
    {
        Assert.True(ProxyEndpoint.TryCreate("127.0.0.1", "7897", out ProxyEndpoint endpoint));
        Assert.Equal("127.0.0.1", endpoint.Host);
        Assert.Equal(7897, endpoint.Port);
        Assert.Equal("http://127.0.0.1:7897", endpoint.Url);
        Assert.Equal("127.0.0.1:7897", endpoint.Display);
    }

    [Fact]
    public void TryCreate_DefaultsEmptyHostToLoopback()
    {
        Assert.True(ProxyEndpoint.TryCreate("  ", "7890", out ProxyEndpoint endpoint));
        Assert.Equal("127.0.0.1", endpoint.Host);
    }

    [Theory]
    [InlineData("127.0.0.1", "0")]
    [InlineData("127.0.0.1", "65536")]
    [InlineData("127.0.0.1", "abc")]
    [InlineData("http://127.0.0.1", "7897")]
    [InlineData("127.0.0.1:7897", "7897")]
    [InlineData("local host", "7897")]
    public void TryCreate_RejectsInvalidValues(string host, string port)
    {
        Assert.False(ProxyEndpoint.TryCreate(host, port, out _));
    }
}

public sealed class CommandLineOptionsTests
{
    [Fact]
    public void Parse_IsCaseInsensitive_AndIgnoresUnknown()
    {
        CommandLineOptions options = CommandLineOptions.Parse(new[] { "--LAUNCH", "--unknown", "--test", "--ui-smoke" });
        Assert.True(options.Launch);
        Assert.True(options.Test);
        Assert.True(options.UiSmoke);
    }

    [Fact]
    public void Parse_Empty_ReturnsDefaults()
    {
        CommandLineOptions options = CommandLineOptions.Parse(Array.Empty<string>());
        Assert.False(options.Launch);
        Assert.False(options.Test);
        Assert.False(options.UiSmoke);
    }
}

public sealed class PackageIdentityTests
{
    private const string Codex =
        "OpenAI.Codex_26.908.4834.0_x64__2p2nqsd0c76g0";

    [Fact]
    public void IsChatGptPackage_MatchesKnownPrefixes()
    {
        Assert.True(PackageIdentity.IsChatGptPackage(Codex));
        Assert.True(PackageIdentity.IsChatGptPackage("OpenAI.ChatGPT_1.0.0.0_x64__2p2nqsd0c76g0"));
        Assert.False(PackageIdentity.IsChatGptPackage("OpenAI.Other_1.0.0.0_x64__8wekyb3d8bbwe"));
        Assert.False(PackageIdentity.IsChatGptPackage(null));
    }

    [Fact]
    public void TryParseVersion_ReadsSecondSegment()
    {
        Assert.True(PackageIdentity.TryParseVersion(Codex, out Version? version));
        Assert.Equal(new Version(26, 908, 4834, 0), version);
    }

    [Fact]
    public void TryParseVersion_RejectsMalformed()
    {
        Assert.False(PackageIdentity.TryParseVersion("OpenAI.Codex", out _));
        Assert.False(PackageIdentity.TryParseVersion("OpenAI.Codex_notaversion_x64__2p2nqsd0c76g0", out _));
    }

    [Fact]
    public void BuildFamilyName_JoinsNameAndPublisher()
    {
        Assert.Equal("OpenAI.Codex_2p2nqsd0c76g0", PackageIdentity.BuildFamilyName(Codex));
        Assert.Null(PackageIdentity.BuildFamilyName(null));
    }
}

public sealed class ProxyProbeTests
{
    [Theory]
    [InlineData("HTTP/1.1 200 Connection established", true)]
    [InlineData("HTTP/1.0 200 OK", true)]
    [InlineData("HTTP/1.1 407 Proxy Authentication Required", false)]
    [InlineData("HTTP/1.1 502 Bad Gateway", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSuccessStatusLine_OnlyAccepts200(string? line, bool expected)
    {
        Assert.Equal(expected, ProxyProbe.IsSuccessStatusLine(line));
    }
}

public sealed class AppSettingsTests
{
    [Fact]
    public void SaveAndLoad_RoundTrips()
    {
        string path = Path.Combine(Path.GetTempPath(), $"cgp-settings-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new AppSettings
            {
                ProxyHost = "10.0.0.5",
                ProxyPort = 1080,
                SetUserEnvironmentVariables = false
            };

            settings.Save(path);
            AppSettings loaded = AppSettings.Load(path);

            Assert.Equal("10.0.0.5", loaded.ProxyHost);
            Assert.Equal(1080, loaded.ProxyPort);
            Assert.False(loaded.SetUserEnvironmentVariables);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(70000)]
    [InlineData(-1)]
    public void Load_InvalidPort_FallsBackToDefault(int port)
    {
        string path = Path.Combine(Path.GetTempPath(), $"cgp-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, $"{{\"ProxyHost\":\"127.0.0.1\",\"ProxyPort\":{port}}}");
            AppSettings loaded = AppSettings.Load(path);
            Assert.Equal(7897, loaded.ProxyPort);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_MissingFile_ReturnsDefaults()
    {
        AppSettings loaded = AppSettings.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json"));
        Assert.Equal("127.0.0.1", loaded.ProxyHost);
        Assert.Equal(7897, loaded.ProxyPort);
        Assert.True(loaded.SetUserEnvironmentVariables);
        Assert.Equal("System", loaded.ThemeMode);
    }

    [Theory]
    [InlineData("dark", "Dark")]
    [InlineData("Light", "Light")]
    [InlineData("system", "System")]
    [InlineData("neon", "System")]
    [InlineData(null, "System")]
    public void Load_ThemeMode_NormalizesOrFallsBack(string? raw, string expected)
    {
        string path = Path.Combine(Path.GetTempPath(), $"cgp-settings-{Guid.NewGuid():N}.json");
        try
        {
            string json = raw is null
                ? "{}"
                : $"{{\"ThemeMode\":\"{raw}\"}}";
            File.WriteAllText(path, json);

            AppSettings loaded = AppSettings.Load(path);

            Assert.Equal(expected, loaded.ThemeMode);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
