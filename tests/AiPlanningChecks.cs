using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Shike
{
    static partial class Check
    {
        private static string AiSample(DateTime date)
        {
            return @"{""summary"":""先准备材料，再参加讨论。"", ""events"":[
                {""title"":""小组讨论"",""category"":""科研"",""date"":""DAY"",""time"":""15:00"",""minutes"":60,""remind"":15,""location"":""研讨室"",""detail"":""带上讲义""},
                {""title"":""整理材料"",""category"":""科研"",""date"":""DAY"",""time"":"""",""minutes"":45,""remind"":10,""detail"":""整理两张图""},
                {""title"":""提交记录"",""category"":""学习"",""date"":""DAY"",""time"":""15:30"",""minutes"":10,""remind"":0,""detail"":""""}]}"
                .Replace("DAY", date.ToString("yyyy-MM-dd"));
        }

        private static void AiPlanningChecks()
        {
            var day = now.Date.AddDays(1);
            var book = new Journal();
            var existing = new Plan
            {
                Title = "私人标题",
                Note = "个人备注",
                Source = "群名",
                Minutes = 60,
                At = day.AddHours(9),
                Planned = true,
                Flexible = true
            };
            book.Items.Add(existing);
            book.Items.Add(new Plan { Title = "未确认消息", Flexible = true });
            var request = new AiRequest("帮我安排讨论", now, 7, book, true);
            Must(request.Prompt.Contains("10:00-11:00") && !request.Prompt.Contains("私人标题")
                && !request.Prompt.Contains("群名") && !request.Prompt.Contains("个人备注")
                && !request.Prompt.Contains("未确认消息"), "only free time can be shared");
            Must(!new AiRequest("安排讨论", now, 7, book, false).Prompt.Contains("10:00-11:00"), "no calendar by default");

            string sample = AiSample(day);
            foreach (var invalid in new[] { "not json", AiSample(day.AddDays(7)), sample.Replace("15:00", "31:00"),
                sample.Replace("45", "-1"), sample.Replace(@"""remind"":15", @"""remind"":15,""command"":""test""") })
            {
                bool rejected = false;
                try
                {
                    AiBatch.Parse(request, invalid);
                }
                catch (FormatException) { rejected = true; }
                Must(rejected && book.Items.Count == 2, "untrusted model output is validated");
            }
            var batch = AiBatch.Parse(request, sample);
            var options = batch.Preview(book, now);
            var prep = options.Single(c => c.Item.Title == "整理材料");
            Must(prep.Start == day.AddHours(10) && options.Count(p => p.Start.HasValue) == 2, "local conflicts and free slots");
            Must(book.Items.Count == 2 && existing.At == day.AddHours(9), "preview never changes existing tasks");
            Must(!batch.TryWrite(book, new[] { prep }, now, () => false, out _) && book.Items.Count == 2,
                "aborted storage leaves no planned items");
            Must(batch.TryWrite(book, new[] { prep }, now, () => true, out _) && book.Items.Count == 3, "write only selected items");
            Must(book.Items.Last().Planned && book.Items.Last().Lead == 10 && !book.Items[1].Planned, "confirmed reminders only");
            Must(!batch.TryWrite(book, new[] { prep }, now, () => true, out _) && book.Items.Count == 3,
                "cannot repeat a write");
            Must(!AiBatch.Parse(request, sample).Preview(book, now).Single(x => x.Item.Title == "整理材料").Start.HasValue,
                "prevent duplicates on regeneration");
            var meeting = options.Single(x => x.Item.Title == "小组讨论");
            Must(meeting.Item.Location == "研讨室" && meeting.Item.Note == "带上讲义", "AI separates venue and notes");
            book.Items.Add(new Plan { Title = "临时来访", Planned = true, At = day.AddHours(15) });
            Must(!batch.TryWrite(book, new[] { meeting }, now, () => true, out _), "check for conflicts after preview");
        }

        private static void AiWindowChecks()
        {
            var win = new Desk(new Journal { Sound = false }, () => { });
            int calls = 0;
            win.GenerateAi = (prompt, token) =>
            {
                calls++;
                return Task.FromResult(AiSample(DateTime.Today.AddDays(1)));
            };
            win.Show();
            win.Left = -14000;
            win.Top = -14000;
            try
            {
                Click(win, "AI 计划");
                win.UpdateLayout();
                var goal = Elements(win).OfType<TextBox>().Single(t => t.AcceptsReturn);
                goal.Text = "明天下午三点讨论一小时，提前整理两张图，三点半提交记录。";
                Must(calls == 0 && !HasAction(win, "写入日程"), "AI only runs on explicit request");
                Click(win, "生成计划");
                PumpUntil(win, () => HasAction(win, "写入日程"));
                Must(calls == 1 && win.Data.Items.Count == 0, "preview does not save");
                Shot(win, "ai-plan");
                var approved = Elements(win).OfType<CheckBox>().First(c => c.IsChecked == true);
                approved.IsChecked = false;
                Click(win, "写入日程");
                Must(win.Data.Items.Count == 1 && win.Data.Items.All(x => x.Planned), "write only selected nonconflicting calendar entries");
                Must(HasAction(win, "自动排程"), "opens calendar on success");
                Click(win, "AI 计划");
                Click(win, "返回");
                Must(HasAction(win, "自动排程"), "return to week");
                win.ReviewImage(SampleNotice(".png", System.Drawing.Imaging.ImageFormat.Png), "已校对的文字");
                Click(win, "AI 计划");
                win.UpdateLayout();
                Must(Elements(win).OfType<TextBox>().Single(t => t.AcceptsReturn).Text == "已校对的文字"
                    && calls == 1, "image text is not sent when opening AI");
                Click(win, "返回");
                Must(HasAction(win, "提取待办"), "back to image keeps review");
                CheckAiCancellation(win);
            }
            finally { win.Close(); }
        }

        private static void CheckAiCancellation(Desk win)
        {
            var oldContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(win.Dispatcher));
            var response = new TaskCompletionSource<string>();
            var token = CancellationToken.None;
            try
            {
                win.GenerateAi = (prompt, cancel) => { token = cancel; return response.Task; };
                Click(win, "AI 计划");
                Click(win, "生成计划");
                Must(HasAction(win, "取消生成"), "can stop generation");
                Click(win, "返回");
                Must(token.IsCancellationRequested && HasAction(win, "提取待办"), "closing the page cancels generation");
                Click(win, "AI 计划");
                win.GenerateAi = (prompt, cancel) => Task.FromResult(AiSample(DateTime.Today.AddDays(1)));
                Click(win, "生成计划");
                Must(HasAction(win, "写入日程"), "a cancelled request never blocks the next one");
                response.SetResult(AiSample(DateTime.Today.AddDays(2)));
                win.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Must(HasAction(win, "写入日程") && win.Data.Items.Count == 1, "late replies cannot write to the current view");
            }
            finally { SynchronizationContext.SetSynchronizationContext(oldContext); }
        }

        // 仅 --live-ai 手动触发。发送虚构输入，使用临时加密文件，绝不触碰用户的日程。
        private static void LiveAiCheck()
        {
            var book = new Journal { Sound = false };
            var current = DateTime.Now;
            var request = new AiRequest("明天下午三点到三点半参加读书会，提前十分钟提醒。只安排这件事。", current, 3, book, false);
            var raw = CodexPlanner.GenerateAsync(request.Prompt, CancellationToken.None).GetAwaiter().GetResult();
            var batch = AiBatch.Parse(request, raw);
            var preview = batch.Preview(book, current);
            Must(preview.Single().Start == current.Date.AddDays(1).AddHours(15), "live date extraction");
            var path = Path.Combine(Path.GetTempPath(), "shike-" + Guid.NewGuid().ToString("N") + ".bin");
            try
            {
                bool Save()
                {
                    Vault.Save(path, book);
                    return true;
                }
                Must(batch.TryWrite(book, preview, current, Save, out _), "write live draft to isolated test vault");
                var saved = Vault.Load(path).Items.Single();
                Must(saved.Planned && saved.Lead == 10 && saved.Minutes == 30, "live reminder persisted");
                Console.WriteLine("Verified live AI to encrypted schedule: {0:yyyy-MM-dd HH:mm} / {1} min / {2} min advance",
                    saved.At, saved.Minutes, saved.Lead);
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}
