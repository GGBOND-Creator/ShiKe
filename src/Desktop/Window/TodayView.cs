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
            var dot = Card(null, radius: 5);
            dot.Background = BrushOf(Accent);
            dot.Width = dot.Height = 8;
            var indicator = Card(dot, TrackColor, 7, 2);
            indicator.VerticalAlignment = VerticalAlignment.Center;
            var heading = Row(indicator.Space(0, 0, 7),
                LabelText(phase, 13, Accent, true));
            Action<DateTime> tick = null;
            var focus = today.Current ?? today.Next;
            if (!hideHeading || focus == null)
                body.Children.Add(Split(heading, total).Space(2, 12, 2, 8));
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
                if (future == null && !compact)
                {
                    empty.Children.Insert(0, Art().Middle().Space(0, 4, 0, 8));
                    foreach (FrameworkElement child in empty.Children)
                        child.Middle();
                    body.Children.Add(empty);
                }
                else
                    body.Children.Add(Lift(Card(empty, Raised, 13, 15)).Space(0, 1, 0, 5));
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
            var action = late ? Small("完成 " + item.Title, Symbol.Circle, () => ToggleDone(item), Sun) :
                Small("调整 " + item.Title, Symbol.Right, () => Edit(item));
            return Split(open, action);
        }

        private FrameworkElement FocusCard(Plan item, TodayAgenda today, bool compact, bool hideHeading, out Action<DateTime> tick)
        {
            bool active = today.Current != null;
            DateTime start = item.At.Value;
            DateTime end = start.AddMinutes(item.Minutes);
            string range = $"{start:HH:mm} – " + (end.Date == start.Date ? "" : "次日 ") + $"{end:HH:mm}";
            var remaining = LabelText("", compact ? 12 : 15, DialLight, true);
            var title = LabelText(item.Title, compact ? 15 : 20, "White", true);
            var percent = LabelText("", compact ? 11 : 17, "White", true);
            var content = Stack();
            Button Details(FrameworkElement info)
            {
                var button = ButtonFor("查看 " + item.Title, info,
                    () => Edit(item), "Transparent", -1, 0).Tool(ItemDescription(item));
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                return button;
            }

            Action<double> drawProgress;
            if (compact)
            {
                string place = string.IsNullOrWhiteSpace(item.Location) ? "" : " · " + item.Location;
                var info = Split(LabelText(range + place, 11, DialText),
                    LabelText(hideHeading ? $"已完成 {today.Completed} / {today.Total}" : "", 11, DialText).Space(4));
                content.Children.Add(Details(Stack(Split(title, remaining.Space(5)), info)));
                var bar = Card(null, DialLight, 3);
                bar.HorizontalAlignment = HorizontalAlignment.Left;
                var track = Card(bar, "#36FFFFFF", 3);
                track.Height = 5;
                double progress = 0;
                track.SizeChanged += (s, e) => bar.Width = e.NewSize.Width * progress;
                if (active)
                    content.Children.Add(Split(track, percent.Space(8)));
                drawProgress = value =>
                {
                    progress = value;
                    bar.Width = track.ActualWidth * progress;
                    AutomationProperties.SetName(track, "已用时间 " + percent.Text);
                };
            }
            else
            {
                var dial = new ScheduleDial(active ? (DateTime?)null : start);
                var gauge = new Grid();
                gauge.Children.Add(dial);
                if (active)
                    gauge.Children.Add(percent.Middle());
                else
                    AutomationProperties.SetName(gauge, "开始时间 " + start.ToString("HH:mm"));
                var hours = Row(Glyph(Symbol.Clock, 14, DialText).Space(0, 0, 5), LabelText(range, 13, DialText, true));
                var info = Stack(hours, title.Space(0, 5), PlaceLine(item, DialText, DialText), remaining.Space(0, 7));
                info.VerticalAlignment = VerticalAlignment.Center;
                content.Children.Add(Split(Details(info), gauge.Space(6)));
                drawProgress = value =>
                {
                    dial.Progress = value;
                    AutomationProperties.SetName(gauge, "已用时间 " + percent.Text);
                };
            }
            tick = now =>
            {
                var delta = (active ? end : start) - now;
                int seconds = Math.Max(0, (int)Math.Ceiling(delta.TotalSeconds));
                string length = seconds >= 3600 ? $"{seconds / 3600} 小时 {seconds / 60 % 60} 分" :
                    $"{seconds / 60:D2}:{seconds % 60:D2}";
                remaining.Text = active ? "剩余 " + length : length + " 后开始";
                if (!active)
                    return;
                double progress = today.Progress(now);
                percent.Text = (int)(100 * progress) + "%";
                drawProgress(progress);
            };

            var feedback = DescriptionText("", 12, DialHand);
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
            var complete = ButtonFor("完成", Row(Glyph(Symbol.Check, 15, Solid).Space(0, 0, 5),
                LabelText("完成", 13, Solid, true)), () => ToggleDone(item), Raised, 35, 2);
            complete.Background = System.Windows.Media.Brushes.White;
            var delay = ButtonFor("推迟 10 分钟", LabelText("+10 分钟", 13, "White", true), Delay, "#26FFFFFF", 35, 2)
                .Tool(active ? "从现在起推迟 10 分钟，保留完整时长" : "向后移动 10 分钟，仅改本次");
            var edit = ButtonFor("重新安排", LabelText("重新安排", 13, "White", true), () => Edit(item), "#26FFFFFF", 35, 2);
            if (compact)
                complete.Height = delay.Height = edit.Height = 28;
            content.Children.Add(Equal(complete.Space(0, 0, 4), delay.Space(2, 0, 2), edit.Space(4)).Space(0, compact ? 3 : 9));
            content.Children.Add(feedback.Space(0, 5));
            var face = Card(content, DialPanel, 15, compact ? 6 : 13);
            face.BorderThickness = new Thickness(1);
            face.BorderBrush = BrushOf(KeyLight);
            return Lift(face, true).Space(0, compact ? 3 : 0, 0, 5);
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
