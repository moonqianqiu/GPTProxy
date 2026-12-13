using ChatGptProxy.Core.Env;
using Xunit;

namespace ChatGptProxy.Core.Tests;

internal sealed class FakeEnvironmentStore : IEnvironmentStore
{
    public Dictionary<string, string?> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int BroadcastCount { get; private set; }

    public string? Get(string name) => Values.TryGetValue(name, out string? value) ? value : null;

    public void Set(string name, string value) => Values[name] = value;

    public void Delete(string name) => Values.Remove(name);

    public void Broadcast() => BroadcastCount++;
}

public sealed class EnvironmentScopeTests
{
    private static readonly ProxyEndpoint Endpoint = new() { Host = "127.0.0.1", Port = 7897 };

    [Fact]
    public void Capture_RecordsExistingAndMissingValues()
    {
        var store = new FakeEnvironmentStore();
        store.Values["HTTPS_PROXY"] = "http://corp:8080";
        var scope = new EnvironmentScope(store);

        EnvironmentSnapshot snapshot = scope.Capture(Endpoint);

        Assert.Equal("http://corp:8080", snapshot.Values["HTTPS_PROXY"]);
        Assert.Null(snapshot.Values["HTTP_PROXY"]);
        Assert.Equal(Endpoint.Url, snapshot.ProxyUrl);
    }

    [Fact]
    public void Apply_WritesFourVariablesAndBroadcastsOnce()
    {
        var store = new FakeEnvironmentStore();
        var scope = new EnvironmentScope(store);

        scope.Apply(Endpoint);

        Assert.Equal(Endpoint.Url, store.Values["HTTP_PROXY"]);
        Assert.Equal(Endpoint.Url, store.Values["HTTPS_PROXY"]);
        Assert.Equal(Endpoint.Url, store.Values["ALL_PROXY"]);
        Assert.Equal(EnvironmentScope.DefaultNoProxy, store.Values["NO_PROXY"]);
        Assert.Equal(1, store.BroadcastCount);
    }

    [Fact]
    public void Restore_BringsBackOriginalValues()
    {
        var store = new FakeEnvironmentStore();
        store.Values["HTTPS_PROXY"] = "http://corp:8080";
        var scope = new EnvironmentScope(store);

        EnvironmentSnapshot snapshot = scope.Capture(Endpoint);
        scope.Apply(Endpoint);
        RestoreReport report = scope.Restore(snapshot);

        Assert.True(report.Changed);
        Assert.Equal("http://corp:8080", store.Values["HTTPS_PROXY"]);
        Assert.False(store.Values.ContainsKey("HTTP_PROXY"));
        Assert.False(store.Values.ContainsKey("ALL_PROXY"));
        Assert.False(store.Values.ContainsKey("NO_PROXY"));
    }

    [Fact]
    public void Capture_MergesUserNoProxyWithoutLosingRules()
    {
        var store = new FakeEnvironmentStore();
        store.Values["NO_PROXY"] = "corp.local;*.internal";
        var scope = new EnvironmentScope(store);

        EnvironmentSnapshot snapshot = scope.Capture(Endpoint);
        scope.Apply(Endpoint, snapshot.AppliedNoProxy);

        string applied = store.Values["NO_PROXY"]!;
        Assert.StartsWith("corp.local,*.internal,", applied);
        Assert.Contains("127.0.0.1", applied);
        Assert.Contains("192.168.0.0/16", applied);

        scope.Restore(snapshot);
        Assert.Equal("corp.local;*.internal", store.Values["NO_PROXY"]);
    }

    [Fact]
    public void Restore_KeepsValueChangedByUser()
    {
        var store = new FakeEnvironmentStore();
        var scope = new EnvironmentScope(store);

        EnvironmentSnapshot snapshot = scope.Capture(Endpoint);
        scope.Apply(Endpoint);
        store.Values["HTTPS_PROXY"] = "http://user:9999";

        RestoreReport report = scope.Restore(snapshot);

        Assert.Equal("http://user:9999", store.Values["HTTPS_PROXY"]);
        Assert.Contains(report.Actions, action => action.Contains("已被其它程序修改", StringComparison.Ordinal));
    }

    [Fact]
    public void RestoreByValue_OnlyDeletesOurValues()
    {
        var store = new FakeEnvironmentStore();
        store.Values["HTTP_PROXY"] = Endpoint.Url;
        store.Values["HTTPS_PROXY"] = "http://other:8888";
        var scope = new EnvironmentScope(store);

        scope.RestoreByValue(Endpoint);

        Assert.False(store.Values.ContainsKey("HTTP_PROXY"));
        Assert.Equal("http://other:8888", store.Values["HTTPS_PROXY"]);
    }

    [Fact]
    public void Matches_UsesHttpsThenHttp()
    {
        var store = new FakeEnvironmentStore();
        var scope = new EnvironmentScope(store);

        Assert.False(scope.Matches(Endpoint));
        store.Values["HTTP_PROXY"] = Endpoint.Url;
        Assert.True(scope.Matches(Endpoint));
        store.Values["HTTPS_PROXY"] = "http://other:1";
        Assert.False(scope.Matches(Endpoint));
    }
}
