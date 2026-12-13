using ChatGptProxy.Core;
using Microsoft.UI.Xaml;

namespace ChatGptProxy.App;

public partial class App : Application
{
    private Window? _window;

    public static AppSettings Settings { get; private set; } = new();

    public static ProxyManagerService Service { get; private set; } = null!;

    public static bool IsUiSmoke { get; private set; }

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Settings = AppSettings.Load();
        Service = ProxyManagerService.Create(Settings);

        CommandLineOptions options = CommandLineOptions.Parse(Environment.GetCommandLineArgs().Skip(1));
        IsUiSmoke = options.UiSmoke;

        if (options.Test)
        {
            ProbeResult result = Service.TestAsync().GetAwaiter().GetResult();
            AppLog.Write(
                (result.TunnelEstablished ? "连通性通过：" : "连通性未通过：") + result.Detail,
                result.TunnelEstablished ? LogLevel.Success : LogLevel.Error);
            Environment.Exit(result.TunnelEstablished ? 0 : 2);
            return;
        }

        if (options.Launch)
        {
            LaunchResult result = Service.Launch(restartUnproxied: true, createShortcut: false);
            if (result.Kind is LaunchResultKind.Launched or LaunchResultKind.AlreadyRunning)
            {
                Environment.Exit(0);
                return;
            }

            _window = new MainWindow(result.Message);
        }
        else
        {
            _window = new MainWindow();
        }

        _window.Activate();
    }

    private static void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        AppLog.Write("未处理异常：" + e.Exception, LogLevel.Error);

        if (IsUiSmoke)
        {
            Environment.Exit(3);
        }

        e.Handled = true;
    }
}
