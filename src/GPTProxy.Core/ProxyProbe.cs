using System.Diagnostics;
using System.Net.Sockets;
using System.Text;

namespace GPTProxy.Core;

public sealed record ProbeResult(bool PortReachable, bool TunnelEstablished, int LatencyMs, string Detail);

public interface IProxyProbe
{
    bool IsPortOpen(ProxyEndpoint endpoint, int timeoutMs);

    Task<ProbeResult> TestAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken = default);
}

/// <summary>真实打通道：HTTP CONNECT chatgpt.com:443，而不是只探测端口。</summary>
public sealed class ProxyProbe : IProxyProbe
{
    private const string TargetHost = "chatgpt.com";
    private const int TargetPort = 443;

    public bool IsPortOpen(ProxyEndpoint endpoint, int timeoutMs)
    {
        try
        {
            using var client = new TcpClient();
            return client.ConnectAsync(endpoint.Host, endpoint.Port).Wait(timeoutMs);
        }
        catch
        {
            return false;
        }
    }

    public async Task<ProbeResult> TestAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            using var client = new TcpClient();
            using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                connectTimeout.CancelAfter(TimeSpan.FromMilliseconds(1500));
                await client.ConnectAsync(endpoint.Host, endpoint.Port, connectTimeout.Token).ConfigureAwait(false);
            }

            NetworkStream stream = client.GetStream();
            byte[] request = Encoding.ASCII.GetBytes(
                $"CONNECT {TargetHost}:{TargetPort} HTTP/1.1\r\n" +
                $"Host: {TargetHost}:{TargetPort}\r\n" +
                "Proxy-Connection: Keep-Alive\r\n\r\n");
            await stream.WriteAsync(request, cancellationToken).ConfigureAwait(false);

            string response = await ReadStatusLineAsync(stream, cancellationToken).ConfigureAwait(false);
            int latency = (int)stopwatch.ElapsedMilliseconds;

            if (string.IsNullOrEmpty(response))
            {
                return new ProbeResult(true, false, latency, "端口可达，但代理无响应（可能是纯 SOCKS 端口）");
            }

            if (IsSuccessStatusLine(response))
            {
                return new ProbeResult(true, true, latency, $"代理可用，已打通 {TargetHost}:{TargetPort}");
            }

            return new ProbeResult(true, false, latency, "端口可达，但代理返回：" + Truncate(response, 60));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new ProbeResult(false, false, (int)stopwatch.ElapsedMilliseconds, "测试已取消");
        }
        catch (OperationCanceledException)
        {
            return new ProbeResult(false, false, (int)stopwatch.ElapsedMilliseconds, "连接超时");
        }
        catch (Exception ex)
        {
            return new ProbeResult(false, false, (int)stopwatch.ElapsedMilliseconds,
                $"无法连接 {endpoint.Display}：{ex.Message}");
        }
    }

    /// <summary>读取响应首行，最多等 8 秒。首行以 \r\n 结束。</summary>
    private static async Task<string> ReadStatusLineAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        byte[] buffer = new byte[256];

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));

        while (builder.Length < 512)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), timeout.Token).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            builder.Append(Encoding.ASCII.GetString(buffer, 0, read));
            string text = builder.ToString();
            int end = text.IndexOf("\r\n", StringComparison.Ordinal);
            if (end >= 0)
            {
                return text[..end].Trim();
            }
        }

        return builder.ToString().Trim();
    }

    /// <summary>判断 CONNECT 的响应首行是否为 200。独立出来便于单测。</summary>
    public static bool IsSuccessStatusLine(string? statusLine)
    {
        if (string.IsNullOrWhiteSpace(statusLine))
        {
            return false;
        }

        string[] parts = statusLine.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[0].StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase) && parts[1] == "200";
    }

    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength];
}
