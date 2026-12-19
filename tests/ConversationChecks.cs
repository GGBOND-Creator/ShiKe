using System;
using System.Linq;
using System.Windows.Controls;

namespace Shike
{
    static partial class Check
    {
        private static void ConversationChecks()
        {
            var book = new Journal { Sound = false, ShowAssistant = true };
            var first = new Plan
            {
                Title = "读书会",
                Note = "不能发送的内部备注",
                Source = "群组",
                Pattern = Repeat.Weekly,
                Minutes = 45,
                Lead = 10
            };
            first.SetStart(now.Date.AddDays(1).AddHours(10), now);
            first.Location = "原定机密地址";
            book.Items.Add(first);
            book.StartSeries(first, now);
            var next = book.Items.Single(x => x.Id != first.Id);
            var change = new AiRequest("把读书会改到下午三点", now, 7, book, false, first);
            Must(change.Prompt.Contains("10:00") && !change.Prompt.Contains(first.Note) && !change.Prompt.Contains(first.Location), "send only selected calendar context");
            string data = @"{""summary"":""本次推迟到下午"",""events"":[{""title"":""读书会"",""category"":""学习"",
                ""date"":""2026-12-18"",""time"":""15:00"",""minutes"":30,""remind"":0,""detail"":""""}]}";
            var batch = AiBatch.Parse(change, data);
            var preview = batch.Preview(book, now);
            Must(preview.Single().Start == now.Date.AddDays(1).AddHours(15) && first.At.Value.Hour == 10, "move preview only");
            var occupied = new Plan { Planned = true, At = preview[0].Start, Title = "预约" };
            book.Items.Add(occupied);
            Must(!batch.TryWrite(book, preview, now, () => true, out _), "block a move into occupied time");
            book.Items.Remove(occupied);
            Must(!batch.TryWrite(book, preview, now, () => false, out _) && book.Items.Contains(first), "rollback failed move");
            Must(batch.TryWrite(book, preview, now, () => true, out _) && book.Items.Count == 2, "move does not duplicate");
            var moved = book.Items.Single(p => p.Id == first.Id);
            Must(moved.Location == first.Location && next.Location == first.Location, "moved item keeps original venue");
            Must(moved.At.Value.Hour == 15 && moved.Minutes == 45 && moved.Lead == 10 && moved.Note == first.Note
                && next.At.Value.Hour == 10 && book.Series.Single().Template.At.Value.Hour == 10, "only selected occurrence changes");
            book.EnsureSeries(now.Date, 14, now);
            Must(book.Items.Count == 2, "original time does not return");
            ChatUiChecks();
        }

        private static void ChatUiChecks()
        {
            var today = DateTime.Today;
            var book = new Journal { Sound = false, ShowAssistant = true };
            book.Items.Add(new Plan { Title = "读书会", Planned = true, At = today.AddDays(1).AddHours(9) });
            var win = new Desk(book, () => { });
            win.GenerateAi = (query, token) => System.Threading.Tasks.Task.FromResult(
                @"{""summary"":""读书会改到下午三点，其他安排保持原样。"",""events"":[{""title"":""读书会"",""category"":""学习"",
                ""date"":""DAY"",""time"":""15:00"",""minutes"":30,""remind"":15,""detail"":""""}]}"
                .Replace("DAY", today.AddDays(1).ToString("yyyy-MM-dd")));
            win.Show();
            var original = (win.Width, win.Height, win.Left, win.Top);
            try
            {
                var input = NamedField(win, "日程对话");
                input.Text = "明天的读书会改到下午三点";
                Click(win, "发送");
                PumpUntil(win, () => HasAction(win, "确认改期"));
                Must(original == (win.Width, win.Height, win.Left, win.Top), "reply keeps frame and placement");
                Must(book.Items.Single().At.Value.Hour == 9, "conversation does not change time until approved");
                Shot(win, "chat");
                foreach (double scale in new[] { 1.0, 1.25, 1.5 })
                    Shot(win, "chat-" + (int)(100 * scale), scale);
                var chat = NamedField(win, "日程对话");
                var bounds = chat.TranslatePoint(new System.Windows.Point(chat.ActualWidth, chat.ActualHeight), win);
                Must(bounds.Y < win.ActualHeight && bounds.X < win.ActualWidth && chat.ActualWidth > 200,
                    "chat stays within the desktop window");
                Click(win, "确认改期");
                Must(book.Items.Single().At.Value.Hour == 15, "change from home conversation");
                Click(win, "收起 AI 对话");
                Must(original == (win.Width, win.Height, win.Left, win.Top), "collapse keeps frame and placement");
                Must(book.ShowAssistant == false && !HasAction(win, "发送"), "remember user collapse");
                Click(win, "展开 AI 对话");
                Must(book.ShowAssistant == true, "reopen chat");
                Click(win, "日历");
                Must(HasAction(win, "收起 AI 对话"), "conversation available in week");
                win.GenerateAi = (query, token) => System.Threading.Tasks.Task.FromResult(AiSample(today.AddMonths(6)));
                NamedField(win, "日程对话").Text = "半年后安排整理和讨论";
                Click(win, "发送");
                PumpUntil(win, () => HasAction(win, "逐项核对"));
                Click(win, "逐项核对");
                Must(book.Items.Count == 1, "multi preview does not commit");
                Click(win, "写入日程");
                Must(book.Items.Count == 3 && book.Items.Any(x => x.Title == "整理材料"), "commit half-year chat suggestions");
                Click(win, "撤销");
                Must(book.Items.Count == 1 && book.Items.Single().At.Value.Hour == 15, "undo AI batch in a single step");
                Click(win, "撤销");
                Must(book.Items.Single().At.Value.Hour == 9, "undo prior chat move separately");
            }
            finally { win.Close(); }
        }
    }
}
