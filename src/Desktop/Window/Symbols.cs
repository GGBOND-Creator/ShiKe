using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Shike
{
    internal enum Symbol
    {
        None, Check, Add, Close, Down, Up, Left, Right, Back, Circle, Copy, Photo,
        SelectArea, Minimize, Settings, Location, Moon, Sun, Exit, Bell, Undo, Palette,
        Calendar, Restore, Stop, Pause, Play, Edit, Message, Send, Pin, Clock
    }

    internal static partial class StyleKit
    {
        // 统一使用 20 × 20 的矢量坐标，图标尺寸和笔画不依赖系统符号字体。
        private static readonly Dictionary<Symbol, string> Outlines = new Dictionary<Symbol, string>
        {
            [Symbol.Check] = "M3 10 L8 15 17 5",
            [Symbol.Add] = "M10 2.5V17.5 M2.5 10H17.5",
            [Symbol.Close] = "M4 4L16 16 M16 4L4 16",
            [Symbol.Down] = "M3 6.5L10 13.5 17 6.5",
            [Symbol.Up] = "M3 13.5L10 6.5 17 13.5",
            [Symbol.Left] = "M13 3.5L6.5 10 13 16.5",
            [Symbol.Right] = "M7 3.5L13.5 10 7 16.5",
            [Symbol.Back] = "M9 3.5L2.5 10 9 16.5 M3 10H18",
            [Symbol.Circle] = "M10 2A8 8 0 1 1 10 18A8 8 0 1 1 10 2Z",
            [Symbol.Copy] = "M6 7Q6 5 8 5H16Q18 5 18 7V16Q18 18 16 18H8Q6 18 6 16Z M13 2H4Q2 2 2 4V13 M9 9H15 M9 13H13",
            [Symbol.Photo] = "M2 5Q2 3 4 3H16Q18 3 18 5V15Q18 17 16 17H4Q2 17 2 15Z M2 14L7 9 11 13 14 10 18 14 M13 6.5A.7 .7 0 1 1 13 7.9A.7 .7 0 1 1 13 6.5",
            [Symbol.SelectArea] = "M2 7V2H7 M13 2H18V7 M18 13V18H13 M7 18H2V13 M6 10H14 M10 6V14",
            [Symbol.Minimize] = "M2 10H18",
            [Symbol.Settings] = "M8 1.8H12L12.6 4 14 4.8 16.3 4.3 18.4 7.7 16.6 9.4 16.6 10.6 18.4 12.3 16.3 15.7 14 15.2 12.6 16 12 18.2H8L7.4 16 6 15.2 3.7 15.7 1.6 12.3 3.4 10.6 3.4 9.4 1.6 7.7 3.7 4.3 6 4.8 7.4 4Z M10 7A3 3 0 1 1 10 13A3 3 0 1 1 10 7Z",
            [Symbol.Location] = "M10 18Q3 12 3 8A7 7 0 1 1 17 8Q17 12 10 18Z M10 6A2 2 0 1 1 10 10A2 2 0 1 1 10 6Z",
            [Symbol.Moon] = "M17.8 12A8 8 0 1 1 8 2.2A7.2 7.2 0 0 0 17.8 12Z",
            [Symbol.Sun] = "M10 6A4 4 0 1 1 10 14A4 4 0 1 1 10 6Z M10 1V3 M10 17V19 M1 10H3 M17 10H19 M3.6 3.6L5 5 M15 15L16.4 16.4 M16.4 3.6L15 5 M5 15L3.6 16.4",
            [Symbol.Exit] = "M9 2H4Q2 2 2 4V16Q2 18 4 18H9 M8 10H18 M14 6L18 10 14 14",
            [Symbol.Bell] = "M3 14Q5 12 5 8A5 5 0 0 1 15 8Q15 12 17 14Z M10 1V3 M8 17Q10 19.5 12 17",
            [Symbol.Undo] = "M7 2L2 7 7 12 M2 7H12A5.5 5.5 0 0 1 12 18H8",
            [Symbol.Palette] = "M11 18A8 8 0 1 1 18 9Q18 13 13 12Q10 12 11.5 15Q13 18 11 18Z M5.5 10H5.7 M8 6H8.2 M13 6.7H13.2",
            [Symbol.Calendar] = "M2 6Q2 4 4 4H16Q18 4 18 6V16Q18 18 16 18H4Q2 18 2 16Z M6 2V6 M14 2V6 M2 9H18 M6 13H7 M11 13H12",
            [Symbol.Restore] = "M7 2H18V13H15 M2 6H14V18H2Z",
            [Symbol.Stop] = "M4 4H16V16H4Z",
            [Symbol.Pause] = "M6 3V17 M14 3V17",
            [Symbol.Play] = "M5 3L17 10 5 17Z",
            [Symbol.Edit] = "M2 18L3 13 14 2Q15 1 16 2L18 4Q19 5 18 6L7 17Z M12 4L16 8",
            [Symbol.Message] = "M2 5Q2 3 4 3H16Q18 3 18 5V13Q18 15 16 15H9L4 18V15Q2 15 2 13Z M6 8H14 M6 11H11",
            [Symbol.Send] = "M2 8L18 2 12 18 9 11Z M9 11L18 2",
            [Symbol.Pin] = "M10 2L18 10 M11 3L6 7 3 7 13 17 13 14 17 9 M8 12L2 18",
            [Symbol.Clock] = "M10 2A8 8 0 1 1 10 18A8 8 0 1 1 10 2Z M10 5V10L13.5 12"
        };

        private static readonly Dictionary<Symbol, Geometry> Icons = new Dictionary<Symbol, Geometry>();

        public static FrameworkElement Glyph(Symbol symbol, double size = 15, string color = Dim)
        {
            if (!Icons.TryGetValue(symbol, out var shape))
            {
                shape = Geometry.Parse(Outlines[symbol]);
                shape.Freeze();
                Icons[symbol] = shape;
            }
            var path = new Path
            {
                Data = shape,
                Width = 20,
                Height = 20,
                Stroke = BrushOf(color),
                StrokeThickness = Math.Max(1.9, 24 / size),
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                SnapsToDevicePixels = false
            };
            return new Viewbox { Width = size, Height = size, Child = path, VerticalAlignment = VerticalAlignment.Center };
        }
    }
}
