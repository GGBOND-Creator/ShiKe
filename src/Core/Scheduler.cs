using System;
using System.Collections.Generic;
using System.Linq;

namespace Shike
{
    public sealed class Proposal
    {
        public Plan Item
        {
            get;
        }
        public DateTime? Start
        {
            get;
        }
        public string Reason
        {
            get;
        }

        public Proposal(Plan item, DateTime? start, string reason)
        {
            Item = item;
            Start = start;
            Reason = reason;
        }
    }

    /// <summary>
    /// 只生成建议。先占用已确认的时段，按截止时间给弹性任务找连续空档。
    /// 用户确认后再提交，排不下的任务不会吞掉原提醒。
    /// </summary>
    public static class Scheduler
    {
        public const int ReminderDays = 14;

        public static bool Overlaps(Plan item, DateTime start, int minutes)
        {
            if (!item.At.HasValue || item.Done)
                return false;
            var current = new Interval(item.At.Value, item.At.Value.AddMinutes(item.Minutes));
            return current.Intersects(new Interval(start, start.AddMinutes(minutes)));
        }

        public static List<Proposal> Suggest(Journal book, DateTime now, SpanKind span = SpanKind.Year)
            => Suggest(book, book.Items, now, span);

        // AI 预览只处理本次生成的候选项，原有弹性任务和待确认消息都保留原状。
        internal static List<Proposal> Suggest(Journal book, IEnumerable<Plan> candidates, DateTime now, SpanKind span = SpanKind.Year)
        {
            var result = new List<Proposal>();
            var limit = Period.PlanningEnd(now, span);
            var busy = book.InRange(now.Date.AddDays(-1), limit).Where(p => !p.Done)
                .ToDictionary(p => p.Id, p => Block(p.At.Value, p.Minutes));

            // 聊天文本必须逐条核对。只有结构化导入的固定事项可以一并确认。
            var fixedDrafts = candidates.Where(p => !p.Planned && !p.Done && !p.Flexible
                && !p.Uncertain && p.ImportKey != null && p.At < limit);
            foreach (var item in fixedDrafts.OrderBy(p => p.At))
            {
                DateTime start = item.At.Value;
                if (start <= now || start.AddMinutes(item.Minutes) > limit)
                {
                    result.Add(new Proposal(item, null, start <= now ? "时间已过" : "结束时间超出规划范围"));
                    continue;
                }
                var slots = ScheduleSeries.Dates(item, start, (limit - start.Date).Days)
                    .Select(at => Block(at, item.Minutes)).ToList();
                if (slots.Count == 0 || slots.Any(slot => busy.Values.Any(slot.Intersects)))
                {
                    result.Add(new Proposal(item, null, "与已有安排重叠"));
                    continue;
                }
                for (int index = 0; index < slots.Count; index++)
                    busy[item.Id + "/" + index] = slots[index];
                result.Add(new Proposal(item, item.At, "固定时间"));
            }

            var flexible = candidates.Where(p => p.Flexible && !p.Done && !p.Uncertain
                    && (!p.Earliest.HasValue || p.Earliest < limit) && (!p.Planned || !p.At.HasValue || p.At < limit))
                .Where(p => !p.Planned || !p.At.HasValue || p.At.Value > now ||
                    (p.At >= now.Date && p.At.Value.AddMinutes(p.Minutes) <= now))
                .OrderBy(p => p.Due ?? DateTime.MaxValue).ThenBy(p => p.Earliest ?? now);

            foreach (var item in flexible)
            {
                // 其他任务原有预约始终保留到此任务找到位置为止。
                var occupied = busy.Where(pair => pair.Key != item.Id).Select(pair => pair.Value);
                var start = FindTime(item, book.Hours, occupied, now, limit);
                if (start == null)
                {
                    result.Add(new Proposal(item, null, item.Due <= now ? "已过截止时间" : "所选范围内没有合适的连续空档"));
                    continue;
                }

                busy[item.Id] = Block(start.Value, item.Minutes);
                if (!item.Planned || start != item.At)
                    result.Add(new Proposal(item, start, item.Planned ? "调整时间" : "按空档安排"));
            }
            return result;
        }

        private static Interval Block(DateTime start, int minutes) => new Interval(start, start.AddMinutes(minutes));

        private static DateTime? FindTime(Plan item, string[] hours, IEnumerable<Interval> occupied, DateTime now, DateTime limit)
        {
            DateTime first = now.Date.AddMinutes((Math.Floor(now.TimeOfDay.TotalMinutes / 5) + 1) * 5);
            if (item.Earliest > first)
                first = item.Earliest.Value;
            if (item.Due < limit)
                limit = item.Due.Value;

            var blocks = occupied.Where(x => x.End > first && x.Start < limit).OrderBy(x => x.Start).ToArray();
            for (var day = first.Date; day < limit; day = day.AddDays(1))
            {
                var openings = Availability.Parse(hours[Availability.DayIndex(day)], day);
                foreach (var opening in openings)
                {
                    var cursor = first > opening.Start ? first : opening.Start;
                    DateTime end = opening.End < limit ? opening.End : limit;
                    foreach (var block in blocks)
                    {
                        if (block.End <= cursor)
                            continue;
                        if (cursor.AddMinutes(item.Minutes) <= block.Start)
                            break;
                        cursor = block.End;
                    }
                    if (cursor.AddMinutes(item.Minutes) <= end)
                        return cursor;
                }
            }
            return null;
        }

        public static bool TryApply(Journal book, IEnumerable<Proposal> suggestions, DateTime now, out string message,
            SpanKind span = SpanKind.Year)
        {
            // 预览期间可能有新会议进入或跨过开始时刻。批次失效时一项也不改。
            var accepted = suggestions.Where(p => p.Start.HasValue).ToList();
            var fresh = Suggest(book, now, span);
            if (accepted.Count == 0 || accepted.Any(p => !fresh.Any(f => f.Item == p.Item && f.Start == p.Start)))
            {
                message = "可用时间发生了变化，请重新预览。";
                return false;
            }
            foreach (var p in accepted)
                p.Item.SetStart(p.Start.Value, now);
            message = "已安排 " + accepted.Count + " 项";
            return true;
        }
    }
}
