using System.Globalization;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Shike;

internal sealed partial class PlannerWindow
{
    private CheckBox Toggle(string label, bool value) => new()
    {
        Content = label, IsChecked = value, FontSize = 13, Foreground = Ink
    };

    private void Confirm(string title, string prompt, string action, Action run) =>
        Form(title, Plate(Text(prompt, 15, Ink, wrap: true)), Equal(KeyButton("取消", Back), KeyButton(action, run, true)));

    private void Edit(Plan original = null, DateTime? initial = null)
    {
        var item = original ?? new Plan();
        bool exists = original != null, occurrence = item.SeriesId != null;
        var when = item.At ?? item.Due ?? initial ?? clock().AddMinutes(30);
        var title = Field(item.Title, "日程标题");
        var date = Field(when.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "年-月-日");
        var time = Field(when.ToString("HH:mm", CultureInfo.InvariantCulture), "时:分");
        var duration = Field(item.Minutes.ToString(), "分钟");
        var kind = Field(item.Category, "分类");
        var location = Field(item.Location, "地点或会议链接");
        var note = Field(item.Note, "补充信息", 3);
        var lead = Field(item.Lead.ToString(), "提前分钟数");
        var silent = Toggle("不提醒", item.Silent);
        var flexible = Toggle(item.Planned ? "允许自动重排" : "按截止时间找空档", item.Flexible);
        var repeat = Choice(["仅这一次", "连续 7 天", "每周，共 4 次", "每周 · 长期", "每天 · 长期", "周一至周五"], (int)item.Pattern);
        var heading = Text("", 12, Muted, true);
        void Method()
        {
            bool find = flexible.IsChecked == true;
            heading.Text = find && !item.Planned ? "截止日期与时间" : "开始日期与时间";
            repeat.IsEnabled = !occurrence && !find && !item.Planned;
            flexible.IsEnabled = !occurrence;
            lead.IsEnabled = silent.IsChecked != true;
        }
        Method();
        flexible.IsCheckedChanged += (_, _) => Method();
        silent.IsCheckedChanged += (_, _) => Method();
        var body = Stack(10, Labeled("事项", title),
            Stack(4, heading, Across("3*,2*", date, time)),
            Equal(Labeled("时长（分钟）", duration), Labeled("分类", kind)),
            Equal(Labeled("重复", repeat), flexible),
            Equal(Labeled("提前提醒（分钟）", lead), silent),
            Labeled("地点", location), Labeled("详情", note),
            Text(item.Source + (occurrence ? "  ·  只修改这一次" : ""), 12, Muted, wrap: true));
        if (!string.IsNullOrEmpty(item.Flag))
            body.Children.Add(Text(item.Flag, 13, Warning, wrap: true));
        if (item.Planned && !item.Done && item.At > clock())
            body.Children.Add(KeyButton("在 AI 对话中调整本次时间", () => LinkPlan(item)));

        void Submit()
        {
            string name = title.Text?.Trim() ?? "";
            if (name.Length == 0) { Notify("请填写事项。"); return; }
            if (!DateTime.TryParseExact(date.Text?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var day) || day.Year is < 1900 or > 2199)
            { Notify("请按 2027-01-01 的格式填写日期。"); return; }
            DateTime start;
            try { start = Availability.Clock(day, time.Text?.Trim()?.Replace('：', ':')); }
            catch (FormatException ex) { Notify(ex.Message); return; }
            if (!int.TryParse(duration.Text, out int minutes) || minutes is < 1 or > 600)
            { Notify("时长应为 1 到 600 分钟。"); return; }
            if (!int.TryParse(lead.Text, out int offset) || offset is < 0 or > 1440)
            { Notify("提前提醒应为 0 到 1440 分钟。"); return; }
            if (exists && !book.Items.Contains(item))
            { Notify("日程已变化，请重新打开。"); return; }

            var now = clock();
            bool allow = flexible.IsChecked == true;
            bool find = allow && !item.Planned;
            bool muted = silent.IsChecked == true;
            bool sameTime = item.Planned && item.At >= start && item.At < start.AddMinutes(1);
            bool detailsOnly = sameTime && minutes == item.Minutes && allow == item.Flexible &&
                offset == item.Lead && muted == item.Silent;
            var pattern = occurrence ? item.Pattern : repeat.IsEnabled ? (Repeat)repeat.SelectedIndex : Repeat.Once;
            bool ongoing = pattern is Repeat.Weekly or Repeat.Daily or Repeat.Weekdays;
            if (!detailsOnly)
            {
                if (start <= now) { Notify("请选择将来的时间。"); return; }
                if (!occurrence && pattern == Repeat.Weekdays && Availability.DayIndex(start) >= 5)
                { Notify("首日请选择周一至周五。"); return; }
                if (!find)
                {
                    var seed = new Plan { Pattern = pattern, At = start };
                    var starts = ongoing && !occurrence
                        ? ScheduleSeries.Dates(seed, start, Math.Max(28, (Period.PlanningEnd(now, SpanKind.Year) - day).Days))
                        : item.RepeatAfter(start, pattern, now).Select(p => p.At.Value).Prepend(start);
                    var busy = book.InRange(day.AddDays(-1), starts.Last().Date.AddDays(2)).Where(p => p != item && !p.Done).ToArray();
                    foreach (var slot in starts)
                    {
                        var conflict = busy.FirstOrDefault(p => Scheduler.Overlaps(p, slot, minutes));
                        if (conflict == null) continue;
                        Notify($"{slot:M 月 d 日 HH:mm} 与「{conflict.Title}」重叠，请调整时间。");
                        return;
                    }
                }
            }
            if (!Change(exists ? "修改日程" : "添加日程", () =>
            {
                item.Title = name;
                item.Location = location.Text?.Trim() ?? "";
                item.Category = string.IsNullOrWhiteSpace(kind.Text) ? "日常" : kind.Text.Trim();
                item.Note = note.Text ?? "";
                if (detailsOnly) return;
                if (!exists) book.Items.Add(item);
                item.Minutes = minutes;
                item.Lead = offset;
                item.Silent = muted;
                item.Flexible = allow;
                item.Pattern = ongoing ? pattern : Repeat.Once;
                if (find)
                {
                    item.At = null;
                    item.Due = start;
                    if (item.Earliest >= start) item.Earliest = null;
                    item.Uncertain = false;
                    item.Flag = "待排程";
                    return;
                }
                item.Earliest = allow ? day : null;
                item.Due = null;
                item.SetStart(start, now);
                if (ongoing && !occurrence) book.StartSeries(item, now);
                book.Items.AddRange(item.RepeatAfter(start, pattern, now));
            })) return;
            if (find) OpenList(View.Pending);
            else if (prior == View.Pending || prior == View.Completed && !item.Done) OpenList(View.Agenda);
            else Back();
            Notify(find ? "已放入待确认，点击自动排程可查找空档。" : $"已保存「{item.Title}」");
        }

        void Delete() => Confirm("删除日程", "删除「" + item.Title + "」" +
            (occurrence ? "这一次的安排？后续重复规则会保留。" : "和它的提醒？"), "确认删除", () =>
        {
            if (Change("删除日程", () => book.RemoveOne(item))) Back();
        });
        var save = KeyButton(item.Planned ? "保存修改" : "确认添加", Submit, true);
        Form(exists ? item.Planned ? "编辑日程" : "核对草稿" : "添加日程", body,
            exists ? Equal(KeyButton("删除", Delete), save) : save);
        if (!exists) title.Focus();
    }

    private void Settings()
    {
        var theme = Choice(Themes, book.ThemeIndex);
        var dark = Toggle("深色模式", book.DarkMode);
        var pin = Toggle("窗口置顶", book.Pin);
        var sound = Toggle("提醒音", book.Sound);
        var opacity = new Slider { Minimum = 75, Maximum = 100, Value = book.OpacityPercent };
        var hours = book.Hours.Select(value => Field(value, "留空为当天不排程")).ToArray();
        var body = Stack(10, KeyButton("AI 接口设置", ConnectionPage),
            Equal(Labeled("主题色", theme), Labeled("不透明度", opacity)), Equal(dark, pin, sound),
            Text("每天可用的时间", 15, Ink, true),
            Text("多段时间用空格分隔，留空表示当天不安排弹性任务。", 12, Muted, wrap: true));
        for (int i = 0; i < 7; i++)
            body.Children.Add(Across("Auto,*", Text("周" + Days[i], 13, Muted), hours[i]));
        body.Children.Add(Text("长期重复规则", 15, Ink, true));
        if (book.Series.Count == 0) body.Children.Add(Text("暂无长期规则", 13, Muted));
        foreach (var rule in book.Series)
        {
            var item = rule.Template;
            string label = ScheduleSeries.Label(item.Pattern);
            if (item.Pattern == Repeat.Weekly) label += Days[Availability.DayIndex(item.At.Value)];
            body.Children.Add(Plate(Across("*,Auto", Stack(3, Text(item.Title, 14, Ink, true),
                Text($"{label}  {item.At:HH:mm}  ·  {item.Minutes} 分钟", 12, Muted)),
                KeyButton("停止", () => Confirm("停止重复", $"移除「{item.Title}」未来的场次？过去和已完成的记录会保留。",
                    "停止重复", () => { if (Change("停止重复", () => book.StopSeries(item.Id, clock()))) Back(); })))));
        }
        body.Children.Add(Text("拾刻  " + typeof(PlannerWindow).Assembly.GetName().Version.ToString(3) + "  ·  Linux x64", 12, Muted));
        void Apply()
        {
            var parsed = hours.Select(h => h.Text?.Trim() ?? "").ToArray();
            for (int i = 0; i < 7; i++)
            {
                try { Availability.Parse(parsed[i]); }
                catch (FormatException ex) { Notify("周" + Days[i] + "，" + ex.Message); return; }
            }
            var previous = (book.ThemeIndex, book.DarkMode, book.Pin, book.Sound, book.OpacityPercent);
            book.ThemeIndex = theme.SelectedIndex;
            book.DarkMode = dark.IsChecked == true;
            book.Pin = pin.IsChecked == true;
            book.Sound = sound.IsChecked == true;
            book.OpacityPercent = (int)opacity.Value;
            if (!Change("调整空档", () => book.Hours = parsed))
            {
                (book.ThemeIndex, book.DarkMode, book.Pin, book.Sound, book.OpacityPercent) = previous;
                return;
            }
            Palette(book);
            ((Border)Content).Background = Paper;
            ((Border)Content).BorderBrush = Edge;
            BuildChat();
            Back();
        }
        Form("设置", body, KeyButton("保存设置", Apply, true));
    }
}
