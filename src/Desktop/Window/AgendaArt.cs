using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Shike
{
    internal static partial class StyleKit
    {
        // 空列表沿用今日表盘与主题颜色，手绘图形按显示器的 DPI 绘制。
        public static FrameworkElement Art()
        {
            var canvas = new Canvas
            {
                Width = 184,
                Height = 114,
                IsHitTestVisible = false,
                UseLayoutRounding = false,
                SnapsToDevicePixels = false
            };
            void Place(FrameworkElement part, double x, double y)
            {
                Canvas.SetLeft(part, x);
                Canvas.SetTop(part, y);
                canvas.Children.Add(part);
            }

            var ground = new RadialGradientBrush(Color.FromArgb(84, 15, 41, 63), Colors.Transparent);
            Place(new Ellipse { Fill = ground, Width = 168, Height = 18 }, 9, 94);
            var paper = new Grid { Width = 90, Height = 86, RenderTransform = new RotateTransform(-9, 45, 43) };
            paper.Children.Add(Card(null, ButtonEdge, 13).Space(2, 5));
            paper.Children.Add(Card(null, ButtonFace, 13).Space(0, 0, 2, 5));
            for (int i = 2; i >= 0; i--)
            {
                var page = Card(null, Raised);
                page.Background = i == 0 ? Gradient("#FFFFFF", "#E4EEF4") : Gradient("#C3D0D9", "#F5F8FB");
                page.CornerRadius = new CornerRadius(0, 0, 11, 11);
                page.BorderBrush = BrushOf("#4993AABB");
                page.BorderThickness = new Thickness(1);
                paper.Children.Add(page.Space(i, 22, 2, 7 - i * 2));
            }
            foreach (double x in new[] { 17.0, 62.0 })
            {
                var loop = Card(null, "#73899B", 4);
                loop.Width = 9;
                loop.Height = 20;
                loop.HorizontalAlignment = HorizontalAlignment.Left;
                loop.VerticalAlignment = VerticalAlignment.Top;
                loop.Child = Card(null, "Transparent", 3).Space(1, 1, 1, 2);
                ((Border)loop.Child).Background = Gradient("#D1DCE8", "#FFFFFF");
                paper.Children.Add(loop.Space(x, -7));
            }
            for (int i = 0; i < 2; i++)
            {
                var line = Card(null, "#B1C8D8", 2);
                line.Width = i == 0 ? 38 : 29;
                line.Height = 4;
                var row = Row(Glyph(Symbol.Check, 16, Solid), line.Space(5));
                row.VerticalAlignment = VerticalAlignment.Top;
                paper.Children.Add(row.Space(12, 30 + 20 * i));
            }
            Place(paper, 36, 14);
            Place(new ScheduleDial(DateTime.Today.AddHours(10).AddMinutes(8), 71), 86, 38);
            const string star = "M8 0Q9 7 16 8Q9 9 8 16Q7 9 0 8Q7 7 8 0Z";
            Place(new Path { Data = Geometry.Parse(star), Fill = BrushOf("#FFB342") }, 8, 36);
            Place(new Path
            {
                Data = Geometry.Parse(star),
                Fill = BrushOf(Accent),
                RenderTransform = new ScaleTransform(.78, .78)
            }, 144, 11);
            return canvas;
        }
    }
}
