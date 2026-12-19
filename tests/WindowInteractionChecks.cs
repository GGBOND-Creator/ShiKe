using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace Shike
{
    static partial class Check
    {
        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendWindowMessage(IntPtr hwnd, uint message, IntPtr wparam, IntPtr lparam);

        [DllImport("user32.dll", EntryPoint = "SetWindowPos")]
        private static extern bool ResizeTestWindow(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int WindowStyleBits(IntPtr hwnd, int index);

        private static void WindowInteractionChecks()
        {
            var file = Path.Combine(Path.GetTempPath(), "shike-size-" + Guid.NewGuid().ToString("N") + ".bin");
            var journal = new Journal { Pin = false, Sound = false, ShowAssistant = true };
            var window = new Desk(journal, () => Vault.Save(file, journal));
            window.Show();
            try
            {
                CheckResizeHandles(window);
                DragDivider(window, -35);
                double height = NamedPane(window, "对话区").ActualHeight;
                CheckEditableDetails(window);
                var saved = Vault.Load(file);
                Must(saved.Items.Single().Location == "南楼 302" && saved.Items.Single().Note.Contains("讲义"), "editable fields survive reload");
                var restored = new Desk(saved, () => { });
                restored.Show();
                try
                {
                    Must(Math.Abs(restored.Width - 790) < 2, "last outer width restored on launch");
                    Must(saved.ChatHeight > 180 && Math.Abs(NamedPane(restored, "对话区").ActualHeight - height) < 2,
                        "encrypted split height restored on launch");
                    Click(restored, "日历");
                    Must(Math.Abs(restored.Width - 790) < 2, "calendar shares the outer size");
                    Click(restored, "返回");
                    Click(restored, "提醒设置");
                    Click(restored, "恢复默认窗口大小");
                    Must(restored.Width == 388 && saved.ChatHeight == 0, "restore both outer size and split");
                }
                finally { restored.Close(); }
            }
            finally
            {
                window.Close();
                foreach (var path in new[] { file, file + ".old", file + ".tmp" })
                    if (File.Exists(path))
                        File.Delete(path);
            }
        }

        private static void CheckResizeHandles(Desk win)
        {
            var hwnd = new WindowInteropHelper(win).Handle;
            int Hit(double x, double y)
            {
                var screen = win.PointToScreen(new Point(x, y));
                int packed = ((int)screen.X & 65535) | ((int)screen.Y << 16);
                return SendWindowMessage(hwnd, 0x0084, IntPtr.Zero, new IntPtr(packed)).ToInt32();
            }
            void Resize(double width, double height)
            {
                SendWindowMessage(hwnd, 0x0231, IntPtr.Zero, IntPtr.Zero);
                var scale = System.Windows.Media.VisualTreeHelper.GetDpi(win);
                // 直接调整测试窗口的原生像素尺寸。保持 Z 顺序、位置、键盘焦点和鼠标位置不变。
                Must(ResizeTestWindow(hwnd, IntPtr.Zero, 0, 0, (int)Math.Round(width * scale.DpiScaleX),
                    (int)Math.Round(height * scale.DpiScaleY), 0x0016), "resize native window");
                win.UpdateLayout();
                SendWindowMessage(hwnd, 0x0232, IntPtr.Zero, IntPtr.Zero);
            }
            double x = win.ActualWidth, y = win.ActualHeight;
            Must(win.ResizeMode == ResizeMode.CanResize, "window can be resized");
            Must((WindowStyleBits(hwnd, -16) & 0x40000) != 0, "Windows sizing frame enabled");
            Must(Hit(13, y / 2) == 10 && Hit(x - 13, y / 2) == 11 && Hit(x / 2, 13) == 12 && Hit(x / 2, y - 13) == 15,
                "Windows detects all four visible borders");
            Must(Hit(14, 14) == 13 && Hit(x - 14, 14) == 14 && Hit(14, y - 14) == 16 && Hit(x - 14, y - 14) == 17,
                "Windows detects all four corners");
            Must(Hit(x / 2, y / 2) == 1 && Hit(x - 30, 39) == 1, "content and controls remain clickable");
            var input = NamedField(win, "日程对话");
            input.Text = "保留这份草稿";
            Resize(win.MinWidth, win.MinHeight);
            Shot(win, "minimum-home");
            Resize(468, 562);
            Click(win, "日历");
            Must(Math.Abs(win.Width - 468) < 2 && Math.Abs(win.Height - 562) < 2, "calendar accepts small desktop size");
            Click(win, "年视图");
            Resize(win.MinWidth, win.MinHeight);
            Shot(win, "minimum-year");
            Resize(790, 602);
            var grid = Elements(win).OfType<UniformGrid>().Single(g => g.Children.Count == 12);
            Must(grid.Columns == 3 && grid.Rows == 4, "year calendar reflows while resizing");
            Shot(win, "narrow-year");
            Resize(1090, 680);
            Must(grid.Columns == 4 && grid.Rows == 3, "year expands without page reload");
            Resize(790, 602);
            Click(win, "月视图");
            Must(Math.Abs(win.Width - 790) < 2 && Math.Abs(win.Height - 602) < 2, "calendar size remains when switching views");
            Click(win, "返回");
            Must(Math.Abs(win.Width - 790) < 2 && Math.Abs(win.Height - 602) < 2 &&
                NamedField(win, "日程对话").Text == "保留这份草稿", "outer size and chat text survive return");
            Click(win, "收起");
            Click(win, "展开");
            Must(Math.Abs(win.Width - 790) < 2, "compact mode does not overwrite custom width");
            Click(win, "新对话");
        }

        private static void CheckEditableDetails(Desk win)
        {
            Click(win, "添加");
            NamedField(win, "日程标题").Text = "课程讨论";
            NamedField(win, "地点").Text = "南楼 301";
            NamedField(win, "详细信息").Text = "带好讲义和笔记本\r\n讨论下周报告的分工";
            Must(NamedField(win, "详细信息").AcceptsReturn, "free text supports line breaks");
            Shot(win, "details");
            Click(win, "确认提醒");
            var entry = win.Data.Items.Single();
            Must(entry.Location == "南楼 301" && entry.Note.Contains("分工"), "details committed");
            Click(win, "查看 课程讨论");
            NamedField(win, "地点").Text = "不保存";
            Click(win, "返回");
            Must(entry.Location == "南楼 301", "cancel does not edit metadata");
            Click(win, "查看 课程讨论");
            NamedField(win, "地点").Text = "南楼 302";
            Click(win, "保存修改");
            win.UpdateLayout();
            Must(Elements(win).OfType<TextBlock>().Any(t => t.Text.Contains("南楼 302")), "location visible on floating card");
            Shot(win, "resized-home");
            Must(entry.RepeatAfter(DateTime.Today, Repeat.WeeklyFour, DateTime.Now).All(p =>
                p.Location == entry.Location && p.Note == entry.Note), "repeat keeps both fields");
            entry.At = DateTime.Today.AddDays(-1).AddHours(10);
            entry.Fired = TimerRules.Due;
            entry.MarkDone(true, DateTime.Now);
            var completed = entry.CompletedAt;
            Click(win, "已完成");
            Click(win, "查看 课程讨论");
            NamedField(win, "详细信息").Text = "已整理讲义";
            Click(win, "保存修改");
            Must(entry.Done && entry.CompletedAt == completed && entry.Note == "已整理讲义" &&
                entry.Fired == TimerRules.Due, "editing notes keeps past completion and alarms");
        }
    }
}
