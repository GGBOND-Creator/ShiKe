using System;
using System.Collections.Generic;
using System.Linq;

namespace Shike
{
    /// <summary>按电脑本地时间划分今天的安排。时间过去不会自动完成事项。</summary>
    public sealed class TodayAgenda
    {
        public int Total
        {
            get; private set;
        }
        public int Completed
        {
            get; private set;
        }
        public Plan Current => Active.FirstOrDefault();
        public Plan Next => Upcoming.FirstOrDefault();
        public List<Plan> Active { get; } = new List<Plan>();
        public List<Plan> Upcoming { get; } = new List<Plan>();
        public List<Plan> Overdue { get; } = new List<Plan>();

        public static TodayAgenda Read(Journal book, DateTime now)
        {
            var view = new TodayAgenda();
            var today = now.Date;
            foreach (var p in book.Items.Where(x => x.Planned && x.At.HasValue && x.At < today.AddDays(1)).OrderBy(x => x.At))
            {
                var start = p.At.Value;
                var end = start.AddMinutes(p.Minutes);
                if (start < today && (p.Done || end <= now))
                    continue;
                view.Total++;
                if (p.Done)
                    view.Completed++;
                else if (start > now)
                    view.Upcoming.Add(p);
                else if (end <= now)
                    view.Overdue.Add(p);
                else
                    view.Active.Add(p);
            }
            return view;
        }

        public double Progress(DateTime now)
        {
            if (Current == null)
                return 0;
            var elapsed = (now - Current.At.Value).TotalMinutes;
            return Math.Max(0, Math.Min(1, elapsed / Current.Minutes));
        }
    }

    public sealed partial class Journal
    {
        // 周视图和今日执行共用。手动指定时刻后，自动排程不再移动这一次。
        public bool TryMoveOne(Plan item, DateTime start, DateTime now, out string message)
        {
            if (!Items.Contains(item) || !item.Planned || item.Done || !item.At.HasValue)
                message = "日程已变化，请重新选择";
            else if (start <= now || start.Year > 2199)
                message = "请选择有效的未来时间";
            else if (start == item.At)
                message = "与原时间相同";
            else
            {
                var conflict = InRange(start.Date.AddDays(-1), start.Date.AddDays(2))
                    .FirstOrDefault(p => p != item && Scheduler.Overlaps(p, start, item.Minutes));
                if (conflict != null)
                {
                    message = $"与「{conflict.Title}」重叠，请另选时间";
                    return false;
                }
                item.SetStart(start, now);
                item.Flexible = false;
                item.Earliest = item.Due = null;
                message = $"本次已移至 {start:M 月 d 日 HH:mm}";
                return true;
            }
            return false;
        }
    }
}
