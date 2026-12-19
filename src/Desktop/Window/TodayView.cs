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
        private Action<DateTime> updateToday;

        // 时钟走动只更新倒计时和进度条。跨过任务边界时只重建列表，保留 AI 输入焦点。
        private void TodayView()
        {
            var body = Stack();
            var scroll = Scroll(body.Space(15, 0, 15, 12));
            ContentArea(scroll);
            DateTime rendered = default;
            DateTime boundary = default;
            bool compact = false, hideHeading = false;
            Action<DateTime> tick = null;
            updateToday = now =>
            {
                if (now >= boundary || now < rendered)
                {
                    rendered = now;
                    var today = TodayAgenda.Read(Data, now);
                    boundary = today.Active.Select(p => p.At.Value.AddMinutes(p.Minutes))
                        .Concat(today.Upcoming.Select(p => p.At.Value)).Append(now.Date.AddDays(1)).Min();
                    body.Children.Clear();
                    tick = DrawToday(body, today, now, compact, hideHeading);
                    scroll.ScrollToTop();
                }
                tick?.Invoke(now);
            };
            scroll.SizeChanged += (s, e) =>
            {
                bool tight = e.NewSize.Height < 205;
                bool small = e.NewSize.Height < 146;
                if ((tight == compact && small == hideHeading) || panel != "home" || tab != TodayTab)
                    return;
                compact = tight;
                hideHeading = small;
                boundary = default;
                updateToday?.Invoke(LocalTime());
            };
            updateToday(LocalTime());
        }

        private Action<DateTime> DrawToday(StackPanel body, TodayAgenda today, DateTime now, bool compact, bool hideHeading)
        {
            var phase = today.Current != null ? "进行中" : today.Next != null ? "下一项" :
                today.Overdue.Any() ? "待收尾" : "今天";
            var total = LabelText($"已完成 {today.Completed} / {today.Total}", 12, Dim, true);
            var dot = Card(null, Accent, 4);
            dot.Width = dot.Height = 7;
            var heading = Row(dot.Space(0, 0, 7),
                LabelText(phase, 13, Accent, true));
            Action<DateTime> tick = null;
            var focus = today.Current ?? today.Next;
            if (!hideHeading || focus == null)
                body.Children.Add(Split(heading, total).Space(2, 11, 2, 8));
            if (focus != null)
            {
                body.Children.Add(FocusCard(focus, today, compact, hideHeading, out tick));
                if (today.Active.Count > 1)
                    AddSection("同时进行", today.Active.Skip(1));
                AddSection(today.Current != null ? "接下来" : "稍后", today.Upcoming.Where(p => p != focus));
            }
            else if (!today.Overdue.Any())
            {
                var headingText = today.Total > 0 ? "今天的安排都完成了" : "今天还没有安排";
                var future = AgendaItems(0).FirstOrDefault(p => p.At >= now.Date.AddDays(1));
                var empty = Stack(LabelText(headingText, 17, Ink, true),
                    DescriptionText(future == null ? "可以从下方添加一件想做的事。" : "下一次安排", 12).Space(0, 7));
                if (future != null)
                {
                    empty.Children.Add(LabelText(Day(future.At.Value), 13, Accent, true).Space(0, 6));
                    empty.Children.Add(TodayLine(future, false));
                }
                body.Children.Add(Card(empty, Pale, 13, 15));
            }
            AddSection("已过时间 · 未完成", today.Overdue, true);
            return tick;

            void AddSection(string title, System.Collections.Generic.IEnumerable<Plan> entries, bool late = false)
            {
                bool first = true;
                foreach (var item in entries)
                {
                    if (first)
                        body.Children.Add(LabelText(title, 12, late ? Sun : Dim, true).Space(2, 12, 0, 3));
                    else
                        body.Children.Add(Line());
                    body.Children.Add(TodayLine(item, late));
                    first = false;
                }
            }
        }

        private FrameworkElement TodayLine(Plan item, bool late)
        {
            var time = LabelText(item.At.Value.ToString("HH:mm"), 14, late ? Sun : Accent, true);
            var name = Stack(LabelText(item.Title, 14, Ink, true), PlaceLine(item));
            var content = Split(time.Space(0, 0, 13), name, false).Space(0, 8, 0, 8);
            var open = ButtonFor("查看 " + item.Title, content, () => Edit(item), "Transparent", -1, 2);
            open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            open.Tool(ItemDescription(item) + "\n点击修改时间与详情");
            var action = late ? Small("完成 " + item.Title, "\uE739", () => ToggleDone(item), Sun) :
                Small("调整 " + item.Title, "\uE76C", () => Edit(item));
            return Split(open, action);
        }

        private FrameworkElement FocusCard(Plan item, TodayAgenda today, bool compact, bool hideHeading, out Action<DateTime> tick)
        {
            bool active = today.Current != null;
            DateTime start = item.At.Value;
            DateTime end = start.AddMinutes(item.Minutes);
            string range = $"{start:HH:mm} – " + (end.Date == start.Date ? "" : "次日 ") + $"{end:HH:mm}";
            var remaining = LabelText("", compact ? 12 : 14, Accent, true);
            var title = LabelText(item.Title, compact ? 15 : 19, Ink, true);
            var time = Split(compact ? title : LabelText(range, 13, Dim, true), remaining.Space(5));
            string place = string.IsNullOrWhiteSpace(item.Location) ? "" : " · " + item.Location;
            FrameworkElement info;
            if (compact)
                info = Split(LabelText(range + place, 11, Dim),
                    LabelText(hideHeading ? $"已完成 {today.Completed} / {today.Total}" : "", 11, Dim).Space(4));
            else
                info = Stack(title, PlaceLine(item));
            var details = ButtonFor("查看 " + item.Title, info,
                () => Edit(item), "Transparent", -1, 0).Tool(ItemDescription(item));
            details.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var content = Stack(time, compact ? details : details.Space(0, 5, 0, 6));
            var percent = LabelText("", 12, Accent, true);
            var bar = Card(null, radius: 4);
            bar.Background = BrushOf(Accent);
            bar.Height = 6;
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            var track = Card(bar, TrackColor, 4);
            double progress = 0;
            track.SizeChanged += (s, e) => bar.Width = e.NewSize.Width * progress;
            if (active)
                content.Children.Add(Split(track, percent.Space(10)));
            tick = now =>
            {
                var delta = (active ? end : start) - now;
                int seconds = Math.Max(0, (int)Math.Ceiling(delta.TotalSeconds));
                string length = seconds >= 3600 ? $"{seconds / 3600} 小时 {seconds / 60 % 60} 分" :
                    $"{seconds / 60:D2}:{seconds % 60:D2}";
                remaining.Text = active ? "剩余 " + length : length + " 后开始";
                if (!active)
                    return;
                progress = today.Progress(now);
                bar.Width = track.ActualWidth * progress;
                percent.Text = (int)(100 * progress) + "%";
                AutomationProperties.SetName(track, "已用时间 " + percent.Text);
            };

            var feedback = DescriptionText("", 12, Sun);
            feedback.Visibility = Visibility.Collapsed;
            void Delay()
            {
                var now = LocalTime();
                var baseline = start > now ? start : now;
                var later = baseline.AddMinutes(10);
                if (MoveOnce(item, later, now, out var result))
                {
                    ShowFeedback(result);
                    Home();
                    return;
                }
                feedback.Text = result;
                feedback.Visibility = Visibility.Visible;
            }
            var complete = ActionButton("完成", "\uE73E", () => ToggleDone(item), true, 34);
            var delay = ButtonFor("推迟 10 分钟", LabelText("+10 分钟", 13, Ink, true), Delay, Raised, 34, 2)
                .Tool(active ? "从现在起推迟 10 分钟，保留完整时长" : "向后移动 10 分钟，仅改本次");
            var edit = ButtonFor("重新安排", LabelText("重新安排", 13, Ink, true), () => Edit(item), Raised, 34, 2);
            if (compact)
                complete.Height = delay.Height = edit.Height = 28;
            content.Children.Add(Equal(complete.Space(0, 0, 4), delay.Space(2, 0, 2), edit.Space(4)).Space(0, compact ? 3 : 9));
            content.Children.Add(feedback.Space(0, 5));
            return Card(content, Pale, 14, compact ? 6 : 13).Space(0, compact ? 4 : 0);
        }

        private bool MoveOnce(Plan item, DateTime start, DateTime now, out string message)
        {
            var change = history.Begin(Data, "改期");
            if (!Data.TryMoveOne(item, start, now, out message))
                return false;
            if (change.Commit(Save))
                return true;
            message = "未能保存，已恢复原时间";
            return false;
        }
    }
}
