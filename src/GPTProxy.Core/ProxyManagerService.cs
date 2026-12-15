using System.Diagnostics;
using System.Runtime.Versioning;
using GPTProxy.Core.Env;

namespace GPTProxy.Core;

public enum LaunchResultKind
{
    Launched,
    AlreadyRunning,
    NeedsRestart,
    Failed
}

public sealed record LaunchResult(LaunchResultKind Kind, string Message);

public sealed record StatusSnapshot(
    InstalledApp? App,
    bool PortOpen,
    bool EnvMatches,
    string? EnvProxyUrl,
    bool AppRunning,
    bool AppRunningWithProxy,
    bool HasEnvResidue,
    bool HasShortcut,
    ProxyEndpoint Endpoint,
    string? RunningProxyUrl = null,
    bool EnvInjectedRecently = false)
{
    /// <summary>有没有可以交给「清理残留」处理的东西。</summary>
    public bool HasResidue => HasEnvResidue || HasShortcut;
}

public sealed record RestoreResult(bool Changed, string Message);

/// <summary>
/// 应用的门面：探测状态、带代理启动、还原环境变量。
/// 界面与命令行只依赖这一个类，具体平台实现全部通过接口注入。
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ProxyManagerService
{
    private readonly AppSettings _settings;
    private readonly IAppLocator _locator;
    private readonly IAppActivator _activator;
    private readonly IProcessController _processes;
    private readonly EnvironmentScope _scope;
    private readonly IShortcutService _shortcuts;
    private readonly IProxyProbe _probe;
    private readonly IProcessLauncher _launcher;
    private readonly IIconProvider _icons;
    private readonly string _snapshotPath;

    /// <summary>启动后等这么久再还原环境变量，给激活器/进程创建留出读取环境的时间。</summary>
    private readonly int _postLaunchRestoreDelayMs;

    private const string LaunchLockName = "GPTProxy.Launch";

    private const int LaunchLockTimeoutMs = 60_000;

    public ProxyManagerService(
        AppSettings settings,
        IAppLocator locator,
        IAppActivator activator,
        IProcessController processes,
        IEnvironmentStore environmentStore,
        IShortcutService shortcuts,
        IProxyProbe probe,
        string snapshotPath,
        int postLaunchRestoreDelayMs = 800,
        IProcessLauncher? launcher = null,
        IIconProvider? icons = null)
    {
        _postLaunchRestoreDelayMs = postLaunchRestoreDelayMs;
        _settings = settings;
        _locator = locator;
        _activator = activator;
        _processes = processes;
        _scope = new EnvironmentScope(environmentStore);
        _shortcuts = shortcuts;
        _probe = probe;
        _launcher = launcher ?? new ShellProcessLauncher();
        _icons = icons ?? new BundledShortcutIcon();
        _snapshotPath = snapshotPath;
    }

    public AppSettings Settings => _settings;

    public static ProxyManagerService Create(AppSettings settings)
    {
        var activator = new ComAppActivator();
        return new ProxyManagerService(
            settings,
            new WindowsAppLocator(),
            activator,
            new WindowsProcessController(activator),
            new RegistryEnvironmentStore(),
            new ShellShortcutService(),
            new ProxyProbe(),
            AppPaths.SnapshotFile);
    }

    public StatusSnapshot Detect()
    {
        // 端点只读一次：界面线程可能正在改 host/port，避免读到「新 host + 旧 port」的组合。
        ProxyEndpoint endpoint = _settings.Endpoint;

        InstalledApp? app = _locator.Find();
        bool portOpen = _probe.IsPortOpen(endpoint, 800);
        bool envMatches = _scope.Matches(endpoint);
        string? envProxyUrl = _scope.CurrentProxyUrl;
        bool running = _processes.IsAnyRunning();
        IReadOnlyList<string> runningProxyUrls = running
            ? _processes.GetRunningProxyUrls()
            : Array.Empty<string>();
        bool runningWithProxy = runningProxyUrls.Any(url => SameProxy(url, endpoint.Url));

        // 改过端口后，残留可能还停在旧地址上；按快照里记的地址再查一次，否则“清理残留”会一直是灰的。
        string? snapshotUrl = SnapshotStore.Load(_snapshotPath)?.ProxyUrl;
        bool staleResidue = !string.IsNullOrEmpty(snapshotUrl) &&
                            !SameProxy(snapshotUrl, endpoint.Url) &&
                            _scope.HasAnyProxyVariable(snapshotUrl!);

        return new StatusSnapshot(
            app, portOpen, envMatches, envProxyUrl, running, runningWithProxy,
            Endpoint: endpoint,
            HasEnvResidue: _scope.HasAnyProxyVariable(endpoint) || _scope.NoProxyLooksOurs() || staleResidue,
            HasShortcut: _shortcuts.OwnsDesktopShortcut,
            RunningProxyUrl: runningProxyUrls.Count > 0 ? runningProxyUrls[0] : null,
            EnvInjectedRecently: EnvInjectedOnLastLaunch);
    }

    public bool OwnsDesktopShortcut => _shortcuts.OwnsDesktopShortcut;

    /// <summary>本次运行期间启动过 ChatGPT 且真的写过环境变量，用于界面展示“已写入并还原”。</summary>
    public bool EnvInjectedOnLastLaunch { get; private set; }

    /// <summary>创建（或更新）本工具自己的桌面启动快捷方式。</summary>
    public void CreateDesktopShortcut()
    {
        // 快捷方式显示 ChatGPT 自己的图标；提取不到时退回本程序图标
        _shortcuts.EnsureDesktopShortcut(
            AppPaths.ExecutablePath, "--launch", _icons.ShortcutIcon());
        AppLog.Write("已创建桌面快捷方式：" + AppPaths.DesktopShortcutName, LogLevel.Success);
    }

    /// <summary>老版本创建的快捷方式图标可能是从 exe 抠出来的模糊图，换成内置的那份。</summary>
    public void RefreshShortcutIcon() =>
        _shortcuts.RefreshIconIfNeeded(AppPaths.ExecutablePath, _icons.ShortcutIcon());

    /// <summary>只删除指向本程序的快捷方式，返回是否真的删掉了。</summary>
    public bool RemoveDesktopShortcut()
    {
        if (!_shortcuts.OwnsDesktopShortcut)
        {
            return false;
        }

        _shortcuts.DeleteDesktopShortcutIfOurs();

        // 删除可能被资源管理器占用而静默失败，这里要确认真没了再报成功
        if (_shortcuts.OwnsDesktopShortcut)
        {
            AppLog.Write("移除桌面快捷方式失败，文件可能被占用", LogLevel.Error);
            return false;
        }

        AppLog.Write("已移除桌面快捷方式", LogLevel.Success);
        return true;
    }

    public Task<ProbeResult> TestAsync(CancellationToken cancellationToken = default) =>
        _probe.TestAsync(_settings.Endpoint, cancellationToken);

    public LaunchResult Launch(bool restartUnproxied)
    {
        ProxyEndpoint endpoint = _settings.Endpoint;

        // 串行化「写环境变量 → 启动 → 还原」，避免两个实例互相把对方写入的值当成用户原值。
        using IDisposable? gate = CrossProcessLock.Acquire(LaunchLockName, LaunchLockTimeoutMs);

        try
        {
            if (!_probe.IsPortOpen(endpoint, 900))
            {
                return new LaunchResult(LaunchResultKind.Failed,
                    $"代理端口 {endpoint.Display} 未监听，请先启动代理客户端。");
            }

            InstalledApp? app = _locator.Find();
            if (app is null || string.IsNullOrEmpty(app.ExecutablePath))
            {
                return new LaunchResult(LaunchResultKind.Failed, "未找到 ChatGPT 桌面版，请确认已安装。");
            }

            EnvironmentSnapshot? applied = null;

            try
            {
                LaunchResult result = LaunchCore(app, endpoint, restartUnproxied, out applied);
                if (result.Kind == LaunchResultKind.Launched && applied is not null)
                {
                    EnvInjectedOnLastLaunch = true;
                }

                return result;
            }
            finally
            {
                RestoreAppliedEnvironment(applied);
            }
        }
        catch (Exception ex)
        {
            // 激活器失败、注册表不可写等异常不能冒到界面上变成“未处理异常”
            AppLog.Write("启动 ChatGPT 失败：" + ex, LogLevel.Error);
            return new LaunchResult(LaunchResultKind.Failed, "启动 ChatGPT 失败：" + ex.Message);
        }
    }

    /// <summary>
    /// ChatGPT 的进程树在创建时已经继承了代理设置，注册表里不必长期保留；
    /// 还原掉才不会把之后启动的 git / npm / pip 等命令行程序一起带进代理。
    /// </summary>
    private void RestoreAppliedEnvironment(EnvironmentSnapshot? applied)
    {
        if (applied is null || !_settings.RestoreEnvironmentAfterLaunch)
        {
            return;
        }

        try
        {
            RestoreReport report = _scope.Restore(applied);

            // 还原成功后这份基线就没用了，留着只会让下一次启动误按旧值判断
            if (!_scope.HasAnyProxyVariable(applied.ProxyUrl))
            {
                SnapshotStore.Delete(_snapshotPath);
            }

            AppLog.Write(
                report.Changed
                    ? "ChatGPT 已启动，已按原始值还原用户环境变量（本次仅在启动时临时生效）"
                    : "ChatGPT 已启动，环境变量未残留",
                LogLevel.Detail);
        }
        catch (Exception ex)
        {
            AppLog.Write("还原环境变量失败，可在主界面点击「清理残留」：" + ex.Message, LogLevel.Error);
        }
    }

    private LaunchResult LaunchCore(
        InstalledApp app,
        ProxyEndpoint endpoint,
        bool restartUnproxied,
        out EnvironmentSnapshot? applied)
    {
        applied = null;

        if (_processes.IsAnyRunning())
        {
            IReadOnlyList<string> runningProxyUrls = _processes.GetRunningProxyUrls();
            if (runningProxyUrls.Any(url => SameProxy(url, endpoint.Url)))
            {
                _processes.ActivateExisting(app, endpoint.Url);
                AppLog.Write("ChatGPT 已在运行（已走代理），已切换到前台", LogLevel.Info);
                return new LaunchResult(LaunchResultKind.AlreadyRunning, "ChatGPT 已在运行，已切换到前台。");
            }

            // 命令行里带着别的代理地址（比如用户刚改过端口）也算“需要重启”，
            // 否则界面会显示已就绪，而实际流量还发往旧端口。
            string reason = runningProxyUrls.Count > 0
                ? $"ChatGPT 正在运行，但代理是 {runningProxyUrls[0]}，与当前设置 {endpoint.Url} 不一致"
                : "ChatGPT 正在运行但未走代理";

            if (!restartUnproxied)
            {
                return new LaunchResult(LaunchResultKind.NeedsRestart, reason + "，需要关闭后重新启动。");
            }

            AppLog.Write("检测到" + reason + "，正在关闭…", LogLevel.Warn);
            _processes.CloseAll(6000, app.InstallPath);
        }

        bool packaged = app.IsPackaged && !string.IsNullOrEmpty(app.Aumid);

        // 只有 MSIX 版需要写注册表：它的进程由系统激活器创建，读不到本进程的环境。
        // 独立版直接注入子进程，注册表一个字节都不碰。
        if (_settings.SetUserEnvironmentVariables && packaged)
        {
            EnvironmentSnapshot? snapshot = SnapshotStore.Load(_snapshotPath);

            // 旧快照只有在“环境里还留着我们写的值”时才可信（说明上次启动中途退出，需要靠它还原）。
            // 否则这份基线可能已经过时：用户在两次启动之间自己改过代理，按旧基线还原会把用户的新值冲掉。
            if (snapshot is not null && !_scope.HasAnyProxyVariable(snapshot.ProxyUrl))
            {
                AppLog.Write("环境变量已是用户当前值，丢弃上次留下的旧快照并重新记录", LogLevel.Detail);
                snapshot = null;
            }

            if (snapshot is null)
            {
                snapshot = _scope.Capture(endpoint);
                AppLog.Write("已记录环境变量原始值，还原时可精确恢复", LogLevel.Detail);
            }

            // 每次启动都刷新“即将写入的值”，否则改过端口后按旧地址还原会误判成“被其它程序改过”而留下残留。
            snapshot.ProxyUrl = endpoint.Url;
            snapshot.AppliedNoProxy = EnvironmentScope.MergeNoProxy(
                snapshot.Values.TryGetValue(EnvironmentScope.NoProxyVariable, out string? originalNoProxy)
                    ? originalNoProxy
                    : null);

            try
            {
                SnapshotStore.Save(snapshot, _snapshotPath);
            }
            catch (Exception ex)
            {
                AppLog.Write("写入环境变量快照失败：" + ex.Message, LogLevel.Error);
                return new LaunchResult(LaunchResultKind.Failed,
                    "无法在程序目录写入环境变量快照。请把 GPTProxy.exe 放到有写入权限的文件夹后重试。");
            }

            // 先登记再写：Apply 中途抛异常时 finally 仍能按快照把已写入的变量还原
            applied = snapshot;
            _scope.Apply(endpoint, snapshot.AppliedNoProxy);
            AppLog.Write($"已临时写入用户环境变量 = {endpoint.Url}", LogLevel.Success);
        }
        else if (!_settings.SetUserEnvironmentVariables)
        {
            AppLog.Write("已跳过环境变量；ChatGPT 内部的 Rust/Node 组件可能无法联网", LogLevel.Warn);
        }
        else
        {
            AppLog.Write("独立安装：代理变量直接注入 ChatGPT 子进程，不写注册表", LogLevel.Detail);
        }

        AppLog.Write($"正在以代理 {endpoint.Display} 启动 ChatGPT…", LogLevel.Info);

        if (packaged)
        {
            try
            {
                _activator.Activate(app.Aumid!, "--proxy-server=" + endpoint.Url);
            }
            catch (Exception ex)
            {
                AppLog.Write("激活 ChatGPT 失败：" + ex.Message, LogLevel.Error);
                return new LaunchResult(LaunchResultKind.Failed, "启动 ChatGPT 失败：" + ex.Message);
            }
        }
        else
        {
            Dictionary<string, string>? childEnvironment = null;

            if (_settings.SetUserEnvironmentVariables)
            {
                childEnvironment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [EnvironmentScope.NoProxyVariable] =
                        EnvironmentScope.MergeNoProxy(_scope.CurrentNoProxy)
                };

                foreach (string name in EnvironmentScope.ProxyVariableNames)
                {
                    childEnvironment[name] = endpoint.Url;
                }
            }

            try
            {
                _launcher.Start(app.ExecutablePath!, "--proxy-server=" + endpoint.Url, childEnvironment);
            }
            catch (Exception ex)
            {
                AppLog.Write("启动 ChatGPT 失败：" + ex.Message, LogLevel.Error);
                return new LaunchResult(LaunchResultKind.Failed, "启动 ChatGPT 失败：" + ex.Message);
            }
        }

        // 先等进程真正创建完（激活器读环境就发生在这个瞬间），再交给 finally 还原。
        if (applied is not null && _settings.RestoreEnvironmentAfterLaunch && _postLaunchRestoreDelayMs > 0)
        {
            Thread.Sleep(_postLaunchRestoreDelayMs);
        }

        _processes.BringWindowToFront(12);
        AppLog.Write("ChatGPT 已启动", LogLevel.Success);
        return new LaunchResult(LaunchResultKind.Launched, "ChatGPT 已启动。");
    }

    private static bool SameProxy(string? left, string? right) =>
        string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);

    public RestoreResult Restore(bool closeApp)
    {
        var messages = new List<string>();
        ProxyEndpoint endpoint = _settings.Endpoint;

        // 与启动流程互斥，避免清理时正好有实例正在写快照；等不到锁也照常清理。
        using IDisposable? gate = CrossProcessLock.Acquire(LaunchLockName, 5_000);

        EnvironmentSnapshot? snapshot = SnapshotStore.Load(_snapshotPath);
        RestoreReport report = snapshot is not null
            ? _scope.Restore(snapshot)
            : _scope.RestoreByValue(endpoint);

        SnapshotStore.Delete(_snapshotPath);
        messages.AddRange(report.Actions);

        // 只看我们自己创建的那个快捷方式，用户自己放的 ChatGPT 快捷方式不碰
        bool ownsShortcut = _shortcuts.OwnsDesktopShortcut;
        if (ownsShortcut)
        {
            _shortcuts.DeleteDesktopShortcutIfOurs();
            messages.Add(_shortcuts.OwnsDesktopShortcut
                ? "桌面快捷方式删除失败，请手动删除"
                : "已清理桌面快捷方式");
        }

        if (closeApp && _processes.IsAnyRunning())
        {
            AppLog.Write("正在关闭 ChatGPT…", LogLevel.Detail);
            _processes.CloseAll(4000, _locator.Find()?.InstallPath);
            messages.Add("已关闭 ChatGPT");
        }

        bool changed = report.Changed || (ownsShortcut && !_shortcuts.OwnsDesktopShortcut);
        if (!changed && messages.Count == 0)
        {
            messages.Add("没有需要清理的配置");
        }

        string message = string.Join("；", messages);
        AppLog.Write("还原完成：" + message, LogLevel.Success);
        return new RestoreResult(changed, message);
    }
}
