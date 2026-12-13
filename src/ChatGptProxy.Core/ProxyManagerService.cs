using System.Diagnostics;
using System.Runtime.Versioning;
using ChatGptProxy.Core.Env;

namespace ChatGptProxy.Core;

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
    bool AppRunningWithProxy);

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
    private readonly string _snapshotPath;

    public ProxyManagerService(
        AppSettings settings,
        IAppLocator locator,
        IAppActivator activator,
        IProcessController processes,
        IEnvironmentStore environmentStore,
        IShortcutService shortcuts,
        IProxyProbe probe,
        string snapshotPath)
    {
        _settings = settings;
        _locator = locator;
        _activator = activator;
        _processes = processes;
        _scope = new EnvironmentScope(environmentStore);
        _shortcuts = shortcuts;
        _probe = probe;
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
        InstalledApp? app = _locator.Find();
        bool portOpen = _probe.IsPortOpen(_settings.Endpoint, 800);
        bool envMatches = _scope.Matches(_settings.Endpoint);
        string? envProxyUrl = _scope.CurrentProxyUrl;
        bool running = _processes.IsAnyRunning();
        bool runningWithProxy = running && _processes.IsAnyRunningWithProxy();

        return new StatusSnapshot(app, portOpen, envMatches, envProxyUrl, running, runningWithProxy);
    }

    public Task<ProbeResult> TestAsync(CancellationToken cancellationToken = default) =>
        _probe.TestAsync(_settings.Endpoint, cancellationToken);

    public LaunchResult Launch(bool restartUnproxied, bool createShortcut)
    {
        ProxyEndpoint endpoint = _settings.Endpoint;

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

        if (_settings.SetUserEnvironmentVariables)
        {
            EnvironmentSnapshot? snapshot = SnapshotStore.Load(_snapshotPath);
            if (snapshot is null)
            {
                snapshot = _scope.Capture(endpoint);
                try
                {
                    SnapshotStore.Save(snapshot, _snapshotPath);
                }
                catch (Exception ex)
                {
                    AppLog.Write("写入环境变量快照失败：" + ex.Message, LogLevel.Error);
                    return new LaunchResult(LaunchResultKind.Failed,
                        "无法在程序目录写入环境变量快照。请把 ChatGptProxy.exe 放到有写入权限的文件夹后重试。");
                }

                AppLog.Write("已记录环境变量原始值，还原时可精确恢复", LogLevel.Detail);
            }

            snapshot.AppliedNoProxy ??= EnvironmentScope.MergeNoProxy(
                snapshot.Values.TryGetValue(EnvironmentScope.NoProxyVariable, out string? originalNoProxy)
                    ? originalNoProxy
                    : null);

            _scope.Apply(endpoint, snapshot.AppliedNoProxy);
            AppLog.Write($"已设置用户环境变量 = {endpoint.Url}", LogLevel.Success);
        }
        else
        {
            AppLog.Write("已跳过环境变量；ChatGPT 内部的 Rust/Node 组件可能无法联网", LogLevel.Warn);
        }

        if (createShortcut && _settings.CreateDesktopShortcut)
        {
            try
            {
                _shortcuts.EnsureDesktopShortcut(AppPaths.ExecutablePath, "--launch");
                AppLog.Write("已更新桌面启动快捷方式", LogLevel.Detail);
            }
            catch (Exception ex)
            {
                AppLog.Write("创建桌面快捷方式失败：" + ex.Message, LogLevel.Warn);
            }
        }

        if (_processes.IsAnyRunning())
        {
            if (_processes.IsAnyRunningWithProxy())
            {
                _processes.ActivateExisting(app, endpoint.Url);
                AppLog.Write("ChatGPT 已在运行（已走代理），已切换到前台", LogLevel.Info);
                return new LaunchResult(LaunchResultKind.AlreadyRunning, "ChatGPT 已在运行，已切换到前台。");
            }

            if (!restartUnproxied)
            {
                return new LaunchResult(LaunchResultKind.NeedsRestart,
                    "ChatGPT 正在运行但未走代理，需要关闭后重新启动。");
            }

            AppLog.Write("检测到未走代理的实例，正在关闭…", LogLevel.Warn);
            _processes.CloseAll(6000);
        }

        AppLog.Write($"正在以代理 {endpoint.Display} 启动 ChatGPT…", LogLevel.Info);

        if (app.IsPackaged && !string.IsNullOrEmpty(app.Aumid))
        {
            _activator.Activate(app.Aumid, "--proxy-server=" + endpoint.Url);
        }
        else
        {
            var startInfo = new ProcessStartInfo(app.ExecutablePath!, "--proxy-server=" + endpoint.Url)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(app.ExecutablePath)
            };
            Process.Start(startInfo);
        }

        _processes.BringWindowToFront(12);
        AppLog.Write("ChatGPT 已启动", LogLevel.Success);
        return new LaunchResult(LaunchResultKind.Launched, "ChatGPT 已启动。");
    }

    public RestoreResult Restore(bool closeApp)
    {
        var messages = new List<string>();

        EnvironmentSnapshot? snapshot = SnapshotStore.Load(_snapshotPath);
        RestoreReport report = snapshot is not null
            ? _scope.Restore(snapshot)
            : _scope.RestoreByValue(_settings.Endpoint);

        SnapshotStore.Delete(_snapshotPath);
        messages.AddRange(report.Actions);

        bool shortcutExisted = _shortcuts.DesktopShortcutExists;
        _shortcuts.DeleteDesktopShortcutIfOurs();
        if (shortcutExisted)
        {
            messages.Add("已清理桌面快捷方式");
        }

        if (closeApp && _processes.IsAnyRunning())
        {
            AppLog.Write("正在关闭 ChatGPT…", LogLevel.Detail);
            _processes.CloseAll(4000);
            messages.Add("已关闭 ChatGPT");
        }

        bool changed = report.Changed || shortcutExisted;
        if (!changed && messages.Count == 0)
        {
            messages.Add("没有需要清理的配置");
        }

        string message = string.Join("；", messages);
        AppLog.Write("还原完成：" + message, LogLevel.Success);
        return new RestoreResult(changed, message);
    }
}
