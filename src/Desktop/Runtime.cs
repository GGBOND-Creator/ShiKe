using System;
using System.Linq;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Collections.Generic;
using Forms = System.Windows.Forms;
using static Shike.StyleKit;
namespace Shike
{
    internal static class Entry
    {
        [STAThread]
        static void Main()
        {
            using (var mutex = new Mutex(true, @"Local\Shike.Planner.1", out bool first))
            using (var reveal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Shike.Show.1"))
            {
                if (!first)
                {
                    reveal.Set();
                    return;
                }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                string path = StoragePaths.Agenda;
                try
                {
                    Journal data;
                    try
                    {
                        data = Vault.Load(path);
                    }
                    catch
                    {
                        if (!File.Exists(path + ".old"))
                            throw;
                        data = Vault.Load(path + ".old");
                        File.Copy(path, path + ".damaged-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                        File.Copy(path + ".old", path, true);
                        MessageBox.Show("已从上次备份恢复日程，请核对最近的修改。", "拾刻");
                    }
                    var win = new Desk(data, () => Vault.Save(path, data));
                    win.LoadConnections();
                    app.MainWindow = win;
                    win.Closed += (s, e) => app.Shutdown();
                    win.Show();
                    win.Start(reveal);
                    app.Run();
                }
                catch (Exception ex) { MessageBox.Show("拾刻无法正常运行。\n" + ex.GetBaseException().Message, "拾刻", MessageBoxButton.OK, MessageBoxImage.Warning); }
            }
        }
    }
    sealed partial class Desk
    {
        Forms.NotifyIcon tray;
        DispatcherTimer heartbeat;
        IntPtr hwnd;
        bool hotkey;
        const int HotId = 0x4055;
        readonly Dictionary<string, Window> alarms = new Dictionary<string, Window>();

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string file, int index, IntPtr large, out IntPtr small, uint count);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        // 托盘和桌面快捷方式的图标尺寸不同。直接从 EXE 取小图，避免先放大再缩小。
        internal static System.Drawing.Icon TrayIcon()
        {
            string file = Assembly.GetExecutingAssembly().Location;
            ExtractIconEx(file, 0, IntPtr.Zero, out var handle, 1);
            if (handle == IntPtr.Zero)
                return System.Drawing.Icon.ExtractAssociatedIcon(file);
            try
            {
                using (var icon = System.Drawing.Icon.FromHandle(handle))
                    return (System.Drawing.Icon)icon.Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }

        public void Start(EventWaitHandle signal)
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("显示拾刻", null, (s, e) => Reveal());
            menu.Items.Add("暂停所有对话", null, (s, e) => { foreach (var w in watches) { w.Paused = true; w.State = "已暂停"; } if (panel == "sources") Sources(); else UpdateStatus(); });
            menu.Items.Add("退出拾刻", null, (s, e) => Close());
            var trayIcon = TrayIcon();
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "拾刻 · 桌面日程", Visible = true, ContextMenuStrip = menu };
            tray.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); };
            tray.BalloonTipClicked += (s, e) => { if (panel == "home") { tiny = false; tab = 1; Home(); Fit(); } Reveal(); };
            hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd).AddHook(Commands);
            hotkey = WindowCapture.RegisterHotKey(hwnd, HotId, 0x4003, 0x44);
            if (!hotkey)
            {
                notice = "快捷键被占用，可点「导入消息」";
                UpdateStatus();
            }
            heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            heartbeat.Tick += (s, e) =>
            {
                if (signal.WaitOne(0))
                    Reveal();
                RefreshTime();
                CheckAlerts();
                if (panel == "home" && ++mailTicks >= 5)
                {
                    mailTicks = 0;
                    ReceivePlans();
                }
            };
            heartbeat.Start();
            RunScanner();
            ReceivePlans();
            Closing += (s, e) =>
            {
                stopped = true;
                RemoveChatImage();
                imageWork?.Cancel();
                aiWork?.Cancel();
                messageJob?.Cancel();
                foreach (var a in watches)
                    a.Paused = true;
                heartbeat.Stop();
                poll.Stop();
                if (countdown != null)
                    countdown.Stop();
                if (hotkey)
                    WindowCapture.UnregisterHotKey(hwnd, HotId);
                tray.Visible = false;
                tray.Dispose();
                trayIcon.Dispose();
                menu.Dispose();
                Save();
            };
        }
        IntPtr Commands(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            // Windows 校时或切换时区后，让下一次心跳重新读取本地日期。
            if (message == 0x001E)
            {
                TimeZoneInfo.ClearCachedData();
                lastSeriesUpdate = default;
            }
            if (message == 0x0312 && w.ToInt32() == HotId)
            {
                handled = true;
                Dispatcher.BeginInvoke(new Action(() => { if (!stopped) Paste(); }));
            }
            return IntPtr.Zero;
        }
        internal int OpenAlarms => alarms.Count;
        private DateTime lastSeriesUpdate;
        internal void CheckAlerts()
        {
            var now = DateTime.Now;
            if (lastSeriesUpdate != now.Date)
            {
                lastSeriesUpdate = now.Date;
                if (Data.EnsureSeries(now.Date, Scheduler.ReminderDays, now) > 0)
                    Save();
                if (panel == "home" && Data.Series.Count > 0)
                    Home();
            }
            foreach (var kv in alarms.ToArray())
            {
                var p = Data.Items.Find(x => x.Id == kv.Key);
                if (p == null || p.Done || p.Fired == 0)
                    kv.Value.Close();
            }
            foreach (var p in Data.Items.ToList())
            {
                int alert = TimerRules.Alert(p, now);
                if (alert == TimerRules.None)
                    continue;
                p.Snooze = null;
                p.Fired = now >= p.At ? TimerRules.Due : TimerRules.Advance;
                Save();
                ShowAlarm(p, alert, false);
            }
        }
        // 撤销提醒弹窗里的操作时，恢复仍有效的弹窗。只记编号，不持有已关闭的窗口。
        private Action RestoreAlarm(string id, int kind) => () =>
        {
            var item = Data.Items.Find(p => p.Id == id);
            var now = DateTime.Now;
            if (item == null || item.Done || item.Silent || !item.At.HasValue || item.Snooze.HasValue)
                return;
            if (item.At.Value.AddMinutes(item.Minutes) > now && TimerRules.Alert(item, now) == TimerRules.None)
                ShowAlarm(item, kind, false, false);
        };

        void ShowAlarm(Plan p, int kind, bool preview, bool sound = true)
        {
            if (alarms.TryGetValue(p.Id, out var prior))
                prior.Close();
            var popup = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = System.Windows.Media.Brushes.Transparent,
                ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
                Width = 348,
                SizeToContent = SizeToContent.Height,
                ShowActivated = false,
                Title = "拾刻提醒",
                FontFamily = TextFace
            };
            AlignToDisplay(popup);
            SetTextQuality(popup, true);
            popup.Resources.MergedDictionaries.Add(ControlStyles);
            popup.Resources[KeyLight] = BrushOf(KeyLight);
            popup.Resources[Accent] = BrushOf(Accent);
            var hint = preview ? "提醒预览" : kind == TimerRules.Advance ? "即将开始"
                : kind == TimerRules.Snoozed ? "再次提醒" : "到时间了";
            var top = Split(Row(Mark(22).Space(0, 0, 7), LabelText(hint, 13, Accent, true), LabelText(When(p.At), 12, Dim).Space(8)), Small("关闭", Symbol.Close, popup.Close));
            var title = DescriptionText(p.Title, 16, Ink);
            title.FontWeight = FontWeights.SemiBold;
            title.MaxHeight = 78;
            void Respond(bool finish)
            {
                if (preview || !Data.Items.Contains(p))
                {
                    popup.Close();
                    return;
                }
                var change = history.Begin(Data, finish ? "完成任务" : "稍后提醒");
                if (finish)
                    p.MarkDone(true, DateTime.Now);
                else
                    TimerRules.Hold(p, DateTime.Now);
                if (change.Commit(Save, RestoreAlarm(p.Id, kind)))
                {
                    if (popup.IsVisible)
                        popup.Close();
                    RefreshConversation();
                }
            }
            var delay = ActionButton("稍后 10 分钟", Symbol.None, () => Respond(false));
            var done = ActionButton("完成", Symbol.Check, () => Respond(true), true);
            var content = Card(Stack(top, Stack(title, PlaceLine(p)).Space(0, 10, 0, 13),
                Equal(delay.Space(0, 0, 5), done.Space(4))), "White", 13, 14).Space(8, 8, 8, 8);
            content.BorderBrush = BrushOf(Outline);
            content.BorderThickness = new Thickness(1);
            var work = SystemParameters.WorkArea;
            popup.Content = content;
            popup.Left = work.Right - popup.Width - 9;
            popup.Loaded += (s, e) => { popup.Top = Math.Max(work.Top + 5, work.Bottom - popup.ActualHeight - 12 - (OpenAlarms > 0 ? (OpenAlarms - 1) % 3 : 0) * 192); };
            popup.Closed += (s, e) => alarms.Remove(p.Id);
            if (!preview)
                alarms[p.Id] = popup;
            popup.Show();
            if (sound && Data.Sound)
                SystemSounds.Exclamation.Play();
        }
    }
}
