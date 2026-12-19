using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private Action updateComposer;
        private string chatHint = "";

        private FrameworkElement ChatBox()
        {
            bool busy = messageJob != null;
            var panel = new DockPanel();
            var header = ChatToolbar(busy);
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(header);

            var disclosure = LabelText("", 11, Dim);
            DockPanel.SetDock(disclosure, Dock.Bottom);
            panel.Children.Add(disclosure.Space(1, 3));

            var box = Field(chatText);
            box.Height = double.NaN;
            box.BorderThickness = new Thickness(0);
            box.TextWrapping = TextWrapping.Wrap;
            box.AcceptsReturn = true;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            box.VerticalContentAlignment = VerticalAlignment.Top;
            box.Padding = new Thickness(4, 7, 4, 4);
            box.IsReadOnly = busy;
            box.MaxLength = AiRequest.MaxInput;
            box.FontSize = 14;
            AutomationProperties.SetName(box, "日程对话");
            var placeholder = LabelText("", 13, Dim).Space(5, 7);
            placeholder.VerticalAlignment = VerticalAlignment.Top;
            placeholder.IsHitTestVisible = false;
            void DisplayHint() => placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            box.TextChanged += (s, e) => { chatText = box.Text; DisplayHint(); };
            DisplayHint();
            var entry = new Grid();
            entry.Children.Add(box);
            entry.Children.Add(placeholder);

            var send = ButtonFor(busy ? "取消发送" : "发送", Glyph(busy ? Symbol.Stop : Symbol.Send, 15, "White"),
                SendChat, Accent, 32, 0).Tool(busy ? "取消" : "发送  Enter · 换行  Shift + Enter");
            send.Width = 33;
            send.VerticalAlignment = VerticalAlignment.Center;
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None)
                    return;
                e.Handled = true;
                if (!busy && !e.IsRepeat && send.IsEnabled)
                    SendChat();
            };
            var picture = Small("添加图片", Symbol.Photo, () => PickImage(AttachChatFile), Accent, Inset)
                .Tool("添加图片 · 可直接拖入图片或按 Ctrl + V 粘贴截图");
            picture.VerticalAlignment = VerticalAlignment.Center;

            var input = Card(Split(picture.Space(4, 0, 3), Split(entry, send.Space(4, 0, 5)), false), Raised, 12, 2);
            input.BorderBrush = BrushOf(Outline);
            input.BorderThickness = new Thickness(1, 2, 1, 1);
            input.IsKeyboardFocusWithinChanged += (s, e) => input.BorderBrush = BrushOf(input.IsKeyboardFocusWithin ? Accent : Outline);

            // 图片文字 / 最近一轮答复与输入框分开滚动，发送和移除按钮始终可见。
            var rows = new Grid();
            var upper = new RowDefinition();
            var composer = new RowDefinition { MinHeight = 40 };
            rows.RowDefinitions.Add(upper);
            rows.RowDefinitions.Add(composer);
            var extra = new Border();
            rows.Children.Add(extra);
            Grid.SetRow(input, 1);
            rows.Children.Add(input);
            panel.Children.Add(rows);

            void SetFooter()
            {
                string detail = chatHint;
                if (chatImage != null && detail == "")
                    detail = chatImage.Error;
                disclosure.Foreground = BrushOf(detail == "" ? Dim : Sun);
                disclosure.Text = detail != "" ? detail.Replace("\n", " ") : chatImage != null ?
                    "原图留在本机 · 发送前可直接修改识别文字" : "图片在本机识别 · 仅发送文字和所关联的日程信息";
                disclosure.ToolTip = detail == "" ? "AI 可见输入文字、识别文字和关联事项的标题、时间与时长。" : detail;
                send.IsEnabled = busy || chatImage == null || chatImage.Ready;
            }

            updateComposer = () =>
            {
                bool hasExtra = chatImage != null || HasChatReply;
                upper.Height = hasExtra ? new GridLength(3, GridUnitType.Star) : new GridLength(0);
                upper.MinHeight = hasExtra ? 38 : 0;
                composer.Height = new GridLength(2, GridUnitType.Star);
                extra.Margin = new Thickness(0, 1, 0, hasExtra ? 4 : 0);
                picture.IsEnabled = !busy && chatImage == null;
                placeholder.Text = chatImage == null ? "输入安排，或粘贴截图…" : "补充要求（选填）";
                if (chatImage != null)
                {
                    extra.Child = PhotoRow(chatImage, SetFooter);
                }
                else
                    extra.Child = HasChatReply ? ChatResult(busy) : null;
                SetFooter();
            };
            updateComposer();
            return panel;
        }

        private FrameworkElement ChatToolbar(bool busy)
        {
            string provider = connectionError ? "检查接口设置" : connections.Label;
            var service = LabelText(provider, 12, Ink, true).Tool(provider);
            var link = ButtonFor("关联日程", LabelText(linkedItem == null ? "关联日程" : "已关联 · " + linkedItem.Title,
                11, Accent, true), () => { }, Pale, 24, 7);
            link.IsEnabled = !busy;
            link.Click += (s, e) => ChooseTarget(link);
            var clear = Small("新对话", Symbol.Add, ClearChat);
            clear.IsEnabled = !busy;
            var range = ButtonFor("对话范围", Row(LabelText(PlanningRanges[(int)chatSpan], 11, Accent, true),
                Glyph(Symbol.Down, 9, Accent).Space(4)), () => { }, Pale, 24, 7);
            range.Tool(PlanningHint(DateTime.Now, chatSpan));
            range.IsEnabled = !busy;
            range.Click += (s, e) => ChooseChatSpan(range);
            var row = Split(service, Row(range.Space(0, 0, 5), link, clear.Space(4)));
            link.MaxWidth = 96;
            row.SizeChanged += (s, e) => link.MaxWidth = Math.Max(96, Math.Min(270, e.NewSize.Width - 212));
            return row;
        }

        private FrameworkElement ChatResult(bool busy)
        {
            // 首先呈现将写入的日期、时刻和事项。长截图不会把核对内容挤到末尾。
            var result = DescriptionText(chatAnswer, 13, Ink);
            result.LineHeight = 18;
            var transcript = Stack(result);
            if (chatQuestion.Length > 0)
                transcript.Children.Add(DescriptionText("你  " + chatQuestion, 12, Dim).Space(0, 4));
            var scroll = Scroll(transcript).Tool(chatAnswer);
            if (pendingChat == null || !chatPreview.Any(p => p.Start.HasValue) || busy)
                return Card(scroll.Space(6, 1, 4, 1), Inset, 9, 3);

            bool several = chatPreview.Count > 1;
            string action = several ? "逐项核对" : pendingChat.OriginalTime.HasValue ? "确认改期" : "确认新增";
            var accept = ActionButton(action, Symbol.None, () =>
            {
                if (several)
                    OpenAiPlanner(chatQuestion, preset: pendingChat);
                else
                    CommitChat();
            }, true, 30);
            accept.VerticalAlignment = VerticalAlignment.Center;
            return Card(Split(scroll.Space(5, 0, 5), accept.Space(0, 0, 3)), Pale, 9, 3);
        }
    }
}
