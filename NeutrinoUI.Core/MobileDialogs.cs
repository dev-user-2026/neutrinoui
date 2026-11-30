using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace NeutrinoUI;

public static class MobileDialogs
{
    public static Control BuildWindowFrame(string title, Control body, Action close, Func<bool>? canClose = null, Action<Action<bool>>? bindCloseEnabled = null)
    {
        var titleText = new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var closeBtn = new Button
        {
            Focusable = false, IsTabStop = false, Width = 46, Height = 46, Padding = new Thickness(0), Background = Brushes.Transparent, Foreground = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = new Viewbox { Width = 18, Height = 18, Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M20,11H7.83L13.42,5.41L12,4L4,12L12,20L13.41,18.59L7.83,13H20V11Z"), Fill = Brushes.White, Stretch = Stretch.Uniform } }
        };
        closeBtn.Click += (_, _) => { if (canClose == null || canClose()) close(); };
        bindCloseEnabled?.Invoke(en => { closeBtn.IsEnabled = en; closeBtn.Opacity = en ? 1.0 : 0.32; });

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Height = 46, Background = SolidColorBrush.Parse("#FF0F172A") };
        Grid.SetColumn(closeBtn, 0); Grid.SetColumn(titleText, 1);
        header.Children.Add(closeBtn); header.Children.Add(titleText);

        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header); dock.Children.Add(body);
        var card = new Border { BorderBrush = SolidColorBrush.Parse("#FF334155"), BorderThickness = new Thickness(1), Background = SolidColorBrush.Parse("#FF162036"), Child = dock };
        card.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; if (canClose == null || canClose()) close(); } };
        return card;
    }

    public static Control BuildChrome(string title, Control body, Action close, Func<bool>? canClose = null, Action<Action<bool>>? bindCloseEnabled = null)
    {
        var frame = BuildWindowFrame(title, body, close, canClose, bindCloseEnabled);
        if (frame is Border b) { b.CornerRadius = new CornerRadius(10); b.MaxWidth = 820; b.MaxHeight = 540; b.HorizontalAlignment = HorizontalAlignment.Center; b.VerticalAlignment = VerticalAlignment.Center; }
        return new Border { Background = SolidColorBrush.Parse("#CC070B14"), Padding = new Thickness(20), Child = frame };
    }
}