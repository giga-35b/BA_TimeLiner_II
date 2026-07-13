using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace BATL2.Desktop.Views;

public static class ConfirmationDialog
{
    public static Task ShowInfoAsync(
        Window owner,
        string title,
        string message,
        string confirmText = "知道了")
    {
        var dialog = new Window
        {
            Title = title,
            Width = 460,
            MinHeight = 170,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        var confirm = new Button
        {
            Content = confirmText,
            MinWidth = 92
        };
        confirm.Click += (_, _) => dialog.Close();

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(22),
            Spacing = 18,
            Children =
            {
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 15
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { confirm }
                }
            }
        };

        return dialog.ShowDialog(owner);
    }

    public static Task<bool> ShowAsync(
        Window owner,
        string title,
        string message,
        string confirmText = "继续")
    {
        var dialog = new Window
        {
            Title = title,
            Width = 430,
            MinHeight = 180,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        var confirm = new Button
        {
            Content = confirmText,
            MinWidth = 84,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.Parse("#B23A3A"))
        };
        var cancel = new Button { Content = "取消", MinWidth = 84 };
        confirm.Click += (_, _) => dialog.Close(true);
        cancel.Click += (_, _) => dialog.Close(false);

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(22),
            Spacing = 18,
            Children =
            {
                new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 15
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 10,
                    Children = { cancel, confirm }
                }
            }
        };

        return dialog.ShowDialog<bool>(owner);
    }
}
