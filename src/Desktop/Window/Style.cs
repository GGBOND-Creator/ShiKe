using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;
using System.Windows.Input;
namespace Shike
{
    internal static partial class StyleKit
    {
        public static readonly FontFamily TextFace = new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
        public static TextBlock LabelText(string text, double size = 14, string color = Ink, bool bold = false)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = BrushOf(color), FontFamily = TextFace, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }
        public static TextBlock DescriptionText(string text, double size = 13, string color = Dim)
        {
            var t = LabelText(text, size, color);
            t.TextWrapping = TextWrapping.Wrap;
            t.LineHeight = size * 1.65;
            t.TextTrimming = TextTrimming.None;
            return t;
        }
        public static FrameworkElement PlaceLine(Plan item, string color = Dim, string symbolColor = Accent)
        {
            if (string.IsNullOrWhiteSpace(item.Location))
                return null;
            return Split(Glyph(Symbol.Location, 14, symbolColor).Space(0, 0, 4),
                LabelText(item.Location, 12, color), false).Tool(item.Location).Space(0, 4);
        }

        public static string ItemDescription(Plan item)
        {
            string text = item.Title;
            if (!string.IsNullOrWhiteSpace(item.Location))
                text += "\n" + item.Location;
            if (!string.IsNullOrWhiteSpace(item.Note))
                text += "\n" + (item.Note.Length <= 180 ? item.Note : item.Note.Substring(0, 180) + "…");
            return text;
        }

        public static T Space<T>(this T e, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
        {
            e.Margin = new Thickness(left, top, right, bottom);
            return e;
        }
        public static T Middle<T>(this T e) where T : FrameworkElement
        {
            e.HorizontalAlignment = HorizontalAlignment.Center;
            return e;
        }
        public static T Tool<T>(this T e, string help) where T : FrameworkElement
        {
            e.ToolTip = help;
            ToolTipService.SetInitialShowDelay(e, 350);
            return e;
        }
        public static StackPanel Stack(params UIElement[] items)
        {
            var s = new StackPanel();
            foreach (var e in items)
                if (e != null)
                    s.Children.Add(e);
            return s;
        }
        public static StackPanel Row(params UIElement[] items)
        {
            var s = Stack(items);
            s.Orientation = Orientation.Horizontal;
            return s;
        }
        public static Grid Split(UIElement left, UIElement right, bool expandLeft = true)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = expandLeft ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = expandLeft ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            g.Children.Add(left);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);
            return g;
        }
        // 尺寸变化时只换行，不重建控件，保持输入、焦点和滚动位置。
        public static Grid ResponsivePair(FrameworkElement first, FrameworkElement second,
            double breakpoint, double gap = 10, bool fill = false, double ratio = .5)
        {
            var grid = new Grid();
            var column = new ColumnDefinition();
            var other = new ColumnDefinition();
            var row = new RowDefinition();
            var below = new RowDefinition();
            grid.ColumnDefinitions.Add(column);
            grid.ColumnDefinitions.Add(other);
            grid.RowDefinitions.Add(row);
            grid.RowDefinitions.Add(below);
            grid.Children.Add(first);
            grid.Children.Add(second);
            var star = new GridLength(1, GridUnitType.Star);
            var zero = new GridLength(0);
            void Arrange(bool stack)
            {
                column.Width = !stack && fill ? new GridLength(ratio, GridUnitType.Star) : star;
                other.Width = stack ? zero : fill ? new GridLength(1 - ratio, GridUnitType.Star) : GridLength.Auto;
                row.Height = fill ? star : GridLength.Auto;
                below.Height = !stack ? zero : fill ? star : GridLength.Auto;
                Grid.SetRow(second, stack ? 1 : 0);
                Grid.SetColumn(second, stack ? 0 : 1);
                second.Margin = stack ? new Thickness(0, gap, 0, 0) : new Thickness(gap, 0, 0, 0);
            }
            Arrange(true);
            grid.SizeChanged += (s, e) =>
            {
                if (e.WidthChanged)
                    Arrange(e.NewSize.Width < breakpoint);
            };
            return grid;
        }

        public static Grid Equal(params UIElement[] parts)
        {
            var g = new Grid();
            int i = 0;
            foreach (var e in parts)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(e, i++);
                g.Children.Add(e);
            }
            return g;
        }
        public static Border Card(UIElement child, string bg = "Transparent", double radius = 0, double pad = 0)
        {
            return new Border { Background = FillOf(bg), CornerRadius = new CornerRadius(radius), Padding = new Thickness(pad), Child = child };
        }
        public static Border Line() => new Border { Background = BrushOf(Soft), Height = 1 };
        public static Button ButtonFor(string name, UIElement child, Action action, string bg = "Transparent",
            double height = 36, double padding = 9, bool relief = true)
        {
            bool key = relief && (bg == Accent || bg == Inset || bg == Raised || bg == "White");
            string face = key && bg == Accent ? ButtonFace : key && bg == Inset ? KeyFace : bg;
            var b = new Button
            {
                Content = child,
                Height = height < 0 ? double.NaN : height,
                Cursor = Cursors.Hand,
                Background = FillOf(face),
                BorderBrush = BrushOf(bg == Accent ? ButtonEdge : KeyEdge),
                Padding = new Thickness(padding, 0, padding, 0),
                Template = (ControlTemplate)ControlStyles[key ? "RaisedButton" : "FlatButton"],
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            AutomationProperties.SetName(b, name);
            b.Click += (o, e) => action();
            return b;
        }
        public static Button ActionButton(string name, Symbol icon, Action action, bool main = false, double height = 37)
        {
            string fg = main ? "White" : Ink;
            return ButtonFor(name, Row(icon == Symbol.None ? null : Glyph(icon, 14, fg).Space(0, 0, 7), LabelText(name, 13, fg, true)), action, main ? Accent : Inset, height);
        }
        public static Button Small(string name, Symbol icon, Action action, string color = Dim, string bg = "Transparent")
        {
            var b = ButtonFor(name, Glyph(icon, 15, color), action, bg, 30, 0);
            b.Width = 30;
            return b.Tool(name);
        }
        public static TextBox Field(string text, int height = 38)
        {
            return new TextBox { Text = text, FontSize = 14, Foreground = BrushOf(Ink), Height = height, VerticalContentAlignment = VerticalAlignment.Center, FontFamily = TextFace, Padding = new Thickness(8, 4, 6, 4), BorderBrush = BrushOf(Outline), Background = BrushOf(Raised), BorderThickness = new Thickness(1), CaretBrush = BrushOf(Accent), SelectionBrush = BrushOf(TrackColor) };
        }
        public static ScrollViewer Scroll(UIElement e) => new ScrollViewer { Content = e, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false, PanningMode = PanningMode.VerticalOnly };
        public static Grid Mark(double size = 26)
        {
            var g = new Grid { Width = size, Height = size };
            var edge = Card(null, ButtonEdge, size * .32);
            g.Children.Add(edge);
            var key = Card(null, ButtonFace, size * .32);
            key.BorderThickness = new Thickness(1);
            key.BorderBrush = BrushOf(KeyLight);
            g.Children.Add(key.Space(0, 0, 0, 1));
            var path = new Path { Data = Geometry.Parse("M 3,9 L 8,14 L 17,3 M 3,3 L 5,5"), Stroke = Brushes.White, StrokeThickness = 2.1, Stretch = Stretch.Uniform, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(size * .2) };
            g.Children.Add(path);
            return g;
        }
    }
}
