using ChatGptProxy.Core;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace ChatGptProxy.App;

public sealed partial class MainWindow : Window
{
    private static readonly SolidColorBrush SuccessBrush = new(Windows.UI.Color.FromArgb(255, 47, 163, 107));
    private static readonly SolidColorBrush WarningBrush = new(Windows.UI.Color.FromArgb(255, 216, 155, 0));
    private static readonly SolidColorBrush DangerBrush = new(Windows.UI.Color.FromArgb(255, 229, 83, 75));
    private static readonly SolidColorBrush NeutralBrush = new(Windows.UI.Color.FromArgb(255, 140, 140, 140));

    private readonly ProxyManagerService _service;
    private readonly DispatcherQueueTimer _settingsSaveTimer;
    private string? _startupMessage;
    private StatusSnapshot? _lastStatus;
    private bool _busy;
    private bool _loadingSettings;

    public MainWindow()
        : this(null)
    {
    }

    public MainWindow(string? startupMessage)
    {
        InitializeComponent();

        _service = App.Service;
        _startupMessage = startupMessage;

        AppLog.Entry += OnLogEntry;
        Closed += OnClosed;

        _settingsSaveTimer = DispatcherQueue.CreateTimer();
        _settingsSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
        _settingsSaveTimer.IsRepeating = false;
        _settingsSaveTimer.Tick += (_, _) => SaveSettingsFromUi(showError: false);

        ConfigureWindow();
        LoadSettingsToUi();

        RootGrid.Loaded += OnRootLoaded;
        _ = RefreshAsync();
    }

    private void ConfigureWindow()
    {
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        try
        {
            AppWindow.Resize(new SizeInt32(1000, 760));
        }
        catch
        {
            // 部分远程桌面环境不允许调整窗口大小
        }

        try
        {
            AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        }
        catch
        {
            // 忽略标题栏配色失败
        }

        try
        {
            SystemBackdrop = new MicaBackdrop();
        }
        catch
        {
            RootGrid.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];
        }
    }

    private void LoadSettingsToUi()
    {
        AppSettings settings = _service.Settings;
        _loadingSettings = true;
        HostBox.Text = settings.ProxyHost;
        PortBox.Text = settings.ProxyPort.ToString();
        EnvCheckBox.IsChecked = settings.SetUserEnvironmentVariables;
        ShortcutCheckBox.IsChecked = settings.CreateDesktopShortcut;
        _loadingSettings = false;

        Version? version = typeof(App).Assembly.GetName().Version;
        VersionText.Text = version is null ? "v2.0" : $"v{version.Major}.{version.Minor}";
    }

    private async void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        if (App.IsUiSmoke)
        {
            await RunUiSmokeAsync();
            return;
        }

        ResizeWindowForDpi();

        if (_startupMessage is null)
        {
            return;
        }

        string message = _startupMessage;
        _startupMessage = null;
        await ShowMessageAsync(message);
    }

    /// <summary>按当前 DPI 换算目标尺寸，并限制在屏幕工作区内，避免高缩放下窗口显得过小。</summary>
    private void ResizeWindowForDpi()
    {
        double scale = RootGrid.XamlRoot?.RasterizationScale ?? 1.0;
        int width = (int)Math.Round(1000 * scale);
        int height = (int)Math.Round(760 * scale);

        try
        {
            DisplayArea area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
            RectInt32 work = area.WorkArea;
            width = Math.Min(width, (int)(work.Width * 0.92));
            height = Math.Min(height, (int)(work.Height * 0.92));

            int x = work.X + Math.Max(0, (work.Width - width) / 2);
            int y = work.Y + Math.Max(0, (work.Height - height) / 2);
            AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
        }
        catch
        {
            try
            {
                AppWindow.Resize(new SizeInt32(width, height));
            }
            catch
            {
                // 远程桌面等环境可能拒绝调整窗口
            }
        }
    }

    private async Task RunUiSmokeAsync()
    {
        await Task.Delay(800);

        HostBox.Text = "127.0.0.1";
        PortBox.Text = "1";
        await Task.Delay(900);

        if (!File.Exists(AppPaths.SettingsFile) ||
            !File.ReadAllText(AppPaths.SettingsFile).Contains("\"ProxyPort\": 1", StringComparison.Ordinal))
        {
            AppLog.Write("UI smoke：代理地址自动保存失败", LogLevel.Error);
            Environment.Exit(4);
        }

        var peer = new ButtonAutomationPeer(TestButton);
        if (peer.GetPattern(PatternInterface.Invoke) is not IInvokeProvider invoke)
        {
            AppLog.Write("UI smoke：无法触发测试按钮", LogLevel.Error);
            Environment.Exit(5);
            return;
        }

        invoke.Invoke();
        await Task.Delay(2500);

        if (TestResultText.Text is "尚未测试" or "测试中…" or "")
        {
            AppLog.Write("UI smoke：测试按钮点击后没有结果", LogLevel.Error);
            Environment.Exit(6);
            return;
        }

        AppLog.Write("UI smoke：主窗口加载、地址自动保存与测试按钮均通过", LogLevel.Success);
        Close();
        Environment.Exit(0);
    }

    private async Task RefreshAsync()
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true, "正在检测环境…");
        try
        {
            StatusSnapshot status = await Task.Run(_service.Detect);
            _lastStatus = status;
            ApplyStatus(status);
            SetBusy(false, "检测完成");
        }
        catch (Exception ex)
        {
            AppLog.Write("检测失败：" + ex.Message, LogLevel.Error);
            SetBusy(false, "检测失败");
        }
    }

    private void ApplyStatus(StatusSnapshot status)
    {
        ProxyEndpoint endpoint = _service.Settings.Endpoint;
        InstalledApp? app = status.App;

        SetDot(AppDot, app is not null, app is null);
        SetDot(PortDot, status.PortOpen, false);
        SetDot(EnvDot, status.EnvMatches, !status.EnvMatches && !string.IsNullOrEmpty(status.EnvProxyUrl));

        AppChipText.Text = app is null ? "未找到 ChatGPT" : "ChatGPT 已安装";
        PortChipText.Text = status.PortOpen ? "代理端口正常" : "端口未监听";
        EnvChipText.Text = status.EnvMatches ? "环境变量已设置" : "环境变量未设置";

        AppRowDot.Fill = app is null ? DangerBrush : SuccessBrush;
        AppValueText.Text = app is null
            ? "未找到"
            : $"{app.VersionText} · {(app.IsPackaged ? "MSIX 打包" : "独立安装")}";

        PortRowDot.Fill = status.PortOpen ? SuccessBrush : DangerBrush;
        PortValueText.Text = $"{endpoint.Display} {(status.PortOpen ? "监听中" : "未监听")}";

        if (!status.AppRunning)
        {
            RunRowDot.Fill = NeutralBrush;
            RunValueText.Text = "未运行";
        }
        else if (status.AppRunningWithProxy)
        {
            RunRowDot.Fill = SuccessBrush;
            RunValueText.Text = "运行中 · 已走代理";
        }
        else
        {
            RunRowDot.Fill = WarningBrush;
            RunValueText.Text = "运行中 · 未走代理";
        }

        if (app is null)
        {
            SetHero(DangerBrush, "\uE783", "未找到 ChatGPT 桌面版",
                "请先从 Microsoft Store 安装 ChatGPT 桌面应用，然后点击「重新检测」。");
            HintText.Text = "缺少 ChatGPT 桌面版";
        }
        else if (!status.PortOpen)
        {
            SetHero(DangerBrush, "\uE783", "代理端口未监听",
                $"无法连接 {endpoint.Display}，请先启动代理客户端，或修改代理地址后重新检测。");
            HintText.Text = "请先启动代理客户端";
        }
        else if (status.EnvMatches)
        {
            SetHero(SuccessBrush, "\uE73E", "代理已就绪",
                $"点击「启动 ChatGPT」，流量经 {endpoint.Url} 转发，无需开启系统代理或 TUN。");
            HintText.Text = "当前状态：已配置";
        }
        else
        {
            SetHero(NeutralBrush, "\uE946", "尚未开启",
                $"确认代理地址后点击「启动 ChatGPT」，工具会写入环境变量并带代理参数启动。");
            HintText.Text = "推荐操作：启动 ChatGPT";
        }
    }

    private void SetHero(SolidColorBrush brush, string glyph, string title, string detail)
    {
        StatusBadge.Background = brush;
        StatusGlyph.Glyph = glyph;
        StatusTitle.Text = title;
        StatusDetail.Text = detail;
    }

    private static void SetDot(Microsoft.UI.Xaml.Shapes.Ellipse dot, bool ok, bool warn)
    {
        dot.Fill = ok ? SuccessBrush : warn ? WarningBrush : NeutralBrush;
    }

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        BusyRing.IsActive = busy;
        BusyRing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;

        LaunchButton.IsEnabled = !busy;
        RestoreButton.IsEnabled = !busy;
        TestButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;

        if (!string.IsNullOrEmpty(status))
        {
            HintText.Text = status;
        }
    }

    private void OnEndpointTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loadingSettings)
        {
            return;
        }

        TestResultText.Text = "尚未测试";
        SettingsStateText.Text = "修改待保存…";

        if (ProxyEndpoint.TryCreate(HostBox.Text, PortBox.Text, out ProxyEndpoint endpoint))
        {
            PortRowDot.Fill = NeutralBrush;
            PortValueText.Text = $"{endpoint.Display} 待检测";
        }
        else
        {
            PortRowDot.Fill = WarningBrush;
            PortValueText.Text = "地址格式待修正";
        }

        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingSettings)
        {
            return;
        }

        SaveSettingsFromUi(showError: false);
    }

    private bool TryApplySettingsFromUi()
    {
        if (!SaveSettingsFromUi(showError: true))
        {
            return false;
        }

        HostBox.Text = _service.Settings.ProxyHost;
        PortBox.Text = _service.Settings.ProxyPort.ToString();
        return true;
    }

    private bool SaveSettingsFromUi(bool showError)
    {
        if (!ProxyEndpoint.TryCreate(HostBox.Text, PortBox.Text, out ProxyEndpoint endpoint))
        {
            if (showError)
            {
                _ = ShowMessageAsync("代理地址格式不正确：主机不能包含空格或斜杠，端口需在 1-65535 之间。");
            }

            return false;
        }

        AppSettings settings = _service.Settings;
        settings.ProxyHost = endpoint.Host;
        settings.ProxyPort = endpoint.Port;
        settings.SetUserEnvironmentVariables = EnvCheckBox.IsChecked == true;
        settings.CreateDesktopShortcut = ShortcutCheckBox.IsChecked == true;

        try
        {
            settings.Save();
            SettingsStateText.Text = "设置已保存";
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("保存设置失败：" + ex.Message, LogLevel.Warn);
            if (showError)
            {
                _ = ShowMessageAsync("设置无法保存到程序目录，请把 ChatGptProxy.exe 放到有写入权限的文件夹。");
            }

            SettingsStateText.Text = "保存失败";
            return false;
        }
    }

    private async void OnTestClick(object sender, RoutedEventArgs e)
    {
        if (_busy || !TryApplySettingsFromUi())
        {
            return;
        }

        SetBusy(true, "正在测试连通性…");
        TestResultText.Text = "测试中…";

        try
        {
            ProbeResult result = await _service.TestAsync();
            if (result.TunnelEstablished)
            {
                TestResultText.Text = $"可用 · {result.LatencyMs} ms";
            }
            else if (result.PortReachable)
            {
                TestResultText.Text = "端口可达，但代理未响应";
            }
            else
            {
                TestResultText.Text = "不可用";
            }

            AppLog.Write(
                (result.TunnelEstablished ? "连通性通过：" : "连通性未通过：") + result.Detail,
                result.TunnelEstablished ? LogLevel.Success : LogLevel.Warn);
        }
        catch (Exception ex)
        {
            TestResultText.Text = "测试失败";
            AppLog.Write("连通性测试异常：" + ex.Message, LogLevel.Error);
        }
        finally
        {
            SetBusy(false, "测试完成");
        }

        await RefreshAsync();
    }

    private async void OnLaunchClick(object sender, RoutedEventArgs e)
    {
        if (_busy || !TryApplySettingsFromUi())
        {
            return;
        }

        SetBusy(true, "正在启动 ChatGPT…");
        LaunchResult result = await Task.Run(() => _service.Launch(restartUnproxied: false, createShortcut: true));
        SetBusy(false, result.Message);

        if (result.Kind == LaunchResultKind.NeedsRestart)
        {
            var dialog = new ContentDialog
            {
                Title = "ChatGPT 正在运行",
                Content = "当前实例没有通过代理启动，界面可能一直停在启动画面。是否关闭它并重新启动？",
                PrimaryButtonText = "关闭并重启",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = RootGrid.XamlRoot
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                SetBusy(true, "正在重启 ChatGPT…");
                result = await Task.Run(() => _service.Launch(restartUnproxied: true, createShortcut: true));
                SetBusy(false, result.Message);
            }
        }

        if (result.Kind == LaunchResultKind.Failed)
        {
            await ShowMessageAsync(result.Message);
        }

        await RefreshAsync();
    }

    private async void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var confirm = new ContentDialog
        {
            Title = "还原",
            Content = "将删除本工具写入的环境变量（按原始值恢复）和桌面快捷方式，不会改动 ChatGPT 本体。",
            PrimaryButtonText = "还原",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = RootGrid.XamlRoot
        };

        if (await confirm.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        bool closeApp = false;
        if (_lastStatus?.AppRunning == true)
        {
            var ask = new ContentDialog
            {
                Title = "关闭 ChatGPT",
                Content = "检测到 ChatGPT 正在运行，是否同时关闭？",
                PrimaryButtonText = "同时关闭",
                CloseButtonText = "保持运行",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = RootGrid.XamlRoot
            };

            closeApp = await ask.ShowAsync() == ContentDialogResult.Primary;
        }

        SetBusy(true, "正在还原…");
        RestoreResult result = await Task.Run(() => _service.Restore(closeApp));
        TestResultText.Text = "尚未测试";
        SetBusy(false, result.Message);

        await RefreshAsync();
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        await RefreshAsync();
    }

    private async Task ShowMessageAsync(string message)
    {
        if (RootGrid.XamlRoot is null)
        {
            AppLog.Write(message, LogLevel.Warn);
            return;
        }

        var dialog = new ContentDialog
        {
            Title = "ChatGPT 代理助手",
            Content = message,
            CloseButtonText = "知道了",
            XamlRoot = RootGrid.XamlRoot
        };

        await dialog.ShowAsync();
    }

    private void OnLogEntry(LogEntry entry)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            string line = $"{entry.Time:HH:mm:ss}  {entry.Text}";
            LogBox.Text = string.IsNullOrEmpty(LogBox.Text) ? line : LogBox.Text + "\r\n" + line;

            if (LogBox.Text.Length > 60000)
            {
                LogBox.Text = LogBox.Text[^40000..];
            }

            LogBox.SelectionStart = LogBox.Text.Length;
        });
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        AppLog.Entry -= OnLogEntry;

        if (ProxyEndpoint.TryCreate(HostBox.Text, PortBox.Text, out ProxyEndpoint endpoint))
        {
            AppSettings settings = _service.Settings;
            settings.ProxyHost = endpoint.Host;
            settings.ProxyPort = endpoint.Port;
            settings.SetUserEnvironmentVariables = EnvCheckBox.IsChecked == true;
            settings.CreateDesktopShortcut = ShortcutCheckBox.IsChecked == true;

            try
            {
                settings.Save();
            }
            catch
            {
                // 关闭阶段保存失败无需提示
            }
        }
    }
}
