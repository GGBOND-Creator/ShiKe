using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Shike;

internal sealed partial class PlannerWindow
{
    private IEnumerable<Plan> ListFor(View view)
    {
        var items = book.Items.OrderBy(p => p.At ?? DateTime.MaxValue);
        if (view == View.Completed)
            return items.Where(x => x.Done).OrderByDescending(x => x.CompletedAt);
        if (view == View.Pending)
            return items.Where(x => !x.Done && !x.Planned);
        var seen = new HashSet<string>();
        return items.Where(p => p.Planned && !p.Done && (p.SeriesId == null ||
            ((p.At?.AddMinutes(p.Minutes) > clock() || p.Snooze.HasValue) && seen.Add(p.SeriesId))));
    }

    internal void OpenList(View view)
    {
        lastList = view;
        updateToday = null;
        timestamp = Text(clock().ToString("M 月 d 日  ddd   HH:mm:ss", CultureInfo.GetCultureInfo("zh-CN")), 17, Ink, true);
        var dateLine = Across("*,Auto", timestamp, KeyButton("自动排程", () => Suggest(SpanKind.Week), plain: true));
        Button Tab(string name, View mode)
        {
            var key = KeyButton(name, () =>
            {
                if (mode == View.Today || mode == View.Agenda)
                {
                    book.PreferToday = mode == View.Today;
                    Save();
                }
                OpenList(mode);
            }, plain: view != mode);
            key.Foreground = view == mode ? Accent : Muted;
            key.Padding = new Thickness(2, 4);
            if (mode != View.Today)
            {
                int count = ListFor(mode).Count();
                if (count > 0)
                    key.Content = name + " " + (count > 99 ? "99+" : count);
            }
            return key;
        }
        var tabs = Equal(Tab("今日执行", View.Today), Tab("日程", View.Agenda),
            Tab("待确认", View.Pending), Tab("已完成", View.Completed));
        tabs.ColumnSpacing = 1;
        var header = Stack(7, dateLine, Plate(tabs, Inset, 2, 11));
        var items = Stack(10);
        items.Margin = new Thickness(3, 6, 3, 7);
        var scroll = Scroll(items);
        Display(view, Vertical("Auto,*", header, scroll));
        if (view == View.Today)
        {
            bool small = false;
            DateTime next = DateTime.MinValue, last = DateTime.MinValue;
            Action<DateTime> tick = null;
            updateToday = now =>
            {
                if (now >= next || now < last)
                {
                    var today = TodayAgenda.Read(book, now);
                    next = today.Active.Select(p => p.At.Value.AddMinutes(p.Minutes))
                        .Concat(today.Upcoming.Select(p => p.At.Value)).Append(now.Date.AddDays(1)).Min();
                    items.Children.Clear();
                    tick = DrawToday(items, today, small);
                }
                last = now;
                tick?.Invoke(now);
            };
            scroll.SizeChanged += (_, e) =>
            {
                if (page != View.Today || small == (e.NewSize.Height < 225))
                    return;
                small = e.NewSize.Height < 225;
                next = DateTime.MinValue;
                updateToday?.Invoke(clock());
            };
            updateToday(clock());
            return;
        }
        string day = "";
        foreach (var item in ListFor(view))
        {
            string name = DayName(item.At);
            if (name != day)
                items.Children.Add(Text(day = name, 12, Muted, true));
            items.Children.Add(ItemRow(item));
        }
        if (items.Children.Count == 0)
            items.Children.Add(Empty(view == View.Pending ? "没有待确认的安排" :
                view == View.Completed ? "完成的事项会留在这里" : "还没有安排"));
    }

    private string DayName(DateTime? date)
    {
        if (date == null)
            return "时间待确认";
        int days = (date.Value.Date - clock().Date).Days;
        return days switch
        {
            0 => "今天", 1 => "明天", -1 => "昨天",
            _ => date.Value.ToString("yyyy 年 M 月 d 日  ddd", CultureInfo.GetCultureInfo("zh-CN"))
        };
    }

    private Control Empty(string title)
    {
        var art = new ScheduleDial(Glow, new TimeSpan(10, 8, 0)) { Width = 78, Height = 78 };
        var body = Stack(10, art, Text(title, 17, Ink, true), Text("可直接添加日程，或导入消息和截图。", 13, Muted, wrap: true));
        foreach (var child in body.Children)
            child.HorizontalAlignment = HorizontalAlignment.Center;
        body.Margin = new Thickness(0, 20);
        return body;
    }

    private void Complete(Plan item)
    {
        if (Change(item.Done ? "恢复事项" : "完成事项", () => item.MarkDone(!item.Done, clock())))
            RefreshPage();
    }

    private Control ItemRow(Plan item)
    {
        bool pending = !item.Planned && !item.Done;
        var color = pending || (!item.Done && item.At?.AddMinutes(item.Minutes) < clock()) ? Warning : Accent;
        var check = KeyButton("", () => { if (pending) Edit(item); else Complete(item); },
            plain: true, help: pending ? "核对时间" : item.Done ? "恢复任务" : "完成任务");
        check.Content = Symbol(pending ? "M10 4V11 M10 15V16 M10 1 A9 9 0 1 1 9.9 1" :
            item.Done ? "M3 10 L8 15 17 5" : "M10 2A8 8 0 1 1 9.99 2", color, 17);
        var label = Text(item.Title, 15, item.Done ? Muted : Ink, true);
        if (item.Done)
            label.TextDecorations = TextDecorations.Strikethrough;
        string repeat = item.SeriesId == null ? "" : "  ·  " + ScheduleSeries.Label(item.Pattern);
        var meta = Text($"{item.Minutes} 分钟  ·  {item.Category}{repeat}" +
            (item.Location == "" ? "" : "  ·  " + item.Location), 12, Muted);
        var open = KeyButton("", () => Edit(item), plain: true, help: "查看 " + item.Title);
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        open.Content = Stack(3, Across("Auto,*", Text(item.At?.ToString("HH:mm") ?? "待定", 14, color, true), label), meta);
        return Plate(Across("Auto,*", check, open), padding: 4, lift: true);
    }

    private Action<DateTime> DrawToday(StackPanel rows, TodayAgenda today, bool small)
    {
        var current = today.Current;
        var focus = current ?? today.Next;
        var heading = Text(current != null ? "●  进行中" : focus != null ? "●  下一项" : "今天", 14, Accent, true);
        var summary = Text($"已完成 {today.Completed} / {today.Total}", 12, Muted, true);
        rows.Children.Add(Across("*,Auto", heading, summary));
        Action<DateTime> tick = null;
        if (focus != null)
        {
            var start = focus.At.Value;
            var end = start.AddMinutes(focus.Minutes);
            var remaining = Text("", small ? 12 : 15, Glow, true);
            var percent = Text("", small ? 12 : 16, Brushes.White, true);
            var dial = new ScheduleDial(Glow, current == null ? start.TimeOfDay : null);
            var gauge = new Grid { Width = 92, Height = 92, Children = { dial } };
            percent.HorizontalAlignment = HorizontalAlignment.Center;
            if (current != null && !small)
                gauge.Children.Add(percent);
            var title = Text(focus.Title, small ? 15 : 20, Brushes.White, true);
            var range = Text($"{start:HH:mm} – {end:HH:mm}", 13, Brushes.White, true);
            var location = string.IsNullOrEmpty(focus.Location) ? null : Text(focus.Location, 12, Brushes.White);
            var info = small ? null : Stack(4, range, title, location, remaining);
            if (info != null)
                info.VerticalAlignment = VerticalAlignment.Center;
            var track = new ProgressBar { Minimum = 0, Maximum = 1, Height = 5, Foreground = Glow };
            var details = KeyButton("", () => Edit(focus), plain: true, help: "查看 " + focus.Title);
            details.Resources["ButtonBackgroundPointerOver"] = Paint("#18FFFFFF");
            details.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            details.Padding = new Thickness(0);
            details.Content = small ? Stack(2, Across("*,Auto", title, remaining), Across("Auto,*", range, location ?? Text("")),
                current != null ? Across("*,Auto", track, percent) : null) : Across("*,Auto", info, gauge);
            tick = now =>
            {
                var left = (current != null ? end : start) - now;
                string duration = left.TotalHours >= 1 ? $"{(int)left.TotalHours} 小时 {left.Minutes} 分" : $"{left.Minutes:D2}:{left.Seconds:D2}";
                remaining.Text = current != null ? "剩余 " + duration : duration + " 后开始";
                double elapsed = today.Progress(now);
                percent.Text = (int)(100 * elapsed) + "%";
                dial.Progress = track.Value = elapsed;
            };
            void Delay()
            {
                var now = clock();
                var change = history.Begin(book, "推迟 10 分钟");
                if (!book.TryMoveOne(focus, (start > now ? start : now).AddMinutes(10), now, out string message))
                {
                    Notify(message);
                    return;
                }
                if (change.Commit(Save))
                    RefreshPage();
            }
            var done = KeyButton("✓  完成", () => Complete(focus));
            done.Background = Brushes.White;
            done.Foreground = Strong;
            var later = KeyButton("+10 分钟", Delay);
            var edit = KeyButton("重新安排", () => Edit(focus));
            foreach (var button in new[] { later, edit })
            {
                button.Background = Paint("#25FFFFFF");
                button.Foreground = Brushes.White;
                button.BorderBrush = Brushes.Transparent;
            }
            var card = Plate(Stack(small ? 5 : 12, details, Equal(done, later, edit)), FocusFill, small ? 7 : 14, 16, true);
            rows.Children.Add(card);
        }
        else if (today.Overdue.Count == 0)
        {
            rows.Children.Add(Empty(today.Total > 0 ? "今天的安排都完成了" : "今天还没有安排"));
            var future = ListFor(View.Agenda).FirstOrDefault(p => p.At >= clock().Date.AddDays(1));
            if (future != null)
            {
                rows.Children.Add(Text("下次安排  ·  " + DayName(future.At), 13, Muted, true));
                rows.Children.Add(ItemRow(future));
            }
        }
        void Group(string title, IEnumerable<Plan> plans)
        {
            bool first = true;
            foreach (var plan in plans)
            {
                if (first)
                    rows.Children.Add(Text(title, 13, Muted, true));
                rows.Children.Add(ItemRow(plan));
                first = false;
            }
        }
        Group("同时进行", today.Active.Skip(1));
        Group("接下来", today.Upcoming.Where(p => p != focus));
        Group("已过时间 · 未完成", today.Overdue);
        return tick;
    }
}

internal sealed class ScheduleDial(IBrush light, TimeSpan? start) : Control
{
    private double progress;
    public double Progress
    {
        get => progress;
        set { if (progress != value) { progress = value; InvalidateVisual(); } }
    }

    public override void Render(DrawingContext context)
    {
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        double radius = Math.Min(center.X, center.Y) - 3;
        if (radius <= 0)
            return;
        Point At(double turns, double scale) => new(center.X + radius * scale * Math.Sin(turns * Math.Tau),
            center.Y - radius * scale * Math.Cos(turns * Math.Tau));
        context.DrawEllipse(Brush.Parse("#0D3440"), new Pen(Brush.Parse("#BED6DA"), 3), center, radius, radius);
        double ring = radius * .83;
        if (start == null)
        {
            context.DrawEllipse(null, new Pen(Brush.Parse("#40FFFFFF"), 5), center, ring, ring);
            var path = new StreamGeometry();
            using (var pen = path.Open())
            {
                pen.BeginFigure(At(0, .83), false);
                pen.ArcTo(At(Math.Min(.99999, Progress), .83), new Size(ring, ring), 0, Progress > .5, SweepDirection.Clockwise);
                pen.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(light, 5, lineCap: PenLineCap.Round), path);
            context.DrawEllipse(Brushes.White, null, At(Progress, .83), 3, 3);
        }
        double outer = start == null ? .69 : .87;
        var major = new Pen(Brushes.White, 1.6);
        var minor = new Pen(Brush.Parse("#75FFFFFF"), .8);
        for (int i = 0; i < 60; i++)
        {
            bool hour = i % 5 == 0;
            context.DrawLine(hour ? major : minor, At(i / 60d, outer), At(i / 60d, outer - (hour ? .09 : .04)));
        }
        if (start.HasValue)
        {
            context.DrawLine(new Pen(Brushes.White, 4, lineCap: PenLineCap.Round), center, At(start.Value.TotalHours / 12, .48));
            context.DrawLine(new Pen(Brush.Parse("#FFCF79"), 3, lineCap: PenLineCap.Round), center, At(start.Value.Minutes / 60d, .67));
            context.DrawEllipse(Brushes.White, null, center, 4, 4);
        }
    }
}
