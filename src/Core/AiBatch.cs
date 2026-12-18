using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Shike
{
    /// <summary>模型只提供纯数据。校验、时间冲突、重复检测和最终写入均由本机完成。</summary>
    public sealed class AiBatch
    {
        private readonly List<Plan> drafts = new List<Plan>();
        private readonly Plan target;
        public DateTime? OriginalTime
        {
            get;
        }
        public string Summary
        {
            get;
        }

        private AiBatch(string summary, AiRequest request)
        {
            Summary = summary;
            target = request.Target;
            OriginalTime = request.OriginalTime;
        }

        public static AiBatch Parse(AiRequest request, string response)
        {
            var root = PlanFile.ParseObject(response);
            PlanFile.CheckFields(root, "summary events");
            var batch = new AiBatch(PlanFile.Required(root, "summary", 500), request);
            if (!root.TryGetValue("events", out var value) || !(value is object[] rows) || rows.Length > 40)
                throw new FormatException("AI 应返回最多 40 个事项。请缩短规划范围。");

            if (request.Target != null && rows.Length > 1)
                throw new FormatException("一次只调整所选的日程。");
            foreach (var row in rows)
            {
                if (!(row is Dictionary<string, object> fields))
                    throw new FormatException("日程格式有误。");
                PlanFile.CheckFields(fields, "title date time minutes category location detail remind repeat");
                if (fields.TryGetValue("location", out var location) && location is string place && string.IsNullOrWhiteSpace(place))
                    fields.Remove("location");
                var repeat = fields.TryGetValue("repeat", out var valueRepeat)
                    ? ScheduleSeries.Parse(valueRepeat as string) : Repeat.Once;
                fields.Remove("repeat");
                var category = PlanFile.Required(fields, "category", 12);
                fields.Remove("category");
                if (!fields.TryGetValue("remind", out var lead) || !(lead is int))
                    throw new FormatException("缺少提前提醒分钟数。");
                foreach (var key in new[] { "time", "detail" })
                {
                    if (!fields.TryGetValue(key, out var field) || !(field is string text))
                        throw new FormatException("缺少时间或说明。");
                    if (string.IsNullOrWhiteSpace(text))
                        fields.Remove(key);
                }

                var draft = PlanFile.ReadEvent(fields, request.FirstDay, request.LastDay);
                if (repeat != Repeat.Once && (!request.AllowsRepeat || !draft.At.HasValue
                    || !ScheduleSeries.Matches(repeat, draft.At.Value, draft.At.Value)))
                    throw new FormatException("长期日程需要明确的重复要求和固定时间。");
                draft.Pattern = repeat;
                draft.Category = category;
                draft.Source = "AI 计划";
                if (request.Target != null)
                {
                    if (repeat != Repeat.Once || draft.At == null)
                        throw new FormatException("改期需要具体的日期和时间。");
                    // 只采纳模型给出的新时间，原始备注、标题和提醒配置不交由模型覆盖。
                    draft.Title = request.Target.Title;
                    draft.Location = request.Target.Location;
                    draft.Minutes = request.Target.Minutes;
                    draft.Lead = request.Target.Lead;
                    draft.Silent = request.Target.Silent;
                    draft.Category = request.Target.Category;
                    draft.Note = "";
                }
                string time = draft.At?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "flexible";
                if (draft.At?.AddMinutes(draft.Minutes) > request.LastDay.AddDays(1))
                    throw new FormatException("结束时间超出规划范围。");
                draft.ImportKey = Journal.Hash("ai\n" + draft.Earliest.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    + "\n" + time + "\n" + draft.Title);
                batch.drafts.Add(draft);
            }
            return batch;
        }

        public List<Proposal> Preview(Journal book, DateTime now)
        {
            if (target != null)
                return PreviewMove(book, now);
            var unique = new List<Plan>();
            var result = new List<Proposal>();
            var keys = new HashSet<string>(book.Items.Select(item => item.ImportKey));
            foreach (var item in drafts)
            {
                bool exists = book.Items.Any(old => old.Title == item.Title && old.At.HasValue
                    && (old.At == item.At || item.Flexible && old.At.Value.Date == item.Earliest));
                if (exists || !keys.Add(item.ImportKey))
                    result.Add(new Proposal(item, null, "已存在或重复"));
                else
                    unique.Add(item);
            }
            result.AddRange(Scheduler.Suggest(book, unique, now));
            return result.OrderBy(p => p.Start ?? DateTime.MaxValue).ToList();
        }

        private List<Proposal> PreviewMove(Journal book, DateTime now)
        {
            if (drafts.Count == 0)
                return new List<Proposal>();
            var draft = drafts.Single();
            var start = draft.At.Value;
            string error = null;
            if (!book.Items.Contains(target) || target.Done || !target.Planned || target.At != OriginalTime)
                error = "原日程已变化，请重新选择";
            else if (target.At <= now)
                error = "原日程已开始，请重新选择";
            else if (start <= now)
                error = "新的时间已过";
            else if (start.AddMinutes(target.Minutes) > Period.PlanningEnd(now, SpanKind.Year))
                error = "新的时间超出年历范围";
            else if (start == OriginalTime)
                error = "与原时间相同";
            else if (book.InRange(start.Date.AddDays(-1), start.Date.AddDays(2)).Any(x => x != target && Scheduler.Overlaps(x, start, target.Minutes)))
                error = "与其他日程重叠";
            return new List<Proposal> { new Proposal(draft, error == null ? draft.At : null, error ?? "仅调整本次") };
        }

        private bool MoveOne(Journal book, DateTime start, DateTime now, Func<bool> save, out string message)
        {
            int index = book.Items.IndexOf(target);
            var moved = target.ScheduledCopy(start, now);
            moved.Flexible = false;
            moved.Earliest = moved.Due = null;
            book.Items[index] = moved;
            bool saved = false;
            try
            {
                saved = save();
            }
            finally { if (!saved) book.Items[index] = target; }
            message = saved ? "已调整「" + target.Title + "」本次时间" : "保存失败，已恢复原时间。";
            return saved;
        }

        public bool TryWrite(Journal book, IEnumerable<Proposal> selection, DateTime now, Func<bool> save, out string message)
        {
            var chosen = selection.ToArray();
            var fresh = Preview(book, now);
            if (chosen.Length == 0 || chosen.Select(p => p.Item.Id).Distinct().Count() != chosen.Length
                || chosen.Any(p => !p.Start.HasValue || !fresh.Any(f => f.Item == p.Item && f.Start == p.Start)))
            {
                message = "日程或时间已变化，请刷新预览后重新确认。";
                return false;
            }

            if (target != null)
                return MoveOne(book, chosen.Single().Start.Value, now, save, out message);

            // 复制后写入，保存失败时原预览仍可使用，也不会误删其他来源的任务。
            var pending = chosen.Select(p => p.Item.ScheduledCopy(p.Start.Value, now)).ToList();
            var newIds = new HashSet<string>(pending.Select(p => p.Id));
            book.Items.AddRange(pending);
            bool stored = false;
            try
            {
                foreach (var entry in pending)
                    book.StartSeries(entry, now);
                stored = save();
            }
            finally
            {
                if (!stored)
                {
                    book.Series.RemoveAll(rule => newIds.Contains(rule.Template.Id));
                    book.Items.RemoveAll(p => newIds.Contains(p.Id) || newIds.Contains(p.SeriesId));
                }
            }
            message = stored ? $"已写入 {pending.Count} 项日程" : "写入失败，已撤回本次操作。";
            return stored;
        }
    }
}
