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
                    active ? Accent : "Transparent", 28, 17);
                switches.Children.Add(button);
            }
            clock = LabelText(DateTime.Now.ToString("HH:mm:ss"), 13, Dim);
            clock.ToolTip = "跟随 Windows 系统时间";
            return Row(clock.Space(0, 0, 16), Card(switches, "#EDF2F4", 10, 2).Space(0, 0, 10));
        }

        private void ShowCalendar()
        {
            int height = calendarSpan == SpanKind.Week ? 660 : 732;
            if (ShowAssistant)
                height += HasChatReply ? 246 : 122;
            OpenWidePage("calendar", 1090, height);
            lastCalendarDay = DateTime.Today;
            // 查看其他月份、单次改期或切换 AI 面板，不会改变年历默认的电脑月份基准。
            var focus = calendarSpan == SpanKind.Year ? lastCalendarDay.AddMonths(yearMonthOffset) : calendarDate;
            var start = Period.Start(focus, calendarSpan);
            var end = Period.Shift(start, calendarSpan);
            // 周视图提供单次编辑，因此只为这七天准备实际记录。
            if (calendarSpan == SpanKind.Week)
                Data.EnsureSeries(start, 7, DateTime.Now);
            var entries = Data.InRange(start, end).OrderBy(x => x.At).ToList();
            Bar("日程计划", Home, SpanSwitch());
            CalendarHeading(start, end, entries);

            string hint = calendarSpan == SpanKind.Year
                ? yearMonthOffset == 0 ? "前 5 个月、本月、后 6 个月。点月份查看月历，深绿色标出今天。"
                    : "正在浏览其他月份。AI 和自动排程仍以电脑当前月为准。" :
                calendarSpan == SpanKind.Month ? "点日期查看当周的全部安排。悬停可查看当天详情。" :
                "点日程可改期，点日期下方的加号可新建。固定事项不会因重排而移动。";
            void AddTask()
            {
                var draft = new Plan();
                if (calendarSpan != SpanKind.Year && calendarDate > DateTime.Today)
                    draft.At = calendarDate.AddHours(9);
                Edit(draft, backToCalendar: true);
            }
            var bar = Split(LabelText(hint, 12, Dim),
                Row(ChatToggle(), ActionButton("新增任务", "\uE710", AddTask, true).Space(8)));
            DockIn(Stack(bar, ShowAssistant ? ChatBox(true).Space(0, 5) : null).Space(22, 10, 23, 15), Dock.Bottom);
            if (calendarSpan == SpanKind.Week)
                WeekColumns(start, entries);
            else
                CalendarOverview(start, entries);
        }

        private void CalendarHeading(DateTime start, DateTime end, List<Plan> entries)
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
            var previous = Small("上一" + step, "\uE76B", () => Move(-1));
            var next = Small("下一" + step, "\uE76C", () => Move(1));
            var today = ButtonFor(reset, LabelText(reset, 12, Accent, true), OpenCalendar, Pale, 30);
            var heading = Row(LabelText(caption, 20, Ink, true), previous.Space(16), today.Space(4, 0, 4), next);
            var actions = Row(ActionButton("周期计划", "", Routines).Space(0, 0, 8),
                ActionButton("AI 计划", "", () => OpenAiPlanner()).Space(0, 0, 8),
                ActionButton("可用时间", "\uE823", HoursEditor).Space(0, 0, 8),
                ActionButton("导入计划", "\uE8E5", ChoosePlan).Space(0, 0, 8),
                ActionButton("自动排程", "\uE768", PreviewSchedule, true));
            var tools = Split(heading, actions);
            tools.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tools.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tools.SizeChanged += (s, e) =>
            {
                bool narrow = e.NewSize.Width < 918;
                Grid.SetColumnSpan(heading, narrow ? 2 : 1);
                Grid.SetColumn(actions, narrow ? 0 : 1);
                Grid.SetColumnSpan(actions, narrow ? 2 : 1);
                Grid.SetRow(actions, narrow ? 1 : 0);
                actions.Margin = new Thickness(0, narrow ? 6 : 0, 0, 0);
            };
            DockIn(tools.Space(23, 0, 23, 10), Dock.Top);

            int finished = entries.Count(x => x.Done);
            int minutes = entries.Where(x => x.Done).Sum(x => x.Minutes);
            var periodName = yearly ? "这 12 个月" : "本" + unit;
            var stats = LabelText($"{periodName}完成 {finished} / {entries.Count} 项    ·    完成项预计时长 {minutes} 分钟", 13, Dim);
            if (!string.IsNullOrEmpty(calendarFeedback))
            {
                stats.Text = calendarFeedback + "    ·    " + stats.Text;
                stats.Foreground = BrushOf(Accent);
                calendarFeedback = null;
            }
            int backlog = Data.Items.Count(x => !x.Planned && !x.Done);
            var inbox = ButtonFor("核对待办", LabelText($"待确认 {backlog} 项   ›", 13, backlog > 0 ? Sun : Accent, true),
                () => { tab = 1; Home(); }, backlog > 0 ? Sand : Pale, 31);
            DockIn(Split(stats, inbox).Space(24, 0, 23, 10), Dock.Top);
        }
    }
}
