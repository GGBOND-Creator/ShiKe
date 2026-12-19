using System;
using System.Linq;
using System.Windows.Controls;

namespace Shike
{
    static partial class Check
    {
        private static void CalendarRangeChecks()
        {
            var leap = new DateTime(2024, 1, 1);
            Must(Period.Days(leap, SpanKind.Year) == 366 && Period.Days(leap.AddYears(1), SpanKind.Year) == 365, "leap year");
            Must(Period.Days(leap.AddMonths(1), SpanKind.Month) == 29 && Period.Days(now, SpanKind.Week) == 7, "calendar months");
            var start = new DateTime(2026, 7, 1);
            var end = new DateTime(2027, 7, 1);
            Must(Period.Start(now, SpanKind.Year) == start, "December shows July through next June");
            Must(Period.Start(new DateTime(2026, 12, 31, 23, 59, 59), SpanKind.Year) == start
                && Period.Start(new DateTime(2027, 1, 1), SpanKind.Year) == start.AddMonths(1), "slides only at month change");
            Must(Period.Start(leap.AddDays(59), SpanKind.Year) == new DateTime(2023, 9, 1), "leap February is month six");
            var book = new Journal();
            var first = new Plan { Pattern = Repeat.Weekly, Title = "讨论", Minutes = 60 };
            first.SetStart(now.Date.AddDays(1).AddHours(15), now);
            book.Items.Add(first);
            book.StartSeries(first, now);
            var day = first.At.Value.Date.AddDays(26 * 7);
            var count = book.Items.Count;
            Must(Period.PlanningEnd(now, SpanKind.Year) == end && Period.PlanningEnd(leap.AddDays(59), SpanKind.Year)
                == new DateTime(2024, 9, 1), "year planning stops after sixth following month");
            Must(Period.PlanningEnd(now, SpanKind.Week) == now.Date.AddDays(7)
                && Period.PlanningEnd(now, SpanKind.Month) == now.Date.AddMonths(1), "week and month still start today");
            var request = new AiRequest("规划一年", now, Period.PlanningDays(now, SpanKind.Year), book, true);
            Must(request.FirstDay == now.Date && request.LastDay == end.AddDays(-1) &&
                !request.Prompt.Contains("2026-12-16") && !request.Prompt.Contains("2027-07-01"), "no past or outside openings");
            var options = AiBatch.Parse(request, AiSample(day)).Preview(book, now);
            Must(!options.Single(x => x.Item.Title == "小组讨论").Start.HasValue, "distant recurring meeting blocks overlap");
            Must(options.Single(x => x.Item.Title == "整理材料").Start?.Date == day, "last visible month can be scheduled");
            Must(book.InRange(now.Date, now.Date.AddYears(1)).Count() == 52 && book.Items.Count == count, "year view does not persist generated copies");
            bool rejected = false;
            try
            {
                AiBatch.Parse(request, AiSample(end));
            }
            catch (FormatException) { rejected = true; }
            Must(rejected, "reject first invisible date");
            ThrowsFormat(() => AiBatch.Parse(request, AiSample(now.Date.AddDays(-1))), "no past tasks from AI");
            ThrowsFormat(() => AiBatch.Parse(request, AiSample(end.AddDays(-1)).Replace("15:00", "23:30")),
                "AI cannot schedule an hour across the end of the last month");
            var beforeMidnight = new DateTime(2026, 12, 31, 23, 59, 0);
            Must(Period.PlanningEnd(beforeMidnight, SpanKind.Year) == end &&
                Period.PlanningEnd(beforeMidnight.AddMinutes(1), SpanKind.Year) == end.AddMonths(1), "AI cutoff rolls at local midnight");
            var task = new Plan { Flexible = true, Earliest = day, Due = day.AddDays(1), Title = "筹备" };
            book.Items.Add(task);
            Must(Scheduler.Suggest(book, now, SpanKind.Month).Count == 0 && Scheduler.Suggest(book, now, SpanKind.Year).Single().Start?.Date == day,
                "auto scheduling respects selected range");
            var boundary = new Journal();
            var last = new Plan { Title = "最后半小时", ImportKey = "last", At = end.AddMinutes(-30) };
            var tooLate = new Plan { Title = "越界", ImportKey = "late", At = end.AddMinutes(-15) };
            var history = new Plan { Title = "历史", Planned = true, Flexible = true, At = now.AddMonths(-1) };
            boundary.Items.AddRange(new[] { last, tooLate, history,
                new Plan { ImportKey = "past", At = now.AddMinutes(-5) },
                new Plan { Flexible = true, Earliest = end }, new Plan { ImportKey = "outside", At = end } });
            var ready = Scheduler.Suggest(boundary, now).Where(x => x.Start.HasValue).ToList();
            Must(ready.Count == 1 && ready[0].Item == last, "only remaining time in the displayed twelve months");
            boundary.Items.Remove(last);
            Must(!Scheduler.Suggest(boundary, now).Any(x => x.Start.HasValue), "meeting cannot cross midnight into excluded month");
            Must(!Scheduler.Suggest(boundary, now.AddMonths(-1)).Any(x => x.Start.HasValue && x.Item == tooLate), "last month has earlier limit");
            boundary.Items.Remove(tooLate);
            Must(Scheduler.Suggest(boundary, now.AddMonths(1)).Any(x => x.Start == end && x.Item.ImportKey == "outside"),
                "first day after limit available after rolling forward");
            var today = DateTime.Today;
            var journal = new Journal { Sound = false, ShowAssistant = false };
            journal.WindowSizes["home"] = new SavedWindowSize { Width = 1090, Height = 744 };
            var demo = new Plan { Pattern = Repeat.Weekly, Title = "研究讨论" };
            demo.SetStart(today.AddHours(16), DateTime.Now);
            journal.Items.Add(demo);
            journal.StartSeries(demo, DateTime.Now);
            journal.Items.Add(new Plan { Title = "整理报告", Planned = true, At = today.AddDays(1).AddHours(10) });
            var win = new Desk(journal, () => { });
            win.Show();
            try
            {
                Click(win, "日历");
                Click(win, "年视图");
                Shot(win, "year");
                var current = new DateTime(today.Year, today.Month, 1);
                void VerifyMonths(DateTime anchor)
                {
                    win.UpdateLayout();
                    var names = Elements(win).OfType<Button>().Select(System.Windows.Automation.AutomationProperties.GetName)
                        .Where(name => name.StartsWith("打开 ")).ToArray();
                    Must(names.SequenceEqual(Enumerable.Range(-5, 12).Select(m => "打开 " + anchor.AddMonths(m).ToString("yyyy-MM"))),
                        "twelve consecutive months with focus in sixth position");
                }
                VerifyMonths(current);
                Click(win, "下一月");
                VerifyMonths(current.AddMonths(1));
                Click(win, "AI 计划");
                win.UpdateLayout();
                var cutoff = current.AddMonths(7).AddDays(-1).ToString("yyyy-MM-dd");
                Must(Elements(win).OfType<TextBlock>().Any(t => t.Text.Contains(cutoff)), "browsing does not extend the planning window");
                Click(win, "返回");
                Click(win, "回到本月");
                VerifyMonths(current);
                var month = current.AddMonths(2);
                Click(win, "打开 " + month.ToString("yyyy-MM"));
                Shot(win, "month");
                Click(win, "查看 " + month.ToString("yyyy-MM-dd"));
                Must(HasAction(win, "添加 " + month.ToString("MM-dd")) && HasAction(win, "编辑 研究讨论"), "year to month to week navigation");
                Click(win, "年视图");
                VerifyMonths(current);
                Click(win, "月视图");
                Click(win, "本月");
                Click(win, "展开 AI 对话");
                Must(HasAction(win, "收起 AI 对话"), "chat available in monthly calendar");
                Shot(win, "month-chat");
                Click(win, "年视图");
                Click(win, "AI 计划");
                win.UpdateLayout();
                var range = Elements(win).OfType<ComboBox>().Single();
                Must(range.Items.Count == 3 && range.SelectedIndex == 2, "year view selects year for AI");
                Must(Elements(win).OfType<TextBlock>().Any(t => t.Text.Contains(cutoff)), "AI shows end of visible year");
                Click(win, "返回");
                Must(HasAction(win, "回到本月"), "back from planner to year");
                Click(win, "自动排程");
                win.UpdateLayout();
                var period = Elements(win).OfType<ComboBox>().Single();
                Must(period.Items.Count == 3 && period.SelectedIndex == 2, "auto scheduler starts with selected year");
                Must(Elements(win).OfType<TextBlock>().Any(t => t.Text.Contains(cutoff)), "auto scheduler shows the same cutoff");
                period.SelectedIndex = 1;
                win.UpdateLayout();
                Must(Elements(win).OfType<ComboBox>().Single().SelectedIndex == 1, "monthly auto schedule");
                Click(win, "返回日历");
                Click(win, "返回");
                Must(HasAction(win, "对话范围"), "floating chat has its own date range");
                win.GenerateAi = (query, token) => throw new Exception("must not send");
                NamedField(win, "日程对话").Text = "取消研究讨论";
                Click(win, "发送");
                win.UpdateLayout();
                Must(Elements(win).OfType<TextBlock>().Any(t => t.Text.Contains("手动删除")) && journal.Series.Count == 1,
                    "cancellation requests never create a meeting");
                Click(win, "新对话");
                var weekday = "一二三四五六日"[Availability.DayIndex(today)];
                var occurrence = today.AddDays(7);
                string prompt = "";
                win.GenerateAi = (query, token) =>
                {
                    prompt = query;
                    return System.Threading.Tasks.Task.FromResult(
                        @"{""summary"":""已列出调整建议"",""events"":[{""title"":""研究讨论"",""category"":""科研"",""date"":""DAY"",""time"":""18:00"",""minutes"":30,""remind"":0,""detail"":""""}]}"
                        .Replace("DAY", occurrence.ToString("yyyy-MM-dd")));
                };
                NamedField(win, "日程对话").Text = "把下周" + weekday + "的研究讨论改到晚上六点";
                Click(win, "发送");
                win.UpdateLayout();
                Must(prompt.Contains(cutoff) && prompt.Contains(occurrence.ToString("yyyy-MM-dd") + " 16:00") && HasAction(win, "确认改期"),
                    "current week plus one resolves exactly one repeated meeting");
                Click(win, "确认改期");
                Must(journal.Items.Any(x => x.At == occurrence.AddHours(18)) && journal.Series.Single().Template.At == today.AddHours(16),
                    "conversation keeps recurring template");
            }
            finally { win.Close(); }
        }
    }
}
