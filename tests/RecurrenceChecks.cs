using System;
using System.Linq;
using System.IO;

namespace Shike
{
    static partial class Check
    {
        private static void RecurrenceChecks()
        {
            var meeting = ChatParser.Parse("每周二晚七点开组会", now);
            var first = new DateTime(2026, 12, 22, 19, 0, 0);
            Must(meeting.Title == "组会" && meeting.At == first && meeting.Pattern == Repeat.Weekly, "native weekly Chinese schedule");
            Must(ChatParser.Parse("每周二19:00组会", first.AddMinutes(5)).At == first.AddDays(7), "advance a missed Tuesday");
            Must(ChatParser.Parse("每天早上八点读书", now).Pattern == Repeat.Daily, "daily language");
            Must(ChatParser.Parse("每周二晚七点组会取消", now).Pattern == Repeat.Once, "never create cancelled recurring event");
            var book = new Journal();
            book.Items.Add(meeting);
            meeting.SetStart(first, now);
            book.StartSeries(meeting, now);
            var future = first.AddDays(7 * 80);
            book.EnsureSeries(future.Date, 7, now);
            book.EnsureSeries(future.Date, 7, now);
            Must(book.Items.Count(x => x.At == future) == 1 && book.Items.Count < 10, "long term series, no mass duplication");
            var next = book.Items.First(x => x.At == first.AddDays(7));
            meeting.MarkDone(true, first);
            Must(!next.Done && TimerRules.Alert(next, next.At.Value) == TimerRules.Due, "each occurrence owns its reminder");
            book.RemoveOne(next);
            book.EnsureSeries(now.Date, 14, now);
            Must(!book.Items.Any(x => x.At == first.AddDays(7)), "skip remains skipped");
            var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
            try
            {
                Vault.Save(file, book);
                var restored = Vault.Load(file);
                restored.EnsureSeries(future.Date, 14, future);
                Must(restored.Series.Count == 1 && restored.Items.Count(x => x.At == future) == 1
                    && restored.Items.Any(x => x.At == future.AddDays(7)), "recurrence survives restart");
                restored.StopSeries(meeting.SeriesId, first.AddHours(2));
                restored.EnsureSeries(future.Date, 14, future);
                Must(!restored.Series.Any() && restored.Items.Count == 1 && restored.Items.Single().Done,
                    "stop keeps past completions");
            }
            finally { if (File.Exists(file)) File.Delete(file); }
        }
    }
}
