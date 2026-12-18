using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Shike
{
    static partial class Check
    {
        private static void SchedulingChecks()
        {
            CheckLegacyAgenda();
            var day = new DateTime(2027, 1, 4); // Monday
            var morning = day.AddHours(8);
            var journal = new Journal();
            var session = new Plan { Title = "固定会议", At = day.AddHours(9.5), Minutes = 45, Planned = true };
            var work = new Plan { Title = "整理数据", Minutes = 60, Flexible = true, Earliest = day };
            var quick = new Plan { Title = "订会议室", Minutes = 25, Flexible = true, Due = day.AddHours(11) };
            var uncertain = new Plan { Title = "改期", At = day.AddHours(9), Uncertain = true };
            journal.Items.AddRange(new[] { session, work, quick, uncertain });

            var changes = Scheduler.Suggest(journal, morning);
            Must(changes.Count == 2, "fixed events and ambiguous chat drafts are protected");
            Must(changes.Single(x => x.Item == quick).Start == day.AddHours(9), "earlier deadline goes first");
            Must(changes.Single(x => x.Item == work).Start == day.AddHours(13), "reserve meeting and lunch");
            Must(!work.Planned && work.At == null, "suggestions do not create live alarms");

            var review = changes.Single(x => x.Item == work);
            var block = new Plan { Title = "临时会议", Planned = true, At = day.AddHours(13.5), Minutes = 30 };
            journal.Items.Add(block);
            Must(!Scheduler.TryApply(journal, changes, morning, out _) && !quick.Planned, "revalidate whole batch before changing a single item");
            journal.Items.Remove(block);
            Must(Scheduler.TryApply(journal, changes, morning, out _) && quick.Planned && work.Planned, "apply after confirmation");
            Must(session.At == day.AddHours(9.5) && work.At == review.Start, "keep fixed clock");
            var shifted = Scheduler.Suggest(journal, day.AddHours(15).AddMinutes(1));
            Must(shifted.Single(x => x.Item == work).Start == day.AddHours(15).AddMinutes(5), "reschedule unfinished work, rounded up");
            Must(shifted.Single(x => x.Item == quick).Start == null, "past deadline explicit");
            Must(!Scheduler.Overlaps(session, day.AddHours(10.25), 30), "touching endpoints fit");
            Must(Scheduler.Overlaps(session, day.AddHours(9), 60), "overlap when starts differ");
            work.Done = true;
            Must(Scheduler.Suggest(journal, morning).All(x => x.Item != work), "never moves completed work");

            journal.Hours[0] = "";
            Must(Scheduler.Suggest(journal, morning).Single(x => x.Item == quick).Start == null, "closed day");
            ThrowsFormat(() => Availability.Parse("13:00-14:00 13:30-15:00"), "overlap rejected");
            ThrowsFormat(() => Availability.Parse("17:00-11:00"), "backwards hours rejected");
            var noRoom = new Journal();
            var urgent = new Plan { Title = "交材料", Flexible = true, Minutes = 75, Due = day.AddHours(10) };
            noRoom.Items.Add(urgent);
            Must(Scheduler.Suggest(noRoom, morning).Single().Start == null, "cannot cross deadline");

            const string data = @"~~~study-plan
{""schema"":1,""id"":""demo"",""name"":""研讨课"",""category"":""学习"",""start_date"":""2027-01-04"",""events"":[
{""id"":""a"",""date"":""2027-01-04"",""title"":""整理提纲"",""minutes"":45},
{""date"":""2027-01-04"",""title"":""小组报告"",""minutes"":60,""time"":""16:00"",""remind"":10}]}
~~~";
            string markdown = data.Replace("~~~", new string((char)96, 3));
            var drafts = PlanFile.Parse(markdown);
            var withDetails = PlanFile.Parse(markdown.Replace(@"""id"":""a""", @"""id"":""a"",""location"":""图书馆"",""detail"":""带资料""")).First();
            Must(withDetails.Location == "图书馆" && withDetails.Note == "带资料", "location is separate from free text");
            Must(drafts.Count == 2 && drafts.All(x => !x.Planned), "Markdown produces unconfirmed drafts");
            Must(drafts[0].Flexible && drafts[0].Earliest == day && drafts[0].Due == day.AddDays(1), "event date applies to flexible slot");
            Must(drafts[1].At == day.AddHours(16) && drafts[1].Lead == 10, "preserve event clock and reminder");
            var book = new Journal();
            Must(book.Import(drafts) == 2 && book.Import(PlanFile.Parse(markdown)) == 0, "repeat file import is idempotent");
            Must(Scheduler.Suggest(book, morning).Count(x => x.Start != null) == 2, "fixed imported events visible for approval");
            ThrowsFormat(() => PlanFile.Parse(markdown.Replace("16:00", "31:20")), "invalid hour");
            ThrowsFormat(() => PlanFile.Parse(markdown.Replace("45", "-8")), "negative duration");
            ThrowsFormat(() => PlanFile.Parse(markdown.Replace("\"events\"", "\"phases\":[],\"events\"")), "reject unsupported templates");
            ThrowsFormat(() => PlanFile.Parse(markdown.Replace("2027-01-04", "2027-02-30")), "calendar validation");
            ThrowsFormat(() => PlanFile.Parse(markdown + Environment.NewLine + markdown), "ambiguous input");

            var root = Path.Combine(Path.GetTempPath(), "Shike-test-" + Guid.NewGuid().ToString("N"));
            var envelope = Inbox.Enqueue(root, drafts);
            Must(!File.ReadAllText(envelope).Contains("研讨课"), "no plaintext queue");
            var empty = new Journal();
            Must(Inbox.Receive(root, empty, () => false) == 0 && File.Exists(envelope) && empty.Items.Count == 0, "failed save retains inbox and rolls back");
            Must(Inbox.Receive(root, empty, () => true) == 2 && !File.Exists(envelope), "successful receive");
            Directory.Delete(root);
            var series = new Plan { Title = "组会", Minutes = 45, Category = "科研", Lead = 30 };
            var copies = series.RepeatAfter(day.AddHours(10), Repeat.WeeklyFour, morning);
            Must(copies.Count == 3 && copies.Last().At == day.AddDays(21).AddHours(10), "next three weekly dates");
            Must(copies.All(c => c.Planned && c.Id != series.Id && c.Minutes == 45 && c.Category == "科研"), "independent series entries");
            Must(series.RepeatAfter(day, Repeat.DailySeven, morning).Last().At == day.AddDays(6), "next six days");
            Must(!series.RepeatAfter(day, Repeat.Once, morning).Any(), "once has no copies");
            var silent = new Plan { At = day.AddHours(8), Silent = true, Planned = true };
            Must(TimerRules.Alert(silent, morning) == 0, "silent plan never rings");
        }

        private static void CheckLegacyAgenda()
        {
            // 1.x 存档没有时长、分类、可用时段或完成时间。用合成内容验证向后兼容。
            const string legacy = @"{""History"":[],""Items"":[{""Id"":""old"",""Title"":""旧版日程"",""Planned"":true,""Source"":""手动添加"",""Note"":"""",""Flag"":""""}],""Pin"":true}";
            string temp = Path.GetTempFileName();
            try
            {
                var encrypted = System.Security.Cryptography.ProtectedData.Protect(
                    System.Text.Encoding.UTF8.GetBytes(legacy), null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
                File.WriteAllBytes(temp, encrypted);
                var restored = Vault.Load(temp);
                Must(restored.Hours.Length == 7, "v1 data gets weekly availability");
                var plan = restored.Items.Single();
                Must(plan.Location == "" && restored.WindowSizes.Count == 0, "legacy files get empty metadata and default sizes");
                Must(plan.Title == "旧版日程" && plan.Planned && plan.Minutes == 30 && plan.Category == "日常", "legacy task retained");
            }
            finally { File.Delete(temp); }
        }

        private static void ThrowsFormat(Action action, string description)
        {
            try
            {
                action();
            }
            catch (FormatException) { Must(true, description); return; }
            throw new Exception("FAIL " + description);
        }
    }
}
