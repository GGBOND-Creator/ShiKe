using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Threading;
using Media = System.Windows.Media;
namespace Shike
{
    static partial class Check
    {
        static int checks;
        static void Must(bool ok, string name)
        {
            if (!ok)
                throw new Exception("FAIL " + name);
            checks++;
        }
        static readonly DateTime now = new DateTime(2026, 12, 17, 14, 30, 0);
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                ChatAndReminderChecks();
                SchedulingChecks();
                AiPlanningChecks();
                ApiChecks();
                RecurrenceChecks();
                TodayAndUndoChecks();
                PrivacyChecks();
                WindowChecks();
                ImageImportChecks();
                AiWindowChecks();
                CalendarWindowChecks();
                ConnectionWindowChecks();
                ConversationChecks();
                CalendarRangeChecks();
                WindowInteractionChecks();
                TodayWindowChecks();
                SplitWindowChecks();
                ChatPictureChecks();
                if (args.Contains("--live-ai"))
                    LiveAiCheck();
                if (args.Contains("--desktop"))
                {
                    ApiRoundTrip();
                    OcrChecks();
                    ImageRecognitionChecks();
                    ChatPictureOcrChecks();
                    RealFrames();
                }
                Console.WriteLine("PASS " + checks + " checks");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
        static void ChatAndReminderChecks()
        {
            var a = ChatParser.Read("下周五下午三点组会，记得提前准备实验数据和PPT", now).Single();
            Must(a.At == new DateTime(2026, 12, 25, 15, 0, 0) && a.Title.Contains("组会"), "next Friday");
            Must(a.Title.Contains("PPT") || a.Note.Contains("PPT"), "keeps deliverables");
            Must(ChatParser.Read("明 天 晚 上 7 ： 30 在 科 研 楼 开 会", now).Single().At == new DateTime(2026, 12, 18, 19, 30, 0), "OCR spacing");
            Must(ChatParser.Read("请周五下午两点半提交论文", now).Single().At == new DateTime(2026, 12, 18, 14, 30, 0), "half hours");
            var tomorrow = now.Date.AddDays(1);
            Must(ChatParser.Parse("明天下午三点一刻组会", now).At == tomorrow.AddHours(15).AddMinutes(15), "quarter past");
            Must(ChatParser.Parse("明晚七点三刻开会", now).At == tomorrow.AddHours(19).AddMinutes(45), "three quarters past");
            Must(ChatParser.Parse("周五十点提交报告", now).At == tomorrow.AddHours(10), "weekday numeral does not become an hour");
            Must(ChatParser.Parse("周五上午十点十五分开会", now).At == tomorrow.AddHours(10).AddMinutes(15), "Chinese minute digits");
            Must(ChatParser.Read("12月26日 09:15 参加答辩", now).Single().At == new DateTime(2026, 12, 26, 9, 15, 0), "numeric date");
            Must(ChatParser.Read("明天晚上交报告", now).Single().Uncertain, "no invented exact time");
            Must(ChatParser.Read("记得整理仿真结果", now).Single().Uncertain, "unresolved date");
            Must(ChatParser.Read("组会取消了，别来了", now).Single().Uncertain, "review cancellations");
            Must(!ChatParser.Read("下午好\n哈哈哈\n好的，收到\n16:30\n今天好冷", now).Any(), "no chat noise");
            Must(ChatParser.Read("明天上午9点开会\n后天16:00交材料", now).Count == 2, "multiple tasks");
            Must(ChatParser.Read("今天13:00报到", now).Single().At < now, "do not silently roll missed event forward");
            Must(ChatParser.Read("明天25:70参加组会", now).Single().Uncertain, "not a valid time");
            Must(ChatParser.Read("周一上午十点答辩", now).Single().At == new DateTime(2026, 12, 21, 10, 0, 0), "following Monday");
            Must(ChatParser.Read("小林 2026/12/17 14:02:01\n明天14:30组会", now).Count == 1, "discard a copied message header");
            Must(ChatParser.Read("明天下午三点\n组会，请提前准备实验数据和PPT", now).Single().At == new DateTime(2026, 12, 18, 15, 0, 0), "wrapped date and body");
            Must(ChatParser.Read("14:20 明天 15:00 提交实验报告", now).Single().At == new DateTime(2026, 12, 18, 15, 0, 0), "chat clock must not steal task time");
            Must(ChatParser.Read("周五的组会改到下午四点", now).Single().Flag == "变更待核实", "changed plans flagged");
            Must(ChatParser.Read("明天15:00开会", now).Single().Title == "开会", "short title");
            Must(ChatParser.Parse("明天10点开组会", now).Category == "科研", "research category");
            Must(ChatParser.Parse("周六下午两点健身", now).Category == "健身", "exercise category");
            Must(ChatParser.Parse("明天12:30吃饭", now).Category == "生活", "life category");
            Must(ChatParser.Parse("后天交作业", now).Category == "学习", "study category");
            var s = new Journal();
            Must(s.Ingest("微信 · A", new[] { a }, now) == 1 && s.Ingest("微信 · A", new[] { a }, now) == 0, "OCR repeats");
            Must(s.Ingest("微信 · B", new[] { a }, now) == 1, "sources remain distinct");
            var t = s.Items.First();
            Must(TimerRules.Alert(t, a.At.Value) == 0, "draft never fires");
            t.Planned = true;
            t.Lead = 15;
            Must(TimerRules.Alert(t, a.At.Value.AddMinutes(-16)) == 0 && TimerRules.Alert(t, a.At.Value.AddMinutes(-15)) == 1, "lead alarm");
            t.Fired = 1;
            Must(TimerRules.Alert(t, a.At.Value.AddMinutes(-4)) == 0 && TimerRules.Alert(t, a.At.Value) == 2, "deadline independent of lead");
            t.Fired = 2;
            Must(TimerRules.Alert(t, a.At.Value.AddHours(1)) == 0, "no re-fire");
            t.Snooze = a.At.Value.AddMinutes(10);
            Must(TimerRules.Alert(t, a.At.Value.AddMinutes(9)) == 0 && TimerRules.Alert(t, a.At.Value.AddMinutes(10)) == 3, "snooze");
            t.Done = true;
            Must(TimerRules.Alert(t, a.At.Value.AddMinutes(11)) == 0, "completed task silent");
            var tmp = Path.GetTempFileName();
            File.Delete(tmp);
            try
            {
                Vault.Save(tmp, s);
                Vault.Save(tmp, s);
                Must(!Encoding.UTF8.GetString(File.ReadAllBytes(tmp)).Contains("PPT") && Vault.Load(tmp).Items.First().Done, "encrypted round trip");
            }
            finally { foreach (var p in new[] { tmp, tmp + ".old" }) if (File.Exists(p)) File.Delete(p); }
        }

        static void PrivacyChecks()
        {
            Must(!WindowCapture.Allowed("chrome") && WindowCapture.Allowed("QQ") && WindowCapture.Allowed("Weixin") && WindowCapture.Allowed("WeChat"), "restrict acquisition to QQ and WeChat clients");
            Must(!ChatIdentity.Match("材料组", "材料组二") && !ChatIdentity.Match("", "") && ChatIdentity.Match("材料小组", "材 料 小 组"), "strict title checks");
            Must(!ChatIdentity.Valid("微信") && !ChatIdentity.Valid("QQ") && !ChatIdentity.Valid("12") && ChatIdentity.Valid("组会通知群"), "reject generic headers");
            int reads = 0;
            var bad = ChatIdentity.Receive("材料讨论", "材料小组", () => { reads++; return "nothing"; }, () => "材料小组");
            Must(bad == null && reads == 0, "no body for different title");
            Must(ChatIdentity.Receive("材料小组", "材料小组", () => "secret", () => "另一个群") == null, "discard on switch");
            Must(ChatIdentity.Receive("材料小组", "材料小组", () => "内容", () => "材料小组") == "内容", "matched frame");
        }

        static void OcrChecks()
        {
            using (var b = new Bitmap(800, 100))
            {
                using (var g = Graphics.FromImage(b))
                using (var f = new Font("Microsoft YaHei", 24))
                {
                    g.Clear(Color.White);
                    g.DrawString("明天下午三点组会", f, Brushes.Black, 20, 15);
                }
                var line = Task.Run(() => Ocr.Text(b)).GetAwaiter().GetResult();
                Must(ChatParser.Read(line, now).Any(x => x.At == new DateTime(2026, 12, 18, 15, 0, 0)), "real Chinese OCR " + line);
            }
        }

        static void WindowChecks()
        {
            var win = new Desk(new Journal { Sound = false }, () => { });
            win.Left = -14000;
            win.Top = -14000;
            win.Show();
            Must(win.Topmost, "pins the floating panel");
            Shot(win, "home");
            var original = (win.Width, win.Height, win.Left, win.Top);
            Click(win, "日历");
            Must(original == (win.Width, win.Height, win.Left, win.Top), "calendar keeps outer frame");
            Click(win, "可用时间");
            Shot(win, "hours");
            Click(win, "保存时段");
            Click(win, "返回");
            Click(win, "选取对话");
            Shot(win, "link");
            Click(win, "返回");
            Click(win, "添加");
            Shot(win, "edit");
            Click(win, "返回");
            win.Import("明天下午三点组会，记得带上实验数据和PPT");
            Shot(win, "confirm");
            Click(win, "确认提醒");
            Must(win.Data.Items.Count == 1 && win.Data.Items[0].Planned, "can confirm a single suggestion");
            Shot(win, "plan");
            Click(win, "收起");
            Must(win.Height < 100, "compact view");
            Shot(win, "compact");
            Click(win, "展开");
            Click(win, "完成任务");
            Must(win.Data.Items[0].Done, "check off from agenda");
            win.Import("下周五下午3点组会，记得提前准备实验数据和PPT");
            win.UpdateLayout();
            var split = Elements(win).OfType<System.Windows.Controls.CheckBox>().FirstOrDefault();
            Must(split != null && split.IsChecked == false, "preparation option is voluntary");
            split.IsChecked = true;
            Click(win, "确认提醒");
            var draft = win.Data.Items.Single(x => !x.Planned);
            Must(draft.Title.Contains("PPT") && draft.At < win.Data.Items.Single(x => x.Planned && !x.Done).At, "preparation enters review before deadline");
            Click(win, "待确认");
            Shot(win, "review");
            Click(win, "核对提醒");
            Click(win, "忽略");
            Must(!win.Data.Items.Any(x => !x.Planned), "dismiss preparation");
            var report = new Plan { Title = "核对材料", Flexible = true, Due = DateTime.Today.AddDays(1).AddHours(17) };
            win.Data.Items.Add(report);
            Click(win, "待确认");
            Click(win, "核对提醒");
            win.UpdateLayout();
            Must(Elements(win).OfType<System.Windows.Controls.TextBox>().Any(field => field.Text == "17:00"),
                "opening a flexible draft keeps the exact deadline");
            Click(win, "返回");
            win.Data.Items.Remove(report);
            var due = new Plan { At = DateTime.Now.AddSeconds(-1), Title = "拾刻提醒测试", Planned = true };
            win.Data.Items.Add(due);
            win.CheckAlerts();
            Must(due.Fired == 2 && win.OpenAlarms == 1, "due reminder opens");
            win.CheckAlerts();
            Must(win.OpenAlarms == 1, "single popup");
            var notification = System.Windows.PresentationSource.CurrentSources
                .Cast<System.Windows.PresentationSource>().Select(s => s.RootVisual)
                .OfType<System.Windows.Window>().Single(w => w.Title == "拾刻提醒");
            notification.UpdateLayout();
            var hold = Elements(notification).OfType<System.Windows.Controls.Button>().Single(b =>
                System.Windows.Automation.AutomationProperties.GetName(b) == "稍后 10 分钟");
            hold.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Must(win.OpenAlarms == 0 && due.Snooze > DateTime.Now, "popup snoozed");
            Click(win, "撤销");
            Must(!due.Snooze.HasValue && win.OpenAlarms == 1 && due.Fired == TimerRules.Due, "undo snooze restores open popup");
            due.Done = true;
            win.CheckAlerts();
            Must(win.OpenAlarms == 0, "closed on finish");
            win.Data.Items.Add(new Plan { Title = "准备讲义", Flexible = true, Minutes = 45, Category = "科研" });
            Click(win, "日历");
            Click(win, "自动排程");
            Shot(win, "preview");
            Click(win, "确认安排");
            Must(win.Data.Items.Single(p => p.Title == "准备讲义").Planned, "desktop approves plan");
            Shot(win, "week");
            Click(win, "返回");
            Must(win.Width == 388, "return to floating panel");
            SampleWeek(win);
            win.Close();
        }

        static void RealFrames()
        {
            var title = new System.Windows.Controls.TextBlock { Text = "材料科研小组", FontSize = 22, Foreground = System.Windows.Media.Brushes.Black };
            var text = new System.Windows.Controls.TextBlock { Text = "明天下午三点组会", FontSize = 22, Foreground = System.Windows.Media.Brushes.Black };
            var layout = new System.Windows.Controls.Canvas { Background = System.Windows.Media.Brushes.White };
            System.Windows.Controls.Canvas.SetLeft(title, 20);
            System.Windows.Controls.Canvas.SetTop(title, 10);
            System.Windows.Controls.Canvas.SetLeft(text, 20);
            System.Windows.Controls.Canvas.SetTop(text, 90);
            layout.Children.Add(title);
            layout.Children.Add(text);
            var dialog = new System.Windows.Window
            {
                Title = "拾刻 · 合成对话测试",
                Width = 428,
                Height = 185,
                ShowActivated = false,
                Left = 75,
                Top = 160,
                ShowInTaskbar = false,
                WindowStyle = System.Windows.WindowStyle.None,
                ResizeMode = System.Windows.ResizeMode.NoResize,
                Topmost = true,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Content = layout
            };
            try
            {
                dialog.Show();
                Settle(dialog);
                var h = new System.Windows.Interop.WindowInteropHelper(dialog).Handle;
                Must(WindowCapture.Pick(h) == null, "reject ordinary app");
                var c = WindowCapture.Client(h);
                var w = new ChatBinding { Pid = System.Diagnostics.Process.GetCurrentProcess().Id, Born = System.Diagnostics.Process.GetCurrentProcess().StartTime.Ticks, Handle = h, App = "合成样本", Size = c.Size };
                w.Header = new Rectangle(0, 0, c.Width, c.Height * 2 / 5);
                w.Body = new Rectangle(0, c.Height * 2 / 5, c.Width, c.Height * 3 / 5);
                w.Name = Task.Run(() => WindowCapture.Register(w)).GetAwaiter().GetResult();
                Must(w.Name == "材料科研小组", "header OCR");
                var sample = Task.Run(() => WindowCapture.Scan(w, () => true)).GetAwaiter().GetResult();
                Console.WriteLine("Frame 1 " + sample.State + " " + sample.Message);
                Must(ChatParser.Read(sample.Message, now).Any(x => x.At == new DateTime(2026, 12, 18, 15, 0, 0)), "window to task " + sample.State);
                w.LastDigest = sample.Digest;
                Must(WindowCapture.Scan(w, () => true).Message == "", "skip unchanged frame");
                text.Text = "后天上午九点提交报告";
                Settle(dialog);
                var next = Task.Run(() => WindowCapture.Scan(w, () => true)).GetAwaiter().GetResult();
                Console.WriteLine("Frame 2 " + next.State + " " + next.Message);
                Must(ChatParser.Read(next.Message, now).Any(x => x.At == new DateTime(2026, 12, 19, 9, 0, 0)), "watch updates on new message");
                title.Text = "另一群聊";
                Settle(dialog);
                Must(WindowCapture.Scan(w, () => true).Message == null, "stop on header switch");
                title.Text = "材料科研小组";
                Settle(dialog);
                var cover = new System.Windows.Window { Width = 100, Height = 100, Left = 120, Top = 230, WindowStyle = System.Windows.WindowStyle.None, ShowInTaskbar = false, Topmost = true, ShowActivated = false };
                try
                {
                    cover.Show();
                    Settle(cover);
                    Must(!WindowCapture.Visible(h, c), "obscured area blocked");
                }
                finally { cover.Close(); }
                Must(!WindowCapture.Scan(w, () => false).State.Contains("最近"), "pause");
                dialog.Width = 500;
                Settle(dialog);
                Must(WindowCapture.Scan(w, () => true).Message == null, "stop on resize");
            }
            finally { dialog.Close(); }
        }
        static void Settle(System.Windows.Window w)
        {
            w.UpdateLayout();
            // WPF 在调度器上安排下一帧。阻塞 UI 线程会让屏幕截图偶尔仍是上一帧。
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle, w.Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(230)
            };
            timer.Tick += (sender, args) => frame.Continue = false;
            timer.Start();
            try
            {
                Dispatcher.PushFrame(frame);
            }
            finally { timer.Stop(); }
        }
        static IEnumerable<System.Windows.DependencyObject> Elements(System.Windows.DependencyObject e)
        {
            yield return e;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(e); i++)
                foreach (var sub in Elements(System.Windows.Media.VisualTreeHelper.GetChild(e, i)))
                    yield return sub;
        }
        static void Click(Desk window, string action)
        {
            window.UpdateLayout();
            var b = Elements(window).OfType<System.Windows.Controls.Button>()
              .FirstOrDefault(x => System.Windows.Automation.AutomationProperties.GetName(x) == action);
            Must(b != null && b.IsEnabled, "button " + action);
            b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        // 从 WPF 矢量树直接渲染双倍像素。图片会在不同屏幕查看，禁用仅适合当前屏幕的子像素着色。
        static void Shot(System.Windows.Window window, string name, double scale = 2)
        {
            window.UpdateLayout();
            var folder = Environment.GetEnvironmentVariable("SHIKE_PREVIEWS");
            if (string.IsNullOrEmpty(folder))
                return;
            Directory.CreateDirectory(folder);
            var img = new Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(window.Width * scale),
                (int)Math.Ceiling(window.Height * scale), 96 * scale, 96 * scale, Media.PixelFormats.Pbgra32);
            var background = new Media.DrawingVisual();
            bool dark = window is Desk desk && desk.Data.DarkMode;
            using (var context = background.RenderOpen())
            {
                var color = dark ? Media.Color.FromRgb(11, 20, 33) : Media.Color.FromRgb(224, 232, 240);
                context.DrawRectangle(new Media.SolidColorBrush(color), null,
                    new System.Windows.Rect(0, 0, img.PixelWidth / scale, img.PixelHeight / scale));
            }
            img.Render(background);
            var root = (Media.Visual)window.Content;
            var mode = Media.TextOptions.TextRenderingModeProperty;
            var previous = root.ReadLocalValue(mode);
            try
            {
                root.SetValue(mode, Media.TextRenderingMode.Grayscale);
                img.Render(root);
            }
            finally
            {
                if (previous == System.Windows.DependencyProperty.UnsetValue)
                    root.ClearValue(mode);
                else
                    root.SetValue(mode, previous);
            }
            var png = new Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(Media.Imaging.BitmapFrame.Create(img));
            using (var f = File.Create(Path.Combine(folder, name + ".png")))
                png.Save(f);
        }
    }
}
