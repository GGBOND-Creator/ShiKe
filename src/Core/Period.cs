using System;

namespace Shike
{
    public enum SpanKind
    {
        Week, Month, Year
    }

    // 年历按整月滚动，当前月排在第六格，右侧保留六个完整月份。所有区间含起点、不含终点。
    public static class Period
    {
        private const int MonthsBefore = 5;

        public static DateTime Start(DateTime day, SpanKind span)
        {
            switch (span)
            {
                case SpanKind.Week:
                    return day.Date.AddDays(-Availability.DayIndex(day));
                case SpanKind.Month:
                    return new DateTime(day.Year, day.Month, 1);
                case SpanKind.Year:
                    return new DateTime(day.Year, day.Month, 1).AddMonths(-MonthsBefore);
                default:
                    throw new ArgumentOutOfRangeException(nameof(span));
            }
        }

        public static DateTime Shift(DateTime day, SpanKind span, int amount = 1)
        {
            switch (span)
            {
                case SpanKind.Week:
                    return day.Date.AddDays(7 * amount);
                case SpanKind.Month:
                    return day.Date.AddMonths(amount);
                case SpanKind.Year:
                    return day.Date.AddYears(amount);
                default:
                    throw new ArgumentOutOfRangeException(nameof(span));
            }
        }

        public static int Days(DateTime day, SpanKind span) => (Shift(day, span) - day.Date).Days;

        // 周、月规划保持从今天起算。年度规划与默认年历共用末月，已经过去的日期只用于查看。
        public static DateTime PlanningEnd(DateTime now, SpanKind span) =>
            Shift(span == SpanKind.Year ? Start(now, span) : now, span);

        public static int PlanningDays(DateTime now, SpanKind span) => (PlanningEnd(now, span) - now.Date).Days;
    }
}
