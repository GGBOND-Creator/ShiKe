using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private int mailTicks;

        private void ReceivePlans()
        {
            try
            {
                int count = Inbox.Receive(StoragePaths.InboxFolder, Data, Save);
                if (count == 0)
                    return;
                notice = "";
                if (tab != TodayTab)
                    tab = 1;
                Home();
                tray?.ShowBalloonTip(3000, "拾刻", $"收到 {count} 项计划，请到「日历 → 自动排程」预览。",
                    System.Windows.Forms.ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                notice = "计划暂未导入，请核对文件";
                if (status != null)
                    status.ToolTip = ex.Message;
                UpdateStatus();
            }
        }

        private void ChoosePlan()
        {
            var picker = new OpenFileDialog
            {
                Title = "导入日程计划或图片",
                Filter = $"计划或图片|*.md;{ImageInput.Filter}|Markdown 计划|*.md|图片|{ImageInput.Filter}",
                CheckFileExists = true
            };
            if (picker.ShowDialog(this) != true)
                return;
            if (ImageInput.Supports(picker.FileName))
            {
                OpenImageFile(picker.FileName);
                return;
            }

            try
            {
                var drafts = PlanFile.Load(picker.FileName);
                var change = history.Begin(Data, "导入计划");
                int count = Data.Import(drafts);
                if (count == 0)
                {
                    MessageBox.Show(this, "这份计划中的事项都已导入。", "拾刻");
                    return;
                }
                if (!change.Commit(Save))
                    return;
                PreviewSchedule(SpanKind.Year);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "无法导入计划", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void PreviewSchedule() => PreviewSchedule(calendarSpan);

        private void PreviewSchedule(SpanKind span)
        {
            Reset("schedule");
            Bar("排程预览", ShowCalendar);
            var now = DateTime.Now;
            var changes = Scheduler.Suggest(Data, now, span);
            int ready = changes.Count(p => p.Start.HasValue);
            int excluded = Data.Items.Count(p => !p.Done && !p.Planned && changes.All(c => c.Item != p));
            var range = Options(PlanningRanges, (int)span);
            range.Width = 115;
            range.SelectionChanged += (s, e) => PreviewSchedule((SpanKind)range.SelectedIndex);
            var explanation = DescriptionText(PlanningHint(now, span) + " 固定安排保持不变，范围外的事项保留原样。", 12);
            var content = Stack(Split(LabelText($"可安排 {ready} 项，未排入 {changes.Count - ready} 项", 15, Ink, true), range),
                explanation.Space(0, 5, 0, 12));

            if (excluded > 0)
                content.Children.Add(ButtonFor("查看待确认", LabelText($"另外 {excluded} 项需要单独核对   ›", 13, Sun, true),
                    () => { tab = 1; Home(); }, Sand, 35).Space(0, 0, 0, 9));

            foreach (var proposal in changes.OrderBy(x => x.Start ?? DateTime.MaxValue))
            {
                var item = proposal.Item;
                string summary = proposal.Start.HasValue ? When(proposal.Start) + " · " + item.Minutes + " 分钟" : proposal.Reason;
                string previous = item.Planned ? "原定 " + When(item.At) : item.Source;
                var lines = Stack(LabelText(item.Title, 14, Ink, true),
                    PlaceLine(item),
                    DescriptionText(summary, 13, proposal.Start.HasValue ? Accent : Sun).Space(0, 2),
                    LabelText(previous, 11, Dim).Space(0, 3)).Space(9, 8, 9, 8);
                var button = ButtonFor("查看 " + item.Title, lines, () => Edit(item, backToCalendar: true),
                    proposal.Start.HasValue ? Pale : Sand, -1, 0);
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                content.Children.Add(button.Space(0, 0, 0, 6));
            }
            if (changes.Count == 0)
                content.Children.Add(DescriptionText("没有需要改动的事项。新建任务时选择「找空档」，或导入带日期的 Markdown 计划。").Space(0, 10));

            var apply = ActionButton("确认安排", Symbol.Check, () =>
            {
                var change = history.Begin(Data, "自动排程");
                if (!Scheduler.TryApply(Data, changes, DateTime.Now, out string message, span))
                {
                    MessageBox.Show(this, message, "拾刻");
                    PreviewSchedule(span);
                    return;
                }
                if (!change.Commit(Save))
                    return;
                var date = changes.Where(c => c.Start.HasValue).Min(c => c.Start.Value.Date);
                calendarDate = date;
                ShowCalendar();
            }, true, 39);
            apply.IsEnabled = ready > 0;
            DockIn(Equal(ActionButton("返回日历", Symbol.None, ShowCalendar).Space(0, 0, 7), apply).Space(17, 10, 17, 15), Dock.Bottom);
            ContentArea(Scroll(content.Space(17, 3, 17, 10)));
        }

        private void HoursEditor()
        {
            Reset("hours");
            Bar("可用时间", ShowCalendar);
            var fields = Data.Hours.Select(s => Field(s, 33)).ToArray();
            var list = Stack(DescriptionText("留空表示休息。多个时段用空格分开，午饭、训练和睡眠时间留在时段外。", 12).Space(0, 0, 0, 10));
            for (int i = 0; i < 7; i++)
            {
                var label = LabelText("周" + Weekdays[i], 13, Ink, true).Space(0, 0, 10);
                fields[i].FontSize = 12;
                list.Children.Add(Split(label, fields[i], false).Space(0, 0, 0, 7));
            }

            var note = DescriptionText("", 12, Sun);
            var confirm = ActionButton("保存时段", Symbol.Check, () =>
            {
                for (int i = 0; i < 7; i++)
                {
                    try
                    {
                        Availability.Parse(fields[i].Text);
                    }
                    catch (FormatException ex)
                    {
                        note.Text = "周" + Weekdays[i] + "，" + ex.Message;
                        fields[i].Focus();
                        return;
                    }
                }
                var change = history.Begin(Data, "修改可用时间");
                Data.Hours = fields.Select(x => x.Text.Trim()).ToArray();
                if (change.Commit(Save))
                    ShowCalendar();
            }, true);
            DockIn(Stack(note.Space(0, 0, 0, 6), confirm).Space(17, 2, 17, 15), Dock.Bottom);
            ContentArea(Scroll(list.Space(17, 0, 17, 0)));
        }
    }
}
