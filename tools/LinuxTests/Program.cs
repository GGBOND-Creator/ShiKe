using System.Security.Cryptography;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Shike;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace DesktopChecks;

internal static class Checks
{
    internal static string Output;
    internal static readonly DateTime Now = new(2030, 5, 8, 15, 25, 12);
    private static int count;

    public static int Main(string[] args)
    {
        Output = Path.GetFullPath(args.FirstOrDefault() ?? "artifacts/linux-shots");
        Directory.CreateDirectory(Output);
        var home = Directory.CreateTempSubdirectory("shike-test-");
        Environment.SetEnvironmentVariable("SHIKE_DATA_HOME", home.FullName);
        try
        {
            StorageAndPlanning();
            return AppBuilder.Configure<TestApp>().UseX11().UseSkia()
                .StartWithClassicDesktopLifetime([], ShutdownMode.OnExplicitShutdown);
        }
        finally { home.Delete(true); }
    }

    internal static void Check(bool result, string label)
    {
        if (!result) throw new InvalidOperationException("FAIL " + label);
        Console.WriteLine($"ok {++count}  {label}");
    }

    private static void StorageAndPlanning()
    {
        var book = Vault.Load(StoragePaths.Agenda);
        var meeting = ChatParser.Read("每周二晚上7点开组会", Now).Single();
        Check(meeting.Pattern == Repeat.Weekly && meeting.At == new DateTime(2030, 5, 14, 19, 0, 0), "每周中文消息");
        meeting.SetStart(meeting.At.Value, Now);
        book.Items.Add(meeting);
        book.StartSeries(meeting, Now);
        Check(book.InRange(Now, Now.AddDays(29)).Count() == 4, "重复日程投影");
        Vault.Save(StoragePaths.Agenda, book);
        Vault.Save(StoragePaths.Agenda, book);
        Check(Vault.Load(StoragePaths.Agenda).Series.Single().Template.Title == meeting.Title &&
            Vault.Load(StoragePaths.Agenda + ".old").Items.Count == 2, "加密存档和上次备份");
        var bytes = File.ReadAllBytes(StoragePaths.Agenda);
        bytes[^1] ^= 1;
        var corrupted = Path.Combine(StoragePaths.Root, "test.bin");
        File.WriteAllBytes(corrupted, bytes);
        bool rejected = false;
        try { Vault.Load(corrupted); }
        catch (CryptographicException) { rejected = true; }
        Check(rejected, "拒绝被修改的存档");
        var privateMode = UnixFileMode.UserWrite | UnixFileMode.UserRead;
        Check(File.GetUnixFileMode(Path.Combine(StoragePaths.Root, "local.key")) == privateMode &&
            File.GetUnixFileMode(StoragePaths.Agenda) == privateMode, "私有密钥和数据文件权限");
        var connection = new AiConnections { Active = Provider.Compatible };
        connection.Current.Model = "demo";
        connection.Current.Secret = Guid.NewGuid().ToString("N");
        connection.Save(AiConnections.FilePath);
        var reopened = AiConnections.Load(AiConnections.FilePath);
        Check(reopened.Current.Secret == connection.Current.Secret, "接口设置往返");
        reopened.Current.Address = "https://example.org/v1";
        Check(reopened.Current.Secret == "", "修改地址清空密钥");
        File.Delete(AiConnections.FilePath);

        var req = new AiRequest("明天上午九点准备材料", Now, 7, book, false);
        string answer = """{"summary":"安排一次准备","events":[{"title":"准备材料","date":"2030-05-09","time":"09:00","minutes":30,"category":"学习","location":"图书馆","detail":"","remind":15,"repeat":"none"}]}""";
        var raw = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = answer } } } });
        var batch = AiBatch.Parse(req, ApiPlanner.Extract(raw, false));
        var suggestions = batch.Preview(book, Now);
        Check(book.Items.Count == 2 && suggestions.Single().Start.HasValue, "模拟 AI 仅预览");
        Check(batch.TryWrite(book, suggestions, Now, () => true, out _) && book.Items.Last().Location == "图书馆", "AI 确认写入");
        Check(Period.Start(Now, SpanKind.Year) == new DateTime(2029, 12, 1) &&
            Period.PlanningEnd(Now, SpanKind.Year) == new DateTime(2030, 12, 1), "滚动十二个月");
        var drafts = new List<Plan> { new() { Title = "练习", ImportKey = "public-test", Flexible = true } };
        Inbox.Enqueue(StoragePaths.InboxFolder, drafts);
        Inbox.Enqueue(StoragePaths.InboxFolder, drafts);
        Check(Inbox.Receive(StoragePaths.InboxFolder, book, () => true) == 1, "重复投递合并");
        var changes = Scheduler.Suggest(book, Now, SpanKind.Week);
        Check(changes.Single().Start > Now && Scheduler.TryApply(book, changes, Now, out _, SpanKind.Week), "只安排未来空档");
    }
}

public sealed class TestApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime;
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                await new GuiChecks().Run(desktop);
                desktop.Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                desktop.Shutdown(1);
            }
        });
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class GuiChecks
{
    private PlannerWindow window;
    private readonly Journal book = new() { PreferToday = true, Sound = false, Pin = false, ShowAssistant = false };
    private DateTime now = Checks.Now;

    private Plan Add(string title, int hour, int minutes, string category, string location = "", bool done = false)
    {
        var p = new Plan { Title = title, Minutes = minutes, Category = category, Location = location };
        p.SetStart(now.Date.AddHours(hour), now);
        if (hour <= now.Hour) p.Fired = TimerRules.Due;
        if (done) p.MarkDone(true, now);
        book.Items.Add(p);
        return p;
    }

    private IEnumerable<T> Find<T>() where T : Control =>
        window.GetVisualDescendants().OfType<T>().Where(x => x.IsEffectivelyVisible);

    private async Task Click(string name)
    {
        var button = Find<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == name);
        if (button == null || !button.IsEffectivelyEnabled)
            throw new InvalidOperationException("没有找到按钮 " + name + "   " +
                string.Join(" / ", Find<Button>().Select(AutomationProperties.GetName)));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(80);
        window.UpdateLayout();
    }

    private TextBox Input(string hint) => Find<TextBox>().Single(b => b.Watermark == hint);

    private async Task Capture(string filename)
    {
        await Task.Delay(220);
        window.UpdateLayout();
        var control = (Control)window.Content;
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)control.Bounds.Width * 2,
            (int)control.Bounds.Height * 2), new Vector(192, 192));
        bitmap.Render(control);
        bitmap.Save(Path.Combine(Checks.Output, filename + ".png"));
        using var normal = new RenderTargetBitmap(new PixelSize((int)control.Bounds.Width, (int)control.Bounds.Height));
        normal.Render(control);
        normal.Save(Path.Combine(Checks.Output, filename + "-1x.png"));
    }

    public async Task Run(IClassicDesktopStyleApplicationLifetime desktop)
    {
        Add("整理笔记", 9, 30, "学习", done: true);
        Add("阅读论文", 11, 40, "科研", done: true);
        Add("准备公开课讲义", 15, 60, "学习", "图书馆 · 三楼自习室");
        Add("讨论演示方案", 17, 45, "科研", "线上会议室");
        Add("晚间慢跑", 19, 30, "健身", "校园操场");
        Add("整理明天的任务", 21, 15, "日常");
        window = new PlannerWindow(book, () => now);
        desktop.MainWindow = window;
        window.Show();
        await Capture("today");
        using (var bitmap = SkiaSharp.SKBitmap.Decode(Path.Combine(Checks.Output, "today.png")))
        {
            // 双倍分辨率下，阴影层曾使文字偏移到卡片外。只检查标题中的浅色像素。
            var title = Find<TextBlock>().Single(t => t.Text == "准备公开课讲义");
            var origin = title.TranslatePoint(default, window).Value;
            int white = 0;
            for (int y = (int)origin.Y * 2; y < (origin.Y + title.Bounds.Height) * 2; y++)
                for (int x = (int)origin.X * 2; x < (origin.X + title.Bounds.Width) * 2; x++)
                    if (bitmap.GetPixel(x, y).Red > 225) white++;
            Checks.Check(white > 50, "双倍分辨率卡片内容未偏移");
        }
        await Click("✓  完成");
        Checks.Check(book.Items.Count(p => p.Done) == 3, "今日执行完成");
        await Click("撤销");
        Checks.Check(book.Items.Count(p => p.Done) == 2, "撤销完成");
        await Click("＋ 添加");
        Input("日程标题").Text = "校对演示稿";
        Input("地点或会议链接").Text = "图书馆";
        Input("时:分").Text = "16:15";
        await Click("确认添加");
        Checks.Check(book.Items.Count == 7 && book.Items.Last().Location == "图书馆", "日程添加地点");
        await Click("查看 校对演示稿");
        Input("补充信息").Text = "带讲义";
        await Click("保存修改");
        Checks.Check(book.Items.Last().Note == "带讲义", "编辑详情");
        await Click("查看 校对演示稿");
        await Click("删除");
        await Click("确认删除");
        Checks.Check(book.Items.Count == 6, "删除单次");
        await Click("撤销");
        Checks.Check(book.Items.Count == 7, "恢复已删除日程");
        await Click("导入");
        Input("粘贴聊天内容或截图，也可打开计划文件").Text = "每周二晚上7点开组会";
        await Click("提取到待确认");
        var draft = book.Items.Last();
        Checks.Check(!draft.Planned && draft.Pattern == Repeat.Weekly, "聊天提取为周期草稿");
        await Click("核对时间");
        await Click("确认添加");
        Checks.Check(book.Series.Count == 1 && draft.Planned, "确认长期规则");
        await Click("今日执行");
        await Click("日历");
        await Capture("week");
        await Click("月");
        await Capture("month");
        await Click("年");
        await Capture("year");
        Checks.Check(Find<Button>().Any(b => AutomationProperties.GetName(b) == "2029-12") &&
            Find<Button>().Any(b => AutomationProperties.GetName(b) == "2030-11"), "周月年视图");
        await Click("返回");
        await Click("设置");
        Find<CheckBox>().Single(b => b.Content as string == "深色模式").IsChecked = true;
        await Click("保存设置");
        await Click("AI 对话");
        await Capture("dark");
        await Click("AI 接口设置");
        Find<ComboBox>().First().SelectedIndex = (int)Provider.Compatible;
        await Task.Delay(100);
        Input("服务商提供的模型 ID").Text = "demo";
        Input("API Key").Text = "demo-key";
        Input("https://api.openai.com/v1").Text = "http://127.0.0.1:1234";
        Checks.Check(string.IsNullOrEmpty(Input("API Key").Text), "切换服务时不复用密钥");
        await Click("保存接口");
        Checks.Check(AiConnections.Load(AiConnections.FilePath).Current.Endpoint.AbsoluteUri ==
            "http://127.0.0.1:1234/v1/chat/completions", "自定义兼容接口设置");
        window.Width = 388;
        window.Height = 530;
        await Capture("small");
        var compose = Find<TextBox>().Single();
        Checks.Check(compose.Bounds.Height >= 32 && compose.TranslatePoint(new Point(0, compose.Bounds.Height), window)?.Y < window.Bounds.Height,
            "小尺寸对话框");
        await Click("收起对话");
        await Click("收起");
        await Capture("compact");
        await Click("展开");
        await Click("自动排程");
        await Click("返回");
        var reminder = Add("模拟提醒", 16, 10, "日常");
        reminder.Lead = 60;
        await Task.Delay(1300);
        var alert = desktop.Windows.Single(w => w.Title == "拾刻提醒");
        alert.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "稍后提醒")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Checks.Check(reminder.Snooze == now.AddMinutes(10), "到点提醒和延后");
        window.Close();
        Checks.Check(Vault.Load(StoragePaths.Agenda).Series.Count == 1, "关闭后存档可读");
        await TestOcr();
    }

    private static async Task TestOcr()
    {
        var label = new TextBlock
        {
            Text = "明天 19:00 开会", FontSize = 54, FontFamily = new FontFamily("Noto Sans CJK SC"),
            Background = Brushes.White, Foreground = Brushes.Black, Padding = new Thickness(26)
        };
        label.Measure(new Size(640, 140));
        label.Arrange(new Rect(0, 0, 640, 140));
        using var image = new RenderTargetBitmap(new PixelSize(640, 140), new Vector(96, 96));
        image.Render(label);
        using var bytes = new MemoryStream();
        image.Save(bytes);
        string text = await ImageReader.ReadAsync(bytes.ToArray(), CancellationToken.None);
        Checks.Check(text.Contains("19") && text.Contains("00") && text.Any(c => c >= 0x4e00), "离线中英文截图 OCR " + text);
    }
}
