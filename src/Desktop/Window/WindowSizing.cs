using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Shike
{
    sealed partial class Desk
    {
        // 拾刻的边框在阴影内侧。Windows 负责拖动、光标形状和最小尺寸，不缩放窗口内容。
        private const double PaperMargin = 12;
        private const int HitTestMessage = 0x0084;
        private const int EnterSizeMove = 0x0231;
        private const int ExitSizeMove = 0x0232;
        private enum ResizeHit
        {
            Left = 10, Right, Top, TopLeft, TopRight, Bottom, BottomLeft, BottomRight
        }

        private string sizeKey;
        private Size? sizeBeforeDrag;

        private void EnableEdgeResizing(Grid layers)
        {
            // 完全透明的像素会让鼠标穿透分层窗口。保留极低透明度以便从阴影处抓住边缘。
            layers.Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255));
            layers.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 0,9 L 9,0 M 5,9 L 9,5"),
                Stroke = StyleKit.BrushOf("#90B4AE"),
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 11,
                Height = 11,
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 19, 19)
            });
            SourceInitialized += (s, e) =>
            {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
                source.AddHook(ResizeMessages);
            };
        }

        private IntPtr ResizeMessages(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == HitTestMessage && WindowState == WindowState.Normal && IsEnabled)
            {
                // 屏幕坐标有符号，左边或上方的副屏可以为负值。转换到当前显示器的 WPF 单位。
                long packed = lParam.ToInt64();
                var pixel = new Point(unchecked((short)packed), unchecked((short)(packed >> 16)));
                var hit = ResizeBorder(PointFromScreen(pixel));
                if (hit.HasValue)
                {
                    handled = true;
                    return new IntPtr((int)hit.Value);
                }
            }
            else if (message == EnterSizeMove)
                sizeBeforeDrag = new Size(ActualWidth, ActualHeight);
            else if (message == ExitSizeMove && sizeBeforeDrag.HasValue)
            {
                var previous = sizeBeforeDrag.Value;
                sizeBeforeDrag = null;
                if (WindowState == WindowState.Normal &&
                    (Math.Abs(ActualWidth - previous.Width) > 0.5 || Math.Abs(ActualHeight - previous.Height) > 0.5))
                {
                    // 只在用户完成一次拉伸时写入，切换页面或显示 AI 回复时不会覆盖偏好。
                    Data.WindowSizes[sizeKey] = new SavedWindowSize { Width = ActualWidth, Height = ActualHeight };
                    Save();
                }
            }
            return IntPtr.Zero;
        }

        private ResizeHit? ResizeBorder(Point position)
        {
            const double edge = PaperMargin + 5, corner = PaperMargin + 18;
            double x = position.X, y = position.Y;
            if (x < 0 || y < 0 || x >= ActualWidth || y >= ActualHeight)
                return null;
            bool nearLeft = x < corner, nearRight = x >= ActualWidth - corner;
            if (y < corner && nearLeft)
                return ResizeHit.TopLeft;
            if (y < corner && nearRight)
                return ResizeHit.TopRight;
            if (y >= ActualHeight - corner && nearLeft)
                return ResizeHit.BottomLeft;
            if (y >= ActualHeight - corner && nearRight)
                return ResizeHit.BottomRight;
            if (x < edge)
                return ResizeHit.Left;
            if (x >= ActualWidth - edge)
                return ResizeHit.Right;
            if (y < edge)
                return ResizeHit.Top;
            if (y >= ActualHeight - edge)
                return ResizeHit.Bottom;
            return null;
        }


        // 所有普通页面共用同一个外框。仅初始化、主动收起/展开和恢复默认大小时设置尺寸。
        private void SizeForMode(bool compact, bool reset = false)
        {
            string key = compact ? "compact" : "home";
            if (key == sizeKey && !reset)
                return;

            sizeKey = key;
            var work = SystemParameters.WorkArea;
            var normal = compact ? new Size(324, 86) : new Size(388, 700);
            MinWidth = Math.Min(compact ? 230 : 352, work.Width - 8);
            MinHeight = Math.Min(compact ? 72 : 480, work.Height - 8);
            // 兼容 2.5 及更早版本，沿用用户最后一次设置的浮窗尺寸。
            if (Data.WindowSizes.TryGetValue(key, out var saved) && saved != null
                && saved.Width > 0 && saved.Height > 0)
                normal = new Size(saved.Width, saved.Height);

            Width = Math.Max(MinWidth, Math.Min(normal.Width, work.Width - 8));
            Height = Math.Max(MinHeight, Math.Min(normal.Height, work.Height - 8));
            if (Left >= work.Left && Left < work.Right && Left + Width > work.Right)
                Left = Math.Max(work.Left, work.Right - Width);
            if (Top >= work.Top && Top < work.Bottom && Top + Height > work.Bottom)
                Top = Math.Max(work.Top, work.Bottom - Height);
        }

        private void RestoreWindowSizes()
        {
            Data.WindowSizes.Clear();
            Data.ChatHeight = 0;
            SizeForMode(false, true);
            Home();
            Fit();
            Save();
        }
    }
}
