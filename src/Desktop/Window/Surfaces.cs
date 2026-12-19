using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Shike
{
    internal static partial class StyleKit
    {
        internal static readonly ResourceDictionary ControlStyles = LoadControlStyles();

        private static ResourceDictionary LoadControlStyles()
        {
            using (var stream = typeof(Desk).Assembly.GetManifestResourceStream("Shike.Controls"))
                return (ResourceDictionary)XamlReader.Load(stream);
        }

        public static void AlignToDisplay(Window window)
        {
            window.UseLayoutRounding = true;
            window.SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(window, TextFormattingMode.Ideal);
            TextOptions.SetTextHintingMode(window, TextHintingMode.Fixed);
        }

        // 分层窗口只在有实色底的内容区使用系统文字抗锯齿。半透明时避免彩边。
        public static void SetTextQuality(UIElement area, bool opaque)
        {
            RenderOptions.SetClearTypeHint(area, opaque ? ClearTypeHint.Enabled : ClearTypeHint.Auto);
            if (opaque)
                area.ClearValue(TextOptions.TextRenderingModeProperty);
            else
                TextOptions.SetTextRenderingMode(area, TextRenderingMode.Grayscale);
        }

        // 阴影只作用于没有内容的底板。避免文字、计时盘跟着阴影栅格化。
        public static Grid Lift(Border face, bool prominent = false)
        {
            var shadow = new Border
            {
                CornerRadius = face.CornerRadius,
                Background = face.Background,
                IsHitTestVisible = false,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(8, 30, 50),
                    Opacity = prominent ? .27 : .15,
                    Direction = 270,
                    BlurRadius = prominent ? 10 : 5,
                    ShadowDepth = prominent ? 4 : 2
                }
            };
            var layer = new Grid();
            layer.Children.Add(shadow);
            layer.Children.Add(face);
            return layer;
        }

        public static Border Well(UIElement child, double radius, double padding)
        {
            var border = Card(child, Recess, radius, padding);
            border.BorderThickness = new Thickness(1);
            border.BorderBrush = BrushOf(Soft);
            return border;
        }
    }
}
