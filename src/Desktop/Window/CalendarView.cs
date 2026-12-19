using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private DateTime calendarDate = DateTime.Today;
        private SpanKind calendarSpan;
        private string calendarFeedback;
        private static readonly string[] Weekdays = { "一", "二", "三", "四", "五", "六", "日" };
        private static readonly string[] PlanningRanges = { "未来一周", "未来一个月", "年历剩余时间" };
        private static readonly string[] Units = { "周", "月", "年" };

        private DateTime lastCalendarDay;
        private int yearMonthOffset;

        private static string PlanningHint(DateTime now, SpanKind span) =>
            $"从现在排到 {Period.PlanningEnd(now, span).AddDays(-1):yyyy-MM-dd}（含当天）。";

        private void OpenCalendar() => Navigate(DateTime.Today, calendarSpan);

        private void Navigate(DateTime focus, SpanKind span)
        {
            if (focus.Year < 2000 || focus.Year > 2199)
                return;
            calendarDate = span == SpanKind.Year ? DateTime.Today : focus.Date;
            yearMonthOffset = 0;
            calendarSpan = span;
            ShowCalendar();
        }

        private FrameworkElement SpanSwitch()
        {
            var switches = Row();
            foreach (SpanKind scope in Enum.GetValues(typeof(SpanKind)))
            {
                bool active = scope == calendarSpan;
                string label = Units[(int)scope];
                var text = LabelText(label, 13, active ? "White" : Dim, true);
                var button = ButtonFor(label + "视图", text, () => Navigate(calendarDate, scope),
                    active ? Accent : "Transparent", 28, 12);
                switches.Children.Add(button);
            }
            clock = LabelText(DateTime.Now.ToString("HH:mm:ss"), 13, Dim);
            clock.ToolTip = "跟随 Windows 系统时间";
            OnPaneSize(size => clock.Visibility = size.Width < 470 ? Visibility.Collapsed : Visibility.Visible);
            return Row(UndoButton().Space(0, 0, 8), clock.Space(0, 0, 14), Well(switches, 11, 2).Space(0, 0, 5));
        }

        private void ShowCalendar()
        {
            Reset("calendar");
            lastCalendarDay = DateTime.Today;
            // 查看其他月份、单次改期或切换 AI 面板，不会改变年历默认的电脑月份基准。
            var focus = calendarSpan == SpanKind.Year ? lastCalendarDay.AddMonths(yearMonthOffset) : calendarDate;
            var start = Period.Start(focus, calendarSpan);
            var end = Period.Shift(start, calendarSpan);
            // 周视图提供单次编辑，因此只为这七天准备实际记录。
            if (calendarSpan == SpanKind.Week)
                Data.EnsureSeries(start, 7, DateTime.Now);
            var entries = Data.InRange(start, end).OrderBy(x => x.At).ToList();
            Bar("日历", Home, SpanSwitch());
            var inbox = CalendarHeading(start, end, entries);

            string hint = calendarSpan == SpanKind.Year
                ? yearMonthOffset == 0 ? "前 5 个月、本月、后 6 个月。点月份查看月历，实色标出今天。"
                    : "正在浏览其他月份。AI 和自动排程仍以电脑当前月为准。" :
                calendarSpan == SpanKind.Month ? "点日期查看当周的全部安排。悬停可查看当天详情。" :
                "拖到其他日期可移动本次，保留时刻。点日程可改时间和详情。";
            void AddTask()
            {
                var draft = new Plan();
                if (calendarSpan != SpanKind.Year && calendarDate > DateTime.Today)
                    draft.At = calendarDate.AddHours(9);
                Edit(draft, backToCalendar: true);
            }
            var help = LabelText(hint, 12, Dim).Tool(hint);
            OnPaneSize(size => help.Visibility = size.Width < 636 ? Visibility.Collapsed : Visibility.Visible);
            var bar = Split(Split(inbox.Space(0, 0, 12), help, false),
                Row(ChatToggle(), ActionButton("新增任务", Symbol.Add, AddTask, true).Space(8)));
            DockIn(bar.Space(16, 6, 16, 8), Dock.Bottom);
            if (calendarSpan == SpanKind.Week)
                WeekColumns(start, entries);
            else
                CalendarOverview(start, entries);
        }

        private Button CalendarHeading(DateTime start, DateTime end, List<Plan> entries)
        {
            string unit = Units[(int)calendarSpan];
            bool yearly = calendarSpan == SpanKind.Year;
            string caption = yearly ? $"{start:yyyy 年 M 月}  —  {end.AddMonths(-1):yyyy 年 M 月}" :
                calendarSpan == SpanKind.Month ? start.ToString("yyyy 年 M 月") :
                start.ToString("yyyy 年 M 月 d 日") + "  —  " + end.AddDays(-1).ToString("M 月 d 日");
            void Move(int direction)
            {
                if (!yearly)
                {
                    Navigate(Period.Shift(calendarDate, calendarSpan, direction), calendarSpan);
                    return;
                }
                if (start.AddMonths(direction).Year < 2000 || end.AddMonths(direction - 1).Year > 2199)
                    return;
                yearMonthOffset += direction;
                ShowCalendar();
            }
            string step = yearly ? "月" : unit;
            string reset = yearly ? "回到本月" : "本" + unit;
            var previous = Small("上一" + step, Symbol.Left, () => Move(-1));
            var next = Small("下一" + step, Symbol.Right, () => Move(1));
            var today = ButtonFor(reset, LabelText(reset, 12, Accent, true), OpenCalendar, Pale, 30);
            var title = LabelText(caption, 18, Ink, true).Tool(caption);
            var heading = Split(title, Row(previous, today.Space(4, 0, 4), next));
            var nav = new[] { "周期计划", "AI 计划", "可用时间", "导入计划", "自动排程" };
            var brief = new[] { "周期", "AI 计划", "时段", "导入", "排程" };
            Action[] open = { Routines, () => OpenAiPlanner(), HoursEditor, ChoosePlan, PreviewSchedule };
            var labels = nav.Select((name, i) => LabelText(name, 12, i == 4 ? "White" : Ink, true)).ToArray();
            var actions = Equal(labels.Select((text, i) => ButtonFor(nav[i], text, open[i],
                i == 4 ? Accent : Inset, 31, 1).Tool(nav[i]).Space(i == 0 ? 0 : 4)).ToArray());
            var tools = ResponsivePair(heading, actions, 829, 7);
            int finished = entries.Count(x => x.Done);
            int minutes = entries.Where(x => x.Done).Sum(x => x.Minutes);
            var periodName = yearly ? "这 12 个月" : "本" + unit;
            var summary = $"{periodName}完成 {finished} / {entries.Count} 项    ·    完成项预计时长 {minutes} 分钟";
            var feedbackText = calendarFeedback;
            calendarFeedback = null;
            var stats = LabelText(feedbackText ?? summary, 12, feedbackText == null ? Dim : Accent).Tool(feedbackText ?? summary);
            OnPaneSize(size =>
            {
                bool small = size.Width < 470;
                title.Text = small && yearly ? $"{start:yy.MM} – {end.AddMonths(-1):yy.MM}" :
                    small && calendarSpan == SpanKind.Week ? $"{start:M 月 d 日} – {end.AddDays(-1):M 月 d 日}" : caption;
                title.FontSize = small ? 14 : 18;
                actions.Width = size.Width >= 861 ? 398 : double.NaN;
                for (int i = 0; i < labels.Length; i++)
                    labels[i].Text = small ? brief[i] : nav[i];
                stats.Visibility = size.Height < 364 && feedbackText == null ? Visibility.Collapsed : Visibility.Visible;
            });
            DockIn(Stack(tools, stats.Space(2, 6)).Space(16, 0, 16, 7), Dock.Top);
            int backlog = Data.Items.Count(x => !x.Planned && !x.Done);
            return ButtonFor("核对待办", LabelText($"待确认 {backlog}  ›", 12, backlog > 0 ? Sun : Accent, true),
                () => { tab = 1; Home(); }, backlog > 0 ? Sand : Pale, 30, 7);
        }
    }
}
