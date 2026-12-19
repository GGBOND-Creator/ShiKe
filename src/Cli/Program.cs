using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Linq;

namespace Shike
{
    internal static class Program
    {
        internal static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            try
            {
                if (args.Length >= 1 && args.Length <= 2 && args[0] == "status")
                {
                    switch (args.Length == 1 ? "week" : args[1])
                    {
                        case "week":
                            return Status(SpanKind.Week);
                        case "month":
                            return Status(SpanKind.Month);
                        case "year":
                            return Status(SpanKind.Year);
                        default:
                            Console.WriteLine("请选择 week、month 或 year。");
                            return 2;
                    }
                }
                if (args.Length == 1 && args[0] == "series")
                    return Series();
                if (args.Length != 2 || !new[] { "check", "preview", "queue" }.Contains(args[0]))
                {
                    Console.WriteLine("shike-plan check | preview | queue <计划.md>");
                    Console.WriteLine("shike-plan status [week|month|year]    查看未来一周、一个月或当前月前后共 12 个月的安排");
                    Console.WriteLine("shike-plan series    查看本机长期重复规则");
                    return args.Length == 1 && args[0] == "--help" ? 0 : 2;
                }

                var drafts = PlanFile.Load(args[1]);
                if (args[0] == "check")
                {
                    Console.WriteLine("通过校验，共 {0} 项。", drafts.Count);
                    return 0;
                }

                if (args[0] == "queue")
                {
                    Inbox.Enqueue(StoragePaths.InboxFolder, drafts);
                    Console.WriteLine("已投递 {0} 项草稿。请在拾刻预览并确认，重复内容会跳过。", drafts.Count);
                    return 0;
                }

                // 预览只在内存中计算。不要让一条预览命令变更桌面端的正式日程。
                var book = Vault.Load(StoragePaths.Agenda);
                int added = book.Import(drafts);
                Console.WriteLine("本次新增 {0} 项，以下为整个日程库的可选变更。", added);
                var changes = Scheduler.Suggest(book, DateTime.Now);
                foreach (var change in changes)
                    Console.WriteLine("{0}  {1}  {2} 分钟  {3}", change.Start?.ToString("yyyy-MM-dd HH:mm") ?? "待处理", change.Item.Title, change.Item.Minutes, change.Reason);
                int review = drafts.Count(p => p.Uncertain);
                if (review > 0)
                    Console.WriteLine("另有 {0} 项需要单独核对。", review);
                return changes.Any(c => !c.Start.HasValue) || review > 0 ? 3 : 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("操作失败，" + ex.Message);
                return 1;
            }
        }

        private static int Series()
        {
            var book = Vault.Load(StoragePaths.Agenda);
            foreach (var rule in book.Series)
            {
                var item = rule.Template;
                string repeat = ScheduleSeries.Label(item.Pattern);
                if (item.Pattern == Repeat.Weekly)
                    repeat += "一二三四五六日"[Availability.DayIndex(item.At.Value)];
                Console.WriteLine("{0} {1:HH:mm}  {2}  {3} 分钟  {4}  首次 {1:yyyy-MM-dd}", repeat, item.At,
                    item.Title, item.Minutes, item.Silent ? "不提醒" : item.Lead == 0 ? "到点提醒" : $"提前 {item.Lead} 分钟及到点提醒");
            }
            return 0;
        }

        private static int Status(SpanKind span)
        {
            var book = Vault.Load(StoragePaths.Agenda);
            var today = DateTime.Today;
            var from = span == SpanKind.Year ? Period.Start(today, span) : today;
            var events = book.InRange(from, Period.PlanningEnd(today, span)).Where(p => !p.Done).OrderBy(p => p.At);
            foreach (var item in events)
                Console.WriteLine("{0:yyyy-MM-dd HH:mm}  {1} 分钟  {2}", item.At, item.Minutes, item.Title);
            Console.WriteLine("待确认 {0} 项", book.Items.Count(p => !p.Planned && !p.Done));
            return 0;
        }
    }
}
