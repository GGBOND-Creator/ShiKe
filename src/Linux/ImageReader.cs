using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using SkiaSharp;

namespace Shike;

// OCR 只通过管道传递图片和文字。原图不会写入拾刻的存档、临时文件或 AI 请求。
internal static class ImageReader
{
    public const int Limit = 32 * 1024 * 1024;
    public static async Task<string> ReadAsync(byte[] bytes, CancellationToken cancel)
    {
        if (bytes.Length > Limit) throw new FormatException("图片不能超过 32 MB。");
        using var input = new MemoryStream(bytes, writable: false);
        using var codec = SKCodec.Create(input);
        if (codec == null || (long)codec.Info.Width * codec.Info.Height > 25000000)
            throw new FormatException("无法读取图片或图片超过 2500 万像素。请裁剪后重试。");

        var info = new ProcessStartInfo("tesseract")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "stdin", "stdout", "-l", "chi_sim+eng", "--psm", "6" }
        };
        using var reader = new Process { StartInfo = info };
        try { reader.Start(); }
        catch (Win32Exception) { throw new FormatException("请安装 tesseract-ocr 和中英文语言包。"); }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var registration = timeout.Token.Register(() =>
        {
            try { reader.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
        });
        var output = reader.StandardOutput.ReadToEndAsync();
        var diagnostic = reader.StandardError.ReadToEndAsync();
        try
        {
            await using var pipe = reader.StandardInput.BaseStream;
            await pipe.WriteAsync(bytes, timeout.Token);
        }
        catch (IOException) { /* Tesseract 可能在读完原图前退出。 */ }
        await reader.WaitForExitAsync();
        string text = (await output).Trim();
        await diagnostic;
        timeout.Token.ThrowIfCancellationRequested();
        if (reader.ExitCode != 0) throw new FormatException("识别失败，请检查中英文语言包或改用 PNG 图片。");
        if (text.Length == 0) throw new FormatException("未识别到文字，请裁剪或放大截图。");
        return text;
    }
}
