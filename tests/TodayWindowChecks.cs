using System;
using System.IO;
using System.Linq;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Shike
{
    static partial class Check
    {
        private static void TodayWindowChecks()
        {
            var file = Path.Combine(Path.GetTempPath(), "shike-today-" + Guid.NewGuid().ToString("N") + ".bin");
            var book = new Journal { Sound = false, Pin = false, ShowAssistant = false };
            var time = DateTime.Today.AddHours(15).AddMinutes(25);
            Plan Add(string title, string place, int offset, int length)
            {
                var item = new Plan { Title = title, Minutes = length, Category = "科研", Location = place };
                item.SetStart(time.AddMinutes(offset), time);
                book.Items.Add(item);
                return item;
            }
            Add("查看实验进度", "", -190, 20).MarkDone(true, time);
            Add("校对图表", "", -105, 35).MarkDone(true, time);
            var writing = Add("整理实验数据", "科研楼 302", -25, 60);
            var meeting = Add("讨论论文修改意见", "图书馆 · 二楼研讨室", 95, 40);
            Add("跑步训练", "体育馆", 335, 30);
            var win = new Desk(book, () => Vault.Save(file, book)) { LocalTime = () => time };
            win.Show();
            bool Sees(string text)
            {
                win.UpdateLayout();
                return Elements(win).OfType<TextBlock>().Any(t => t.Text.Contains(text));
            }
            var start = time;
            try
            {
                Click(win, "今日执行");
                Must(Sees("已完成 2 / 5") && Sees("41%") && Sees("剩余 35:00") && Sees("科研楼 302") && Sees("图书馆"), "today clock, progress and venues");
                var dial = Elements(win).OfType<ScheduleDial>().Single();
                Must(Math.Abs(dial.Progress - 25.0 / 60) < .0001 && dial.ActualWidth == dial.ActualHeight,
                    "dial matches elapsed time and stays round");
                Must(win.UseLayoutRounding && win.SnapsToDevicePixels
                    && TextOptions.GetTextFormattingMode(win) == TextFormattingMode.Ideal, "render labels and align to the current display");
                Must(Elements(win).OfType<System.Windows.UIElement>().Where(e => e.Effect != null)
                    .All(e => e is Border border && border.Child == null && !border.IsHitTestVisible),
                    "shadow effects never rasterize the visible content");
                using (var tray = Desk.TrayIcon())
                    Must(tray.Size == System.Windows.Forms.SystemInformation.SmallIconSize, "native tray icon size");
                Shot(win, "today");
                foreach (double scale in new[] { 1.0, 1.25, 1.5 })
                    Shot(win, "today-" + (int)(scale * 100), scale);
                Click(win, "完成");
                Must(writing.Done && Sees("已完成 3 / 5") && Sees("后开始"), "complete from focus");
                Must(Elements(win).OfType<Grid>().Any(e => AutomationProperties.GetName(e) == "开始时间 17:00"),
                    "upcoming dial reads the next start time");
                Shot(win, "upcoming");
                Click(win, "撤销");
                Must(!writing.Done && Sees("进行中"), "undo completion from focus");
                var original = writing.At;
                Click(win, "推迟 10 分钟");
                Must(writing.At == time.AddMinutes(10) && writing.Fired < TimerRules.Due, "reschedule and re-arm");
                Click(win, "撤销");
                Must(writing.At == original, "restore original time");
                Click(win, "重新安排");
                NamedField(win, "地点").Text = "主楼";
                Click(win, "保存修改");
                Must(writing.Location == "主楼" && Sees("进行中"), "edit keeps focus mode");
                Click(win, "撤销");
                Must(writing.Location == "科研楼 302", "restore location");
                Click(win, "展开 AI 对话");
                var draft = NamedField(win, "日程对话");
                dial = Elements(win).OfType<ScheduleDial>().Single();
                draft.Text = "这句还没写完";
                time = time.AddSeconds(1);
                win.RefreshTime();
                Must(Sees("剩余 34:59"), "second tick");
                Must(dial == Elements(win).OfType<ScheduleDial>().Single() && dial.Progress > 25.0 / 60,
                    "update the dial without rebuilding the window");
                time = meeting.At.Value;
                win.RefreshTime();
                Must(Sees("已过时间") && Sees("剩余 40:00") && draft == NamedField(win, "日程对话"), "advance without replacing text input");
                Click(win, "完成 整理实验数据");
                Must(!win.TryUndoKey(Key.Z, ModifierKeys.Control, draft) && writing.Done, "respect native text undo");
                Must(win.TryUndoKey(Key.Z, ModifierKeys.Control, win), "Ctrl+Z handles schedule outside text input");
                Must(!writing.Done && NamedField(win, "日程对话").Text == draft.Text, "clear overdue and undo without losing message");
                time = start;
                win.RefreshTime();
                Must(Sees("剩余 35:00"), "readjust after computer clock rolls back");
                Click(win, "提醒设置");
                Click(win, "外观设置");
                Click(win, "深色");
                Click(win, "靛蓝");
                win.UpdateLayout();
                var slider = Elements(win).OfType<Slider>().Single();
                slider.Value = 85;
                Must(TextOptions.GetTextRenderingMode(slider) == TextRenderingMode.Grayscale,
                    "avoid colored fringes on a translucent window");
                var saved = Vault.Load(file);
                Must(saved.DarkMode && saved.PreferToday && saved.OpacityPercent == 85 && saved.ThemeIndex == 1 && win.Opacity == .85, "appearance and preferred mode persist");
                slider.Value = 100;
                Must(RenderOptions.GetClearTypeHint(slider) == ClearTypeHint.Enabled ||
                    Elements(win).OfType<Border>().Any(b => RenderOptions.GetClearTypeHint(b) == ClearTypeHint.Enabled),
                    "opaque surface opts into native text rendering");
                Shot(win, "appearance");
                time = time.AddSeconds(6);
                Click(win, "返回浮窗");
                Must(((SolidColorBrush)NamedField(win, "日程对话").Background).Color.R < 80 && Sees("进行中"), "dark input background");
                NamedField(win, "日程对话").Clear();
                Shot(win, "today-dark");
                win.Width = 352;
                win.Height = 480;
                Shot(win, "today-small", 1.5);
                Must(!Elements(win).OfType<ScheduleDial>().Any() && Sees("41%"),
                    "compact window keeps the progress percentage without squeezing in a dial");
                var finish = Elements(win).OfType<Button>().Single(b => AutomationProperties.GetName(b) == "完成");
                var bottom = finish.TranslatePoint(new System.Windows.Point(0, finish.ActualHeight), win).Y;
                var footer = Elements(win).OfType<Button>().Single(b => AutomationProperties.GetName(b) == "导入图片");
                Must(bottom < footer.TranslatePoint(new System.Windows.Point(), win).Y, "all focus actions visible above small-window chat");
                Click(win, "重新安排");
                Shot(win, "edit-dark");
                void WaitForLayout() => win.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                WaitForLayout();
                var datePicker = Elements(win).OfType<DatePicker>().Single();
                datePicker.IsDropDownOpen = true;
                WaitForLayout();
                var datePopup = (System.Windows.Controls.Primitives.Popup)datePicker.Template.FindName("PART_Popup", datePicker);
                Must(datePicker.IsDropDownOpen && datePopup.IsOpen && datePicker.SelectedDate == time.Date, "themed date popup");
                datePicker.IsDropDownOpen = false;
                WaitForLayout();
                var mode = Elements(win).OfType<ComboBox>().First();
                mode.IsDropDownOpen = true;
                WaitForLayout();
                Must(mode.IsDropDownOpen, "themed options menu opens");
                Must(mode.ItemContainerGenerator.ContainerFromIndex(0) is ComboBoxItem row && row.ActualHeight > 0, "themed choices rendered");
                mode.IsDropDownOpen = false;
                Click(win, "返回");
                Click(win, "日历");
                var nextMonday = Period.Start(DateTime.Today, SpanKind.Week).AddDays(7);
                var weekly = new Plan { Title = "组会", Pattern = Repeat.Weekly, Lead = 15, Location = "会议室" };
                weekly.SetStart(nextMonday.AddHours(19), DateTime.Now);
                book.Items.Add(weekly);
                book.StartSeries(weekly, DateTime.Now);
                Click(win, "下一周");
                var day = nextMonday.AddDays(1);
                Must(win.MoveWeekItem(weekly, day) && weekly.At == day.AddHours(19) && weekly.OriginalAt == nextMonday.AddHours(19), "move one weekly card");
                Must(book.Series.Single().Template.At == weekly.OriginalAt && weekly.Location == "会议室", "preserve rule and details");
                Must(!win.MoveWeekItem(weekly, DateTime.Today.AddDays(-1)), "week protects past");
                Click(win, "撤销");
                Must(weekly.At == nextMonday.AddHours(19), "undo from calendar");
                Click(win, "本周");
                Shot(win, "week-dark");
                Click(win, "可用时间");
                win.UpdateLayout();
                var hours = book.Hours[0];
                Elements(win).OfType<TextBox>().First().Text = "13:00-15:00";
                Click(win, "保存时段");
                Must(book.Hours[0] == "13:00-15:00", "new working hours");
                Click(win, "撤销");
                Must(book.Hours[0] == hours, "undo availability change");
                Click(win, "返回");
                Click(win, "提醒设置");
                Click(win, "外观设置");
                Click(win, "恢复默认");
                Must(!book.DarkMode && book.ThemeIndex == 0 && book.OpacityPercent == 100, "reset appearance");
                Click(win, "返回浮窗");
                Click(win, "日程");
                Must(!book.PreferToday, "choose classic default");
                win.Import("明天15:00开会\n后天16:00交材料");
                Must(book.Items.Count(p => !p.Planned) == 2, "import for undo");
                Click(win, "撤销");
                Must(book.Items.All(p => p.Planned), "one-step manual import undo");
            }
            finally
            {
                win.Close();
                foreach (var path in new[] { file, file + ".old", file + ".tmp" })
                    if (File.Exists(path))
                        File.Delete(path);
            }
        }
    }
}
