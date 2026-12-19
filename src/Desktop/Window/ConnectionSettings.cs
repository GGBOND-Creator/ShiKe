using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private AiConnections connections = new AiConnections();
        private bool connectionError;
        internal string ConnectionPath = AiConnections.FilePath;

        internal void LoadConnections()
        {
            try
            {
                connections = AiConnections.Load(ConnectionPath);
            }
            catch { connectionError = true; } // 不在配置损坏时将输入擅自转发到其他服务。
            localAiReady = !connectionError && HasLocalAi();
            RefreshConversation();
        }

        private bool HasLocalAi()
        {
            if (connections.Active != Provider.Codex)
                return false;
            try
            {
                return CodexPlanner.Locate() != null;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.IO.IOException) { return false; }
        }

        private Task<string> GeneratePlanAsync(string prompt, CancellationToken cancel)
        {
            if (GenerateAi != null)
                return GenerateAi(prompt, cancel);
            if (connectionError)
                throw new InvalidOperationException("读取接口设置失败，请重新保存接口设置。");
            return connections.Active == Provider.Codex ? CodexPlanner.GenerateAsync(prompt, cancel)
                : ApiPlanner.SendAsync(connections.Current, prompt, cancel);
        }

        private void OpenConnections(Action back)
        {
            Reset("ai-settings");
            Bar("AI 接口设置", back);
            var copy = connections.Copy();
            var content = new DockPanel();
            var title = LabelText("选择服务", 15, Ink, true).Space(0, 0, 0, 12);
            var choices = new System.Windows.Controls.Primitives.UniformGrid();
            var caption = DescriptionText("服务分别保存。切换服务后，点击「保存并使用」生效。", 12).Space(1, 10);
            var menu = Stack(title, choices, caption);
            content.Children.Add(menu);
            var panel = new DockPanel();
            content.Children.Add(panel);
            ContentArea(content.Space(16, 4, 16, 16));
            bool compact = false;
            void ArrangeMenu()
            {
                DockPanel.SetDock(menu, compact ? Dock.Top : Dock.Left);
                menu.Width = compact ? double.NaN : 187;
                menu.Margin = compact ? new Thickness(0, 0, 0, 9) : new Thickness(0, 0, 20, 0);
                choices.Columns = compact ? 3 : 1;
                title.Visibility = caption.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                foreach (Button button in choices.Children)
                {
                    string name = AutomationProperties.GetName(button);
                    button.Height = compact ? 34 : 60;
                    button.Margin = compact ? new Thickness(2, 0, 2, 0) : new Thickness(0, 0, 0, 8);
                    button.Padding = new Thickness(compact ? 2 : 12, 0, compact ? 2 : 12, 0);
                    button.HorizontalContentAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                    var lines = (StackPanel)button.Content;
                    ((TextBlock)lines.Children[0]).Text = compact && name.StartsWith("OpenAI") ? "OpenAI" : name;
                    lines.Children[1].Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                }
            }
            OnPaneSize(size => { compact = size.Width < 640; ArrangeMenu(); });

            void Select(Provider kind)
            {
                if (aiWork != null)
                    return;
                copy.Active = kind;
                choices.Children.Clear();
                void Add(Provider value, string name, string description)
                {
                    bool selected = kind == value;
                    var lines = Stack(LabelText(name, 13, selected ? Accent : Ink, true),
                        LabelText(description, 11, Dim).Space(0, 4));
                    var button = ButtonFor(name, lines, () => Select(value), selected ? Pale : Inset, 60, 12);
                    button.HorizontalContentAlignment = HorizontalAlignment.Left;
                    choices.Children.Add(button.Tool(name));
                }
                Add(Provider.Compatible, "OpenAI / 中转站", "自定义地址和模型");
                Add(Provider.DeepSeek, "DeepSeek", "官方 API");
                Add(Provider.Codex, "Codex", "沿用本机登录");
                ArrangeMenu();
                panel.Children.Clear();
                BuildConnectionForm(panel, copy, back);
            }
            Select(copy.Active);
        }

        private void BuildConnectionForm(DockPanel host, AiConnections options, Action back)
        {
            bool codex = options.Active == Provider.Codex;
            bool official = options.Active == Provider.DeepSeek;
            var profile = options.Current;
            var hint = DescriptionText("", 12);
            var form = Stack();
            var apply = ActionButton("保存并使用", Symbol.Check, Apply, true);
            Button test = null;
            test = ActionButton("测试连接", Symbol.None, Test);
            var footer = Stack(hint.Space(0, 6, 0, 8), Split(test, apply));
            test.HorizontalAlignment = HorizontalAlignment.Left;
            test.Visibility = codex ? Visibility.Collapsed : Visibility.Visible;
            DockPanel.SetDock(footer, Dock.Bottom);
            host.Children.Add(footer);
            host.Children.Add(Scroll(form));
            if (codex)
            {
                form.Children.Add(LabelText("使用 Codex", 17, Ink, true));
                form.Children.Add(DescriptionText("通过已登录的 Codex CLI 生成建议。无需另填 API Key。").Space(0, 13));
                form.Children.Add(DescriptionText("要填写接口地址或接入自己的中转站，请选择 OpenAI。").Space(0, 12));
                return;
            }

            var address = Field(profile.Address, 34);
            address.IsReadOnly = official;
            address.MaxLength = 512;
            var model = Field(profile.Model, 34);
            model.MaxLength = 160;
            var protocol = Options(new[] { "Chat Completions", "Responses" }, profile.Responses ? 1 : 0);
            protocol.IsEnabled = !official;
            var secret = new PasswordBox
            {
                Background = BrushOf(Raised),
                Foreground = BrushOf(Ink),
                CaretBrush = BrushOf(Accent),
                Password = profile.Secret ?? "",
                Height = 34,
                FontSize = 14,
                MaxLength = 4096,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 2, 8, 2)
            };
            AutomationProperties.SetName(address, "Base URL");
            AutomationProperties.SetName(model, "模型 ID");
            AutomationProperties.SetName(secret, "API Key");
            var finalUrl = DescriptionText("", 12, Accent);
            var clear = ButtonFor("清除密钥", LabelText("清除", 12, Dim), secret.Clear, Inset, 34);
            form.Children.Add(LabelText(official ? "DeepSeek 官方接口" : "OpenAI 兼容接口", 17, Ink, true));
            form.Children.Add(Labeled(official ? "官方地址" : "Base URL 或完整请求地址", address));
            form.Children.Add(finalUrl.Space(0, 4));
            form.Children.Add(Equal(Labeled("请求协议", protocol).Space(0, 9, 10), Labeled("模型 ID", model)));
            form.Children.Add(Labeled("API Key", Split(secret.Space(0, 0, 7), clear)));
            form.Children.Add(DescriptionText(official
                ? "默认使用 deepseek-flash，也可填写账号支持的其他模型 ID。"
                : "中转站请填站方提供的地址、模型 ID 和专用密钥。更改地址会清空原密钥。填完整地址时自动识别协议。", 12).Space(0, 9));
            form.Children.Add(DescriptionText("密钥由当前 Windows 账户加密保存。测试连接只发送虚构示例，可能产生少量费用。", 12).Space(0, 6));

            void Refresh()
            {
                hint.Text = "";
                try
                {
                    var endpoint = profile.Endpoint;
                    finalUrl.Text = "请求将发送至 " + endpoint.AbsoluteUri;
                    finalUrl.Foreground = BrushOf(Accent);
                    bool fixedProtocol = official || profile.Address.EndsWith("/responses", StringComparison.OrdinalIgnoreCase)
                        || profile.Address.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase);
                    protocol.IsEnabled = !fixedProtocol;
                    if (fixedProtocol)
                        protocol.SelectedIndex = endpoint.AbsolutePath.EndsWith("/responses", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                }
                catch (FormatException ex)
                {
                    finalUrl.Text = ex.Message;
                    finalUrl.Foreground = BrushOf(Sun);
                }
            }
            address.TextChanged += (s, e) =>
            {
                profile.Address = address.Text;
                if (string.IsNullOrEmpty(profile.Secret))
                    secret.Clear();
                Refresh();
            };
            model.TextChanged += (s, e) => { profile.Model = model.Text.Trim(); hint.Text = ""; };
            secret.PasswordChanged += (s, e) => { profile.Secret = secret.Password.Trim(); hint.Text = ""; };
            protocol.SelectionChanged += (s, e) => { profile.Responses = protocol.SelectedIndex == 1; Refresh(); };
            Refresh();

            void Apply()
            {
                try
                {
                    options.Save(ConnectionPath);
                    messageJob?.Cancel();
                    ClearChat();
                    connections = options;
                    localAiReady = HasLocalAi();
                    connectionError = false;
                    back();
                }
                catch (FormatException ex) { hint.Text = ex.Message; hint.Foreground = BrushOf(Sun); }
                catch { hint.Text = "保存失败，请检查本机存储权限。"; hint.Foreground = BrushOf(Sun); }
            }

            async void Test()
            {
                if (aiWork != null)
                    return;
                using (var job = new CancellationTokenSource())
                {
                    aiWork = job;
                    test.IsEnabled = apply.IsEnabled = form.IsEnabled = false;
                    hint.Foreground = BrushOf(Dim);
                    hint.Text = "正在测试所选模型，返回可取消…";
                    try
                    {
                        var sample = new AiRequest("明天下午三点读书 30 分钟，只生成这一项。", DateTime.Now, 3, new Journal(), false);
                        string response = await ApiPlanner.SendAsync(profile, sample.Prompt, job.Token);
                        job.Token.ThrowIfCancellationRequested();
                        var plan = AiBatch.Parse(sample, response);
                        if (!plan.Preview(new Journal(), DateTime.Now).Any(p => p.Start.HasValue))
                            throw new FormatException("示例中没有可用事项。");
                        hint.Text = "连接成功，已验证计划格式。测试内容没有写入日程。";
                        hint.Foreground = BrushOf(Accent);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        hint.Text = ex is InvalidOperationException || ex is TimeoutException || ex is FormatException
                            ? ex.Message : "测试失败，请核对服务设置。";
                        hint.Foreground = BrushOf(Sun);
                    }
                    finally
                    {
                        if (aiWork == job)
                            aiWork = null;
                        test.IsEnabled = apply.IsEnabled = form.IsEnabled = true;
                    }
                }
            }
        }
    }
}
