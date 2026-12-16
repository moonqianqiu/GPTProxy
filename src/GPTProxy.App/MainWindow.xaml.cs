using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Shapes;
using System.Windows.Threading;
using GPTProxy.Core;

namespace GPTProxy.App;

public partial class MainWindow : Window
{
    // 状态色直接用 Fluent 主题画刷键名：浅色/深色下各自有合适对比度，切换主题时通过资源引用自动更新
    private const string SuccessBrushKey = "SystemFillColorSuccessBrush";
    private const string WarningBrushKey = "SystemFillColorCautionBrush";
    private const string DangerBrushKey = "SystemFillColorCriticalBrush";
    private const string NeutralBrushKey = "SystemFillColorNeutralBrush";

    /// <summary>界面日志超过这个长度就截断，只保留最后一段，避免无限增长。</summary>
    private const int LogTrimThreshold = 60000;

    private const int LogTrimKeep = 40000;

    private readonly ProxyManagerService _service;
    private readonly DispatcherTimer _settingsSaveTimer;
    private string? _startupMessage;
    private StatusSnapshot? _lastStatus;
    private bool _busy;
    private bool _loadingSettings;

    /// <summary>有没有可清理的残留；跟着最近一次检测结果走，不单独存一份。</summary>
    private bool CanClean => _lastStatus?.HasResidue == true;

    /// <summary>桌面上有没有本工具创建的快捷方式。</summary>
    private bool HasShortcut => _lastStatus?.HasShortcut == true;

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
        ContentHost.SizeChanged += OnContentSizeChanged;
        LogExpander.SizeChanged += OnContentSizeChanged;
        SourceInitialized += OnSourceInitialized;
        StateChanged += OnStateChanged;
        Loaded += OnLoaded;
        Closed += OnClosed;

        _settingsSaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _settingsSaveTimer.Tick += (_, _) =>
        {
            _settingsSaveTimer.Stop();
            SaveSettingsFromUi(showError: false);
        };

        LoadSettingsToUi();

        if (!App.IsUiSmoke)
        {
            _ = RefreshAsync();
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;

            // Windows 11：交给 DWM 画圆角；Windows 10 不支持该属性，系统会忽略
            int preference = 2; // DWMWCP_ROUND
            _ = DwmSetWindowAttribute(handle, 33, ref preference, sizeof(int));

            // 让 DWM 认为窗口有边框，从而补上系统投影；只占 1px，不影响版式
            Margins margins = new() { Bottom = 1 };
            _ = DwmExtendFrameIntoClientArea(handle, ref margins);
        }
        catch
        {
            // Windows 10 不支持圆角偏好，忽略即可
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (App.IsUiSmoke)
        {
            _ = RunUiSmokeAsync();
            return;
        }

        Width = Math.Min(960, SystemParameters.WorkArea.Width * 0.92);
        RefitHeight();

        if (_startupMessage is not null)
        {
            string message = _startupMessage;
            _startupMessage = null;
            ShowMessage(message);
        }
    }

    private void OnLogToggled(object sender, RoutedEventArgs e) => RefitHeight();

    /// <summary>
    /// Fluent Expander 的收起动画晚于 Collapsed 事件完成，事件触发时内容仍占着旧高度；
    /// 等内容实际尺寸变化后再排一次高度适配，避免窗口底部留下空白。
    /// </summary>
    private void OnContentSizeChanged(object sender, SizeChangedEventArgs e) => ScheduleRefit();

    private int _refitPass;

    /// <summary>上一次由代码设定的高度；用户手动拖过窗口后就不再自动收窄。</summary>
    private double _autoHeight = double.NaN;

    /// <summary>按内容高度调整窗口，避免底部留白或出现滚动条。</summary>
    private void RefitHeight()
    {
        _refitPass = 0;
        ScheduleRefit();
    }

    private void ScheduleRefit()
    {
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (WindowState != WindowState.Normal)
            {
                return;
            }

            ContentScroll.UpdateLayout();

            double max = SystemParameters.WorkArea.Height * 0.95;

            // 用户自己拖过窗口大小后就不再自动改高度：内容多了会出现滚动条，但窗口不会跳。
            if (!double.IsNaN(_autoHeight) && Math.Abs(Height - _autoHeight) > 1)
            {
                return;
            }

            // 直接量内容自身的高度，而不是 ExtentHeight/ViewportHeight 的差值：
            // 滚动条出现或消失会改变可视宽度、文字重新折行，两次取整会算出两个不同结果，
            // 窗口就会连着跳两下（用户看到的“闪一下”）。按“不出现滚动条”的宽度量一次即可定高。
            double availableWidth = ContentScroll.ActualWidth
                                    - ContentScroll.Padding.Left - ContentScroll.Padding.Right
                                    - SystemParameters.VerticalScrollBarWidth;
            if (availableWidth <= 0)
            {
                return;
            }

            ContentHost.Measure(new Size(availableWidth, double.PositiveInfinity));
            double extent = ContentHost.DesiredSize.Height
                            + ContentScroll.Padding.Top + ContentScroll.Padding.Bottom;
            if (extent <= 0)
            {
                return;
            }

            // 标题栏 + 边框的实际高度随 DPI 取整，用布局实测值而不是写死 48+2
            double chrome = ContentScroll.ActualHeight > 0
                ? Height - ContentScroll.ActualHeight
                : 50;
            double target = Math.Min(extent + chrome + 1, max);

            if (Math.Abs(Height - target) > 0.5)
            {
                Height = target;
                _autoHeight = target;

                // 高度变化会影响换行与滚动条，再收敛一轮
                if (_refitPass++ < 3)
                {
                    ScheduleRefit();
                }
            }
        }), DispatcherPriority.Render);
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        MaximizeGlyph.Text = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnThemeClick(object sender, RoutedEventArgs e)
    {
        // 三档循环：跟随系统 → 浅色 → 深色 → 跟随系统
        string next = App.Settings.ThemeMode switch
        {
            AppSettings.ThemeSystem => AppSettings.ThemeLight,
            AppSettings.ThemeLight => AppSettings.ThemeDark,
            _ => AppSettings.ThemeSystem
        };

        App.Settings.ThemeMode = next;
        App.ApplyTheme(next);
        UpdateThemeButton();

        try
        {
            App.Settings.Save();
        }
        catch (Exception ex)
        {
            AppLog.Write("保存外观设置失败：" + ex.Message, LogLevel.Warn);
        }
    }

    private void UpdateThemeButton()
    {
        ThemeButtonText.Text = App.Settings.ThemeMode switch
        {
            AppSettings.ThemeLight => "外观：浅色",
            AppSettings.ThemeDark => "外观：深色",
            _ => "外观：跟随系统"
        };
    }

    private void LoadSettingsToUi()
    {
        AppSettings settings = _service.Settings;

        _loadingSettings = true;
        HostBox.Text = settings.ProxyHost;
        PortBox.Text = settings.ProxyPort.ToString(CultureInfo.InvariantCulture);
        _loadingSettings = false;

        Version? version = typeof(App).Assembly.GetName().Version;
        VersionText.Text = version is null ? "v2.1" : $"v{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
        SettingsStateText.Text = "设置会自动保存";
        UpdateThemeButton();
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
            SetBusy(false, null);
            RefitHeight();
        }
        catch (Exception ex)
        {
            AppLog.Write("检测失败：" + ex.Message, LogLevel.Error);
            SetBusy(false, "检测失败");
        }
    }

    private void ApplyStatus(StatusSnapshot status)
    {
        // 用检测时真正用的端点渲染，避免用户刚改端口、检测还按旧值跑的瞬间自相矛盾
        ProxyEndpoint endpoint = status.Endpoint;
        InstalledApp? app = status.App;

        SetDot(AppDot, app is not null, app is null);
        SetDot(PortDot, status.PortOpen, false);
        // 环境变量是启动时临时写入、随后还原的：常态就是“没有占用”，只有真的留下残留才标黄。
        bool hasEnvResidue = status.HasEnvResidue;
        SetDot(EnvDot, !hasEnvResidue, hasEnvResidue);

        AppChipText.Text = app is null ? "未找到 ChatGPT" : "ChatGPT 已安装";
        PortChipText.Text = status.PortOpen ? "代理端口正常" : "端口未监听";
        EnvChipText.Text = hasEnvResidue
            ? "环境变量有残留"
            : app is { IsPackaged: false }
                ? "独立版 · 不写注册表"
                : status.EnvInjectedRecently
                    ? "启动后已还原"
                    : "环境变量未占用";

        AppRowDot.SetResourceReference(Shape.FillProperty, app is null ? DangerBrushKey : SuccessBrushKey);
        AppValueText.Text = app is null
            ? "未找到"
            : $"{app.VersionText} · {(app.IsPackaged ? "MSIX 打包" : "独立安装")}";

        PortRowDot.SetResourceReference(Shape.FillProperty, status.PortOpen ? SuccessBrushKey : DangerBrushKey);
        PortValueText.Text = $"{endpoint.Display} {(status.PortOpen ? "监听中" : "未监听")}";

        if (!status.AppRunning)
        {
            RunRowDot.SetResourceReference(Shape.FillProperty, NeutralBrushKey);
            RunValueText.Text = "未运行";
        }
        else if (status.AppRunningWithProxy)
        {
            RunRowDot.SetResourceReference(Shape.FillProperty, SuccessBrushKey);
            RunValueText.Text = "运行中 · 已走代理";
        }
        else if (status.RunningProxyUrl is not null)
        {
            RunRowDot.SetResourceReference(Shape.FillProperty, WarningBrushKey);
            RunValueText.Text = $"运行中 · 代理为 {status.RunningProxyUrl}";
        }
        else
        {
            RunRowDot.SetResourceReference(Shape.FillProperty, WarningBrushKey);
            RunValueText.Text = "运行中 · 未走代理";
        }

        RestoreButton.IsEnabled = !_busy && CanClean;
        ShortcutButton.Content = HasShortcut ? "移除桌面快捷方式" : "创建桌面快捷方式";
        RestoreButton.ToolTip = CanClean
            ? "按快照还原残留的环境变量，并删除本工具创建的快捷方式"
            : "没有需要清理的环境变量或快捷方式";

        if (status.EnvMatches)
        {
            // 残留会影响这台机器上所有程序，优先级高于“ChatGPT 有没有装”
            SetHero(WarningBrushKey, "\uE7BA", "环境变量里还留着代理",
                "检测到上次启动写入的环境变量没有还原干净，这会让其它程序也走代理。" +
                "点击「清理残留」按快照恢复原值。");
            HintText.Text = "推荐操作：清理残留";
        }
        else if (app is null)
        {
            SetHero(DangerBrushKey, "\uE783", "未找到 ChatGPT 桌面版",
                "请先从 Microsoft Store 安装 ChatGPT 桌面应用，然后点击「重新检测」。");
            HintText.Text = "缺少 ChatGPT 桌面版";
        }
        else if (!status.PortOpen)
        {
            SetHero(DangerBrushKey, "\uE783", "代理端口未监听",
                $"无法连接 {endpoint.Display}，请先启动代理客户端，或修改代理地址后重新检测。");
            HintText.Text = "请先启动代理客户端";
        }
        else if (status.AppRunning && !status.AppRunningWithProxy && status.RunningProxyUrl is not null)
        {
            SetHero(WarningBrushKey, "\uE7BA", "代理地址与设置不一致",
                $"ChatGPT 当前使用 {status.RunningProxyUrl} 运行，而设置里是 {endpoint.Url}。" +
                "点击「启动 ChatGPT」会关闭它并按新地址重启。");
            HintText.Text = "推荐操作：重启 ChatGPT";
        }
        else if (status.AppRunningWithProxy)
        {
            SetHero(SuccessBrushKey, "\uE73E", "代理已就绪",
                $"ChatGPT 正通过 {endpoint.Url} 转发，无需开启系统代理或 TUN；环境变量仅在启动时临时生效。");
            HintText.Text = "当前状态：已配置";
        }
        else
        {
            SetHero(NeutralBrushKey, "\uE946", "尚未开启",
                "确认代理地址后点击「启动 ChatGPT」，工具会临时写入环境变量并带代理参数启动，随后自动还原。");
            HintText.Text = "推荐操作：启动 ChatGPT";
        }
    }

    private void SetHero(string brushKey, string glyph, string title, string detail)
    {
        StatusBadge.SetResourceReference(Border.BackgroundProperty, brushKey);
        StatusGlyph.Text = glyph;
        StatusTitle.Text = title;
        StatusDetail.Text = detail;
    }

    private static void SetDot(Ellipse dot, bool ok, bool warn)
    {
        string brushKey = NeutralBrushKey;
        if (ok)
        {
            brushKey = SuccessBrushKey;
        }
        else if (warn)
        {
            brushKey = WarningBrushKey;
        }

        dot.SetResourceReference(Shape.FillProperty, brushKey);
    }

    private void SetBusy(bool busy, string? status)
    {
        _busy = busy;
        BusyBar.IsIndeterminate = busy;
        BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;

        LaunchButton.IsEnabled = !busy;
        RestoreButton.IsEnabled = !busy && CanClean;
        ShortcutButton.IsEnabled = !busy;
        TestButton.IsEnabled = !busy;
        RefreshButton.IsEnabled = !busy;
        HostBox.IsEnabled = !busy;
        PortBox.IsEnabled = !busy;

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
            PortRowDot.SetResourceReference(Shape.FillProperty, NeutralBrushKey);
            PortValueText.Text = $"{endpoint.Display} 待检测";
        }
        else
        {
            PortRowDot.SetResourceReference(Shape.FillProperty, WarningBrushKey);
            PortValueText.Text = "地址格式待修正";
        }

        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    private bool TryApplySettingsFromUi()
    {
        if (!SaveSettingsFromUi(showError: true))
        {
            return false;
        }

        HostBox.Text = _service.Settings.ProxyHost;
        PortBox.Text = _service.Settings.ProxyPort.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    private bool SaveSettingsFromUi(bool showError)
    {
        if (!ProxyEndpoint.TryCreate(HostBox.Text, PortBox.Text, out ProxyEndpoint endpoint))
        {
            if (showError)
            {
                ShowMessage("代理地址格式不正确：主机不能包含空格或斜杠，端口需在 1-65535 之间。");
            }

            return false;
        }

        AppSettings settings = _service.Settings;
        settings.ProxyHost = endpoint.Host;
        settings.ProxyPort = endpoint.Port;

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
                ShowMessage("设置无法保存到程序目录，请把 GPTProxy.exe 放到有写入权限的文件夹。");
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
        LaunchResult result = await Task.Run(() => _service.Launch(restartUnproxied: false));
        SetBusy(false, result.Message);

        if (result.Kind == LaunchResultKind.NeedsRestart)
        {
            bool restart = AppDialog.Confirm(
                this,
                "ChatGPT 正在运行",
                "当前实例的代理参数与本工具的设置不一致（或没有代理），界面可能停在启动画面。" +
                "是否关闭它并按当前设置重新启动？",
                confirmText: "重启",
                cancelText: "取消");

            if (restart)
            {
                SetBusy(true, "正在重启 ChatGPT…");
                result = await Task.Run(() => _service.Launch(restartUnproxied: true));
                SetBusy(false, result.Message);
            }
        }

        if (result.Kind == LaunchResultKind.Failed)
        {
            ShowMessage(result.Message);
        }

        await RefreshAsync();
    }

    private async void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        bool confirmed = AppDialog.Confirm(
            this,
            "清理残留",
            "将按快照还原本工具写入的环境变量，并删除本工具创建的桌面快捷方式，不会改动 ChatGPT 本体。",
            confirmText: "清理",
            cancelText: "取消");

        if (!confirmed)
        {
            return;
        }

        bool closeApp = false;
        if (_lastStatus?.AppRunning == true)
        {
            closeApp = AppDialog.Confirm(
                this,
                "关闭 ChatGPT",
                "检测到 ChatGPT 正在运行，清理前是否一并关闭？",
                confirmText: "关闭",
                cancelText: "保留");
        }

        SetBusy(true, "正在还原…");
        try
        {
            RestoreResult result = await Task.Run(() => _service.Restore(closeApp));
            TestResultText.Text = "尚未测试";
            SetBusy(false, result.Message);
        }
        catch (Exception ex)
        {
            // 注册表写入失败等异常不能变成未处理异常把程序带崩
            AppLog.Write("清理残留失败：" + ex, LogLevel.Error);
            SetBusy(false, "清理失败");
            ShowMessage("清理残留失败：" + ex.Message);
        }

        await RefreshAsync();
    }

    private async void OnShortcutClick(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        bool removing = HasShortcut;
        SetBusy(true, removing ? "正在移除快捷方式…" : "正在创建快捷方式…");
        string message = await Task.Run(() =>
        {
            try
            {
                if (removing)
                {
                    return _service.RemoveDesktopShortcut()
                        ? "已移除桌面快捷方式。"
                        : "移除失败：桌面上没有本工具创建的快捷方式，或文件正被占用。";
                }

                _service.CreateDesktopShortcut();
                return "已创建桌面快捷方式「PChatGPT」，点击它即可带代理启动。";
            }
            catch (Exception ex)
            {
                AppLog.Write("操作桌面快捷方式失败：" + ex.Message, LogLevel.Error);
                return "操作桌面快捷方式失败：" + ex.Message;
            }
        });

        SetBusy(false, message);
        await RefreshAsync();
    }

    private void OnHelpClick(object sender, RoutedEventArgs e)
    {
        AppDialog.ShowSections(
            this,
            "使用说明",
            new[]
            {
                new DialogSection("为什么要动环境变量",
                    "ChatGPT 桌面版内部的 Rust、Node 组件只认 HTTP_PROXY、HTTPS_PROXY、ALL_PROXY、NO_PROXY，" +
                    "不读窗口里的代理设置。不写这四个变量，登录和对话会卡在“正在连接”。"),
                new DialogSection("什么时候写、什么时候还",
                    "只在点「启动 ChatGPT」到 ChatGPT 进程创建完成这一两秒内写入：应用商店版写用户环境变量，" +
                    "独立安装版直接注入 ChatGPT 子进程。进程一建好就按快照还原，之后打开的 git、npm、pip 读不到这些变量。"),
                new DialogSection("桌面快捷方式",
                    "「PChatGPT」只在本工具里创建和移除，不碰系统里其它 ChatGPT 快捷方式。" +
                    "图标用 ChatGPT 的官方标识，点它等于打开本程序并自动启动 ChatGPT。"),
                new DialogSection("清理残留",
                    "只做两件事：把仍然残留的环境变量按快照还原，删除本工具创建的快捷方式。" +
                    "没有可清理的内容时按钮是灰的，正常使用不会留下东西。")
            });
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        await RefreshAsync();
    }

    private void ShowMessage(string message)
    {
        AppDialog.ShowInfo(this, "提示", message, "确定");
    }

    private void OnLogEntry(LogEntry entry)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            string line = $"{entry.Time:HH:mm:ss}  {entry.Text}";
            LogBox.AppendText((LogBox.Text.Length == 0 ? string.Empty : Environment.NewLine) + line);

            if (LogBox.Text.Length > LogTrimThreshold)
            {
                LogBox.Text = LogBox.Text[^LogTrimKeep..];
            }

            LogBox.ScrollToEnd();
        }), DispatcherPriority.Background);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _settingsSaveTimer.Stop();
        AppLog.Entry -= OnLogEntry;

        if (ProxyEndpoint.TryCreate(HostBox.Text, PortBox.Text, out ProxyEndpoint endpoint))
        {
            AppSettings settings = _service.Settings;
            settings.ProxyHost = endpoint.Host;
            settings.ProxyPort = endpoint.Port;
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

    private async Task RunUiSmokeAsync()
    {
        await Task.Delay(800);

        for (int i = 0; i < 20 && _busy; i++)
        {
            await Task.Delay(250);
        }

        HostBox.Text = "127.0.0.1";
        PortBox.Text = "1";
        await Task.Delay(900);

        if (!File.Exists(AppPaths.SettingsFile) ||
            !File.ReadAllText(AppPaths.SettingsFile).Contains("\"ProxyPort\": 1", StringComparison.Ordinal))
        {
            AppLog.Write("UI smoke：代理地址自动保存失败", LogLevel.Error);
            Application.Current.Shutdown(4);
            return;
        }

        TestButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(2500);

        if (TestResultText.Text is "尚未测试" or "测试中…" or "")
        {
            AppLog.Write("UI smoke：测试按钮点击后没有结果", LogLevel.Error);
            Application.Current.Shutdown(6);
            return;
        }

        AppLog.Write(
            $"UI smoke：主窗口加载、地址自动保存与测试按钮均通过；窗口高度 {Height:F0}，内容高度 {ContentHost.ActualHeight:F0}",
            LogLevel.Success);
        Application.Current.Shutdown(0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
