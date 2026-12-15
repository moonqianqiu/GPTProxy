using GPTProxy.Core;
using GPTProxy.Core.Env;
using Xunit;

namespace GPTProxy.Core.Tests;

internal sealed class FakeAppLocator : IAppLocator
{
    public InstalledApp? App { get; set; } = new InstalledApp
    {
        DisplayName = "ChatGPT",
        FamilyName = "OpenAI.Codex_8wekyb3d8bbwe",
        AppId = "App",
        Version = "26.1.0.0",
        InstallPath = @"C:\Fake\ChatGPT",
        ExecutablePath = @"C:\Fake\ChatGPT\ChatGPT.exe"
    };

    public InstalledApp? Find() => App;
}

internal sealed class FakeActivator : IAppActivator
{
    public bool ThrowOnActivate { get; set; }

    public int Calls { get; private set; }

    public string? LastAumid { get; private set; }

    public string? LastArguments { get; private set; }

    public void Activate(string aumid, string arguments)
    {
        Calls++;
        LastAumid = aumid;
        LastArguments = arguments;
        if (ThrowOnActivate)
        {
            throw new InvalidOperationException("激活器不可用");
        }
    }
}

internal sealed class FakeProcessController : IProcessController
{
    public bool Running { get; set; }

    /// <summary>已运行实例命令行里的 --proxy-server 值。</summary>
    public string? RunningProxyUrl { get; set; }

    public int CloseCalls { get; private set; }

    public string? LastCloseInstallPath { get; private set; }

    public int ActivateExistingCalls { get; private set; }

    public int BringToFrontCalls { get; private set; }

    public bool IsAnyRunning() => Running;

    public IReadOnlyList<string> GetRunningProxyUrls() =>
        RunningProxyUrl is null ? Array.Empty<string>() : new[] { RunningProxyUrl };

    public void CloseAll(int waitMs, string? installPath = null)
    {
        CloseCalls++;
        LastCloseInstallPath = installPath;
        Running = false;
        RunningProxyUrl = null;
    }

    public void ActivateExisting(InstalledApp app, string proxyUrl) => ActivateExistingCalls++;

    public void BringWindowToFront(int seconds) => BringToFrontCalls++;
}

internal sealed class FakeIconProvider : IIconProvider
{
    public string? IconFile { get; set; } = "/tmp/chatgpt-icon.ico";

    public string? ShortcutIcon() => IconFile;
}

internal sealed class FakeShortcutService : IShortcutService
{
    public int EnsureCalls { get; private set; }

    public string? LastIconPath { get; private set; }

    public int DeleteCalls { get; private set; }

    public int RefreshIconCalls { get; private set; }

    public bool DesktopShortcutExists { get; set; }

    public bool OwnsDesktopShortcut => DesktopShortcutExists;

    public void EnsureDesktopShortcut(string executablePath, string arguments, string? iconPath)
    {
        EnsureCalls++;
        LastIconPath = iconPath;
    }

    public void RefreshIconIfNeeded(string executablePath, string? iconPath) => RefreshIconCalls++;

    public void DeleteDesktopShortcutIfOurs()
    {
        DeleteCalls++;
        DesktopShortcutExists = false;
    }
}

internal sealed class FakeProcessLauncher : IProcessLauncher
{
    public int Calls { get; private set; }

    public string? ExecutablePath { get; private set; }

    public string? Arguments { get; private set; }

    public IReadOnlyDictionary<string, string>? Environment { get; private set; }

    public void Start(string executablePath, string arguments, IReadOnlyDictionary<string, string>? environment)
    {
        Calls++;
        ExecutablePath = executablePath;
        Arguments = arguments;
        Environment = environment;
    }
}

internal sealed class FakeProbe : IProxyProbe
{
    public bool PortOpen { get; set; } = true;

    public bool IsPortOpen(ProxyEndpoint endpoint, int timeoutMs) => PortOpen;

    public Task<ProbeResult> TestAsync(ProxyEndpoint endpoint, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProbeResult(PortOpen, PortOpen, 1, PortOpen ? "ok" : "closed"));
}

public sealed class ProxyManagerServiceTests : IDisposable
{
    private readonly string _snapshotPath;
    private readonly FakeAppLocator _locator = new();
    private readonly FakeActivator _activator = new();
    private readonly FakeProcessController _processes = new();
    private readonly FakeEnvironmentStore _environment = new();
    private readonly FakeShortcutService _shortcuts = new();
    private readonly FakeProbe _probe = new();
    private readonly FakeProcessLauncher _launcher = new();
    private readonly FakeIconProvider _icons = new();
    private readonly AppSettings _settings = new() { ProxyHost = "127.0.0.1", ProxyPort = 7897 };
    private readonly ProxyManagerService _service;

    public ProxyManagerServiceTests()
    {
        _snapshotPath = Path.Combine(Path.GetTempPath(), $"cgp-snapshot-{Guid.NewGuid():N}.json");
        // 测试里不等那 800ms 的启动后延迟
        _service = new ProxyManagerService(
            _settings, _locator, _activator, _processes, _environment, _shortcuts, _probe, _snapshotPath,
            postLaunchRestoreDelayMs: 0, launcher: _launcher, icons: _icons);
    }

    public void Dispose()
    {
        if (File.Exists(_snapshotPath))
        {
            File.Delete(_snapshotPath);
        }
    }

    [Fact]
    public void Launch_WhenPortClosed_ReturnsFailed()
    {
        _probe.PortOpen = false;

        LaunchResult result = _service.Launch(restartUnproxied: false);

        Assert.Equal(LaunchResultKind.Failed, result.Kind);
        Assert.Equal(0, _activator.Calls);
        Assert.Empty(_environment.Values);
    }

    [Fact]
    public void Launch_WhenAppMissing_ReturnsFailed()
    {
        _locator.App = null;

        LaunchResult result = _service.Launch(restartUnproxied: false);

        Assert.Equal(LaunchResultKind.Failed, result.Kind);
        Assert.Equal(0, _activator.Calls);
    }

    [Fact]
    public void Launch_WritesEnvironmentAndActivates()
    {
        LaunchResult result = _service.Launch(restartUnproxied: false);

        Assert.Equal(LaunchResultKind.Launched, result.Kind);
        // 启动完成后环境变量已按快照还原，注册表里不留值
        Assert.Empty(_environment.Values);
        Assert.Equal("OpenAI.Codex_8wekyb3d8bbwe!App", _activator.LastAumid);
        Assert.Equal("--proxy-server=http://127.0.0.1:7897", _activator.LastArguments);
        Assert.Equal(0, _shortcuts.EnsureCalls);   // 快捷方式改为按钮显式创建，启动时不再顺带创建
        Assert.Equal(1, _processes.BringToFrontCalls);
        Assert.Equal(0, _launcher.Calls);
        Assert.False(File.Exists(_snapshotPath), "环境已还原，快照不再需要");
    }

    [Fact]
    public void Launch_SecondTime_KeepsOriginalSnapshot()
    {
        _settings.RestoreEnvironmentAfterLaunch = false;   // 保留写入状态，快照才会跨次留存
        _environment.Values["HTTPS_PROXY"] = "http://corp:8080";

        _service.Launch(false);
        EnvironmentSnapshot? first = SnapshotStore.Load(_snapshotPath);
        Assert.NotNull(first);
        Assert.Equal("http://corp:8080", first!.Values["HTTPS_PROXY"]);

        _settings.ProxyPort = 7898;
        _environment.Values["HTTPS_PROXY"] = "http://127.0.0.1:7897";   // 与快照一致，视为我们上次写的
        _service.Launch(false);

        EnvironmentSnapshot? second = SnapshotStore.Load(_snapshotPath);
        Assert.NotNull(second);
        Assert.Equal("http://corp:8080", second!.Values["HTTPS_PROXY"]);
        // 原始值保持不变，但要写入的地址要跟着最新设置走，否则还原时会误判成“被别人改过”
        Assert.Equal("http://127.0.0.1:7898", second.ProxyUrl);
    }

    [Fact]
    public void Launch_RestoresOriginalEnvironmentAfterStart()
    {
        _environment.Values["HTTPS_PROXY"] = "http://corp:8080";
        _environment.Values["NO_PROXY"] = "corp.local";

        LaunchResult result = _service.Launch(false);

        Assert.Equal(LaunchResultKind.Launched, result.Kind);
        Assert.Equal("http://corp:8080", _environment.Values["HTTPS_PROXY"]);
        Assert.Equal("corp.local", _environment.Values["NO_PROXY"]);
        Assert.False(_environment.Values.ContainsKey("HTTP_PROXY"));
        Assert.False(File.Exists(_snapshotPath), "环境已还原，快照不再需要");
    }

    [Fact]
    public void Launch_WhenAutoRestoreDisabled_KeepsEnvironmentApplied()
    {
        _settings.RestoreEnvironmentAfterLaunch = false;

        _service.Launch(false);

        Assert.Equal("http://127.0.0.1:7897", _environment.Values["HTTPS_PROXY"]);
    }

    [Fact]
    public void Launch_ChangingPortBeforeRestore_LeavesNoResidue()
    {
        _environment.Values["HTTPS_PROXY"] = "http://corp:8080";
        _service.Launch(false);

        _settings.ProxyPort = 7898;
        _service.Launch(false);

        Assert.Equal("http://corp:8080", _environment.Values["HTTPS_PROXY"]);
    }

    [Fact]
    public void CreateAndRemoveShortcut_TogglesOwnership()
    {
        Assert.False(_service.OwnsDesktopShortcut);

        _service.CreateDesktopShortcut();
        Assert.Equal(1, _shortcuts.EnsureCalls);

        // 创建后（假实现里由测试标记为存在）才能移除
        _shortcuts.DesktopShortcutExists = true;
        Assert.True(_service.RemoveDesktopShortcut());
        Assert.Equal(1, _shortcuts.DeleteCalls);

        // 不属于我们的快捷方式不删
        _shortcuts.DesktopShortcutExists = false;
        Assert.False(_service.RemoveDesktopShortcut());
        Assert.Equal(1, _shortcuts.DeleteCalls);
    }

    [Fact]
    public void CreateShortcut_UsesChatGptIconFromProvider()
    {
        _service.CreateDesktopShortcut();

        Assert.Equal("/tmp/chatgpt-icon.ico", _shortcuts.LastIconPath);
    }

    [Fact]
    public void CreateShortcut_FallsBackToOwnIcon_WhenChatGptIconUnavailable()
    {
        _icons.IconFile = null;

        _service.CreateDesktopShortcut();

        // 传 null，由 ShellShortcutService 回退到本程序图标
        Assert.Null(_shortcuts.LastIconPath);
    }

    [Fact]
    public void Detect_ReflectsWhetherEnvironmentWasInjectedThisSession()
    {
        Assert.False(_service.Detect().EnvInjectedRecently);

        _service.Launch(false);

        // 打包版启动成功且写过变量：界面据此显示“启动后已还原”
        Assert.True(_service.Detect().EnvInjectedRecently);
    }

    [Fact]
    public void Detect_UnpackagedLaunch_DoesNotClaimEnvironmentInjected()
    {
        _locator.App = new InstalledApp
        {
            DisplayName = "ChatGPT",
            FamilyName = null,
            InstallPath = @"C:\Fake\ChatGPT",
            ExecutablePath = @"C:\Fake\ChatGPT\ChatGPT.exe"
        };

        _service.Launch(false);

        // 独立版压根不写注册表，不能说“已写入并还原”
        Assert.False(_service.Detect().EnvInjectedRecently);
    }

    [Fact]
    public void Detect_ReportsResidueAndOwnedShortcut()
    {
        StatusSnapshot clean = _service.Detect();
        Assert.False(clean.HasEnvResidue);
        Assert.False(clean.HasShortcut);

        _environment.Values["HTTPS_PROXY"] = "http://127.0.0.1:7897";
        _shortcuts.DesktopShortcutExists = true;

        StatusSnapshot dirty = _service.Detect();
        Assert.True(dirty.HasEnvResidue);
        Assert.True(dirty.HasShortcut);
        Assert.True(dirty.HasResidue);
    }

    [Fact]
    public void Launch_Unpackaged_InjectsEnvironmentWithoutWritingRegistry()
    {
        _locator.App = new InstalledApp
        {
            DisplayName = "ChatGPT",
            FamilyName = null,
            Version = null,
            InstallPath = @"C:\Fake\ChatGPT",
            ExecutablePath = @"C:\Fake\ChatGPT\ChatGPT.exe"
        };
        _environment.Values["NO_PROXY"] = "corp.local";

        LaunchResult result = _service.Launch(false);

        Assert.Equal(LaunchResultKind.Launched, result.Kind);
        // 注册表一个值都没动
        Assert.Single(_environment.Values);
        Assert.Equal("corp.local", _environment.Values["NO_PROXY"]);
        Assert.False(File.Exists(_snapshotPath));

        // 代理变量只注入到子进程
        Assert.Equal(1, _launcher.Calls);
        Assert.NotNull(_launcher.Environment);
        Assert.Equal("http://127.0.0.1:7897", _launcher.Environment!["HTTPS_PROXY"]);
        Assert.Equal("http://127.0.0.1:7897", _launcher.Environment!["HTTP_PROXY"]);
        Assert.Equal("http://127.0.0.1:7897", _launcher.Environment!["ALL_PROXY"]);
        Assert.StartsWith("corp.local", _launcher.Environment!["NO_PROXY"]);
        Assert.Equal("--proxy-server=http://127.0.0.1:7897", _launcher.Arguments);
        Assert.Equal(0, _activator.Calls);
    }

    [Fact]
    public void Launch_Packaged_DoesNotInjectChildEnvironment()
    {
        _service.Launch(false);

        Assert.Equal(0, _launcher.Calls);
        Assert.Equal(1, _activator.Calls);
    }

    [Fact]
    public void Launch_RunningWithoutProxy_NeedsRestart()
    {
        _processes.Running = true;
        _processes.RunningProxyUrl = null;

        LaunchResult result = _service.Launch(restartUnproxied: false);

        Assert.Equal(LaunchResultKind.NeedsRestart, result.Kind);
        Assert.Equal(0, _processes.CloseCalls);
        Assert.Equal(0, _activator.Calls);
    }

    [Fact]
    public void Launch_RunningWithoutProxy_WithRestart_ClosesThenLaunches()
    {
        _processes.Running = true;
        _processes.RunningProxyUrl = null;

        LaunchResult result = _service.Launch(restartUnproxied: true);

        Assert.Equal(LaunchResultKind.Launched, result.Kind);
        Assert.Equal(1, _processes.CloseCalls);
        Assert.Equal(1, _activator.Calls);
    }

    [Fact]
    public void Launch_RunningWithProxy_ActivatesExisting()
    {
        _processes.Running = true;
        _processes.RunningProxyUrl = "http://127.0.0.1:7897";

        LaunchResult result = _service.Launch(restartUnproxied: false);

        Assert.Equal(LaunchResultKind.AlreadyRunning, result.Kind);
        Assert.Equal(1, _processes.ActivateExistingCalls);
        Assert.Equal(0, _activator.Calls);
    }

    [Fact]
    public void Launch_WhenEnvironmentDisabled_DoesNotTouchVariables()
    {
        _settings.SetUserEnvironmentVariables = false;

        _service.Launch(false);

        Assert.Empty(_environment.Values);
        Assert.False(File.Exists(_snapshotPath));
    }

    [Fact]
    public void Restore_RestoresOriginalEnvironmentAndCleansShortcut()
    {
        // 关掉启动后自动还原，让环境变量保持“已写入”状态，验证手动还原路径
        _settings.RestoreEnvironmentAfterLaunch = false;
        _environment.Values["HTTPS_PROXY"] = "http://corp:8080";
        _service.Launch(false);
        _shortcuts.DesktopShortcutExists = true;

        RestoreResult result = _service.Restore(closeApp: false);

        Assert.True(result.Changed);
        Assert.Equal("http://corp:8080", _environment.Values["HTTPS_PROXY"]);
        Assert.False(_environment.Values.ContainsKey("HTTP_PROXY"));
        Assert.Equal(1, _shortcuts.DeleteCalls);
        Assert.False(File.Exists(_snapshotPath));
    }

    [Fact]
    public void Restore_AfterAutoRestore_OnlyCleansShortcutAndSnapshot()
    {
        _environment.Values["HTTPS_PROXY"] = "http://corp:8080";
        _service.Launch(false);
        _shortcuts.DesktopShortcutExists = true;

        RestoreResult result = _service.Restore(closeApp: false);

        Assert.True(result.Changed);
        Assert.Equal("http://corp:8080", _environment.Values["HTTPS_PROXY"]);
        Assert.Equal(1, _shortcuts.DeleteCalls);
        Assert.False(File.Exists(_snapshotPath));
    }

    [Fact]
    public void Restore_WithoutSnapshot_DeletesOnlyOurValues()
    {
        _environment.Values["HTTP_PROXY"] = "http://127.0.0.1:7897";
        _environment.Values["HTTPS_PROXY"] = "http://other:1";

        _service.Restore(closeApp: false);

        Assert.False(_environment.Values.ContainsKey("HTTP_PROXY"));
        Assert.Equal("http://other:1", _environment.Values["HTTPS_PROXY"]);
    }

    [Fact]
    public void Launch_WhenActivationFails_ReturnsFailedAndRestoresEnvironment()
    {
        _activator.ThrowOnActivate = true;
        _environment.Values["HTTPS_PROXY"] = "http://corp:8080";

        LaunchResult result = _service.Launch(false);

        Assert.Equal(LaunchResultKind.Failed, result.Kind);
        Assert.Contains("激活器不可用", result.Message, StringComparison.Ordinal);
        // 抛异常也必须回到原值，不能在注册表里留下代理
        Assert.Equal("http://corp:8080", _environment.Values["HTTPS_PROXY"]);
        Assert.False(_environment.Values.ContainsKey("HTTP_PROXY"));
        Assert.False(_environment.Values.ContainsKey("NO_PROXY"));
    }

    [Fact]
    public void Launch_WhenEnvironmentWriteFailsMidway_RestoresWrittenValues()
    {
        _environment.ThrowAfterSets = 2;

        LaunchResult result = _service.Launch(false);

        Assert.Equal(LaunchResultKind.Failed, result.Kind);
        // 已写进去的两条被还原掉，没有残留
        Assert.False(_environment.Values.ContainsKey("HTTP_PROXY"));
        Assert.False(_environment.Values.ContainsKey("HTTPS_PROXY"));
        Assert.Equal(0, _activator.Calls);
    }

    [Fact]
    public void Launch_RunningWithDifferentProxy_NeedsRestart()
    {
        _processes.Running = true;
        _processes.RunningProxyUrl = "http://127.0.0.1:1080";

        LaunchResult result = _service.Launch(restartUnproxied: false);

        Assert.Equal(LaunchResultKind.NeedsRestart, result.Kind);
        Assert.Contains("1080", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, _activator.Calls);
    }

    [Fact]
    public void Launch_Restart_PassesInstallPathToCloseAll()
    {
        _processes.Running = true;
        _processes.RunningProxyUrl = "http://127.0.0.1:1080";

        _service.Launch(restartUnproxied: true);

        Assert.Equal(@"C:\Fake\ChatGPT", _processes.LastCloseInstallPath);
    }

    [Fact]
    public void Detect_RunningWithDifferentProxy_IsNotProxied()
    {
        _processes.Running = true;
        _processes.RunningProxyUrl = "http://127.0.0.1:1080";

        StatusSnapshot status = _service.Detect();

        Assert.True(status.AppRunning);
        Assert.False(status.AppRunningWithProxy);
        Assert.Equal("http://127.0.0.1:1080", status.RunningProxyUrl);
    }

    [Fact]
    public void Detect_NoProxyResidue_CountsAsResidue()
    {
        _environment.Values[GPTProxy.Core.Env.EnvironmentScope.NoProxyVariable] =
            GPTProxy.Core.Env.EnvironmentScope.DefaultNoProxy;

        StatusSnapshot status = _service.Detect();

        Assert.True(status.HasEnvResidue);
        Assert.True(status.HasResidue);
    }

    [Fact]
    public void Detect_AfterAutoRestore_ReportsNoResidue()
    {
        _environment.Values["NO_PROXY"] = "corp.local";
        _service.Launch(false);

        StatusSnapshot status = _service.Detect();

        Assert.False(status.HasEnvResidue);
        Assert.Equal("corp.local", _environment.Values["NO_PROXY"]);
    }

    [Fact]
    public void Launch_SecondRun_KeepsValueUserChangedBetweenLaunches()
    {
        _environment.Values["HTTPS_PROXY"] = "http://corp:8080";
        _service.Launch(false);
        Assert.Equal("http://corp:8080", _environment.Values["HTTPS_PROXY"]);

        // 用户在两次启动之间把代理换成了别的
        _environment.Values["HTTPS_PROXY"] = "http://new-corp:9090";

        _service.Launch(false);

        Assert.Equal("http://new-corp:9090", _environment.Values["HTTPS_PROXY"]);
    }

    [Fact]
    public void Launch_AfterCrashWithResidue_UsesOldSnapshotAsBaseline()
    {
        // 模拟上次启动写完环境变量后进程被杀：注册表里留着我们的值，快照也在
        _environment.Values["HTTPS_PROXY"] = "http://corp:8080";
        var snapshot = new EnvironmentSnapshot { ProxyUrl = "http://127.0.0.1:7897" };
        snapshot.Values["HTTPS_PROXY"] = "http://corp:8080";
        snapshot.Values["HTTP_PROXY"] = null;
        snapshot.Values["ALL_PROXY"] = null;
        snapshot.Values["NO_PROXY"] = null;
        SnapshotStore.Save(snapshot, _snapshotPath);
        _environment.Values["HTTPS_PROXY"] = "http://127.0.0.1:7897";

        _service.Launch(false);

        // 用旧基线还原回用户原值，而不是把我们的残留当成“用户原值”
        Assert.Equal("http://corp:8080", _environment.Values["HTTPS_PROXY"]);
    }

    [Fact]
    public void Detect_FindsResidueLeftAtOldAddress()
    {
        // 快照记的是旧端口，注册表里也还留着旧端口的地址，但设置已经改成新端口
        var snapshot = new EnvironmentSnapshot { ProxyUrl = "http://127.0.0.1:7897" };
        snapshot.Values["HTTP_PROXY"] = null;
        snapshot.Values["HTTPS_PROXY"] = null;
        snapshot.Values["ALL_PROXY"] = null;
        snapshot.Values["NO_PROXY"] = null;
        SnapshotStore.Save(snapshot, _snapshotPath);
        _environment.Values["HTTPS_PROXY"] = "http://127.0.0.1:7897";
        _settings.ProxyPort = 7898;

        StatusSnapshot status = _service.Detect();

        Assert.True(status.HasEnvResidue);

        RestoreResult result = _service.Restore(closeApp: false);
        Assert.True(result.Changed);
        Assert.False(_environment.Values.ContainsKey("HTTPS_PROXY"));
    }
}
