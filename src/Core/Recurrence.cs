using System;
using System.Collections.Generic;
using System.Linq;

namespace Shike
{
    /// <summary>长期规则和每次日程分开保存。改期、跳过或完成一次，不会改变下一次。</summary>
    public sealed class ScheduleSeries
    {
        public Plan Template;
        public List<DateTime> Skipped = new List<DateTime>();

        public static string Label(Repeat pattern)
        {
            switch (pattern)
            {
                case Repeat.Weekly:
                    return "每周";
                case Repeat.Daily:
                    return "每天";
                case Repeat.Weekdays:
                    return "周一至周五";
                default:
                    return "单次";
            }
        }

        public static Repeat Parse(string name)
        {
            switch (name)
            {
                case "none":
                    return Repeat.Once;
                case "daily":
                    return Repeat.Daily;
                case "weekly":
                    return Repeat.Weekly;
                case "weekdays":
                    return Repeat.Weekdays;
                default:
                    throw new FormatException("不支持该重复方式。");
            }
        }

        public static bool Matches(Repeat pattern, DateTime anchor, DateTime date)
        {
            if (date.Date < anchor.Date)
                return false;
            switch (pattern)
            {
                case Repeat.Weekly:
                    return date.DayOfWeek == anchor.DayOfWeek;
                case Repeat.Daily:
                    return true;
                case Repeat.Weekdays:
                    return Availability.DayIndex(date) < 5;
                default:
                    return date.Date == anchor.Date;
            }
        }

        public static IEnumerable<DateTime> Dates(Plan seed, DateTime from, int days)
        {
            DateTime anchor = seed.At.Value;
            for (int i = 0; i < days; i++)
            {
                DateTime date = from.Date.AddDays(i);
                if (Matches(seed.Pattern, anchor, date))
                    yield return date + anchor.TimeOfDay;
            }
        }

        public IEnumerable<DateTime> Window(DateTime from, int days) =>
            Dates(Template, from, days).Where(at => !Skipped.Contains(at));
    }

    public sealed partial class Journal
    {
        public List<ScheduleSeries> Series = new List<ScheduleSeries>();

        public void StartSeries(Plan first, DateTime now)
        {
            if (first.Pattern == Repeat.Once || first.SeriesId != null)
                return;
            if (!first.Planned || !first.At.HasValue || first.Flexible || !ScheduleSeries.Matches(first.Pattern, first.At.Value, first.At.Value))
                throw new InvalidOperationException("长期日程需要有效的固定起始时间。");

            first.OriginalAt = first.At;
            first.SeriesId = first.Id;
            var rule = new ScheduleSeries { Template = first.ScheduledCopy(first.At.Value, now) };
            Series.Add(rule);
            FillWindow(rule, first.At.Value.Date, Scheduler.ReminderDays, now);
        }

        public int EnsureSeries(DateTime from, int days, DateTime now)
        {
            int before = Items.Count;
            foreach (var series in Series)
                FillWindow(series, from, days, now);
            return Items.Count - before;
        }

        // 年历、排程预览只投影缺少的场次，浏览整年也无需把数百条日程写进文件。
        public IEnumerable<Plan> InRange(DateTime from, DateTime end)
        {
            foreach (var item in Items.Where(p => p.Planned && p.At >= from && p.At < end))
                yield return item;
            foreach (var series in Series)
                foreach (var entry in Missing(series, from.Date, (end.Date - from.Date).Days + 1, from))
                    if (entry.At >= from && entry.At < end)
                        yield return entry;
        }

        // 只为近期与用户查看的周生成实例。用原始时间判重，单次移动后仍占据原来的序号。
        private void FillWindow(ScheduleSeries series, DateTime from, int days, DateTime now)
            => Items.AddRange(Missing(series, from, days, now).ToList());

        private IEnumerable<Plan> Missing(ScheduleSeries series, DateTime from, int days, DateTime now)
        {
            var seed = series.Template;
            var used = new HashSet<DateTime>(Items.Where(p => p.SeriesId == seed.Id && p.OriginalAt.HasValue)
                .Select(p => p.OriginalAt.Value));
            foreach (DateTime at in series.Window(from, days))
            {
                if (!used.Add(at))
                    continue;
                var entry = seed.ScheduledCopy(at, now);
                entry.Id = Guid.NewGuid().ToString("N");
                entry.OriginalAt = at;
                entry.ImportKey = null;
                entry.Earliest = entry.Due = null;
                if (at.AddMinutes(entry.Minutes) <= now)
                    entry.Fired = TimerRules.Due;
                yield return entry;
            }
        }

        public void RemoveOne(Plan item)
        {
            var series = Series.Find(rule => rule.Template.Id == item.SeriesId);
            if (series != null && item.OriginalAt.HasValue)
                series.Skipped.Add(item.OriginalAt.Value);
            Items.Remove(item);
        }

        public void StopSeries(string id, DateTime now)
        {
            if (string.IsNullOrEmpty(id) || Series.RemoveAll(rule => rule.Template.Id == id) == 0)
                return;
            Items.RemoveAll(p => p.SeriesId == id && !p.Done && p.At >= now);
        }

        public Plan NextOccurrence(ScheduleSeries rule, DateTime now)
        {
            return Items.Where(p => p.SeriesId == rule.Template.Id && p.At.HasValue && !p.Done &&
                (p.At.Value.AddMinutes(p.Minutes) > now || p.Snooze.HasValue)).OrderBy(p => p.At).FirstOrDefault();
        }
    }
}
