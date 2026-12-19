using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private void Routines()
        {
            Reset("routines");
            Bar("周期计划", ShowCalendar, UndoButton().Space(0, 0, 12));
            var now = DateTime.Now;
            Data.EnsureSeries(now.Date, 28, now);
            var text = Field(routineText);
            text.TextChanged += (s, e) => routineText = text.Text;
            AutomationProperties.SetName(text, "周期要求");
            var error = DescriptionText("", 12, Sun);
            var identify = ActionButton("识别并核对", Symbol.None, () =>
            {
                if (string.IsNullOrWhiteSpace(text.Text))
                {
                    error.Text = "请先填写一条安排。";
                    return;
                }
                var proposed = ChatParser.Parse(text.Text, DateTime.Now);
                if (proposed.Pattern == Repeat.Once || !proposed.At.HasValue || proposed.Uncertain)
                {
                    error.Text = "未识别出长期安排，请明确频率和时间，或使用手动添加。";
                    return;
                }
                proposed.Source = "周期计划";
                proposed.Lead = 0;
                Edit(proposed, backToCalendar: true);
            }, true);
            var manual = ActionButton("手动添加", Symbol.Add, () =>
                Edit(new Plan { Pattern = Repeat.Weekly }, backToCalendar: true));
            var actions = Row(identify, manual.Space(7));
            var form = Stack(LabelText("添加长期安排", 16, Ink, true),
                DescriptionText("输入一条安排，例如“每周三下午两点读书会”。本机识别，核对后才会写入。", 12).Space(0, 5),
                ResponsivePair(text, actions, 455, 8).Space(0, 12), error.Space(0, 4));
            DockIn(form.Space(23, 2, 23, 10), Dock.Top);
            DockIn(Split(LabelText($"进行中   {Data.Series.Count}", 15, Ink, true),
                LabelText("单独改期请点周视图中的那一次", 12, Dim)).Space(23, 0, 23, 10), Dock.Top);
            var entries = Stack();
            foreach (var rule in Data.Series.OrderBy(s => Data.NextOccurrence(s, now)?.At))
                entries.Children.Add(SeriesRow(rule, now).Space(0, 0, 4, 9));
            if (Data.Series.Count == 0)
                entries.Children.Add(Card(DescriptionText("这里会列出每天、每周和周一至周五的长期计划。可以跳过一次、修改后续或停止重复。"), Pale, 12, 18));
            ContentArea(Scroll(entries.Space(23, 0, 18, 18)));
        }

        private FrameworkElement SeriesRow(ScheduleSeries rule, DateTime now)
        {
            var seed = rule.Template;
            var next = Data.NextOccurrence(rule, now);
            string frequency = seed.Pattern == Repeat.Weekly
                ? "每周" + Weekdays[Availability.DayIndex(seed.At.Value)] : ScheduleSeries.Label(seed.Pattern);
            string alarm = seed.Silent ? "不提醒" : seed.Lead == 0 ? "到点提醒" : $"提前 {seed.Lead} 分钟及到点提醒";
            var info = Stack(LabelText(seed.Title, 15, Ink, true),
                PlaceLine(seed),
                LabelText($"{frequency} {seed.At:HH:mm} · {seed.Minutes} 分钟 · {alarm}", 13, Accent).Space(0, 5),
                LabelText(next == null ? "近期没有待办" : "下一次  " + When(next.At), 12, Dim).Space(0, 5));
            var skip = ActionButton("跳过一次", Symbol.None, () =>
            {
                if (!Confirm($"跳过 {When(next.At)} 的「{seed.Title}」？其他日期保持不变。"))
                    return;
                var change = history.Begin(Data, "跳过一次");
                Data.RemoveOne(next);
                change.Commit(Save);
                Routines();
            });
            skip.IsEnabled = next != null;
            var edit = ActionButton("修改后续", Symbol.None, () =>
            {
                DateTime start = ScheduleSeries.Dates(seed, DateTime.Today, 8).FirstOrDefault(t => t > DateTime.Now);
                var replacement = new Plan
                {
                    Title = seed.Title,
                    At = start == default ? seed.At : start,
                    Category = seed.Category,
                    Pattern = seed.Pattern,
                    Minutes = seed.Minutes,
                    Lead = seed.Lead,
                    Silent = seed.Silent,
                    Source = "周期计划",
                    Location = seed.Location,
                    Note = seed.Note
                };
                Edit(replacement, replacing: rule);
            });
            var stop = ButtonFor("停止重复", LabelText("停止重复", 13, Sun, true), () =>
            {
                if (!Confirm($"停止「{seed.Title}」的后续重复和提醒？过去与已完成的记录保留。"))
                    return;
                var change = history.Begin(Data, "停止重复");
                Data.StopSeries(seed.Id, DateTime.Now);
                change.Commit(Save);
                Routines();
            }, Sand, 37);
            var actions = Row(skip, edit.Space(6), stop.Space(6));
            actions.VerticalAlignment = VerticalAlignment.Center;
            return Card(ResponsivePair(info, actions, 512), Pale, 12, 12);
        }

        private bool Confirm(string text) => MessageBox.Show(this, text, "周期计划",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }
}
