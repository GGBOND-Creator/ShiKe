using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Shike;

internal sealed partial class PlannerWindow
{
    private TextBox importBox;
    private readonly CancellationTokenSource lifetime = new();
    private bool recognizing;

    private void ImportPage()
    {
        var input = Field("", "粘贴聊天内容或截图，也可打开计划文件", 9);
        input.MaxHeight = 380;
        var actions = Equal(KeyButton("粘贴", () => _ = PasteAsync(false)),
            KeyButton("图片或文件", () => _ = PickAsync(input, false)));
        void Import()
        {
            string text = input.Text ?? "";
            bool planFile = text.Contains("\u0060\u0060\u0060study-plan");
            if (text.Length > (planFile ? 524288 : 32000))
            { Notify("内容过长，请分段导入。"); return; }
            try
            {
                var now = clock();
                var tasks = planFile ? PlanFile.Parse(text) : ChatParser.Read(text, now);
                if (tasks.Count == 0) { Notify("未识别到安排，请补充事项和日期或时间。"); return; }
                var change = history.Begin(book, "导入草稿");
                int count = planFile ? book.Import(tasks) : book.Ingest("手动导入", tasks, now);
                if (count == 0) { Notify("这些内容已经导入。"); return; }
                if (!change.Commit(Save)) return;
                OpenList(View.Pending);
                Notify($"已导入 {count} 条草稿，请核对后确认。");
            }
            catch (FormatException ex) { Notify(ex.Message); }
            catch (ArgumentException) { Notify("日期或格式有误，请检查原文。"); }
        }
        Form("导入", Stack(12, Text("支持 QQ、微信文字、图片和 study-plan 文件。图片在本机识别，确认前不会设置提醒。",
            13, Muted, wrap: true), actions, input), KeyButton("提取到待确认", Import, true));
        importBox = input;
        input.Focus();
    }

    private void EnableDrop()
    {
        Closed += (_, _) => lifetime.Cancel();
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (compact || page == View.Form && importBox == null) e.DragEffects = DragDropEffects.None;
            else e.DragEffects &= DragDropEffects.Copy;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (compact || page == View.Form && importBox == null) return;
            e.Handled = true;
            var file = e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().FirstOrDefault();
            bool intoChat = ShowChat && page != View.Form && e.GetPosition(chat).Y >= 0;
            if (file == null) { Notify("请拖入图片、TXT 或 Markdown 文件。"); return; }
            if (!intoChat && importBox == null) ImportPage();
            _ = ReadFileAsync(file, intoChat ? composer : importBox);
        }, RoutingStrategies.Tunnel);
    }

    private async Task PickAsync(TextBox target, bool imagesOnly)
    {
        try
        {
            var types = new List<FilePickerFileType>
            {
                new("图片") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.tiff"] }
            };
            if (!imagesOnly) types.Insert(0, new FilePickerFileType("计划或图片") { Patterns = ["*.md", "*.txt", .. types[0].Patterns] });
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = imagesOnly ? "选择截图" : "打开计划或图片", FileTypeFilter = types
            });
            if (files.Count > 0) await ReadFileAsync(files[0], target);
        }
        catch { Notify("无法打开文件选择器。也可以直接拖入文件或粘贴截图。"); }
    }

    private void Insert(TextBox target, string value)
    {
        if (target != importBox && target != composer || target.IsReadOnly)
        { Notify("输入框已切换或只读，请重新导入。"); return; }
        target.Focus();
        target.SelectedText = value;
    }

    private async Task ReadFileAsync(IStorageFile file, TextBox target)
    {
        if (target.IsReadOnly) { Notify("请先处理当前的 AI 预览。"); return; }
        try
        {
            bool text = Path.GetExtension(file.Name).ToLowerInvariant() is ".md" or ".txt";
            int limit = text ? 512 * 1024 : ImageReader.Limit;
            await using var stream = await file.OpenReadAsync();
            using var output = new MemoryStream();
            var buffer = new byte[65536];
            int n;
            while ((n = await stream.ReadAsync(buffer, lifetime.Token)) > 0)
            {
                if (output.Length + n > limit) { Notify(text ? "文本不能超过 512 KB。" : "图片不能超过 32 MB。"); return; }
                output.Write(buffer, 0, n);
            }
            if (text) Insert(target, new UTF8Encoding(false, true).GetString(output.ToArray()).TrimStart('\uFEFF'));
            else await RecognizeAsync(target, output.ToArray());
        }
        catch { Notify("读取失败，请检查文件是否可用。文本需为 UTF-8 编码。"); }
    }

    private async Task PasteAsync(bool fromComposer)
    {
        if (Clipboard == null) { Notify("剪贴板不可用。"); return; }
        if (!fromComposer && importBox == null) ImportPage();
        var target = fromComposer ? composer : importBox;
        if (target.IsReadOnly) return;
        try
        {
            using var bitmap = await Clipboard.TryGetBitmapAsync();
            if (bitmap != null)
            {
                if ((long)bitmap.PixelSize.Width * bitmap.PixelSize.Height > 25000000)
                { Notify("图片过大，请裁剪后再粘贴。"); return; }
                using var stream = new MemoryStream();
                bitmap.Save(stream);
                await RecognizeAsync(target, stream.ToArray());
            }
            else if (await Clipboard.TryGetTextAsync() is string value)
                Insert(target, value);
            else if ((await Clipboard.TryGetFilesAsync())?.OfType<IStorageFile>().FirstOrDefault() is { } file)
                await ReadFileAsync(file, target);
            else Notify("剪贴板没有可用文字或截图。");
        }
        catch { Notify("无法读取剪贴板，请尝试拖入图片。"); }
    }

    private async Task RecognizeAsync(TextBox target, byte[] bytes)
    {
        if (recognizing) { Notify("正在识别上一张图片。"); return; }
        recognizing = true;
        Notify("本机正在识别图片…");
        try
        {
            string text = await ImageReader.ReadAsync(bytes, lifetime.Token);
            Notify("已识别，请核对时间和文字。");
            Insert(target, text);
        }
        catch (FormatException ex) { Notify(ex.Message); }
        catch (OperationCanceledException) { Notify("识别已取消或超时。"); }
        catch { Notify("无法识别，请尝试更清晰的截图。"); }
        finally { recognizing = false; }
    }
}
