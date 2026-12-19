using System;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shike
{
    static partial class Check
    {
        private static void WithChatWindow(Action<Desk> check)
        {
            var previous = SynchronizationContext.Current;
            var book = new Journal { Sound = false, Pin = false, ShowAssistant = true, PreferToday = true };
            book.WindowSizes["home"] = new SavedWindowSize { Width = 726, Height = 590 };
            var win = new Desk(book, () => { });
            win.Show();
            try
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(win.Dispatcher));
                win.UpdateLayout();
                check(win);
            }
            finally
            {
                win.Close();
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        private static DataObject PhotoData()
        {
            var data = new DataObject();
            data.SetImage(SampleNotice(".png", ImageFormat.Png));
            return data;
        }

        private static bool HasPhotoText(Desk win) => Elements(win).OfType<TextBox>()
            .Any(t => AutomationProperties.GetName(t) == "图片文字");

        private static void ChatPictureChecks()
        {
            WithChatWindow(win =>
            {
                var outer = (win.Width, win.Height, win.Left, win.Top);
                var now = DateTime.Today.AddHours(15).AddMinutes(25);
                win.LocalTime = () => now;
                var active = new Plan { Title = "整理实验数据", Location = "科研楼 302", Minutes = 60 };
                active.SetStart(now.AddMinutes(-25), now);
                win.Data.Items.Add(active);
                win.Home();
                var image = PhotoData();
                string sent = null;
                win.GenerateAi = (text, token) =>
                {
                    sent = text;
                    return Task.FromResult(@"{""summary"":""建议安排组会。"",""events"":[{""title"":""组会"",""category"":""科研"",
                        ""date"":""DAY"",""time"":""16:00"",""minutes"":30,""remind"":10,""detail"":""""}]}"
                        .Replace("DAY", DateTime.Today.AddDays(1).ToString("yyyy-MM-dd")));
                };
                var typed = NamedField(win, "日程对话");
                typed.Text = "组会前 10 分钟提醒我";
                Must(HasAction(win, "添加图片") && !win.TryChatImage(new DataObject(DataFormats.UnicodeText, "普通文字")), "plain text paste stays native");
                Must(win.IsChatDrop(new Point(40, 30), image) && !win.IsChatDrop(new Point(40, -45), image),
                    "only images over the chat go to the composer");
                var result = new TaskCompletionSource<string>();
                win.RecognizeChatImage = (source, token) => result.Task;
                Must(win.TryChatImage(image) && !HasAction(win, "发送") && HasAction(win, "移除图片"), "attach screenshot with in-progress OCR");
                result.SetResult("明天下午三点组会");
                PumpUntil(win, () => HasPhotoText(win));
                Must(typed == NamedField(win, "日程对话") && sent == null && win.Data.Items.Count == 1, "recognition keeps focus and does not send");
                Must(NamedField(win, "图片文字").Text == "明天下午三点组会", "editable OCR alongside typed message");
                Shot(win, "chat-photo");
                Click(win, "查看对话图片");
                Must(HasAction(win, "切换原图缩放") && outer == (win.Width, win.Height, win.Left, win.Top), "inline zoom without leaving chat");
                Click(win, "关闭图片预览");
                NamedField(win, "图片文字").Text = "明天下午四点组会";
                Click(win, "日历");
                Shot(win, "week-photo");
                Click(win, "月视图");
                Click(win, "收起 AI 对话");
                Click(win, "展开 AI 对话");
                DragDivider(win, -58);
                Must(NamedField(win, "图片文字").Text.Contains("四点") && NamedField(win, "日程对话").Text == typed.Text, "attachment and input survive pages and resize");
                Shot(win, "calendar-photo");
                Click(win, "返回");
                Shot(win, "split-photo");
                Click(win, "发送");
                PumpUntil(win, () => HasAction(win, "确认新增"));
                Must(sent.Contains("明天下午四点组会") && !sent.Contains("三点组会") && sent.Contains(typed.Text)
                    && !sent.Contains("base64") && !sent.Contains("科研楼") && !sent.Contains("image/png"), "only edited text sent");
                Must(!HasAction(win, "移除图片") && win.Data.Items.Count == 1 && outer == (win.Width, win.Height, win.Left, win.Top), "no write until confirmed");
                Shot(win, "photo-proposal");
                Click(win, "确认新增");
                Must(win.Data.Items.Last().At == DateTime.Today.AddDays(1).AddHours(16), "screenshot through AI confirmation");
                Click(win, "撤销");
                Must(win.Data.Items.Count == 1, "confirmed image plan is undoable");
                Click(win, "新对话");
                var late = new TaskCompletionSource<string>();
                win.RecognizeChatImage = (source, token) => late.Task;
                win.TryChatImage(image);
                PumpUntil(win, () => HasAction(win, "查看对话图片"));
                Click(win, "移除图片");
                late.SetResult("过时的文字");
                win.RecognizeChatImage = (source, token) => Task.FromResult("");
                win.TryChatImage(image);
                PumpUntil(win, () => HasPhotoText(win));
                Must(!HasAction(win, "发送") && NamedField(win, "图片文字").Text == "", "blank photo and cancelled stale OCR");
                NamedField(win, "图片文字").Text = "明天四点去图书馆";
                Must(HasAction(win, "发送"), "manual fallback");
                win.GenerateAi = (prompt, ct) => Task.FromResult("bad response");
                Click(win, "发送");
                PumpUntil(win, () => HasPhotoText(win));
                Must(NamedField(win, "图片文字").Text.Contains("图书馆") && NamedField(win, "日程对话").Text == "", "after failed send image and instructions return separately");
                Click(win, "新对话");
                Must(!HasPhotoText(win) && !HasAction(win, "移除图片"), "new chat forgets photo");
                win.RecognizeChatImage = (source, token) => Task.FromResult("明天上午九点组会");
                win.TryChatImage(image);
                PumpUntil(win, () => HasPhotoText(win));
                NamedField(win, "图片文字").Text = new string('字', 8050);
                sent = null;
                win.GenerateAi = (prompt, token) => { sent = prompt; return Task.FromResult("bad response"); };
                Click(win, "发送");
                Must(sent == null && NamedField(win, "图片文字").Text.Length == 8050, "long OCR never silently truncated or submitted");
                Click(win, "移除图片");
                var unsupported = new DataObject(DataFormats.FileDrop, new[] { "test.txt" });
                Must(win.TryChatImage(unsupported) && !HasAction(win, "移除图片"), "nonimage file stays out of chat");
            });
        }

        private static void ChatPictureOcrChecks()
        {
            WithChatWindow(win =>
            {
                var path = Path.Combine(Path.GetTempPath(), "Shike-chat-" + Guid.NewGuid().ToString("N") + ".png");
                try
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(SampleNotice(".png", ImageFormat.Png)));
                    using (var file = File.Create(path))
                        png.Save(file);
                    foreach (var data in new[] { new DataObject(DataFormats.FileDrop, new[] { path }), PhotoData(),
                        new DataObject("PNG", new MemoryStream(File.ReadAllBytes(path))) })
                    {
                        Must(win.TryChatImage(data), "file drop or screenshot accepted");
                        PumpUntil(win, () => HasPhotoText(win));
                        var text = NamedField(win, "图片文字").Text;
                        Must(ChatParser.Read(text, now).Single().At == now.Date.AddDays(1).AddHours(15), "Windows OCR inside chat");
                        Must(win.Data.Items.Count == 0 && HasAction(win, "发送"), "attachment ready but still private");
                        Click(win, "移除图片");
                    }
                }
                finally { File.Delete(path); }
            });
        }
    }
}
