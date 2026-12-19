using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Shike;

// 只操作视觉树，不存储日程。所有页面共用同一字号、间距、配色和键盘焦点样式。
internal abstract class PlannerSurface : Window
{
    protected static readonly string[] Themes = ["松绿", "靛蓝", "鸢紫"];
    protected static readonly string[] Ranges = ["未来一周", "未来一个月", "年历剩余时间"];
    protected static readonly string[] Days = ["一", "二", "三", "四", "五", "六", "日"];
    protected static readonly FontFamily Typeface = new("Noto Sans CJK SC, WenQuanYi Micro Hei, Microsoft YaHei, sans-serif");
    protected IBrush Ink, Muted, Paper, Raised, Inset, Edge, Accent, Strong, Soft, Warning, FocusFill, Glow;

    protected static IBrush Paint(string color) => Brush.Parse(color);
    protected static LinearGradientBrush Gradient(string from, string to, bool diagonal = false) => new()
    {
        StartPoint = RelativePoint.TopLeft,
        EndPoint = diagonal ? RelativePoint.BottomRight : new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = [new GradientStop(Color.Parse(from), 0), new GradientStop(Color.Parse(to), 1)]
    };

    protected void Palette(Journal book)
    {
        bool dark = book.DarkMode;
        int i = Math.Clamp(book.ThemeIndex, 0, Themes.Length - 1);
        string[] colors = ["#047864", "#3259BF", "#7544AD"];
        string[] lights = ["#82F2CA", "#B8D5FF", "#E9C8FF"];
        string[] ends = ["#003C36", "#152C59", "#362053"];
        Ink = Paint(dark ? "#F1F7FF" : "#122A37");
        Muted = Paint(dark ? "#B1C6D8" : "#506777");
        Paper = Gradient(dark ? "#203343" : "#FCFEFF", dark ? "#101E2B" : "#EEF4F8");
        Raised = Paint(dark ? "#293F51" : "#FFFFFF");
        Edge = Paint(dark ? "#415C70" : "#CEDDE7");
        Inset = Paint(dark ? "#11202F" : "#E1EAF1");
        Strong = Paint(colors[i]);
        Accent = dark ? Paint(lights[i]) : Strong;
        Soft = Paint((dark ? new[] { "#163F3D", "#223D66", "#422B60" } : new[] { "#E0F4ED", "#E8F0FF", "#F3EBFF" })[i]);
        Glow = Paint(lights[i]);
        Warning = Paint(dark ? "#FFC492" : "#9C4906");
        FocusFill = Gradient(colors[i], ends[i], true);
        RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Background = Paper;
        FontFamily = Typeface;
        Foreground = Ink;
        Topmost = book.Pin;
        Opacity = Math.Clamp(book.OpacityPercent, 75, 100) / 100d;
    }

    protected TextBlock Text(string label, double size = 14, IBrush color = null, bool bold = false, bool wrap = false) => new()
    {
        Text = label, FontSize = size, Foreground = color ?? Ink,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    protected static StackPanel Stack(double space, params Control[] elements)
    {
        var panel = new StackPanel { Spacing = space };
        foreach (var child in elements)
            if (child != null)
                panel.Children.Add(child);
        return panel;
    }

    protected static StackPanel Row(double gap, params Control[] elements)
    {
        var result = Stack(gap, elements);
        result.Orientation = Orientation.Horizontal;
        result.VerticalAlignment = VerticalAlignment.Center;
        return result;
    }

    protected static Grid Across(string columns, params Control[] elements)
    {
        var panel = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 7 };
        for (int i = 0; i < elements.Length; i++)
        {
            Grid.SetColumn(elements[i], i);
            panel.Children.Add(elements[i]);
        }
        return panel;
    }

    protected static Grid Equal(params Control[] children) =>
        Across(string.Join(",", children.Select(_ => "*")), children);

    protected static Grid Vertical(string rows, params Control[] elements)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions(rows) };
        for (int i = 0; i < elements.Length; i++)
        {
            Grid.SetRow(elements[i], i);
            grid.Children.Add(elements[i]);
        }
        return grid;
    }

    protected static ScrollViewer Scroll(Control body) => new()
    {
        Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 4)
    };

    // 单独画底部投影，避免某些缩放比例下原生 BoxShadow 改变子控件的绘制坐标。
    private sealed class Card : Decorator
    {
        private static readonly IBrush Shadow = Paint("#0B002437");

        public override void Render(DrawingContext context)
        {
            var border = (Border)Child;
            for (int i = 1; i <= 6; i++)
            {
                double spread = i * .45;
                var rect = new Rect(-spread, 1 + i * .5, Bounds.Width + spread * 2, Bounds.Height + spread);
                double radius = border.CornerRadius.TopLeft + spread;
                context.DrawRectangle(Shadow, null, rect, radius, radius);
            }
            base.Render(context);
        }
    }

    protected Control Plate(Control child, IBrush fill = null, double padding = 12, double radius = 12, bool lift = false)
    {
        var border = new Border
        {
            Child = child, Padding = new Thickness(padding), CornerRadius = new CornerRadius(radius),
            Background = fill ?? Raised, BorderBrush = fill == null ? Edge : Brushes.Transparent,
            BorderThickness = new Thickness(1)
        };
        return lift ? new Card { Child = border } : border;
    }

    protected Button KeyButton(string label, Action run, bool main = false, bool plain = false, string help = null)
    {
        var button = new Button
        {
            Content = label, MinHeight = 32, FontSize = 13, FontWeight = FontWeight.SemiBold,
            Foreground = main ? Brushes.White : plain ? Accent : Ink,
            Background = main ? Strong : plain ? Brushes.Transparent : Raised,
            BorderBrush = plain ? Brushes.Transparent : main ? Paint("#38001824") : Edge,
            BorderThickness = new Thickness(1, 1, 1, plain ? 1 : 2),
            CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        AutomationProperties.SetName(button, help ?? label);
        if (help != null)
            ToolTip.SetTip(button, help);
        button.Resources["ButtonBackgroundPointerOver"] = main ? FocusFill : Soft;
        button.Resources["ButtonForegroundPointerOver"] = main ? Brushes.White : Accent;
        button.Resources["ButtonBackgroundPressed"] = Inset;
        button.Resources["ButtonForegroundPressed"] = Ink;
        button.Resources["ButtonBackgroundDisabled"] = Brushes.Transparent;
        button.Resources["ButtonForegroundDisabled"] = Muted;
        button.Click += (_, _) => run();
        return button;
    }

    protected TextBox Field(string initial, string hint, int lines = 1)
    {
        var box = new TextBox
        {
            Text = initial ?? "", Watermark = hint, FontSize = 14, MinHeight = lines == 1 ? 36 : 24 * lines + 12,
            BorderBrush = Edge, CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 6),
            TextWrapping = lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
            AcceptsReturn = lines > 1, Background = Raised, Foreground = Ink
        };
        AutomationProperties.SetName(box, hint);
        return box;
    }

    protected ComboBox Choice(IEnumerable<string> labels, int selected) => new()
    {
        ItemsSource = labels.ToArray(), SelectedIndex = selected, FontSize = 13,
        HorizontalAlignment = HorizontalAlignment.Stretch, MinHeight = 34,
        Background = Raised, Foreground = Ink, BorderBrush = Edge, CornerRadius = new CornerRadius(8)
    };

    protected StackPanel Labeled(string title, Control input) => Stack(4, Text(title, 12, Muted, true), input);

    protected static Control Symbol(string data, IBrush color, int size = 16) => new Viewbox
    {
        Width = size, Height = size,
        Child = new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse(data), Stroke = color, StrokeThickness = 1.85, StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round, Width = 20, Height = 20, Stretch = Stretch.None
        }
    };
}
