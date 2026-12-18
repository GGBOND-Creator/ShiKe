using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;

namespace Shike
{
    public readonly struct Interval
    {
        public DateTime Start
        {
            get;
        }
        public DateTime End
        {
            get;
        }

        public Interval(DateTime start, DateTime end)
        {
            Start = start;
            End = end;
        }

        // 相邻时间段允许首尾相接，例如 10:00 结束后可以立刻开会。
        public bool Intersects(Interval other) => Start < other.End && other.Start < End;
    }

    public static class Availability
    {
        public static string[] DefaultHours() =>
            Enumerable.Repeat("09:00-11:00 13:00-17:00 19:00-21:00", 7).ToArray();

        public static int DayIndex(DateTime date) => ((int)date.DayOfWeek + 6) % 7;

        public static List<Interval> Parse(string input, DateTime date = default)
        {
            var result = new List<Interval>();
            foreach (string pair in input.Trim().Split(new[] { ' ', ',', '，', '；', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] times = pair.Replace('：', ':').Split('-');
                if (times.Length != 2)
                    throw new FormatException("每段请写成 09:00-11:00。");
                var slot = new Interval(Clock(date, times[0]), Clock(date, times[1]));
                if (slot.Start >= slot.End)
                    throw new FormatException("结束时间应晚于开始时间。");
                if (result.Any(slot.Intersects))
                    throw new FormatException("可用时间有重叠。");
                result.Add(slot);
            }
            return result.OrderBy(x => x.Start).ToList();
        }

        public static DateTime Clock(DateTime date, string clock)
        {
            if (!DateTime.TryParseExact(clock, new[] { "H:mm", "HH:mm" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime stamp))
                throw new FormatException("时间请按 09:30 的格式填写。");
            return date.Date + stamp.TimeOfDay;
        }
    }
}
