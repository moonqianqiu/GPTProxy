namespace ChatGptProxy.Core;

/// <summary>本地代理地址。Host 只接受主机名或 IPv4 字面量，端口范围 1-65535。</summary>
public sealed record ProxyEndpoint
{
    public required string Host { get; init; }

    public required int Port { get; init; }

    /// <summary>传给 Chromium 与环境变量的地址，例如 http://127.0.0.1:7897。</summary>
    public string Url => $"http://{Host}:{Port}";

    /// <summary>界面展示用，例如 127.0.0.1:7897。</summary>
    public string Display => $"{Host}:{Port}";

    public static bool TryCreate(string? host, string? portText, out ProxyEndpoint endpoint)
    {
        endpoint = null!;

        string normalizedHost = string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();
        if (normalizedHost.Length == 0 ||
            normalizedHost.Contains(' ') ||
            normalizedHost.Contains('/') ||
            normalizedHost.Contains(':') ||
            normalizedHost.Contains('\\'))
        {
            return false;
        }

        if (!int.TryParse(portText?.Trim(), out int port) || port is < 1 or > 65535)
        {
            return false;
        }

        endpoint = new ProxyEndpoint { Host = normalizedHost, Port = port };
        return true;
    }
}
