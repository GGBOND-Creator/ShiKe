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
                Glyph(ShowAssistant ? "\uE70E" : "\uE70D", 10, Accent).Space(6));
            return ButtonFor(title, body, () =>
            {
                Data.ShowAssistant = !ShowAssistant;
                Save();
                RefreshConversation();
                Fit();
            }, ShowAssistant ? Pale : "#EFF4F6", 27, 9).Tool(title);
        }

        private void ClearChat()
        {
            chatQuestion = chatAnswer = chatText = "";
            linkedItem = null;
            pendingChat = null;
            chatPreview.Clear();
            RefreshConversation();
        }

        private FrameworkElement ChatBox(bool wide)
        {
            bool busy = messageJob != null;
            string provider = connectionError ? "检查接口设置" : connections.Label;
            var service = LabelText(provider, 11, Dim, true).Tool(provider);
            var link = ButtonFor("关联日程", LabelText(linkedItem == null ? "关联日程" : "已关联 · " + linkedItem.Title,
                11, Accent, true), () => { }, Pale, 25, 7);
            link.MaxWidth = wide ? 270 : 120;
            link.IsEnabled = !busy;
            link.Click += (s, e) => ChooseTarget(link);
            var clear = Small("新对话", "\uE710", ClearChat);
            clear.IsEnabled = !busy;
            var range = ButtonFor("对话范围", Row(LabelText(PlanningRanges[(int)chatSpan], 11, Accent, true),
                Glyph("\uE70D", 9, Accent).Space(4)), () => { }, Pale, 25, 7);
            range.Tool(PlanningHint(DateTime.Now, chatSpan));
            range.IsEnabled = !busy;
            range.Click += (s, e) => ChooseChatSpan(range);
            var header = Split(service, Row(range.Space(0, 0, 5), link, clear.Space(4)));

            var box = Field(chatText, 46);
            box.BorderThickness = new Thickness(0);
            box.TextWrapping = TextWrapping.Wrap;
            box.AcceptsReturn = true;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.IsReadOnly = busy;
            box.MaxLength = 6000;
            box.FontSize = 13;
            AutomationProperties.SetName(box, "日程对话");
            var placeholder = LabelText("说说要新增或调整的安排…", 13, Dim).Space(9);
            placeholder.IsHitTestVisible = false;
            void ShowHint() => placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            box.TextChanged += (s, e) => { chatText = box.Text; ShowHint(); };
            ShowHint();
            var entry = new Grid();
            entry.Children.Add(box);
            entry.Children.Add(placeholder);
            var send = ButtonFor(busy ? "取消发送" : "发送", Glyph(busy ? "\uE71A" : "\uE72A", 15, "White"),
                SendChat, Accent, 34, 0).Tool(busy ? "取消" : "发送  Enter · 换行  Shift + Enter");
            send.Width = 35;
            send.VerticalAlignment = VerticalAlignment.Center;
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
                {
                    e.Handled = true;
                    if (!busy && !e.IsRepeat)
                        SendChat();
                }
            };
            var input = Card(Split(entry, send.Space(4, 0, 6)), "White", 10, 2);
            input.BorderBrush = BrushOf("#A5CFC5");
            input.BorderThickness = new Thickness(1);
            var body = Stack(header);
            if (HasChatReply)
            {
                var transcript = Stack();
                if (chatQuestion.Length > 0)
                    transcript.Children.Add(DescriptionText("你  " + chatQuestion, 12, Dim));
                transcript.Children.Add(DescriptionText(chatAnswer, 13, Ink).Space(0, 3));
                var scroll = Scroll(transcript);
                scroll.MaxHeight = Height < 600 ? 47 : wide ? 72 : 100;
                scroll.Loaded += (s, e) => scroll.ScrollToEnd();
                var ready = chatPreview.Count(p => p.Start.HasValue);
                if (pendingChat != null && ready > 0 && !busy)
                {
                    bool several = chatPreview.Count > 1;
                    string action = several ? "逐项核对" : pendingChat.OriginalTime.HasValue ? "确认改期" : "确认新增";
                    var accept = ActionButton(action, "", () =>
                    {
                        if (several)
                            OpenAiPlanner(chatQuestion, preset: pendingChat);
                        else
                            CommitChat();
                    }, true, 30);
                    accept.HorizontalAlignment = HorizontalAlignment.Right;
                    body.Children.Add(Card(Stack(scroll, accept.Space(0, 5)), "#ECF6F3", 9, 8).Space(0, 2, 0, 7));
                }
                else
                    body.Children.Add(Card(scroll, "#F0F4F6", 9, 7).Space(0, 2, 0, 7));
            }
            body.Children.Add(input);
            var disclosure = DescriptionText("AI 可见对话和关联事项的标题、时间和时长。", 10.5, Dim);
            body.Children.Add(disclosure.Space(1, 4));
            return body;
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
            var question = chatText.Trim();
            if (question.Length == 0)
                return;
            var now = DateTime.Now;
            if (Regex.IsMatch(question, @"^(请|帮我|麻烦|把|将)*(取消|删除|停止重复)|(?:取消|删除)(?:掉|了)?[。！]?$"))
            {
                pendingChat = null;
                chatPreview.Clear();
                chatAnswer = "请点日程手动删除或跳过本次。要停止后续重复，请用「日历 → 周期计划」。";
                RefreshConversation();
                return;
            }
            if (!ResolveTarget(question, now))
            {
                pendingChat = null;
                RefreshConversation();
                return;
            }
            string context = pendingChat != null && chatQuestion.Length + chatAnswer.Length <= 1600
                ? "上一轮需求 " + chatQuestion + "\n上次建议 " + chatAnswer + "\n按最新要求调整 " : "";
            if (context.Length + question.Length > AiRequest.MaxInput)
            {
                chatAnswer = "请把输入精简到 6000 字以内。";
                pendingChat = null;
                RefreshConversation();
                return;
            }
            var request = new AiRequest(context + question, now, Period.PlanningDays(now, chatSpan), Data, false, linkedItem);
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
                        chatText = question;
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
            bool success = pendingChat.TryWrite(Data, chatPreview, DateTime.Now, Save, out string message);
            chatAnswer = message;
            if (success)
            {
                chatAnswer += " · " + When(at);
                calendarDate = at.Date;
                tab = 0;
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
