using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace NeutrinoUI;

public static class DialogChrome
{
    public static void Apply(Window win, string title, Control body, bool showClose = true, bool showBack = true)
    {
        win.Title = title;
        win.SystemDecorations = SystemDecorations.None;
        win.ShowInTaskbar = false;
        win.ExtendClientAreaToDecorationsHint = true;
        if (!double.IsNaN(win.Height) && win.Height > 0) win.Height += 46;
        else win.SizeToContent = SizeToContent.Height;

        win.Opened += (_, _) => win.Activate();
        win.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (showClose || showBack) win.Close();
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        var backBtn = new Button
        {
            Focusable = false, IsTabStop = false,
            Content = new Viewbox { Width = 18, Height = 18, Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M20,11H7.83L13.42,5.41L12,4L4,12L12,20L13.41,18.59L7.83,13H20V11Z"), Fill = Brushes.White, Stretch = Stretch.Uniform } },
            Width = 44, Height = 46, Padding = new Thickness(0), Background = Brushes.Transparent, Foreground = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
        };
        backBtn.Click += (_, _) => win.Close();

        var titleText = new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(showBack ? 8 : 14, 0, 8, 0) };

        var closeBtn = new Button
        {
            Focusable = false, IsTabStop = false,
            Content = new Viewbox { Width = 16, Height = 16, Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z"), Fill = Brushes.White, Stretch = Stretch.Uniform } },
            Width = 44, Height = 46, Padding = new Thickness(0), Background = Brushes.Transparent, Foreground = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
        };
        closeBtn.Click += (_, _) => win.Close();

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = 46, Background = SolidColorBrush.Parse("#FF0F172A") };
        header.PointerPressed += (_, e) => { if (e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) win.BeginMoveDrag(e); };
        Grid.SetColumn(backBtn, 0); Grid.SetColumn(titleText, 1); Grid.SetColumn(closeBtn, 2);
        if (showBack) header.Children.Add(backBtn);
        else if (showClose) header.Children.Add(closeBtn);
        header.Children.Add(titleText);

        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(body);
        win.Content = new Border { BorderBrush = SolidColorBrush.Parse("#FF334155"), BorderThickness = new Thickness(1), Background = SolidColorBrush.Parse("#FF162036"), Child = dock };
    }
}