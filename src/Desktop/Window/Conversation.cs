using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        // 对话草稿和上一轮结果只留在内存。日程库中仅保存开关和明确确认的修改。
        private bool localAiReady;
        private bool ShowAssistant => Data.ShowAssistant ?? (connections.Active != Provider.Codex || localAiReady);
        private string chatText = "", chatQuestion = "", chatAnswer = "";
        private Plan linkedItem;
        private AiBatch pendingChat;
        private List<Proposal> chatPreview = new List<Proposal>();
        private CancellationTokenSource messageJob;
        private bool HasChatReply => chatAnswer.Length != 0;
        private SpanKind chatSpan = SpanKind.Year;

        private void RefreshConversation()
        {
            if (panel == "calendar")
                ShowCalendar();
            else if (panel == "home")
                Home();
        }

        private Button ChatToggle()
        {
            var title = ShowAssistant ? "收起 AI 对话" : "展开 AI 对话";
            var body = Row(LabelText("AI 对话", 12, Accent, true),
                Glyph(ShowAssistant ? Symbol.Up : Symbol.Down, 10, Accent).Space(6));
            return ButtonFor(title, body, () =>
            {
                Data.ShowAssistant = !ShowAssistant;
                Save();
                RefreshConversation();
            }, ShowAssistant ? Pale : Inset, 27, 9).Tool(title);
        }

        private void ClearChat()
        {
            RemoveChatImage();
            chatQuestion = chatAnswer = chatText = "";
            linkedItem = null;
            pendingChat = null;
            chatPreview.Clear();
            RefreshConversation();
        }


        private void ChooseChatSpan(Button source)
        {
            var menu = new ContextMenu { PlacementTarget = source };
            foreach (SpanKind span in Enum.GetValues(typeof(SpanKind)))
            {
                var last = Period.PlanningEnd(DateTime.Today, span).AddDays(-1);
                var option = new MenuItem { Header = PlanningRanges[(int)span] + $"   至 {last:yyyy-MM-dd}", IsChecked = chatSpan == span };
                option.Click += (s, e) =>
                {
                    if (chatSpan == span)
                        return;
                    string draft = chatText.Length > 0 || pendingChat == null ? chatText : chatQuestion;
                    chatSpan = span;
                    chatText = draft;
                    chatQuestion = chatAnswer = "";
                    pendingChat = null;
                    linkedItem = null;
                    chatPreview.Clear();
                    RefreshConversation();
                };
                menu.Items.Add(option);
            }
            menu.IsOpen = true;
        }

        private IEnumerable<Plan> FutureOptions(DateTime now) => Data.InRange(now, Period.PlanningEnd(now, chatSpan))
            .Where(p => !p.Done && p.At > now)
            .OrderBy(p => p.At);

        // 浏览年历时的远期场次只是投影。仅在选中时将这一场链接到日程库内的真实记录。
        private Plan FindOccurrence(Plan item)
        {
            if (item == null || Data.Items.Contains(item))
                return item;
            Data.EnsureSeries(item.At.Value.Date, 1, DateTime.Now);
            return Data.Items.FirstOrDefault(p => p.SeriesId == item.SeriesId && p.OriginalAt == item.OriginalAt);
        }

        private void ChooseTarget(Button source)
        {
            var menu = new ContextMenu { PlacementTarget = source, MaxHeight = 360 };
            void Add(ItemsControl parent, string name, Plan item)
            {
                var choice = new MenuItem { Header = name, IsChecked = linkedItem == item };
                choice.Click += (s, e) =>
                {
                    linkedItem = FindOccurrence(item);
                    pendingChat = null;
                    chatPreview.Clear();
                    chatQuestion = "";
                    chatAnswer = item == null ? "" : "调整本次  " + When(item.At) + "  " + item.Title;
                    RefreshConversation();
                };
                parent.Items.Add(choice);
            }
            Add(menu, "不关联，按输入内容安排", null);
            var future = FutureOptions(DateTime.Now).ToList();
            foreach (var group in future.GroupBy(p => p.At.Value.ToString("yyyy 年 M 月")))
            {
                ItemsControl parent = menu;
                if (future.Count > 22)
                {
                    parent = new MenuItem { Header = group.Key };
                    menu.Items.Add(parent);
                }
                foreach (var item in group)
                    Add(parent, When(item.At) + "   " + item.Title, item);
            }
            menu.IsOpen = true;
        }

        private bool ResolveTarget(string question, DateTime now)
        {
            if (linkedItem != null)
            {
                if (Data.Items.Contains(linkedItem) && !linkedItem.Done && linkedItem.At > now
                    && linkedItem.At < Period.PlanningEnd(now, chatSpan))
                    return true;
                linkedItem = null;
                chatAnswer = "原日程已变化，请重新关联。";
                return false;
            }
            if (pendingChat != null || !Regex.IsMatch(question, "改到|改为|改成|改至|调整|移到|移动|推迟|提前到|挪到|延后|改期|顺延|往后|往前"))
                return true;
            var matches = FutureOptions(now).Where(p => !string.IsNullOrEmpty(p.Title) && question.Contains(p.Title)).ToList();
            if (matches.Count > 0)
            {
                var source = Regex.Match(question, @"今天|明天|后天|(?:本|这|下)周[一二三四五六日天]");
                if (source.Success && source.Index < question.IndexOf(matches[0].Title, StringComparison.Ordinal))
                {
                    var day = ChatParser.Parse(source.Value + " 12:00 开会", now.Date).At;
                    matches = matches.Where(p => p.At.Value.Date == day?.Date).ToList();
                }
            }
            if (matches.Count == 1)
            {
                linkedItem = FindOccurrence(matches[0]);
                return linkedItem != null;
            }
            chatAnswer = matches.Count > 1 ? "找到多个场次。请点「关联日程」选中要改的那一次，再发送。" :
                "请点「关联日程」选择" + PlanningRanges[(int)chatSpan] + "内要调整的事项，再发送。";
            return false;
        }

        private async void SendChat()
        {
            if (messageJob != null)
            {
                messageJob.Cancel();
                return;
            }
            var typed = chatText.Trim();
            var photo = chatImage;
            if (photo != null && !photo.Ready)
            {
                ShowChatHint(photo.Loading ? "图片还在识别，请稍候。" : "请补充图片文字，或移除图片后发送。");
                return;
            }
            var question = photo == null ? typed :
                (typed.Length == 0 ? "请从图片文字中提取日程。" : typed) + "\n【图片识别文字】\n" + photo.Text.Trim();
            if (question.Length == 0)
                return;
            var now = DateTime.Now;
            chatHint = "";
            void RejectQuestion()
            {
                pendingChat = null;
                chatPreview.Clear();
                if (photo != null)
                    chatHint = chatAnswer;
                RefreshConversation();
            }
            if (Regex.IsMatch(question, @"^(请|帮我|麻烦|把|将)*(取消|删除|停止重复)|(?:取消|删除)(?:掉|了)?[。！]?$"))
            {
                chatAnswer = "请点日程手动删除或跳过本次。要停止后续重复，请用「日历 → 周期计划」。";
                RejectQuestion();
                return;
            }
            if (!ResolveTarget(question, now))
            {
                RejectQuestion();
                return;
            }
            string context = pendingChat != null && chatQuestion.Length + chatAnswer.Length <= 1600
                ? "上一轮需求 " + chatQuestion + "\n上次建议 " + chatAnswer + "\n按最新要求调整 " : "";
            if (context.Length + question.Length > AiRequest.MaxInput)
            {
                chatAnswer = "请将对话和图片文字合计精简到 8000 字以内。";
                RejectQuestion();
                return;
            }
            var request = new AiRequest(context + question, now, Period.PlanningDays(now, chatSpan), Data, false, linkedItem);
            chatImage = null;
            chatQuestion = question;
            chatText = "";
            chatAnswer = "正在生成建议…";
            pendingChat = null;
            chatPreview.Clear();
            using (var job = new CancellationTokenSource())
            {
                messageJob = job;
                RefreshConversation();
                try
                {
                    var response = await GeneratePlanAsync(request.Prompt, job.Token);
                    job.Token.ThrowIfCancellationRequested();
                    pendingChat = AiBatch.Parse(request, response);
                    chatPreview = pendingChat.Preview(Data, DateTime.Now);
                    chatAnswer = DescribeChatResult();
                }
                catch (OperationCanceledException) { chatAnswer = "已取消，未修改日程。"; }
                catch (FormatException) { chatAnswer = "返回的计划不符合要求。请明确日期和时间后再试。"; }
                catch (TimeoutException ex) { chatAnswer = ex.Message; }
                catch (InvalidOperationException ex) { chatAnswer = ex.Message; }
                catch (Exception) { chatAnswer = "请求失败，请在「AI 接口设置」检查所选服务。"; }
                finally
                {
                    if (pendingChat == null && chatQuestion == question)
                    {
                        chatText = typed;
                        chatImage = photo;
                        if (photo != null)
                            chatHint = chatAnswer;
                    }
                    messageJob = null;
                    if (!stopped)
                        RefreshConversation();
                }
            }
        }

        private string DescribeChatResult()
        {
            if (chatPreview.Count == 0)
                return pendingChat.Summary;
            if (chatPreview.Count > 1)
                return pendingChat.Summary + "\n共 " + chatPreview.Count + " 项，请逐项核对。";
            var option = chatPreview.Single();
            if (!option.Start.HasValue)
                return option.Item.Title + " · " + option.Reason + "，日程未改动。";
            if (pendingChat.OriginalTime.HasValue)
                return "仅调整本次「" + option.Item.Title + "」\n" + When(pendingChat.OriginalTime) + " → " + When(option.Start);
            string frequency = option.Item.Pattern == Repeat.Once ? "" : " · " + ScheduleSeries.Label(option.Item.Pattern) + "长期重复";
            string place = string.IsNullOrWhiteSpace(option.Item.Location) ? "" : " · " + option.Item.Location;
            return option.Item.Title + frequency + place + "\n" + When(option.Start) + " · " + option.Item.Minutes + " 分钟" +
                (option.Item.Lead > 0 ? $" · 提前 {option.Item.Lead} 分钟提醒" : " · 到点提醒");
        }

        private void CommitChat()
        {
            var at = chatPreview[0].Start.Value;
            var change = history.Begin(Data, pendingChat.OriginalTime.HasValue ? "AI 改期" : "AI 新增");
            bool success = pendingChat.TryWrite(Data, chatPreview, DateTime.Now, () => change.Commit(Save), out string message);
            chatAnswer = message;
            if (success)
            {
                chatAnswer += " · " + When(at);
                calendarDate = at.Date;
                tab = PreferredTab;
                linkedItem = null;
            }
            else
                chatText = chatQuestion;
            pendingChat = null;
            chatPreview.Clear();
            RefreshConversation();
        }
    }
}
