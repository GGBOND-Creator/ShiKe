using System;

namespace Shike
{
    public static class TimerRules
    {
        public const int None = 0;
        public const int Advance = 1;
        public const int Due = 2;
        public const int Snoozed = 3;

        public static int Alert(Plan p, DateTime now)
        {
            if (!p.Planned || p.Done || !p.At.HasValue || p.Silent)
                return None;
            if (p.Snooze.HasValue)
                return p.Snooze.Value <= now ? Snoozed : None;
            if (p.SeriesId != null && now >= p.At.Value.AddMinutes(p.Minutes))
                return None;
            if (now >= p.At.Value)
                return p.Fired < Due ? Due : None;
            bool timeForAdvance = p.Lead > 0 && p.At.Value.AddMinutes(-p.Lead) <= now;
            return timeForAdvance && p.Fired < Advance ? Advance : None;
        }
        public static void Hold(Plan p, DateTime now)
        {
            p.Snooze = now.AddMinutes(10);
            if (p.At > now && p.Snooze > p.At)
                p.Snooze = p.At;
        }
    }
}
