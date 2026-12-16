using System.Windows;
using System.Windows.Threading;
using GPTProxy.App.Diagnostics;
using GPTProxy.Core;

namespace GPTProxy.App;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();

    public static ProxyManagerService Service { get; private set; } = null!;

    public static bool IsUiSmoke { get; private set; }

    /// <summary>一直持有到进程退出，靠系统在进程结束时释放；不能提前 Dispose。</summary>
    private Mutex? _instanceLock;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        CommandLineOptions options = CommandLineOptions.Parse(e.Args);
        IsUiSmoke = options.UiSmoke;

        // 先读设置并应用外观，保证“已在运行”的提示框也沿用用户选过的主题
        Settings = AppSettings.Load();
        ApplyTheme(Settings.ThemeMode);

        // 同一时刻只留一个主界面；--launch 走 service 里的启动锁，不占用这个互斥体，
        // 这样界面开着时双击桌面快捷方式仍然能拉起 ChatGPT。
        if (IsInteractiveMode(options) && !TryHoldInstanceLock())
        {
            AppLog.Write("已有一个 GPTProxy 在运行，本次启动直接退出", LogLevel.Warn);
            AppDialog.ShowInfo(null, "GPTProxy", "已经在运行，请从任务栏切换到已打开的窗口。", "确定");
            Shutdown(0);
            return;
        }

        Service = ProxyManagerService.Create(Settings);

        if (options.Test)
        {
            ProbeResult result = Service.TestAsync().GetAwaiter().GetResult();
            AppLog.Write(
                (result.TunnelEstablished ? "连通性通过：" : "连通性未通过：") + result.Detail,
                result.TunnelEstablished ? LogLevel.Success : LogLevel.Error);
            Shutdown(result.TunnelEstablished ? 0 : 2);
            return;
        }

        if (options.ShotPath is { } shotPath)
        {
            MainWindow shotWindow = new();
            MainWindow = shotWindow;
            shotWindow.WindowStartupLocation = WindowStartupLocation.Manual;
            shotWindow.Left = -20000;
            shotWindow.Top = 0;
            shotWindow.ShowInTaskbar = false;
            shotWindow.Show();
            _ = ShotRenderer.CaptureAsync(shotWindow, shotPath);
            return;
        }

        MainWindow window;

        if (options.Launch)
        {
            LaunchResult result = Service.Launch(restartUnproxied: true);
            if (result.Kind is LaunchResultKind.Launched or LaunchResultKind.AlreadyRunning)
            {
                Shutdown(0);
                return;
            }

            window = new MainWindow(result.Message);
        }
        else
        {
            window = new MainWindow();
        }

        MainWindow = window;
        window.Show();
    }

    /// <summary>把设置里的外观选项应用到内置 Fluent 主题。</summary>
    public static void ApplyTheme(string? mode)
    {
        ThemeMode themeMode = mode switch
        {
            AppSettings.ThemeLight => ThemeMode.Light,
            AppSettings.ThemeDark => ThemeMode.Dark,
            _ => ThemeMode.System
        };

        // .NET 10 里在代码中设置 ThemeMode 仍标记为实验性 API（WPF0001），
        // 官方支持在 App.xaml 里写属性，代码切换需要显式压掉该警告。
#pragma warning disable WPF0001
        Application.Current.ThemeMode = themeMode;
#pragma warning restore WPF0001
    }

    private static bool IsInteractiveMode(CommandLineOptions options) =>
        !options.Launch && !options.Test && !options.UiSmoke && options.ShotPath is null;

    private bool TryHoldInstanceLock()
    {
        try
        {
            var mutex = new Mutex(initiallyOwned: false, "GPTProxy.App.Instance");
            bool acquired;
            try
            {
                acquired = mutex.WaitOne(TimeSpan.Zero);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            if (!acquired)
            {
                mutex.Dispose();
                return false;
            }

            _instanceLock = mutex;
            return true;
        }
        catch
        {
            // 互斥体不可用时不能阻止程序启动
            return true;
        }
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Write("未处理异常：" + e.Exception, LogLevel.Error);

        if (IsUiSmoke)
        {
            e.Handled = true;
            Current.Shutdown(3);
            return;
        }

        try
        {
            AppDialog.ShowInfo(null, "出错了", "程序遇到未处理的异常：" + e.Exception.Message, "确定");
        }
        catch
        {
            // 极端情况下自绘对话框也起不来，退回系统提示，至少让用户看到原因
            MessageBox.Show(
                "程序遇到未处理的异常：" + Environment.NewLine + e.Exception.Message,
                "GPTProxy",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        e.Handled = true;
    }
}
