using System;
using System.Linq;

namespace Shike
{
    static partial class Check
    {
        private static void TodayAndUndoChecks()
        {
            var book = new Journal();
            Plan Add(DateTime at, string title)
            {
                var p = new Plan { Title = title, Location = "会议室", Minutes = 30 };
                p.SetStart(at, now);
                book.Items.Add(p);
                return p;
            }

            var done = Add(now.AddHours(-3), "已完成");
            done.MarkDone(true, now);
            var missed = Add(now.AddMinutes(-30), "刚结束");
            var current = Add(now.AddMinutes(-15), "正在做");
            var next = Add(now.AddMinutes(15), "下一项");
            Add(now.Date.AddDays(1), "明天");
            book.Items.Add(new Plan { At = now, Title = "草稿" });
            var view = TodayAgenda.Read(book, now);
            Must(view.Current == current && view.Next == next && view.Overdue.Single() == missed, "today partitions boundaries");
            Must(view.Completed == 1 && view.Total == 4 && view.Progress(now) == .5, "today count and elapsed");
            Must(view.Progress(now.AddDays(-1)) == 0 && view.Progress(now.AddDays(1)) == 1, "progress clamped");
            Must(TodayAgenda.Read(book, now.AddMinutes(15)).Current == next, "turn over on end");
            Must(TodayAgenda.Read(book, now.AddDays(2)).Total == 0, "no phantom tasks");
            var overnight = Add(now.Date.AddMinutes(-12), "跨夜");
            Must(TodayAgenda.Read(book, now.Date).Current == overnight && TodayAgenda.Read(book, now).Total == 4, "overnight only while ongoing");
            Must(!book.TryMoveOne(current, now, now, out _) && !book.TryMoveOne(current, next.At.Value, now, out _), "reject past and conflicts");
            Must(!book.TryMoveOne(done, now.AddHours(4), now, out _) && !book.TryMoveOne(book.Items[5], now.AddHours(4), now, out _), "cannot drag done or draft");
            var history = new ScheduleHistory();
            var move = history.Begin(book, "移动");
            current.Fired = 2;
            Must(book.TryMoveOne(current, now.AddHours(1), now, out _) && move.Commit(() => true), "move once");
            var moved = book.Items.Single(p => p.Id == current.Id);
            Must(moved.Location == "会议室" && moved.Fired == 0 && moved.At == now.AddHours(1), "move re-arms reminders");
            var finish = history.Begin(book, "完成");
            moved.MarkDone(true, now);
            Must(finish.Commit(() => true) && history.Next == "完成", "newest first");
            var later = Add(now.AddHours(4), "后台到达");
            next.Fired = 2;
            book.Pin = false;
            Must(!history.Undo(book, () => false) && book.Items.Single(p => p.Id == current.Id).Done, "failed undo stays undoable");
            Must(history.Undo(book, () => true) && !book.Items.Single(p => p.Id == current.Id).Done && history.Next == "移动", "undo completion");
            Must(history.Undo(book, () => true) && book.Items.Single(p => p.Id == current.Id).At == now.AddMinutes(-15), "undo move");
            Must(book.Items.Contains(later) && next.Fired == 2 && !book.Pin && history.Next == null, "preserve unrelated arrivals, alarms, settings");

            var add = history.Begin(book, "周期");
            var weekly = Add(now.AddDays(1), "例会");
            weekly.Pattern = Repeat.Weekly;
            book.StartSeries(weekly, now);
            add.Commit(() => true);
            book.EnsureSeries(now.Date, 50, now);
            var skip = history.Begin(book, "跳过");
            book.RemoveOne(weekly);
            skip.Commit(() => true);
            history.Undo(book, () => true);
            Must(book.Series.Single().Skipped.Count == 0 && book.Items.Count(p => p.Id == weekly.Id) == 1, "undo restores skipped slot");
            var stop = history.Begin(book, "停止");
            book.StopSeries(weekly.Id, now);
            stop.Commit(() => true);
            history.Undo(book, () => true);
            Must(book.Series.Count == 1 && book.Items.Count(p => p.SeriesId == weekly.Id) > 4, "undo stopped series");
            history.Undo(book, () => true);
            Must(!book.Series.Any() && !book.Items.Any(p => p.SeriesId == weekly.Id), "undo creation includes later generated occurrences");

            var edits = history.Begin(book, "导入");
            book.Ingest("消息", new[] { new Plan { Title = "一" }, new Plan { Title = "二" } }, now);
            edits.Commit(() => true);
            book.Ingest("消息", new[] { new Plan { Title = "三" } }, now);
            history.Undo(book, () => true);
            Must(book.History.Count == 1 && book.Items.Any(p => p.Title == "三") && book.Ingest("消息", new[] { new Plan { Title = "一" } }, now) == 1, "undo only imported batch and matching fingerprints");
            var failed = history.Begin(book, "删除");
            book.RemoveOne(next);
            Must(!failed.Commit(() => false) && book.Items.Any(p => p.Id == next.Id) && history.Next == null, "no undo record on failure");
            var notes = history.Begin(book, "补充备注");
            later.Note = "临时说明";
            notes.Commit(() => true);
            later.Fired = TimerRules.Advance;
            history.Undo(book, () => true);
            Must(later.Note == "" && later.Fired == TimerRules.Advance, "undo text keeps a later alarm");
            for (int i = 0; i < 23; i++)
            {
                var edit = history.Begin(book, "编辑");
                book.Items[0].Title = i.ToString();
                edit.Commit(() => true);
            }
            while (history.Undo(book, () => true))
            {
            }
            Must(book.Items[0].Title == "2", "history bounded to latest 20 operations");
        }
    }
}
