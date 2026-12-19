using System;
using System.Windows;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using RectI = System.Drawing.Rectangle;
using static Shike.StyleKit;
namespace Shike
{
    sealed partial class Desk
    {
        DispatcherTimer countdown;
        DispatcherTimer poll;
        bool scanning, stopped;
        readonly Dictionary<ChatBinding, TextBlock> watchLabels = new Dictionary<ChatBinding, TextBlock>();
        void Sources()
        {
            Sources("");
        }
        void Sources(string tip)
        {
            notice = "";
            tiny = false;
            Reset("sources");
            Bar("选取对话", Home);
            var rows = Stack();
            watchLabels.Clear();
            foreach (var w in watches)
            {
                var pause = Small(w.Paused ? "继续" : "暂停", w.Paused ? Symbol.Play : Symbol.Pause, () =>
                {
                    w.Paused = !w.Paused;
                    w.State = w.Paused ? "已暂停" : "等待读取";
                    Sources();
                    StartScan();
                });
                var remove = Small("解除绑定", Symbol.Close, () => { w.Paused = true; watches.Remove(w); Sources(); });
                var label = LabelText(w.State, 11, Dim).Space(0, 5);
                label.Tool(w.State);
                watchLabels.Add(w, label);
                rows.Children.Add(Card(Stack(Split(LabelText(w.Source, 13, Ink, true), Row(pause, remove)), label), Pale, 9, 9).Space(0, 0, 0, 8));
            }
            var select = ActionButton("5 秒后开始框选", Symbol.SelectArea, Countdown, true, 40);
            DockIn(select.Space(17, 10, 17, 16), Dock.Bottom);
            if (tip != "")
                rows.Children.Add(Card(DescriptionText(tip, 13, Sun), Sand, 8, 9).Space(0, 0, 0, 10));
            rows.Children.Add(LabelText("绑定一个聊天窗口", 16, Ink, true).Space(0, 4, 0, 10));
            rows.Children.Add(Bullet("1", "先打开 QQ 或微信", "点下方按钮，5 秒内切到目标对话。"));
            rows.Children.Add(Bullet("2", "框选两处", "先框完整群名或昵称，再框最新几条消息。避开输入框和会变化的数字。"));
            rows.Children.Add(Bullet("3", "核对名称，开启读取", "每 8 秒检查一次可见选区。识别到的日程先进入「待确认」。"));
            rows.Children.Add(DescriptionText("仅识别选区。标题变化、最小化或被遮挡会停读。保持窗口大小，退出后需要重选。", 12).Space(0, 3));
            ContentArea(Scroll(rows.Space(18, 2, 18, 2)));
        }
        UIElement Bullet(string number, string label, string detail)
        {
            var id = Card(LabelText(number, 12, Accent, true).Middle(), Pale, 13);
            id.Width = 25;
            id.Height = 25;
            id.VerticalAlignment = VerticalAlignment.Top;
            return Split(id.Space(0, 0, 11), Stack(LabelText(label, 14, Ink, true), DescriptionText(detail, 12).Space(0, 2)), false).Space(0, 0, 0, 13);
        }
        void AbortBinding()
        {
            if (countdown != null)
                countdown.Stop();
            Sources();
        }
        void Countdown()
        {
            Reset("count");
            int n = 5;
            var number = LabelText("5", 54, Accent, true).Middle();
            var center = Stack(number, LabelText("现在切到 QQ 或微信对话", 16, Ink, true).Middle().Space(0, 14), DescriptionText("点击要识别的聊天，让它处于最前面。", 13).Middle().Space(0, 7), ActionButton("取消", Symbol.None, AbortBinding).Middle().Space(0, 22));
            center.VerticalAlignment = VerticalAlignment.Center;
            ContentArea(center);
            countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            countdown.Tick += (s, e) =>
            {
                number.Text = (--n).ToString();
                if (n > 0)
                    return;
                countdown.Stop();
                var target = WindowCapture.Pick(WindowCapture.GetForegroundWindow());
                if (target == null)
                {
                    Sources("没有选中 QQ 或微信聊天窗口。请再试一次，倒计时内点一下目标聊天。");
                    Reveal();
                    return;
                }
                Hide();
                BeginSelection(target);
            };
            countdown.Start();
        }
        async void BeginSelection(ChatBinding w)
        {
            string error = null;
            try
            {
                await Task.Delay(260);
                if (stopped)
                    return;
                var picker = new Selector(w);
                bool? ok = picker.ShowDialog();
                if (ok == true)
                {
                    await Task.Delay(300);
                    w.Name = await Task.Run(() => WindowCapture.Register(w));
                }
                if (!stopped && ok == true)
                {
                    Reset("confirmBind");
                    Bar("确认选中的对话", Sources);
                    var name = DescriptionText(w.Name, 18, Accent);
                    name.FontWeight = FontWeights.SemiBold;
                    var summary = Stack(LabelText(w.App + " 识别到的标题", 13, Dim).Space(0, 10, 0, 12), Card(name, Pale, 10, 14),
                     DescriptionText("请核对名称是否完整。确认后只在这个窗口的标题画面保持一致时，识别你框选的消息区。").Space(0, 14),
                     DescriptionText("同名聊天可能无法区分。建议把目标对话单独打开，并把拾刻移到选区外。", 12, Sun).Space(0, 14));
                    var okBtn = ActionButton("开启读取", Symbol.Check, () =>
                    {
                        if (watches.Any(v => v.Handle == w.Handle && v.Name == w.Name))
                        {
                            foreach (var old in watches.Where(v => v.Handle == w.Handle && v.Name == w.Name).ToArray())
                            {
                                old.Paused = true;
                                watches.Remove(old);
                            }
                        }
                        watches.Add(w);
                        tab = 1;
                        Home();
                        StartScan();
                    }, true, 39);
                    DockIn(Equal(ActionButton("重选", Symbol.None, Sources).Space(0, 0, 6), okBtn).Space(16, 10, 16, 16), Dock.Bottom);
                    ContentArea(Scroll(summary.Space(18, 2, 18, 9)));
                    Reveal();
                    return;
                }
            }
            catch (InvalidOperationException ex) { error = ex.Message; }
            catch { error = "选区读取失败。请检查窗口和系统中文识别组件。"; }
            if (!stopped)
            {
                Sources(error ?? "");
                Reveal();
            }
        }
        public void RunScanner()
        {
            poll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            poll.Tick += (s, e) => StartScan();
            poll.Start();
        }
        async void StartScan()
        {
            if (scanning || stopped || panel == "count" || panel == "confirmBind" || !watches.Any(w => !w.Paused))
                return;
            scanning = true;
            try
            {
                foreach (var w in watches.ToArray())
                {
                    if (stopped || w.Paused)
                        continue;
                    var sample = await Task.Run(() => WindowCapture.Scan(w, () => !w.Paused));
                    if (stopped || w.Paused || !watches.Contains(w))
                        continue;
                    w.State = sample.State;
                    if (sample.Digest != null)
                        w.LastDigest = sample.Digest;
                    int count = 0;
                    if (!String.IsNullOrWhiteSpace(sample.Message))
                    {
                        var now = DateTime.Now;
                        count = Data.Ingest(w.Source, ChatParser.Read(sample.Message, now), now);
                    }
                    if (watchLabels.TryGetValue(w, out var label))
                    {
                        label.Text = w.State;
                        label.ToolTip = w.State;
                    }
                    if (count != 0)
                    {
                        Save();
                        if (panel == "home")
                        {
                            if (tab != TodayTab && (tab == 2 || !Data.Items.Any(p => p.Planned && !p.Done)))
                                tab = 1;
                            Home();
                        }
                        if (tray != null)
                            tray.ShowBalloonTip(3800, "拾刻", count + " 条新待办等你确认。", System.Windows.Forms.ToolTipIcon.Info);
                    }
                }
                if (panel == "home")
                    UpdateStatus();
            }
            catch { notice = "这次读取失败，请检查选区"; UpdateStatus(); }
            finally { scanning = false; }
        }
    }
    sealed class Selector : Window
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint options);
        readonly Canvas area = new Canvas { Background = BrushOf("#4A0E2830"), ClipToBounds = true };
        readonly ChatBinding target;
        readonly TextBlock tip = LabelText("①  框选完整群名或昵称     Esc 取消", 14, "White", true);
        readonly Border help;
        Point? anchor;
        Border box;
        RectI pos;
        public Selector(ChatBinding w)
        {
            target = w;
            pos = WindowCapture.Client(w.Handle);
            if (pos.Size != target.Size)
                throw new InvalidOperationException("请还原聊天窗口后重试。");
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Cursor = Cursors.Cross;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Content = area;
            Width = Math.Min(pos.Width, 680);
            Height = Math.Min(pos.Height, 510);
            help = Card(tip, "#F107655B", 9, 11);
            help.IsHitTestVisible = false;
            area.Children.Add(help);
            Canvas.SetLeft(help, 10);
            Canvas.SetBottom(help, 12);
            Loaded += (s, e) => { SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), pos.X, pos.Y, pos.Width, pos.Height, 0x40); Activate(); Focus(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) DialogResult = false; };
            area.MouseLeftButtonDown += (s, e) =>
            {
                if (anchor != null)
                    return;
                anchor = e.GetPosition(area);
                area.CaptureMouse();
                box = Card(null, "#2852FFBB", 3);
                box.BorderThickness = new Thickness(2);
                box.BorderBrush = BrushOf("#62FFE3");
                area.Children.Add(box);
                Draw(anchor.Value);
            };
            area.MouseMove += (s, e) => { if (anchor != null) Draw(e.GetPosition(area)); };
            area.MouseLeftButtonUp += (s, e) =>
            {
                if (!anchor.HasValue)
                    return;
                Draw(e.GetPosition(area));
                anchor = null;
                area.ReleaseMouseCapture();
                double kx = pos.Width / area.ActualWidth, ky = pos.Height / area.ActualHeight;
                RectI r = RectI.Intersect(new RectI(0, 0, pos.Width, pos.Height), new RectI((int)(Canvas.GetLeft(box) * kx), (int)(Canvas.GetTop(box) * ky), (int)(box.Width * kx), (int)(box.Height * ky)));
                if (r.Width < 18 || r.Height < 11 || (!target.Header.IsEmpty && (r.IntersectsWith(target.Header) || r.Width < 75 || r.Height < 36)))
                {
                    area.Children.Remove(box);
                    tip.Text = target.Header.IsEmpty ? "选区太小，请重框完整名称" : "重框消息区，勿与名称重叠";
                    return;
                }
                if (target.Header.IsEmpty)
                {
                    if (r.Width > pos.Width * .95 && r.Height > pos.Height * .2 || r.Height > pos.Height * .35)
                    {
                        area.Children.Remove(box);
                        tip.Text = "第一步只框选名称，不要包含聊天正文";
                        return;
                    }
                    target.Header = r;
                    tip.Text = "②  框选消息区，避开输入框     Esc 取消";
                    Canvas.SetBottom(help, double.NaN);
                    Canvas.SetTop(help, 6);
                }
                else
                {
                    target.Body = r;
                    DialogResult = true;
                }
            };
        }
        void Draw(Point v)
        {
            var p = anchor.Value;
            var x = Math.Max(0, Math.Min(v.X, area.ActualWidth));
            var y = Math.Max(0, Math.Min(v.Y, area.ActualHeight));
            Canvas.SetLeft(box, Math.Min(p.X, x));
            Canvas.SetTop(box, Math.Min(p.Y, y));
            box.Width = Math.Abs(p.X - x);
            box.Height = Math.Abs(p.Y - y);
        }
    }
}
