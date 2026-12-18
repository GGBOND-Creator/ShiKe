using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using static Shike.StyleKit;
namespace Shike
{
    sealed partial class Desk : Window
    {
        public readonly Journal Data;
        readonly Action persist;
        readonly Border surface = new Border();
        readonly DockPanel frame = new DockPanel();
        readonly List<ChatBinding> watches = new List<ChatBinding>();
        bool tiny;
        int tab;
        string panel = "", notice = "";
        TextBlock clock, date, status;
        string lastDay = "";
        Point? floatingPosition;
        double NormalHeight => Math.Min(518, SystemParameters.WorkArea.Height - 8);
        public Desk(Journal data, Action save)
        {
            Data = data;
            Data.EnsureSeries(DateTime.Today, Scheduler.ReminderDays, DateTime.Now);
            persist = save;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            Topmost = data.Pin;
            ShowInTaskbar = false;
            Title = "拾刻 · 桌面日程";
            FontFamily = TextFace;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
            Width = 388;
            Height = NormalHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var work = SystemParameters.WorkArea;
            Left = work.Right - Width - 13;
            Top = work.Top + 46;
            if (data.X > -99000)
            {
                Left = data.X;
                Top = data.Y;
            }
            Fit();
            surface.Background = BrushOf(Paper);
            surface.Margin = new Thickness(PaperMargin);
            surface.CornerRadius = new CornerRadius(18);
            surface.BorderBrush = BrushOf("#D8E4E6");
            surface.BorderThickness = new Thickness(1);
            // 仅给底层边框加阴影，文字和图标留在原生 DPI 的绘制层。
            var shadow = new Border
            {
                Margin = surface.Margin,
                CornerRadius = surface.CornerRadius,
                Background = Brushes.White,
                IsHitTestVisible = false
            };
            shadow.Effect = new DropShadowEffect { Color = Color.FromRgb(12, 41, 51), Opacity = .19, BlurRadius = 14, ShadowDepth = 3, Direction = 270 };
            var layers = new Grid();
            layers.Children.Add(shadow);
            layers.Children.Add(surface);
            EnableEdgeResizing(layers);
            Content = layers;
            surface.Child = frame;
            EnableImageDrop();
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    if (panel == "home")
                        ToggleCompact();
                    else if (panel == "count")
                        AbortBinding();
                    else
                        Home();
                    e.Handled = true;
                }
                if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.N && panel == "home")
                {
                    Edit(new Plan());
                    e.Handled = true;
                }
                if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.V && panel == "home" && !(e.OriginalSource is TextBox))
                {
                    e.Handled = true;
                    Paste();
                }
            };
            Home();
        }
        void Fit()
        {
            double l = SystemParameters.VirtualScreenLeft, t = SystemParameters.VirtualScreenTop;
            Left = Math.Max(l, Math.Min(Left, l + SystemParameters.VirtualScreenWidth - Width));
            Top = Math.Max(t, Math.Min(Top, t + SystemParameters.VirtualScreenHeight - Height));
            if (!System.Windows.Forms.Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new System.Drawing.Rectangle((int)Left + 15, (int)Top + 14, 80, 46))))
            {
                Left = SystemParameters.WorkArea.Right - Width - 12;
                Top = SystemParameters.WorkArea.Top + 35;
            }
        }
        bool Save()
        {
            Data.X = floatingPosition?.X ?? Left;
            Data.Y = floatingPosition?.Y ?? Top;
            try
            {
                persist();
                return true;
            }
            catch (Exception ex) { MessageBox.Show(this, "日程没有写入磁盘，请检查空间或权限。\n" + ex.Message, "拾刻", MessageBoxButton.OK, MessageBoxImage.Warning); return false; }
        }
        void Drag(UIElement area)
        {
            area.MouseLeftButtonDown += (s, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    if (e.ClickCount == 2 && panel == "home")
                    {
                        ToggleCompact();
                        return;
                    }
                    try
                    {
                        DragMove();
                        Save();
                    }
                    catch (InvalidOperationException) { }
                }
            };
        }
        // 展开页面时记住浮窗位置，避免把居中坐标存进日程库。
        void OpenWidePage(string kind, double width, double height)
        {
            tiny = false;
            Reset(kind, width, height, true);
        }

        void Reset(string kind, double width = 388, double height = 518, bool wide = false)
        {
            imageWork?.Cancel();
            // 旧请求可能还在结束中，新页面不能继续引用它。
            var previous = aiWork;
            aiWork = null;
            previous?.Cancel();
            frame.Children.Clear();
            panel = kind;
            clock = date = status = null;
            if (tiny && kind == "home")
                SizePage("compact", 324, 86, false);
            else
                SizePage(kind, width, height, wide);
        }
        void DockIn(UIElement el, Dock side)
        {
            DockPanel.SetDock(el, side);
            frame.Children.Add(el);
        }
        void ContentArea(UIElement el)
        {
            frame.Children.Add(el);
        }
        void Bar(string title, Action back = null, UIElement extra = null)
        {
            var brand = back == null ? Row(Mark(25), LabelText("拾刻", 16, Ink, true).Space(8, 0)) : Row(Small("返回", "\uE72B", back), LabelText(title, 15, Ink, true).Space(6));
            var drag = Card(brand);
            Drag(drag);
            var pin = Small(Data.Pin ? "取消置顶" : "置顶", "\uE718", () =>
            {
                Data.Pin = !Data.Pin;
                Topmost = Data.Pin;
                Save();
                if (panel == "home")
                    Home();
                else
                    Sources();
            }, Data.Pin ? Accent : Dim, Data.Pin ? Pale : "Transparent");
            UIElement tools;
            if (back == null)
            {
                var label = Row(Glyph("\uE787", 13, Accent).Space(0, 0, 5), LabelText("日历", 12, Accent, true));
                tools = Row(ButtonFor("AI 计划", LabelText("AI 计划", 12, "White", true),
                    () => OpenAiPlanner(), Accent, 30).Space(0, 0, 5),
                    ButtonFor("日历", label, OpenCalendar, Pale, 30).Tool("周、月、年计划").Space(0, 0, 6),
                    pin, Small("收起", "\uE70E", ToggleCompact).Space(4),
                    Small("隐藏到托盘", "\uE921", Hide).Tool("隐藏到托盘，提醒仍会响").Space(2));
            }
            else
                tools = Row(extra, Small("关闭此页", "\uE711", back));
            DockIn(Split(drag, tools).Space(back == null ? 17 : 10, 12, 11, 10), Dock.Top);
        }
        void ToggleCompact()
        {
            tiny = !tiny;
            Home();
            Fit();
            Save();
        }
        public void Reveal()
        {
            if (!IsVisible)
                Show();
            WindowState = WindowState.Normal;
            Activate();
        }
        public void Home()
        {
            int extraHeight = ShowAssistant ? (HasChatReply ? 274 : 122) : 0;
            Reset("home", height: 518 + extraHeight);
            if (tiny)
            {
                var p = AgendaItems(0).FirstOrDefault();
                int c = Data.Items.Count(x => !x.Planned && !x.Done);
                var line = LabelText(p == null ? (c > 0 ? c + " 条待确认" : "暂时没有日程") : When(p.At) + "   " + p.Title, 13, Ink, true);
                var drag = Card(Split(Mark(24).Space(0, 0, 9), line, false));
                Drag(drag);
                ContentArea(Split(drag, Row(Small("展开", "\uE70D", ToggleCompact), Small("隐藏到托盘", "\uE921", Hide))).Space(13, 0, 9));
                return;
            }
            Bar("");
            date = LabelText("", 23, Ink, true);
            clock = LabelText("", 14, Dim);
            clock.FontFamily = new FontFamily("Segoe UI");
            clock.FontSize = 17;
            clock.ToolTip = "跟随 Windows 系统时间";
            var headline = Card(Split(date, clock)).Space(18, 3, 18, 9);
            Drag(headline);
            DockIn(headline, Dock.Top);
            var list = AgendaItems(tab).ToList();
            var tabs = Equal(Tab("日程", 0), Tab("待确认", 1), Tab("已完成", 2)).Space(11, 0, 11, 0);
            DockIn(tabs, Dock.Top);
            DockIn(Line().Space(16, 0, 16), Dock.Top);
            status = LabelText("", 11, Dim);
            var stateBtn = ButtonFor("管理对话", Row(Glyph("\uE8F2", 13, Accent).Space(0, 0, 5), status, Glyph("\uE76C", 10, Dim).Space(4)), Sources, "Transparent", 27, 3);
            stateBtn.HorizontalAlignment = HorizontalAlignment.Left;
            var settings = Small("提醒设置", "\uE713", () => Settings()).Tool("提醒设置与退出");
            var controls = Equal(
                ActionButton("导入消息", "\uE8C8", Paste).Tool("粘贴文字或截图  Ctrl + Alt + D").Space(0, 0, 4),
                ActionButton("导入图片", "\uE8B9", ChooseImage).Tool("选择图片，也可以拖放到浮窗").Space(3, 0, 3),
                ActionButton("添加", "\uE710", () => Edit(new Plan()), true).Space(4));
            var options = Split(stateBtn, Row(ChatToggle(), settings.Space(3))).Space(0, 4);
            DockIn(Stack(Line().Space(0, 0, 0, 10), controls, options,
                ShowAssistant ? ChatBox(false) : null).Space(15, 0, 15, 7), Dock.Bottom);
            UpdateStatus();
            if (list.Count == 0)
            {
                string label = tab == 0 ? "还没有安排" : tab == 1 ? "没有待确认的消息" : "完成的事会留在这里";
                string hint = tab == 2 ? "勾选日程，看看自己做完了什么。" : watches.Count == 0 ? "选取 QQ 或微信对话，自动提取待办。" : "新消息里的待办会先出现在「待确认」。";
                var art = Art().Middle();
                var caption = LabelText(label, 16, Ink, true).Middle().Space(0, 4);
                var help = LabelText(hint, 12, Dim).Middle().Space(0, 6);
                var action = watches.Count == 0 ? "选取对话" : "查看对话";
                var select = tab == 2 ? null : ButtonFor(action,
                    Row(Glyph("\uE722", 14, Accent).Space(0, 0, 6), LabelText(action, 13, Accent, true)),
                    Sources, Pale, 34, 14).Middle().Space(0, 12);
                var center = Stack(art, caption, help, select);
                center.VerticalAlignment = VerticalAlignment.Center;
                var empty = new Grid();
                empty.Children.Add(center);
                empty.SizeChanged += (s, e) =>
                {
                    double space = e.NewSize.Height;
                    art.Visibility = space >= 218 ? Visibility.Visible : Visibility.Collapsed;
                    help.Visibility = space >= (select == null ? 60 : 102) ? Visibility.Visible : Visibility.Collapsed;
                    if (select != null)
                        select.Margin = new Thickness(0, space < 84 ? 0 : 12, 0, 0);
                };
                ContentArea(empty);
            }
            else
            {
                var entries = Stack();
                string group = "";
                foreach (var p in list)
                {
                    string n = p.At.HasValue ? Day(p.At.Value) : "需要核对时间";
                    if (group != n)
                    {
                        group = n;
                        entries.Children.Add(LabelText(n, 12, Dim, true).Space(4, 12, 0, 4));
                    }
                    entries.Children.Add(Item(p));
                }
                ContentArea(Scroll(entries.Space(12, 0, 12, 12)));
            }
        }
        public void RefreshTime()
        {
            if (panel != "home" && panel != "calendar")
                return;
            string day = DateTime.Now.ToString("M 月 d 日  ddd", CultureInfo.GetCultureInfo("zh-CN"));
            if (lastDay != "" && lastDay != day)
            {
                lastDay = day;
                if (panel == "calendar" && calendarDate == lastCalendarDay)
                    calendarDate = DateTime.Today;
                RefreshConversation();
                return;
            }
            lastDay = day;
            if (date != null)
                date.Text = day;
            if (clock != null)
                clock.Text = DateTime.Now.ToString("HH:mm:ss");
        }
        void UpdateStatus()
        {
            RefreshTime();
            if (status != null)
            {
                int count = watches.Count(x => !x.Paused);
                int live = watches.Count(x => !x.Paused && x.State.StartsWith("最近检查"));
                status.MaxWidth = 145;
                if (notice != "")
                    status.Text = notice;
                else if (watches.Count == 0)
                    status.Text = "选择 QQ / 微信对话";
                else if (count == 0)
                    status.Text = "已暂停全部对话";
                else if (live == count)
                    status.Text = $"正在检查 {live} 个对话";
                else
                    status.Text = $"{live} / {count} 个对话可读，查看原因";
                status.Foreground = BrushOf(notice != "" || count > live ? Sun : Dim);
            }
        }
        static int Index(Plan x) => x.Done ? 2 : x.Planned ? 0 : 1;
        private IEnumerable<Plan> AgendaItems(int index)
        {
            // 浮窗只显示每个长期计划的下一次，周视图保留所有场次。
            var seen = new HashSet<string>();
            var now = DateTime.Now;
            foreach (var item in Data.Items.Where(x => Index(x) == index).OrderBy(x => x.At ?? DateTime.MaxValue))
            {
                if (index == 0 && item.SeriesId != null)
                {
                    if (item.At?.AddMinutes(item.Minutes) <= now && !item.Snooze.HasValue)
                        continue;
                    if (!seen.Add(item.SeriesId))
                        continue;
                }
                yield return item;
            }
        }
        Button Tab(string text, int i)
        {
            int n = AgendaItems(i).Count();
            string ink = tab == i ? Accent : Dim;
            var inside = Row(LabelText(text, 13, ink, tab == i));
            if (n > 0)
                inside.Children.Add(Card(LabelText(n.ToString(), 11, i == 1 ? Sun : ink, true), i == 1 ? Sand : Soft, 6, 3).Space(5));
            var shell = Card(inside.Middle());
            shell.Padding = new Thickness(0, 6, 0, 8);
            shell.BorderThickness = new Thickness(0, 0, 0, 2);
            shell.BorderBrush = BrushOf(tab == i ? Accent : "Transparent");
            return ButtonFor(text, shell, () => { tab = i; Home(); }, "Transparent", 40, 0);
        }
        static string Day(DateTime dt)
        {
            int d = (dt.Date - DateTime.Today).Days;
            return d == 0 ? "今天" : d == 1 ? "明天" : d == -1 ? "昨天" : dt.ToString(dt.Year == DateTime.Now.Year ? "M 月 d 日  ddd" : "yyyy 年 M 月 d 日", CultureInfo.GetCultureInfo("zh-CN"));
        }
        static string When(DateTime? dt) => dt.HasValue ? (dt.Value.Date == DateTime.Today ? "" : Day(dt.Value) + " ") + dt.Value.ToString("HH:mm") : "待定";
        Border Item(Plan p)
        {
            var draft = !p.Planned && !p.Done;
            var txt = LabelText(p.Title, 14, p.Done ? Dim : Ink, true);
            if (p.Done)
                txt.TextDecorations = TextDecorations.Strikethrough;
            var t = LabelText(p.At.HasValue ? p.At.Value.ToString("HH:mm") : "待定", 14, draft ? Sun : p.At < DateTime.Now && !p.Done ? Sun : Accent, true);
            string flag = p.Snooze.HasValue ? "已延后 · " : "";
            if (p.Pattern != Repeat.Once)
                flag += ScheduleSeries.Label(p.Pattern) + " · ";
            if (draft)
                flag = (p.Flag != "" ? p.Flag : "待确认") + " · ";
            var sub = LabelText($"{flag}{p.Minutes} 分钟 · {p.Category} · {p.Source}", 11, Dim);
            var body = Stack(Split(t.Space(0, 0, 10), txt, false), PlaceLine(p), sub.Space(0, 4)).Space(0, 7, 0, 7);
            var content = ButtonFor("查看 " + p.Title, body, () => Edit(p), "Transparent", -1, 4);
            content.Tool(ItemDescription(p));
            content.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var icon = draft ? Small("核对提醒", "\uE70F", () => Edit(p), Sun)
                : Small(p.Done ? "恢复任务" : "完成任务", p.Done ? "\uE73E" : "\uE739",
                    () => ToggleDone(p), p.Done ? Accent : Dim);
            var row = Split(icon.Space(0, 0, 3), content, false);
            var box = Card(row, draft ? "#FFF6E8" : "#EEF5F4", 10, 4).Space(0, 2, 0, 4);
            return box;
        }
        private void ToggleDone(Plan item)
        {
            item.MarkDone(!item.Done, DateTime.Now);
            if (!item.Done)
                tab = 0;
            Save();
            Home();
        }

        public void Settings()
        {
            Reset("settings");
            Bar("提醒设置", Home);
            var sound = new CheckBox { Content = "提醒时播放系统提示音", IsChecked = Data.Sound, FontSize = 14, Foreground = BrushOf(Ink) };
            sound.Click += (s, e) => { Data.Sound = sound.IsChecked == true; Save(); };
            ContentArea(Scroll(Stack(sound.Space(0, 12, 0, 12),
             DescriptionText("时间跟随这台电脑。隐藏到托盘后仍会检查日程，电脑休眠或退出拾刻时不会响铃。"),
             ActionButton("预览提醒", "\uE7ED", () => ShowAlarm(new Plan { Title = "这是提醒预览", At = DateTime.Now }, 2, true)).Space(0, 12),
             ActionButton("AI 接口设置", "\uE713", () => OpenConnections(Settings)).Space(0, 9),
             ActionButton("恢复默认窗口大小", "\uE777", RestoreWindowSizes).Space(0, 9),
             Line().Space(0, 16, 0, 14), LabelText("隐私与存储", 14, Ink, true),
             DescriptionText("只在框选后按需识别画面。图片不存盘，待办和对应文字片段加密保存在当前 Windows 用户目录。退出软件即解除对话绑定。").Space(0, 7),
             ActionButton("退出拾刻", "\uE8AC", Close).Space(0, 18)).Space(19, 0, 19, 10)));
        }
    }
}
