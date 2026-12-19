using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace Shike;

internal sealed partial class PlannerWindow
{
    private AiConnections connections;
    private bool connectionError, connected, shareOpenings;
    private TextBox composer;
    private Plan linked;
    private SpanKind chatRange;
    private CancellationTokenSource pendingJob;
    private AiBatch response;
    private bool ShowChat => book.ShowAssistant ?? connected;

    private void LoadConnection()
    {
        try { connections = AiConnections.Load(AiConnections.FilePath); }
        catch
        {
            connections = new AiConnections();
            connectionError = true;
        }
        connected = !connectionError && (connections.Active != Provider.Codex || CodexPlanner.Locate() != null);
    }

    private void ConnectionPage()
    {
        if (pendingJob != null) { Notify("请先取消当前请求。"); return; }
        var config = connections.Copy();
        var provider = Choice(["Codex CLI", "OpenAI / 兼容中转站", "DeepSeek 官方"], (int)config.Active);
        var details = new Border();
        Action capture = null;
        void Fields()
        {
            config.Active = (Provider)provider.SelectedIndex;
            var profile = config.Current;
            if (config.Active == Provider.Codex)
            {
                details.Child = Text(CodexPlanner.Locate() == null ?
                    "未找到 codex，请先在 Linux 中安装并登录 Codex CLI，或选择其他接口。" :
                    "使用当前 Linux 用户已登录的 Codex CLI。拾刻不保存登录凭据。", 14, Ink, wrap: true);
                capture = null;
                return;
            }
            bool relay = config.Active == Provider.Compatible;
            var address = Field(profile.Address, "https://api.openai.com/v1");
            var model = Field(profile.Model, "服务商提供的模型 ID");
            var key = Field(profile.Secret, "API Key");
            key.PasswordChar = '●';
            var protocol = Choice(["Chat Completions", "Responses"], profile.Responses ? 1 : 0);
            // 地址一旦改变就清除填好的旧密钥，即使稍后改回也要求重新输入。
            address.TextChanging += (_, _) => key.Text = "";
            details.Child = Stack(10,
                relay ? Labeled("服务地址", address) : Text("api.deepseek.com", 13, Muted),
                relay ? Labeled("接口协议", protocol) : null,
                Labeled("模型", model), Labeled("密钥（保存在本机）", key),
                Text("只使用你信任的服务。更换地址后请重新填写密钥。本机回环地址可使用 HTTP。",
                    12, Muted, wrap: true));
            capture = () =>
            {
                if (relay) profile.Address = address.Text ?? "";
                profile.Secret = key.Text?.Trim() ?? "";
                profile.Model = model.Text?.Trim() ?? "";
                profile.Responses = relay && protocol.SelectedIndex == 1;
            };
        }
        Fields();
        provider.SelectionChanged += (_, _) => { if (provider.SelectedIndex >= 0) Fields(); };
        void SaveConnection()
        {
            try
            {
                capture?.Invoke();
                config.Save(AiConnections.FilePath);
            }
            catch (FormatException ex) { Notify(ex.Message); return; }
            catch { Notify("无法保存接口设置，请检查用户目录权限。"); return; }
            LoadConnection();
            book.ShowAssistant = true;
            Save();
            BuildChat();
            Back();
            Notify(connected ? "已保存，发送前可核对接口和文字。" : "请先安装并登录 Codex CLI。");
        }
        void Forget()
        {
            Confirm("清除接口设置", "清除本机保存的接口地址、模型和密钥？已保存的日程会保留。", "清除设置", () =>
            {
                try { File.Delete(AiConnections.FilePath); }
                catch { Notify("删除失败，请检查目录权限。"); return; }
                LoadConnection();
                book.ShowAssistant = false;
                Save();
                BuildChat();
                Back();
            });
        }
        Form("AI 接口", Stack(12, Labeled("服务商", provider), details,
            Text("发送后，所选服务会收到输入的文字、本机时间和规划范围。可选择附带空档。改期会附带关联日程的必要信息。",
                13, Muted, wrap: true)), Equal(KeyButton("清除设置", Forget), KeyButton("保存接口", SaveConnection, true)));
    }

    private void LinkPlan(Plan item)
    {
        if (pendingJob != null) { Notify("请先等待当前请求结束。"); return; }
        linked = item;
        response = null;
        book.ShowAssistant = true;
        Save();
        BuildChat();
        Back();
        composer.Focus();
    }

    private void BuildChat()
    {
        string text = composer?.Text ?? "";
        bool waiting = pendingJob != null;
        var service = KeyButton(connected ? connections.Label : "配置 AI", ConnectionPage, plain: true, help: "AI 接口设置");
        service.Content = Text(connected ? connections.Label : "配置 AI", 12, Accent, true);
        service.HorizontalContentAlignment = HorizontalAlignment.Left;
        service.Padding = new Thickness(2);
        var range = Choice(Ranges, (int)chatRange);
        range.SelectionChanged += (_, _) =>
        {
            if (range.SelectedIndex >= 0) chatRange = (SpanKind)range.SelectedIndex;
        };
        range.IsEnabled = !waiting && response == null;
        var share = Toggle("附空档", shareOpenings);
        share.IsEnabled = !waiting;
        share.IsCheckedChanged += (_, _) => shareOpenings = share.IsChecked == true;
        var head = Across("*,133,Auto", service, range, share);
        composer = Field(text, linked == null ? "输入计划，或粘贴截图后核对文字…" : "这次改到什么时候？", 2);
        composer.MinHeight = 36;
        composer.VerticalAlignment = VerticalAlignment.Stretch;
        composer.IsReadOnly = waiting || response != null;
        composer.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter && args.KeyModifiers == KeyModifiers.Control)
            {
                args.Handled = true;
                if (!waiting && response == null) _ = SendAsync();
            }
        };
        var open = KeyButton("图片", () => _ = PickAsync(composer, true));
        open.IsEnabled = !composer.IsReadOnly;
        var left = response != null ? KeyButton("放弃预览", () => { response = null; BuildChat(); }, plain: true)
            : linked == null ? KeyButton("粘贴", () => _ = PasteAsync(true), plain: true)
            : KeyButton("", () => { linked = null; BuildChat(); }, plain: true, help: "取消关联");
        if (linked != null && response == null) left.Content = Text("× " + linked.Title, 12, Accent, true);
        left.IsEnabled = !waiting;
        var submit = waiting ? KeyButton("取消请求", () => pendingJob?.Cancel())
            : response != null ? KeyButton("查看预览", () => Preview(response.Preview(book, clock()), chatRange, response), true)
            : KeyButton("发送给 AI", () => _ = SendAsync(), true);
        var actions = Across("Auto,*,Auto", open, left, submit);
        var grid = Vertical("Auto,*,Auto", head, composer, actions);
        grid.RowSpacing = 5;
        chat.Child = Plate(grid, Inset, 7);
        splitter.Background = Edge;
        splitter.Margin = new Thickness(50, 5);
    }

    private async Task SendAsync()
    {
        if (pendingJob != null || response != null) return;
        if (!connected) { ConnectionPage(); return; }
        string goal = composer.Text?.Trim() ?? "";
        if (goal.Length is 0 or > AiRequest.MaxInput) { Notify("请输入 1 到 8000 个字。"); return; }
        if (linked == null && Regex.IsMatch(goal, "改期|推迟|提前到|挪到|调整到|改到|移到"))
        { Notify("请打开原日程，选择「在 AI 对话中调整本次时间」。"); return; }
        if (linked != null && (!book.Items.Contains(linked) || linked.Done || linked.At <= clock()))
        { Notify("关联日程已变化，请重新选择。"); return; }

        using var job = new CancellationTokenSource();
        pendingJob = job;
        BuildChat();
        try
        {
            var now = clock();
            var request = new AiRequest(goal, now, Period.PlanningDays(now, chatRange), book, shareOpenings, linked);
            string raw = connections.Active == Provider.Codex
                ? await CodexPlanner.GenerateAsync(request.Prompt, job.Token)
                : await ApiPlanner.SendAsync(connections.Current.Copy(), request.Prompt, job.Token);
            job.Token.ThrowIfCancellationRequested();
            response = AiBatch.Parse(request, raw);
            if (page != View.Form && ShowChat && !compact)
                Preview(response.Preview(book, clock()), chatRange, response);
            else Notify("计划已生成，请在 AI 对话里查看预览。");
        }
        catch (OperationCanceledException) { Notify("已取消，没有写入日程。"); }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or TimeoutException)
        { Notify(ex.Message); }
        catch { Notify("未能生成计划，请检查接口和返回格式。"); }
        finally
        {
            pendingJob = null;
            BuildChat();
        }
    }
}
