using System.Windows;
using System.Windows.Threading;
using ChatGptProxy.Core;

namespace ChatGptProxy.App;

public partial class App : Application
{
    public static AppSettings Settings { get; private set; } = new();

    public static ProxyManagerService Service { get; private set; } = null!;

    public static bool IsUiSmoke { get; private set; }

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Settings = AppSettings.Load();
        Service = ProxyManagerService.Create(Settings);

        CommandLineOptions options = CommandLineOptions.Parse(e.Args);
        IsUiSmoke = options.UiSmoke;

        if (options.Test)
        {
            ProbeResult result = Service.TestAsync().GetAwaiter().GetResult();
            AppLog.Write(
                (result.TunnelEstablished ? "连通性通过：" : "连通性未通过：") + result.Detail,
                result.TunnelEstablished ? LogLevel.Success : LogLevel.Error);
            Shutdown(result.TunnelEstablished ? 0 : 2);
            return;
        }

        MainWindow window;

        if (options.Launch)
        {
            LaunchResult result = Service.Launch(restartUnproxied: true, createShortcut: false);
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

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Write("未处理异常：" + e.Exception, LogLevel.Error);

        if (IsUiSmoke)
        {
            e.Handled = true;
            Current.Shutdown(3);
            return;
        }

        MessageBox.Show(
            "程序遇到未处理的异常：" + Environment.NewLine + e.Exception.Message,
            "ChatGPT 代理助手",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
