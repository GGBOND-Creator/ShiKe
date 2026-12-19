using System;
using System.Windows;
using System.Windows.Media;
using static Shike.StyleKit;

namespace Shike
{
    // 空闲时指针指向下一项的开始时刻。任务开始后，用一圈表示整段任务时长。
    internal sealed class ScheduleDial : FrameworkElement
    {
        private const double Center = 48;
        private static readonly Point Origin = new Point(Center, Center);
        private readonly DrawingGroup face = new DrawingGroup();
        private readonly bool active;
        private readonly Brush indicator;
        private readonly Pen sweep;
        private double progress;

        internal ScheduleDial(DateTime? nextStart, double size = 96)
        {
            Width = Height = size;
            SnapsToDevicePixels = false;
            IsHitTestVisible = false;
            active = !nextStart.HasValue;
            indicator = BrushOf(DialLight);
            sweep = Stroke(indicator, 5);
            using (var drawing = face.Open())
            {
                DrawFace(drawing, active);
                if (nextStart.HasValue)
                    DrawHands(drawing, nextStart.Value);
            }
            face.Freeze();
        }

        public double Progress
        {
            get => progress;
            set
            {
                double next = Math.Min(1, Math.Max(0, value));
                if (next == progress)
                    return;
                progress = next;
                InvalidateVisual();
            }
        }

        // 刻度、外圈、指针只构建一次。倒计时每秒只需更新弧线和端点。
        protected override void OnRender(DrawingContext context)
        {
            double scale = Math.Min(ActualWidth, ActualHeight) / (2 * Center);
            context.PushTransform(new ScaleTransform(scale, scale));
            context.DrawDrawing(face);
            if (active && progress > 0)
            {
                Point end = At(progress, 36);
                if (progress == 1)
                    context.DrawEllipse(null, sweep, Origin, 36, 36);
                else
                {
                    var arc = new StreamGeometry();
                    using (var path = arc.Open())
                    {
                        path.BeginFigure(At(0, 36), false, false);
                        path.ArcTo(end, new Size(36, 36), 0, progress > .5,
                            SweepDirection.Clockwise, true, true);
                    }
                    arc.Freeze();
                    context.DrawGeometry(null, sweep, arc);
                }
                context.DrawEllipse(Brushes.White, new Pen(indicator, 1.5), end, 3.2, 3.2);
            }
            context.Pop();
        }

        private static Point At(double turns, double radius)
        {
            double angle = turns * 2 * Math.PI;
            return new Point(Center + Math.Sin(angle) * radius, Center - Math.Cos(angle) * radius);
        }

        private static Pen Stroke(Brush brush, double thickness)
        {
            var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            return pen;
        }

        private static void DrawFace(DrawingContext dc, bool progressRing)
        {
            var rim = new LinearGradientBrush { StartPoint = new Point(.15, 0), EndPoint = new Point(.8, 1) };
            rim.GradientStops.Add(new GradientStop(Color.FromRgb(240, 254, 255), 0));
            rim.GradientStops.Add(new GradientStop(Color.FromRgb(144, 174, 185), .42));
            rim.GradientStops.Add(new GradientStop(Color.FromRgb(222, 241, 246), .76));
            rim.GradientStops.Add(new GradientStop(Color.FromRgb(111, 143, 163), 1));
            dc.DrawEllipse(BrushOf("#4A00122A"), null, new Point(48, 50), 46, 46);
            dc.DrawEllipse(rim, null, Origin, 45, 45);
            dc.DrawEllipse(BrushOf(DialBase), Stroke(BrushOf("#6505182B"), 1.4), Origin, 42, 42);
            var light = new LinearGradientBrush(Color.FromArgb(42, 255, 255, 255), Colors.Transparent, 75);
            dc.DrawEllipse(light, null, Origin, 41, 41);
            if (progressRing)
                dc.DrawEllipse(null, Stroke(BrushOf("#3AFFFFFF"), 5), Origin, 36, 36);
            double radius = progressRing ? 30 : 37;
            var major = Stroke(BrushOf("#E0FFFFFF"), 1.7);
            var minor = Stroke(BrushOf("#69FFFFFF"), .9);
            for (int i = 0; i < 60; i++)
            {
                bool hour = i % 5 == 0;
                dc.DrawLine(hour ? major : minor, At(i / 60.0, radius),
                    At(i / 60.0, radius - (hour ? 3.6 : 1.4)));
            }
        }

        private static void DrawHands(DrawingContext dc, DateTime start)
        {
            dc.DrawLine(Stroke(Brushes.White, 4.5), Origin, At(start.TimeOfDay.TotalHours / 12, 20));
            dc.DrawLine(Stroke(BrushOf(DialHand), 2.8), Origin, At(start.Minute / 60.0, 29));
            dc.DrawEllipse(BrushOf(DialBase), Stroke(Brushes.White, 2), Origin, 3.6, 3.6);
        }
    }
}
