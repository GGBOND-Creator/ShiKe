using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private static ComboBox Options(IEnumerable<string> choices, int index)
        {
            return new ComboBox
            {
                ItemsSource = choices.ToList(),
                SelectedIndex = index,
                Height = 32,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        private static FrameworkElement Labeled(string title, UIElement input) =>
            Stack(LabelText(title, 12, Dim, true).Space(0, 0, 0, 4), input).Space(0, 9);

        private void Edit(Plan item, string special = "", bool backToCalendar = false, ScheduleSeries replacing = null)
        {
            bool exists = Data.Items.Contains(item);
            bool occurrence = item.SeriesId != null;
            bool draft = replacing == null && !item.Planned && (exists || item.Source != "手动添加");
            tiny = false;
            Reset("edit");
            Action back = backToCalendar ? ShowCalendar : Home;
            if (replacing != null)
                back = Routines;
            Bar(replacing != null ? "修改后续安排" : occurrence ? "仅修改本次" : draft ? "核对待办" : exists ? "编辑日程" : "新建提醒", back);

            var title = Field(item.Title, 44);
            title.MaxLength = 130;
            title.TextWrapping = TextWrapping.Wrap;
            title.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            AutomationProperties.SetName(title, "日程标题");
            var location = Field(item.Location, 34);
            location.MaxLength = 240;
            AutomationProperties.SetName(location, "地点");
            var details = Field(item.Note, 74);
            details.TextWrapping = TextWrapping.Wrap;
            details.AcceptsReturn = true;
            details.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            details.VerticalContentAlignment = VerticalAlignment.Top;
            details.Padding = new Thickness(9, 6, 9, 6);
            details.MaxLength = 8000;
            AutomationProperties.SetName(details, "详细信息");
            var suggest = ChatParser.PreparationTitle(item.Note);
            bool allowPreparation = draft && suggest != "" && item.Title != suggest;
            var prepare = new CheckBox { Content = "另拟一条准备任务，放入「待确认」", FontSize = 12, IsChecked = false, Foreground = BrushOf(Accent) };

            var categories = new[] { "科研", "学习", "健身", "生活", "临时", "日常", item.Category }.Distinct().ToList();
            var category = Options(categories, categories.IndexOf(item.Category));
            var minutes = Field(item.Minutes.ToString(), 32);
            minutes.MaxLength = 3;

            bool flexibleDraft = !item.Planned && item.Flexible;
            var method = Options(item.Planned ? new[] { "固定开始", "允许重排" } : new[] { "固定开始", "找空档" }, item.Flexible ? 1 : 0);
            var repeat = Options(new[] { "仅这一次", "连续 7 天", "每周，共 4 次", "每周 · 长期", "每天 · 长期", "周一至周五" }, (int)item.Pattern);
            method.IsEnabled = !occurrence && replacing == null;
            repeat.IsEnabled = !exists || draft;

            var when = item.At ?? DateTime.Now.AddMinutes(30);
            if (flexibleDraft)
                when = item.Due ?? DateTime.Today.AddDays(1).AddHours(21);
            var date = new DatePicker
            {
                SelectedDate = when.Date,
                FontSize = 14,
                Height = 33,
                VerticalContentAlignment = VerticalAlignment.Center,
                Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN"),
                FirstDayOfWeek = DayOfWeek.Monday
            };
            date.DateValidationError += (s, e) => e.ThrowException = false;
            var clock = Field(when.ToString("HH:mm"), 33).Space(7);
            clock.Width = 93;
            clock.MaxLength = 5;
            var timeLabel = LabelText("", 12, Dim, true);
            var note = LabelText(special != "" ? special : item.Flag != "" ? item.Flag + "，请核对。" : item.At < DateTime.Now ? "原时间已过，请重新指定。" : "", 12, Sun);
            var offsets = new[] { -1, 0, 5, 15, 30, 60, 1440, item.Lead }.Distinct().OrderBy(n => n).ToList();
            var lead = Options(offsets.Select(n => n < 0 ? "不提醒" : n == 0 ? "仅到点" : n == 1440 ? "提前 1 天及到点" : "提前 " + n + " 分钟及到点"),
                offsets.IndexOf(item.Silent ? -1 : item.Lead));
            repeat.Width = 132;
            var origin = LabelText(item.Source, 11, Dim).Tool(item.Source);
            origin.MaxWidth = 190;
            var detailLabel = Split(LabelText("详细信息", 12, Dim, true), origin);
            var form = Stack(
                Labeled("要做什么", title),
                Equal(Labeled("安排方式", method).Space(0, 9, 6), Labeled("预计分钟", minutes).Space(0, 9, 6), Labeled("分类", category)),
                Split(timeLabel, LabelText("本机时间", 11, Dim)).Space(0, 9, 0, 4), Split(date, clock), note.Space(0, 2),
                Split(Labeled("提醒", lead).Space(0, 6, 7), Labeled("重复", repeat).Space(0, 6)),
                Labeled("地点（选填）", location),
                detailLabel.Space(0, 9, 0, 4), details,
                allowPreparation ? prepare.Space(0, 9) : null);

            var feedback = DescriptionText("", 12, Sun);
            string submitLabel = replacing != null ? "更新后续" : item.Planned ? "保存修改" : "确认提醒";
            var submit = ActionButton(submitLabel, Symbol.Check, SaveForm, true, 38);
            void UpdateMode()
            {
                bool find = !item.Planned && method.SelectedIndex == 1;
                timeLabel.Text = find ? "最晚完成时间" : "开始日期与时间";
                if (find)
                    repeat.SelectedIndex = 0;
                repeat.IsEnabled = (!exists || draft) && !find;
                submit.Content = LabelText(find ? "保存草稿并预览" : submitLabel, 13, "White", true);
                if (allowPreparation)
                    prepare.Visibility = find ? Visibility.Collapsed : Visibility.Visible;
            }
            method.SelectionChanged += (s, e) => UpdateMode();
            UpdateMode();

            void SaveForm()
            {
                string text = title.Text.Trim();
                if (text.Length == 0)
                {
                    feedback.Text = "请填写待办内容。";
                    title.Focus();
                    return;
                }
                if (!int.TryParse(minutes.Text, out int length) || length < 1 || length > 600)
                {
                    feedback.Text = "预计时长应为 1 到 600 分钟。";
                    return;
                }
                if (!date.SelectedDate.HasValue || date.SelectedDate.Value.Year > 2199)
                {
                    feedback.Text = "请选择有效日期。";
                    return;
                }
                DateTime start;
                try
                {
                    start = Availability.Clock(date.SelectedDate.Value, clock.Text.Trim().Replace('：', ':'));
                }
                catch (FormatException ex) { feedback.Text = ex.Message; return; }
                var now = DateTime.Now;
                int leadMinutes = offsets[lead.SelectedIndex];
                void UpdateDetails()
                {
                    item.Title = text;
                    item.Location = location.Text.Trim();
                    item.Note = details.Text;
                    item.Category = category.SelectedItem.ToString();
                }
                // 只编辑文字时保留完成时间、单次改期、已触发提醒及稍后提醒。
                if (exists && item.Planned && item.At.HasValue &&
                    start == item.At.Value.Date.AddHours(item.At.Value.Hour).AddMinutes(item.At.Value.Minute)
                    && length == item.Minutes && item.Flexible == (method.SelectedIndex == 1)
                    && leadMinutes == (item.Silent ? -1 : item.Lead))
                {
                    var detailsChange = history.Begin(Data, "编辑详情");
                    UpdateDetails();
                    if (detailsChange.Commit(Save))
                        back();
                    return;
                }
                if (start <= now)
                {
                    feedback.Text = "请选择未来的时间。";
                    return;
                }

                bool find = !item.Planned && method.SelectedIndex == 1;
                var cycle = (Repeat)repeat.SelectedIndex;
                bool ongoing = cycle == Repeat.Weekly || cycle == Repeat.Daily || cycle == Repeat.Weekdays;
                if (ongoing && !occurrence && cycle == Repeat.Weekdays && Availability.DayIndex(start) >= 5)
                {
                    feedback.Text = "首次日期请选择周一至周五。";
                    return;
                }
                if (replacing != null && !ongoing)
                {
                    feedback.Text = "请选择长期重复方式。";
                    return;
                }
                var dates = ongoing && !occurrence
                    ? ScheduleSeries.Dates(new Plan { At = start, Pattern = cycle }, start, Period.Days(start, SpanKind.Year))
                    : item.RepeatAfter(start, cycle, now).Select(p => p.At.Value).Concat(new[] { start });
                if (!find && !AcceptConflicts(item, dates, length, replacing))
                    return;
                if (replacing != null && MessageBox.Show(this, "替换这一周期所有未完成的未来安排？已结束和已完成的记录保留。",
                    "更新周期计划", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                var change = history.Begin(Data, replacing != null ? "修改周期" : draft ? "确认日程" : exists ? "编辑日程" : "新增日程");
                UpdateDetails();
                item.Minutes = length;
                item.Silent = leadMinutes < 0;
                item.Lead = Math.Max(0, leadMinutes);
                item.Flexible = method.SelectedIndex == 1;
                item.Pattern = ongoing ? cycle : Repeat.Once;
                if (replacing != null)
                    Data.StopSeries(replacing.Template.Id, now);
                if (!exists)
                    Data.Items.Add(item);

                if (find)
                {
                    item.At = null;
                    item.Due = start;
                    if (item.Earliest >= start)
                        item.Earliest = null;
                    item.Flag = "待排程";
                    item.Uncertain = false;
                    if (change.Commit(Save))
                        PreviewSchedule();
                    return;
                }

                item.Earliest = item.Flexible ? start.Date : (DateTime?)null;
                item.Due = null;
                item.SetStart(start, now);
                if (ongoing && !occurrence)
                    Data.StartSeries(item, now);
                Data.Items.AddRange(item.RepeatAfter(start, cycle, now));
                if (allowPreparation && prepare.IsChecked == true)
                {
                    var before = start.AddDays(-1);
                    if (before <= now)
                        before = start.AddMinutes(-60);
                    Data.Items.Add(new Plan
                    {
                        Title = suggest,
                        Note = "准备事项 · " + text,
                        At = before > now ? before : (DateTime?)null,
                        Source = item.Source,
                        Flag = "准备时间待定",
                        Uncertain = true,
                        Category = item.Category
                    });
                }
                if (!change.Commit(Save))
                    return;
                tab = PreferredTab;
                if (backToCalendar)
                    calendarDate = start.Date;
                back();
            }

            var cancel = ActionButton(!exists ? "取消" : draft ? "忽略" : occurrence ? "跳过本次" : "删除", Symbol.None, () =>
            {
                if (exists)
                {
                    if (!draft && MessageBox.Show(this, "删除「" + item.Title + "」和它的提醒？", "拾刻",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return;
                    var change = history.Begin(Data, draft ? "忽略消息" : occurrence ? "跳过本次" : "删除日程");
                    Data.RemoveOne(item);
                    if (!change.Commit(Save))
                        return;
                }
                back();
            });
            cancel.Width = 85;
            DockIn(Stack(feedback.Space(0, 0, 0, 4), Split(cancel, submit.Space(8), false)).Space(17, 4, 17, 15), Dock.Bottom);
            var editor = Scroll(form.Space(18, 0, 18, 6));
            editor.SizeChanged += (s, e) =>
            {
                details.Height = Math.Max(74, Math.Min(300, e.NewSize.Height - 407));
            };
            ContentArea(editor);
            if (!exists && !draft)
                Dispatcher.BeginInvoke(new Action(() => title.Focus()));
        }

        private bool AcceptConflicts(Plan item, IEnumerable<DateTime> dates, int minutes, ScheduleSeries replacing)
        {
            var starts = dates.ToArray();
            var conflicts = Data.InRange(starts.Min().Date.AddDays(-1), starts.Max().Date.AddDays(2)).Where(x => x != item && !x.Done &&
                (replacing == null || x.SeriesId != replacing.Template.Id) &&
                starts.Any(t => Scheduler.Overlaps(x, t, minutes))).ToList();
            if (conflicts.Count == 0)
                return true;
            string names = string.Join("\n", conflicts.Take(3).Select(p => When(p.At) + "  " + p.Title));
            return MessageBox.Show(this, $"有 {conflicts.Count} 项时间重叠。仍要安排吗？\n\n{names}",
                "核对时间", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        }
    }
}
