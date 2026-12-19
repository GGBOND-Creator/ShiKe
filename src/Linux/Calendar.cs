using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Shike;

internal sealed partial class PlannerWindow
{
    private SpanKind calendarSpan;
    private DateTime? selectedDate;

    private void Calendar()
    {
        updateToday = null;
        timestamp = null;
        var today = clock().Date;
        var span = calendarSpan;
        var day = span == SpanKind.Year ? today : selectedDate ?? today;
        var from = Period.Start(day, span);
        var end = Period.Shift(from, span);
        if (span == SpanKind.Week)
            book.EnsureSeries(from, 7, clock());
        var plans = book.InRange(from, end).OrderBy(p => p.At).ToLookup(p => p.At.Value.Date);
        void Visit(SpanKind mode, DateTime focus)
        {
            calendarSpan = mode;
            selectedDate = focus.Date;
            Calendar();
        }
        Button Tab(string name, SpanKind mode) => KeyButton(name, () => Visit(mode, day), span == mode);
        var tabs = Equal(Tab("周", SpanKind.Week), Tab("月", SpanKind.Month), Tab("年", SpanKind.Year));
        string period = span switch
        {
            SpanKind.Week => $"{from:yyyy.M.d} – {end.AddDays(-1):M.d}",
            SpanKind.Month => $"{from:yyyy 年 M 月}",
            _ => $"{from:yyyy.M} – {end.AddMonths(-1):yyyy.M}"
        };
        var bar = Across("*,Auto,Auto", Text(period, 16, Ink, true),
            KeyButton("今天", () => Visit(SpanKind.Week, today), plain: true), KeyButton("自动排程", () => Suggest(span)));
        var nav = span == SpanKind.Year ? tabs : Across("Auto,*,Auto",
            KeyButton("‹", () => Visit(span, Period.Shift(day, span, -1)), help: "上一页"),
            tabs, KeyButton("›", () => Visit(span, Period.Shift(day, span)), help: "下一页"));
        var rows = Stack(8);
        rows.Margin = new Thickness(3, 10);
        if (span == SpanKind.Week)
        {
            var dates = Enumerable.Range(0, 7).Select(i =>
            {
                var d = from.AddDays(i);
                var chip = KeyButton("", () => Visit(span, d), d == day, help: d.ToString("yyyy-MM-dd"));
                chip.Padding = new Thickness(0, 6);
                chip.Content = Stack(2, Center(Days[i], 12, d == day ? Brushes.White : Muted),
                    Center(d.Day.ToString(), 15, d == day ? Brushes.White : d == today ? Accent : Ink));
                return chip;
            }).ToArray();
            var strip = Equal(dates);
            strip.ColumnSpacing = 4;
            rows.Children.Add(strip);
            foreach (var d in Enumerable.Range(0, 7).Select(i => from.AddDays(i)))
            {
                var entries = plans[d];
                if (d != day && !entries.Any()) continue;
                var title = Text($"{d:M 月 d 日}  周{Days[Availability.DayIndex(d)]}  ·  {entries.Count()} 项",
                    14, d == day ? Accent : Muted, true);
                if (d >= today)
                    rows.Children.Add(Across("*,Auto", title, KeyButton("＋ 添加到当天", () =>
                        Edit(initial: d == today ? clock().AddMinutes(30) : d.AddHours(9)), plain: true)));
                else rows.Children.Add(title);
                foreach (var plan in entries)
                    rows.Children.Add(ItemRow(plan));
                if (!entries.Any()) rows.Children.Add(Plate(Text("这一天暂无安排", 13, Muted)));
            }
        }
        else if (span == SpanKind.Month)
        {
            rows.Children.Add(Equal(Days.Select(d => Center(d, 13, Muted)).ToArray()));
            int offset = Availability.DayIndex(from);
            for (var week = from.AddDays(-offset); week < end; week = week.AddDays(7))
            {
                var cells = new List<Control>();
                for (int i = 0; i < 7; i++)
                {
                    var d = week.AddDays(i);
                    if (d < from || d >= end) { cells.Add(new Border()); continue; }
                    var key = KeyButton("", () => Visit(SpanKind.Week, d), d == today, help: d.ToString("yyyy-MM-dd"));
                    int count = plans[d].Count();
                    key.Padding = new Thickness(0, 7);
                    if (d != today && count > 0) key.Background = Soft;
                    key.Content = Stack(3, Center(d.Day.ToString(), 15, d == today ? Brushes.White : Ink),
                        Center(count == 0 ? " " : count + " 项", 11, d == today ? Brushes.White : Accent));
                    cells.Add(key);
                }
                var grid = Equal(cells.ToArray());
                grid.ColumnSpacing = 4;
                rows.Children.Add(grid);
            }
            rows.Children.Add(Text("点击日期可查看当周安排。", 12, Muted));
        }
        else
        {
            Control Month(DateTime first)
            {
                var all = plans.Where(g => g.Key >= first && g.Key < first.AddMonths(1)).SelectMany(g => g).ToArray();
                var key = KeyButton("", () => Visit(SpanKind.Month, first), help: first.ToString("yyyy-MM"));
                bool current = first == Period.Start(today, SpanKind.Month);
                key.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                key.Padding = new Thickness(9, 6);
                if (current) { key.Background = Soft; key.BorderBrush = Accent; }
                var line = Across("*,Auto", Text(first.ToString("yyyy 年 M 月"), 14, current ? Accent : Ink, true),
                    Text(all.Length + " 项", 12, Muted));
                var strip = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(",", Enumerable.Repeat("*", 31))), ColumnSpacing = 1 };
                for (int i = 0; i < DateTime.DaysInMonth(first.Year, first.Month); i++)
                {
                    var d = first.AddDays(i);
                    var mark = new Border { Height = 10, Background = plans.Contains(d) ? Accent : Edge, CornerRadius = new CornerRadius(1) };
                    Grid.SetColumn(mark, i);
                    strip.Children.Add(mark);
                }
                key.Content = Stack(6, line, strip);
                return key;
            }
            for (int i = 0; i < 12; i += 2)
                rows.Children.Add(Equal(Month(from.AddMonths(i)), Month(from.AddMonths(i + 1))));
            rows.Children.Add(Text("每格对应一天，深色标出有安排的日期。点击月份查看详情。", 12, Muted, wrap: true));
        }
        Display(View.Calendar, Vertical("Auto,*", Stack(7, bar, nav), Scroll(rows)));
    }

    private TextBlock Center(string value, double size, IBrush brush)
    {
        var label = Text(value, size, brush, true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return label;
    }

    private void Suggest(SpanKind span) => Preview(Scheduler.Suggest(book, clock(), span), span);

    private void Preview(List<Proposal> proposals, SpanKind span, AiBatch ai = null)
    {
        var body = Stack(9);
        if (ai == null)
        {
            var range = Choice(Ranges, (int)span);
            range.SelectionChanged += (_, _) =>
            {
                if (range.SelectedIndex >= 0 && range.SelectedIndex != (int)span)
                    Suggest((SpanKind)range.SelectedIndex);
            };
            body.Children.Add(range);
        }
        else body.Children.Add(Text(ai.Summary, 14, Ink, wrap: true));
        body.Children.Add(Text($"仅排将来的任务，最晚至 {Period.PlanningEnd(clock(), span).AddDays(-1):yyyy 年 M 月 d 日}。",
            12, Muted, wrap: true));
        if (proposals.Count == 0 && ai == null)
            body.Children.Add(Text("暂无待排程的任务。添加时可勾选「按截止时间找空档」。聊天草稿请逐条核对。", 14, Ink, wrap: true));
        var choices = new List<(CheckBox Box, Proposal Plan)>();
        foreach (var proposal in proposals)
        {
            var item = proposal.Item;
            var box = Toggle("", proposal.Start.HasValue);
            box.IsEnabled = proposal.Start.HasValue;
            choices.Add((box, proposal));
            string repeat = item.Pattern == Repeat.Once ? "" : "  ·  " + ScheduleSeries.Label(item.Pattern);
            string place = string.IsNullOrWhiteSpace(item.Location) ? "" : "  ·  " + item.Location;
            var details = Stack(3, Text(item.Title, 15, Ink, true, true),
                Text((proposal.Start?.ToString("M 月 d 日 HH:mm") ?? "未安排") + $"  ·  {item.Minutes} 分钟{repeat}{place}",
                    13, Muted, wrap: true),
                Text(proposal.Reason, 12, box.IsEnabled ? Accent : Warning, wrap: true),
                ai != null && !string.IsNullOrWhiteSpace(item.Note) ? Text(item.Note, 12, Muted, wrap: true) : null);
            body.Children.Add(Plate(Across("Auto,*", box, details), padding: 9));
        }
        void Write()
        {
            var chosen = choices.Where(c => c.Box.IsChecked == true).Select(c => c.Plan).ToList();
            if (chosen.Count == 0) { Notify("请选择要写入的事项。"); return; }
            var change = history.Begin(book, ai == null ? "自动排程" : "AI 调整");
            string message;
            bool ready = ai == null ? Scheduler.TryApply(book, chosen, clock(), out message, span)
                : ai.TryWrite(book, chosen, clock(), () => true, out message);
            if (!ready) { Notify(message); return; }
            if (!change.Commit(Save)) return;
            if (ai != null)
            {
                response = null;
                linked = null;
                composer.Text = "";
                BuildChat();
            }
            OpenList(View.Agenda);
            Notify(message);
        }
        var write = KeyButton("确认写入", Write, true);
        write.IsEnabled = proposals.Any(p => p.Start.HasValue);
        Form(ai == null ? "自动排程" : "AI 计划预览", body, write);
    }
}
