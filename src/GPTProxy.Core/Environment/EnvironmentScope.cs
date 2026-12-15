namespace GPTProxy.Core.Env;

public sealed record RestoreReport(bool Changed, IReadOnlyList<string> Actions);

/// <summary>
/// 用户级代理环境变量的写入与还原。
/// 写入前调用 <see cref="Capture"/> 保存原值，还原时按快照恢复，
/// 不再出现“只删等于本工具值、用户原值找不回”的问题。
/// </summary>
public sealed class EnvironmentScope
{
    public static readonly string[] ProxyVariableNames = { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY" };

    public const string NoProxyVariable = "NO_PROXY";

    public const string DefaultNoProxy =
        "localhost,127.0.0.1,::1,10.0.0.0/8,172.16.0.0/12,192.168.0.0/16";

    /// <summary>三个代理变量 + NO_PROXY；由 <see cref="ProxyVariableNames"/> 派生，避免两处列表各改一半。</summary>
    private static readonly string[] AllVariableNames =
        ProxyVariableNames.Append(NoProxyVariable).ToArray();

    private readonly IEnvironmentStore _store;

    public EnvironmentScope(IEnvironmentStore store)
    {
        _store = store;
    }

    public EnvironmentSnapshot Capture(ProxyEndpoint endpoint)
    {
        var snapshot = new EnvironmentSnapshot
        {
            ProxyUrl = endpoint.Url,
            CreatedAt = DateTimeOffset.Now
        };

        foreach (string name in AllVariableNames)
        {
            snapshot.Values[name] = _store.Get(name);
        }

        snapshot.AppliedNoProxy = MergeNoProxy(snapshot.Values[NoProxyVariable]);

        return snapshot;
    }

    /// <summary>把默认内网排除项追加到用户已有 NO_PROXY 之后，不覆盖用户自己的规则。</summary>
    public static string MergeNoProxy(string? existing)
    {
        var items = new List<string>();

        foreach (string item in (existing ?? string.Empty).Split(
                     new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!items.Contains(item, StringComparer.OrdinalIgnoreCase))
            {
                items.Add(item);
            }
        }

        foreach (string item in DefaultNoProxy.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!items.Contains(item, StringComparer.OrdinalIgnoreCase))
            {
                items.Add(item);
            }
        }

        return string.Join(",", items);
    }

    public void Apply(ProxyEndpoint endpoint, string? noProxy = null)
    {
        foreach (string name in ProxyVariableNames)
        {
            _store.Set(name, endpoint.Url);
        }

        _store.Set(NoProxyVariable, noProxy ?? DefaultNoProxy);
        _store.Broadcast();
    }

    /// <summary>按快照恢复。用户在本工具之外改过的值保持不动。</summary>
    public RestoreReport Restore(EnvironmentSnapshot snapshot)
    {
        var actions = new List<string>();
        bool changed = false;

        foreach (string name in AllVariableNames)
        {
            string ours;
            if (name == NoProxyVariable)
            {
                // 旧版快照里可能没有 AppliedNoProxy，用当时记下的原值重新合并一次，
                // 否则合并后的 NO_PROXY 会被当成“被别的程序改过”而留在注册表里。
                ours = snapshot.AppliedNoProxy
                       ?? MergeNoProxy(snapshot.Values.TryGetValue(NoProxyVariable, out string? captured)
                           ? captured
                           : null);
            }
            else
            {
                ours = snapshot.ProxyUrl;
            }

            string? current = _store.Get(name);
            bool hasOriginal = snapshot.Values.TryGetValue(name, out string? original);

            if (!hasOriginal || original is null)
            {
                if (current is not null && Equals(current, ours))
                {
                    _store.Delete(name);
                    changed = true;
                    actions.Add($"已删除 {name}");
                }
                else if (current is not null)
                {
                    actions.Add($"{name} 已被其它程序修改，保留现值");
                }
            }
            else if (current is null || Equals(current, ours))
            {
                if (!Equals(current, original))
                {
                    _store.Set(name, original);
                    changed = true;
                    actions.Add($"已恢复 {name}");
                }
            }
            else
            {
                actions.Add($"{name} 已被其它程序修改，保留现值");
            }
        }

        if (changed)
        {
            _store.Broadcast();
        }

        return new RestoreReport(changed, actions);
    }

    /// <summary>没有快照时的兜底：只删除值等于本工具写入值的变量。</summary>
    public RestoreReport RestoreByValue(ProxyEndpoint endpoint)
    {
        var actions = new List<string>();
        bool changed = false;

        foreach (string name in AllVariableNames)
        {
            string ours = name == NoProxyVariable ? DefaultNoProxy : endpoint.Url;
            string? current = _store.Get(name);
            if (current is not null && Equals(current, ours))
            {
                _store.Delete(name);
                changed = true;
                actions.Add($"已删除 {name}");
            }
        }

        if (changed)
        {
            _store.Broadcast();
        }

        return new RestoreReport(changed, actions);
    }

    /// <summary>三个代理变量里是否还有值等于本工具写入的地址（说明有残留）。</summary>
    public bool HasAnyProxyVariable(ProxyEndpoint endpoint) => HasAnyProxyVariable(endpoint.Url);

    /// <summary>同上，但按任意地址判断（用于比对旧快照里记下的地址）。</summary>
    public bool HasAnyProxyVariable(string url)
    {
        foreach (string name in ProxyVariableNames)
        {
            string? current = _store.Get(name);
            if (current is not null && Equals(current, url))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 当前 NO_PROXY 是否已包含本工具写入的全部默认条目（说明是我们写的，或我们追加过）。
    /// 用于「清理残留」的可用性判断：只删代理变量不够，合并进去的 NO_PROXY 也得能清掉。
    /// </summary>
    public bool NoProxyLooksOurs()
    {
        string? current = _store.Get(NoProxyVariable);
        if (string.IsNullOrWhiteSpace(current))
        {
            return false;
        }

        HashSet<string> items = current
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return DefaultNoProxy
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .All(items.Contains);
    }

    public bool Matches(ProxyEndpoint endpoint)
    {
        string? value = _store.Get("HTTPS_PROXY") ?? _store.Get("HTTP_PROXY");
        return value is not null && Equals(value, endpoint.Url);
    }

    public string? CurrentProxyUrl => _store.Get("HTTPS_PROXY") ?? _store.Get("HTTP_PROXY");

    /// <summary>用户当前的 NO_PROXY 原值（未合并），用于给独立版子进程注入时保留用户已有规则。</summary>
    public string? CurrentNoProxy => _store.Get(NoProxyVariable);

    private static bool Equals(string? left, string? right) =>
        string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
}
