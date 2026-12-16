using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GPTProxy.App;

/// <summary>帮助/提示对话框里的一段内容：Heading 为空时就是普通正文。</summary>
public sealed record DialogSection(string? Heading, string Body);

/// <summary>
/// 与主界面同一套样式的模态对话框，替代系统 MessageBox
/// （系统对话框用的是另一套字体、配色和直角按钮，和界面拼在一起很割裂）。
/// </summary>
public partial class AppDialog : Window
{
    private AppDialog(string title, IReadOnlyList<DialogSection> sections, string confirmText, string? cancelText)
    {
        InitializeComponent();

        // 窗口标题同步成对话框标题：任务栏/读屏和 Alt+Tab 都会念这个名字
        Title = title;
        TitleText.Text = title;
        ConfirmButton.Content = confirmText;

        if (cancelText is not null)
        {
            CancelButton.Content = cancelText;
            CancelButton.Visibility = Visibility.Visible;
        }

        foreach (DialogSection section in sections)
        {
            if (!string.IsNullOrWhiteSpace(section.Heading))
            {
                var heading = new TextBlock
                {
                    Text = section.Heading,
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, SectionHost.Children.Count == 0 ? 0 : 16, 0, 6)
                };
                heading.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
                SectionHost.Children.Add(heading);
            }

            var body = new TextBlock
            {
                Text = section.Body,
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight
            };
            body.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            SectionHost.Children.Add(body);
        }

        Loaded += (_, _) =>
        {
            // 内容过高时收窄滚动区，窗口本身不超过屏幕可读高度
            if (BodyScroll.ActualHeight > 470)
            {
                BodyScroll.Height = 470;
            }
        };
    }

    public bool Confirmed { get; private set; }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Confirmed = false;
            Close();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            Confirmed = true;
            Close();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private static bool Show(
        Window? owner,
        string title,
        IReadOnlyList<DialogSection> sections,
        string confirmText,
        string? cancelText)
    {
        var dialog = new AppDialog(title, sections, confirmText, cancelText);

        if (owner is not null && owner.IsVisible)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        dialog.ShowDialog();
        return dialog.Confirmed;
    }

    /// <summary>只有一个“知道了”按钮的提示框。</summary>
    public static void ShowInfo(Window? owner, string title, string body, string confirmText = "知道了")
    {
        Show(owner, title, new[] { new DialogSection(null, body) }, confirmText, null);
    }

    /// <summary>多段的说明框（帮助页），每段可带小标题。</summary>
    public static void ShowSections(Window? owner, string title, IReadOnlyList<DialogSection> sections, string confirmText = "知道了")
    {
        Show(owner, title, sections, confirmText, null);
    }

    /// <summary>确认框，返回是否点了确认。</summary>
    public static bool Confirm(
        Window? owner,
        string title,
        string body,
        string confirmText = "确定",
        string cancelText = "取消")
    {
        return Show(owner, title, new[] { new DialogSection(null, body) }, confirmText, cancelText);
    }
}