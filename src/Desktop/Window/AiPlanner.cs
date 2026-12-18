using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private CancellationTokenSource aiWork;
        internal Func<string, CancellationToken, Task<string>> GenerateAi;

        private void OpenAiPlanner(string initial = "", Action back = null, AiBatch preset = null, SpanKind? selected = null)
        {
            var span = selected ?? (preset != null ? chatSpan : panel == "calendar" ? calendarSpan : SpanKind.Week);
            if (back == null)
                back = panel == "calendar" ? ShowCalendar : Home;
            OpenWidePage("ai", 912, 590);
            Bar("AI 计划", back);
            var screen = new AiPlannerView(this, initial, back, preset, span);
            ContentArea(screen.Layout.Space(22, 0, 22, 20));
        }

        // 每次打开页面创建独立的输入和预览。关闭页面后丢弃未确认的建议。
        private sealed class AiPlannerView
        {
            private readonly Desk desk;
            private readonly Action returnTo;
            private readonly TextBox goal;
            private readonly ComboBox range;
            private readonly TextBlock rangeHint = DescriptionText("", 12, Accent);
            private readonly CheckBox share;
            private readonly Button generate, write;
            private readonly TextBlock status = DescriptionText("", 12);
            private readonly TextBlock count = LabelText("", 12, Dim);
            private readonly StackPanel results = Stack();
            private readonly ScrollViewer scroll;
            private readonly Dictionary<Proposal, CheckBox> choices = new Dictionary<Proposal, CheckBox>();
            private AiBatch batch;

            public FrameworkElement Layout
            {
                get;
            }

            public AiPlannerView(Desk owner, string initial, Action returnTo, AiBatch preset, SpanKind span)
            {
                desk = owner;
                this.returnTo = returnTo;
                goal = Field(initial, 140);
                goal.AcceptsReturn = true;
                goal.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                goal.TextWrapping = TextWrapping.Wrap;
                goal.VerticalContentAlignment = VerticalAlignment.Top;
                goal.Padding = new Thickness(11, 8, 11, 8);
                TextBlock.SetLineHeight(goal, 24);
                AutomationProperties.SetName(goal, "计划要求");
                range = Options(PlanningRanges, (int)span);
                range.Width = 128;
                share = new CheckBox
                {
                    Content = "附上空闲时段（仅时间）",
                    IsChecked = false,
                    FontSize = 13,
                    Foreground = BrushOf(Ink),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                generate = ActionButton("生成计划", "", GenerateOrCancel, true, 39);
                write = ActionButton("写入日程", "\uE73E", Write, true, 39);
                scroll = Scroll(results);
                Layout = BuildLayout();

                goal.TextChanged += (s, e) => ResetPreview();
                range.SelectionChanged += (s, e) => ResetPreview();
                share.Click += (s, e) => ResetPreview();
                ResetPreview();
                if (preset != null)
                {
                    batch = preset;
                    ShowPreview();
                }
            }

            private FrameworkElement BuildLayout()
            {
                var example = ButtonFor("填入示例", LabelText("填入示例", 12, Accent, true), () =>
                {
                    goal.Text = "明天下午三点开一小时组会，提前 15 分钟提醒。上午安排 45 分钟整理数据，开会前留 20 分钟演练汇报。";
                    goal.Focus();
                }, Pale, 29);
                void UpdateExample() => example.Visibility =
                    string.IsNullOrWhiteSpace(goal.Text) && goal.IsEnabled ? Visibility.Visible : Visibility.Hidden;
                goal.TextChanged += (s, e) => UpdateExample();
                UpdateExample();

                var header = Split(LabelText("想安排什么？", 17, Ink, true), example);
                var label = DescriptionText("写下要做的事、截止时间，以及希望留空的时段。", 12);
                var provider = LabelText(desk.connectionError ? "请重新配置服务" : desk.connections.Label, 12, Accent, true);
                provider.Tool(provider.Text);
                var settings = ButtonFor("AI 接口设置", LabelText("接口设置", 12, Accent, true),
                    () => desk.OpenConnections(() => desk.OpenAiPlanner(goal.Text, returnTo, selected: (SpanKind)range.SelectedIndex)), Pale, 30);
                var input = Stack(Split(provider, settings).Space(0, 0, 0, 10), header, label.Space(0, 6), goal.Space(0, 9),
                    Split(LabelText("规划范围", 13, Ink, true), range).Space(0, 15),
                    rangeHint.Space(0, 5),
                    share.Space(0, 9),
                    DescriptionText("点生成后，需求和日期会发给上方服务，可能消耗额度。不会自动发送原图和已有日程标题。", 12).Space(0, 10),
                    status.Space(0, 8));
                var left = new DockPanel();
                DockPanel.SetDock(generate, Dock.Bottom);
                left.Children.Add(generate.Space(0, 12));
                left.Children.Add(Scroll(input));

                var right = new DockPanel();
                var top = Split(LabelText("计划预览", 17, Ink, true), count);
                top.Height = 29;
                DockPanel.SetDock(top, Dock.Top);
                right.Children.Add(top.Space(0, 0, 0, 10));
                var bottom = Split(LabelText("只新增勾选的事项", 12, Dim), write);
                write.MinWidth = 142;
                DockPanel.SetDock(bottom, Dock.Bottom);
                right.Children.Add(bottom.Space(0, 12));
                right.Children.Add(scroll);

                var columns = new Grid();
                columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(43, GridUnitType.Star) });
                columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(57, GridUnitType.Star) });
                columns.Children.Add(left.Space(0, 0, 21));
                var divider = new Border
                {
                    BorderBrush = BrushOf(Soft),
                    BorderThickness = new Thickness(1, 0, 0, 0),
                    Child = right.Space(21)
                };
                Grid.SetColumn(divider, 1);
                columns.Children.Add(divider);
                return columns;
            }

            private void ResetPreview()
            {
                rangeHint.Text = PlanningHint(DateTime.Now, (SpanKind)range.SelectedIndex);
                batch = null;
                choices.Clear();
                write.IsEnabled = false;
                results.Children.Clear();
                results.Children.Add(Card(Stack(LabelText("先预览，再决定写入哪些日程", 14, Accent, true),
                    DescriptionText("AI 会把目标拆成任务。拾刻在本机检查时间冲突，遇到重复或排不下的事项会标出原因。", 13).Space(0, 9)),
                    "#EFF7F5", 12, 18));
                count.Text = "";
                status.Text = goal.Text.Length > AiRequest.MaxInput ? "请把需求精简到 8000 字以内。" : "";
                status.Foreground = BrushOf(Sun);
                generate.IsEnabled = !string.IsNullOrWhiteSpace(goal.Text) && goal.Text.Length <= AiRequest.MaxInput;
            }

            private void SetBusy(bool busy)
            {
                goal.IsEnabled = range.IsEnabled = share.IsEnabled = !busy;
                generate.Content = LabelText(busy ? "取消生成" : "生成计划", 13, "White", true);
                AutomationProperties.SetName(generate, busy ? "取消生成" : "生成计划");
                if (!busy)
                    return;
                results.Children.Clear();
                results.Children.Add(DescriptionText("正在拆解任务并估算时长…", 14, Accent));
                results.Children.Add(DescriptionText("最多等待 2 分钟。可以随时取消，日程不会改变。", 12).Space(0, 8));
                results.Children.Add(new ProgressBar
                {
                    IsIndeterminate = true,
                    Height = 4,
                    Foreground = BrushOf(Accent)
                }.Space(0, 15));
            }

            private async void GenerateOrCancel()
            {
                if (desk.aiWork != null)
                {
                    desk.aiWork.Cancel();
                    return;
                }
                ResetPreview();
                var now = DateTime.Now;
                var request = new AiRequest(goal.Text, now, Period.PlanningDays(now, (SpanKind)range.SelectedIndex), desk.Data, share.IsChecked == true);
                using (var job = new CancellationTokenSource())
                {
                    desk.aiWork = job;
                    SetBusy(true);
                    try
                    {
                        string reply = await desk.GeneratePlanAsync(request.Prompt, job.Token);
                        job.Token.ThrowIfCancellationRequested();
                        batch = AiBatch.Parse(request, reply);
                        ShowPreview();
                    }
                    catch (OperationCanceledException) { Error("已取消，未写入日程。"); }
                    catch (FormatException) { Error("返回的日期或格式不合要求。请核对规划范围，再重新生成。"); }
                    catch (TimeoutException ex) { Error(ex.Message); }
                    catch (InvalidOperationException ex) { Error(ex.Message); }
                    catch (Exception) { Error("未能完成生成，请检查所选服务的接口设置。"); }
                    finally
                    {
                        if (desk.aiWork == job)
                            desk.aiWork = null;
                        SetBusy(false);
                    }
                }
            }

            private void Error(string message)
            {
                ResetPreview();
                status.Text = message;
            }

            private void ShowPreview()
            {
                results.Children.Clear();
                choices.Clear();
                results.Children.Add(DescriptionText(batch.Summary, 13, Ink).Space(0, 0, 5, 10));
                var proposals = batch.Preview(desk.Data, DateTime.Now);
                foreach (var proposal in proposals)
                    results.Children.Add(EntryCard(proposal).Space(0, 0, 4, 8));
                scroll.ScrollToTop();
                UpdateCount();
            }

            private FrameworkElement EntryCard(Proposal proposal)
            {
                var item = proposal.Item;
                bool ready = proposal.Start.HasValue;
                var check = new CheckBox { IsChecked = ready, IsEnabled = ready, VerticalAlignment = VerticalAlignment.Top };
                AutomationProperties.SetName(check, "选择 " + item.Title);
                check.Click += (s, e) => UpdateCount();
                choices.Add(proposal, check);

                string time = ready ? When(proposal.Start) + " – " + proposal.Start.Value.AddMinutes(item.Minutes).ToString("HH:mm")
                    : When(item.At ?? item.Earliest) + " · " + proposal.Reason;
                string alarm = item.Lead == 0 ? "到点提醒" : $"提前 {item.Lead} 分钟提醒";
                if (item.Pattern != Repeat.Once)
                    alarm = ScheduleSeries.Label(item.Pattern) + "长期重复 · " + alarm;
                var info = Stack(DescriptionText(item.Title, 14, Ink), PlaceLine(item),
                    DescriptionText(time, 13, ready ? Accent : Sun).Space(0, 3),
                    LabelText($"{item.Category} · {item.Minutes} 分钟 · {alarm}", 12, Dim).Space(0, 4));
                if (item.Note.Length > 0)
                    info.Children.Add(DescriptionText(item.Note, 12).Space(0, 6));
                return Card(Split(check.Space(0, 5, 10), info, false), ready ? "#EDF7F4" : Sand, 11, 12);
            }

            private void UpdateCount()
            {
                int selected = choices.Count(kv => kv.Value.IsChecked == true);
                int blocked = choices.Count(kv => !kv.Key.Start.HasValue);
                count.Text = $"已选 {selected} 项" + (blocked > 0 ? $" · 跳过 {blocked} 项" : "");
                write.IsEnabled = selected > 0;
            }

            private void Write()
            {
                var selected = choices.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToArray();
                if (!batch.TryWrite(desk.Data, selected, DateTime.Now, desk.Save, out var message))
                {
                    ShowPreview();
                    foreach (var pair in choices)
                        pair.Value.IsChecked = pair.Key.Start.HasValue && selected.Any(old => old.Item == pair.Key.Item);
                    UpdateCount();
                    status.Text = message;
                    return;
                }
                var first = selected.Min(p => p.Start.Value.Date);
                desk.calendarDate = first;
                desk.tab = 0;
                desk.calendarFeedback = message;
                if (desk.pendingChat == batch)
                {
                    desk.pendingChat = null;
                    desk.linkedItem = null;
                    desk.chatPreview.Clear();
                    desk.chatAnswer = message;
                }
                desk.ShowCalendar();
            }
        }
    }
}
