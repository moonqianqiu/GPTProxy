using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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

        // 同一时刻只留一个主界面；--launch 走 service 里的启动锁，不占用这个互斥体，
        // 这样界面开着时双击桌面快捷方式仍然能拉起 ChatGPT。
        if (IsInteractiveMode(options) && !TryHoldInstanceLock())
        {
            AppLog.Write("已有一个 GPTProxy 在运行，本次启动直接退出", LogLevel.Warn);
            AppDialog.ShowInfo(null, "GPTProxy", "已经在运行，请从任务栏切换到已打开的窗口。", "确定");
            Shutdown(0);
            return;
        }

        Settings = AppSettings.Load();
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
            _ = RenderShotAsync(shotWindow, shotPath);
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

    /// <summary>调试用：把界面渲染成 PNG，便于在没有交互的环境里检查排版。</summary>
    private static async Task RenderShotAsync(MainWindow window, string path)
    {
        await Task.Delay(1500).ConfigureAwait(true);

        try
        {
            FrameworkElement root = (FrameworkElement)window.Content;
            root.UpdateLayout();

            DpiScale dpi = VisualTreeHelper.GetDpi(root);
            const double scale = 2.0;
            int width = (int)Math.Round(root.ActualWidth * dpi.DpiScaleX * scale);
            int height = (int)Math.Round(root.ActualHeight * dpi.DpiScaleY * scale);

            RenderTargetBitmap bitmap = new(
                Math.Max(width, 1),
                Math.Max(height, 1),
                96 * dpi.DpiScaleX * scale,
                96 * dpi.DpiScaleY * scale,
                PixelFormats.Pbgra32);
            bitmap.Render(root);

            PngBitmapEncoder encoder = new();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream stream = File.Create(path))
            {
                encoder.Save(stream);
            }

            DumpTextMetrics(root);

            AppLog.Write(
                $"界面截图已保存：{path}（{width}x{height}，DPI {dpi.DpiScaleX:0.##}，窗口 {window.ActualWidth:0}x{window.ActualHeight:0}）",
                LogLevel.Success);
            Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            AppLog.Write("界面截图失败：" + ex, LogLevel.Error);
            Current.Shutdown(4);
        }
    }

    /// <summary>诊断用：记录文本元素的实际高度与期望高度，判断是否被布局裁剪。</summary>
    private static void DumpTextMetrics(FrameworkElement root)
    {
        int index = 0;
        foreach (TextBlock block in EnumerateTextBlocks(root))
        {
            if (index++ >= 14)
            {
                break;
            }

            string text = block.Text.Length > 12 ? block.Text[..12] : block.Text;
            AppLog.Write(string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "TB#{0} '{1}' fs={2:0.#} actual={3:0.###} desired={4:0.###} mode={5} font={6}",
                index,
                text,
                block.FontSize,
                block.ActualHeight,
                block.DesiredSize.Height,
                TextOptions.GetTextFormattingMode(block),
                block.FontFamily.Source),
                LogLevel.Info);
        }
    }

    private static IEnumerable<TextBlock> EnumerateTextBlocks(DependencyObject node)
    {
        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(node, i);
            if (child is TextBlock block)
            {
                yield return block;
            }

            foreach (TextBlock nested in EnumerateTextBlocks(child))
            {
                yield return nested;
            }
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
