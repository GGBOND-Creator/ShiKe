using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Shike
{
    public enum Repeat
    {
        Once, DailySeven, WeeklyFour, Weekly, Daily, Weekdays
    }

    // 1.x 的字段名同时也是加密日程内的 JSON 键，升级时保持兼容。
    public sealed class Plan
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Title = "";
        public string Location = "";
        public string Note = "";
        public string Source = "手动添加";
        public string Category = "日常";
        public string ImportKey;
        public string Flag = "";
        public Repeat Pattern;
        public string SeriesId;
        public DateTime? OriginalAt;

        public DateTime? At;
        public DateTime? Earliest;
        public DateTime? Due;
        public DateTime? CompletedAt;
        public int Minutes = 30;
        public bool Planned;
        public bool Done;
        public bool Flexible;
        public bool Uncertain;

        public DateTime? Snooze;
        public int Lead = 15;
        public int Fired;
        public bool Silent;

        [OnDeserialized]
        private void Upgrade(StreamingContext context)
        {
            Location = Location ?? "";
            Note = Note ?? "";
            if (Minutes <= 0)
                Minutes = 30;
            if (string.IsNullOrWhiteSpace(Category))
                Category = "日常";
        }

        // 字段均为值类型或不可变字符串，快照不会持有可变子对象。
        internal Plan Copy() => (Plan)MemberwiseClone();

        internal Plan ScheduledCopy(DateTime when, DateTime now)
        {
            var copy = Copy();
            copy.SetStart(when, now);
            return copy;
        }

        public void SetStart(DateTime when, DateTime now)
        {
            At = when;
            Planned = true;
            Done = false;
            CompletedAt = null;
            Uncertain = false;
            Flag = "";
            Snooze = null;
            Fired = when.AddMinutes(-Lead) <= now ? 1 : 0;
        }

        public void MarkDone(bool value, DateTime now)
        {
            Done = value;
            CompletedAt = value ? now : (DateTime?)null;
            Snooze = null;
        }

        // 每次发生都有自己的 Id、完成状态和提醒。修改其中一项不影响其他日期。
        public List<Plan> RepeatAfter(DateTime start, Repeat repeat, DateTime now)
        {
            int count = repeat == Repeat.WeeklyFour ? 4 : repeat == Repeat.DailySeven ? 7 : 1;
            int interval = repeat == Repeat.WeeklyFour ? 7 : 1;
            var copies = new List<Plan>();
            for (int index = 1; index < count; index++)
            {
                var copy = new Plan
                {
                    Title = Title,
                    Location = Location,
                    Note = Note,
                    Source = Source,
                    Category = Category,
                    Minutes = Minutes,
                    Lead = Lead,
                    Silent = Silent
                };
                copy.SetStart(start.AddDays(index * interval), now);
                copies.Add(copy);
            }
            return copies;
        }
    }
}
