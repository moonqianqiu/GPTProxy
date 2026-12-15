using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GPTProxy.Core;

namespace GPTProxy.App.Diagnostics;

/// <summary>
/// `--shot=&lt;路径&gt;` 用到的一次性诊断：把界面渲染成 PNG，并把文本元素的实测高度写进日志，
/// 方便在没有交互的环境里核排版。只在调试时走，不参与正常启动流程。
/// </summary>
internal static class ShotRenderer
{
    private const double OutputScale = 2.0;

    private const int TextMetricLimit = 14;

    public static async Task CaptureAsync(Window window, string path)
    {
        await Task.Delay(1500);

        try
        {
            FrameworkElement root = (FrameworkElement)window.Content;
            root.UpdateLayout();

            DpiScale dpi = VisualTreeHelper.GetDpi(root);
            int width = (int)Math.Round(root.ActualWidth * dpi.DpiScaleX * OutputScale);
            int height = (int)Math.Round(root.ActualHeight * dpi.DpiScaleY * OutputScale);

            RenderTargetBitmap bitmap = new(
                Math.Max(width, 1),
                Math.Max(height, 1),
                96 * dpi.DpiScaleX * OutputScale,
                96 * dpi.DpiScaleY * OutputScale,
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
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            AppLog.Write("界面截图失败：" + ex, LogLevel.Error);
            Application.Current.Shutdown(4);
        }
    }

    /// <summary>记录文本元素的实际高度与期望高度，判断是否被布局裁剪。</summary>
    private static void DumpTextMetrics(FrameworkElement root)
    {
        int index = 0;
        foreach (TextBlock block in EnumerateTextBlocks(root))
        {
            if (index++ >= TextMetricLimit)
            {
                break;
            }

            string text = block.Text.Length > 12 ? block.Text[..12] : block.Text;
            AppLog.Write(string.Format(
                CultureInfo.InvariantCulture,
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
}