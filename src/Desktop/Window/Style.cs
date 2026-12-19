using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Markup;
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
        public static FrameworkElement PlaceLine(Plan item)
        {
            if (string.IsNullOrWhiteSpace(item.Location))
                return null;
            return Split(Glyph("\uE707", 12, Accent).Space(0, 0, 5),
                LabelText(item.Location, 12, Dim), false).Tool(item.Location).Space(0, 4);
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

        public static TextBlock Glyph(string code, double size = 15, string color = Dim)
        {
            var t = LabelText(code, size, color);
            t.FontFamily = new FontFamily("Segoe MDL2 Assets");
            return t;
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
        static ControlTemplate button = (ControlTemplate)XamlReader.Parse(@"
  <ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
   <Grid>
   <Border x:Name='panel' Background='{TemplateBinding Background}' CornerRadius='9' Padding='{TemplateBinding Padding}' BorderThickness='1' BorderBrush='Transparent'>
    <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/>
   </Border>
   <Border x:Name='shade' Background='Transparent' CornerRadius='9' IsHitTestVisible='False'/>
   </Grid>
   <ControlTemplate.Triggers>
    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='shade' Property='Background' Value='{DynamicResource Accent}'/><Setter TargetName='shade' Property='Opacity' Value='.09'/></Trigger>
    <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='panel' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
    <Trigger Property='IsPressed' Value='True'><Setter TargetName='shade' Property='Opacity' Value='.17'/></Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
   </ControlTemplate.Triggers>
  </ControlTemplate>");
        public static Button ButtonFor(string name, UIElement child, Action action, string bg = "Transparent", double height = 36, double padding = 9)
        {
            var b = new Button { Content = child, Height = height < 0 ? double.NaN : height, Cursor = Cursors.Hand, Background = FillOf(bg), Padding = new Thickness(padding, 0, padding, 0), Template = button, HorizontalContentAlignment = HorizontalAlignment.Center };
            if (height < 0)
                b.Height = double.NaN;
            AutomationProperties.SetName(b, name);
            b.Click += (o, e) => action();
            return b;
        }
        public static Button ActionButton(string name, string icon, Action action, bool main = false, double height = 37)
        {
            string fg = main ? "White" : Ink;
            return ButtonFor(name, Row(string.IsNullOrEmpty(icon) ? null : Glyph(icon, 14, fg).Space(0, 0, 7), LabelText(name, 13, fg, true)), action, main ? Accent : Inset, height);
        }
        public static Button Small(string name, string icon, Action action, string color = Dim, string bg = "Transparent")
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
            var edge = new Border { Background = FillOf(Accent), CornerRadius = new CornerRadius(size * .32) };
            g.Children.Add(edge);
            var path = new Path { Data = Geometry.Parse("M 3,9 L 8,14 L 17,3 M 3,3 L 5,5"), Stroke = Brushes.White, StrokeThickness = 2.1, Stretch = Stretch.Uniform, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(size * .2) };
            g.Children.Add(path);
            return g;
        }
        public static FrameworkElement Art()
        {
            return (FrameworkElement)XamlReader.Parse(@"
<Viewbox xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='192' Height='111'>
 <Canvas Width='226' Height='127'>
  <Ellipse Canvas.Left='42' Canvas.Top='104' Width='144' Height='12' Fill='#E3EFEB'/>
  <Path Stroke='#A8CEC6' StrokeThickness='2' StrokeDashArray='2,3' Data='M14,81 Q31,48 55,72 C78,100 36,102 49,69 C64,28 123,34 164,42 C208,52 198,102 216,90'/>
  <Path Fill='#F2A343' Data='M38,29 L41,38 50,41 41,44 38,53 35,44 26,41 35,38Z'/>
  <Path Fill='#4DB39F' Data='M196,22 L198,28 204,30 198,32 196,38 194,32 188,30 194,28Z'/>
  <Canvas Canvas.Left='60' Canvas.Top='15'><Canvas.RenderTransform><RotateTransform Angle='-10' CenterX='42' CenterY='45'/></Canvas.RenderTransform>
   <Rectangle Width='82' Height='91' RadiusX='13' RadiusY='13' Canvas.Left='4' Canvas.Top='4' Fill='#055F56'/>
   <Rectangle Width='83' Height='92' RadiusX='13' RadiusY='13' Fill='#B5E8D9' Stroke='#116A5C' StrokeThickness='2'/>
   <Rectangle Width='81' Height='70' RadiusX='11' RadiusY='11' Canvas.Left='1' Canvas.Top='21' Fill='#FAFFFC'/>
   <Path Stroke='#116A5C' StrokeThickness='2' Data='M0,23 H83'/>
   <Path Stroke='#15594F' StrokeThickness='6' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Data='M20,-4 V9 M62,-4 V9'/>
   <Path Stroke='#10836E' StrokeThickness='3.5' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Data='M13,42 L17,46 L25,36 M13,62 L17,66 L25,56'/>
   <Path Stroke='#98BFB8' StrokeThickness='4' StrokeStartLineCap='Round' StrokeEndLineCap='Round' Data='M34,42 H64 M34,62 H58'/>
  </Canvas>
  <Ellipse Canvas.Left='123' Canvas.Top='54' Width='60' Height='60' Fill='#DB8127'/>
  <Ellipse Canvas.Left='121' Canvas.Top='51' Width='59' Height='59' Fill='#FFCA6A' Stroke='#B76614' StrokeThickness='2'/>
  <Ellipse Canvas.Left='127' Canvas.Top='57' Width='47' Height='47' Fill='#FFFCF1'/>
  <Path Stroke='#244448' StrokeThickness='3.5' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Data='M150.5,65 V80.5 L162,86'/>
  <Ellipse Canvas.Left='147' Canvas.Top='77' Width='7' Height='7' Fill='#C1701F'/>
 </Canvas>
</Viewbox>");
        }
    }
}
