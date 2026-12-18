using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Shike
{
    static partial class Check
    {
        // 使用临时文件代替用户的照片和剪贴板。删除原件后，预览和识别仍必须有效。
        private static BitmapSource SampleNotice(string suffix, ImageFormat format, bool longImage = false,
            bool rotatePhoto = false)
        {
            string path = Path.Combine(Path.GetTempPath(), "拾刻通知-" + Guid.NewGuid().ToString("N") + suffix);
            try
            {
                using (var picture = new Bitmap(810, longImage ? 6120 : 164))
                using (var canvas = Graphics.FromImage(picture))
                using (var font = new Font("Microsoft YaHei", 23))
                {
                    canvas.Clear(Color.White);
                    canvas.DrawString("明天下午三点组会", font, Brushes.Black, 35, 35);
                    if (longImage)
                    {
                        canvas.DrawString("周五上午九点开会", font, Brushes.Black, 35, 2015);
                        canvas.DrawString("后天上午十点交报告", font, Brushes.Black, 35, 6000);
                    }
                    if (rotatePhoto)
                    {
                        var metadata = new BitmapMetadata("jpg");
                        metadata.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
                        var encoder = new JpegBitmapEncoder();
                        var blank = new WriteableBitmap(810, 164, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null);
                        encoder.Frames.Add(BitmapFrame.Create(blank, null, metadata, null));
                        using (var output = File.Create(path))
                            encoder.Save(output);
                    }
                    else
                        picture.Save(path, format);
                }
                return ImageInput.Open(path);
            }
            finally { File.Delete(path); }
        }

        private static void ImageImportChecks()
        {
            Must(ImageInput.Supports("通知.JPEG") && ImageInput.Supports("日程.PNG")
                && !ImageInput.Supports("记录.md"), "image selection and plan routing");
            foreach (var picture in new[] { SampleNotice(".png", ImageFormat.Png),
                SampleNotice(".jpg", ImageFormat.Jpeg), SampleNotice(".bmp", ImageFormat.Bmp) })
            {
                Must(picture.IsFrozen && picture.PixelWidth == 810 && picture.PixelHeight == 164,
                    "file image survives closing the source");
            }
            Must(ImageInput.JoinLines("明 天 下 午 三 点 组 会\nMeet at 13:30") == "明天下午三点组会\nMeet at 13:30",
                "keep English spaces and OCR line boundaries");
            var rotated = SampleNotice(".jpeg", ImageFormat.Jpeg, rotatePhoto: true);
            Must(rotated.PixelHeight == 810 && rotated.PixelWidth == 164, "follow phone EXIF orientation");
            var repeats = new List<Ocr.Line> { new Ocr.Line("开 会", 100, 30) };
            ImageInput.AppendSection(repeats, new[] { new Ocr.Line("开会", 118, 28), new Ocr.Line("开会", 155, 28) }, 60);
            Must(repeats.Count == 2 && repeats.Last().CenterY == 155, "deduplicate only overlapping lines");
            var win = new Desk(new Journal { Sound = false }, () => { });
            win.Show();
            win.Left = -14000;
            win.Top = -14000;
            try
            {
                win.UpdateLayout();
                Must(HasAction(win, "导入图片"), "image button on home");
                Must(win.AllowDrop && win.Data.Items.Count == 0, "drop enabled without reading the clipboard");
                CheckImageCancellation(win);
                var source = SampleNotice(".png", ImageFormat.Png);
                win.ReviewImage(source, "明天下午三点组会");
                Shot(win, "image-review");
                Must(win.Data.Items.Count == 0 && HasAction(win, "复制文字"), "image review is private until accepted");
                var editor = Elements(win).OfType<TextBox>().Single();
                var preview = Elements(win).OfType<System.Windows.Controls.Image>().Single();
                double fittedWidth = preview.ActualWidth;
                Click(win, "切换原图缩放");
                win.UpdateLayout();
                Must(preview.ActualWidth > fittedWidth * 1.8, "zoom into small characters");
                Click(win, "切换原图缩放");
                editor.Text = "明天下午四点组会";
                Click(win, "提取待办");
                Must(win.Data.Items.Count == 0, "single image suggestion is only a draft");
                Click(win, "确认提醒");
                Must(win.Data.Items.Single().At == DateTime.Today.AddDays(1).AddHours(16), "edited OCR time is used");
                win.ReviewImage(source, "后天十点提交论文\n明天早上九点开会");
                Click(win, "提取待办");
                Must(win.Data.Items.Count(p => !p.Planned) == 2, "multiple image suggestions require review");
                double left = win.Left, top = win.Top;
                Click(win, "日历");
                win.ReviewImage(source, "");
                win.UpdateLayout();
                Must(!HasAction(win, "提取待办"), "empty OCR prevents import");
                Click(win, "返回");
                Must(HasAction(win, "自动排程"), "return to week after cancellation");
                Click(win, "返回");
                Must(win.Left == left && win.Top == top, "restore float position after image and week");
            }
            finally { win.Close(); }
        }

        // 测试入口没有常驻消息循环。用当前窗口的调度器来执行异步操作及其 UI 回调。
        private static void PumpUntil(Desk win, Func<bool> complete)
        {
            var timer = Stopwatch.StartNew();
            while (!complete() && timer.Elapsed < TimeSpan.FromSeconds(12))
            {
                win.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(10);
            }
            Must(complete(), "image result delivered without blocking the UI");
        }

        private static void CheckImageCancellation(Desk win)
        {
            var original = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(win.Dispatcher));
            try
            {
                var read = win.ReadImageAsync(() => SampleNotice(".png", ImageFormat.Png));
                Click(win, "返回");
                PumpUntil(win, () => read.IsCompleted);
                read.GetAwaiter().GetResult();
                Must(HasAction(win, "导入图片") && win.Data.Items.Count == 0, "late OCR cannot replace current view");
                var bad = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
                try
                {
                    File.WriteAllText(bad, "bad image");
                    var invalid = win.ReadImageAsync(() => ImageInput.Open(bad));
                    PumpUntil(win, () => invalid.IsCompleted);
                    invalid.GetAwaiter().GetResult();
                    Must(Elements(win).OfType<TextBlock>().Any(label => label.Text.Contains("无法打开图片")),
                        "corrupted file handled without saving");
                    Click(win, "返回");
                }
                finally { File.Delete(bad); }
            }
            finally { SynchronizationContext.SetSynchronizationContext(original); }
        }

        private static bool HasAction(Desk window, string name)
        {
            window.UpdateLayout();
            return Elements(window).OfType<Button>().Any(b => b.IsEnabled &&
                System.Windows.Automation.AutomationProperties.GetName(b) == name);
        }

        private static void ImageRecognitionChecks()
        {
            var jpeg = SampleNotice(".jpg", ImageFormat.Jpeg);
            string text = Task.Run(() => ImageInput.ReadAsync(jpeg, CancellationToken.None)).GetAwaiter().GetResult();
            Must(ChatParser.Read(text, now).Single().At == now.Date.AddDays(1).AddHours(15), "JPEG to task using Windows OCR");
            var full = SampleNotice(".png", ImageFormat.Png, true);
            string lines = Task.Run(() => ImageInput.ReadAsync(full, CancellationToken.None)).GetAwaiter().GetResult();
            var entries = ChatParser.Read(lines, now);
            Must(entries.Count == 3 && entries.Last().At == now.Date.AddDays(2).AddHours(10),
                "long image keeps the beginning, seam and end once: " + lines);
            CheckDroppedNotice();
        }

        private static void CheckDroppedNotice()
        {
            var win = new Desk(new Journal { Sound = false }, () => { });
            var original = SynchronizationContext.Current;
            var path = Path.Combine(Path.GetTempPath(), "拾刻-" + Guid.NewGuid().ToString("N") + ".png");
            win.Show();
            try
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(SampleNotice(".png", ImageFormat.Png)));
                using (var output = File.Create(path))
                    encoder.Save(output);
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(win.Dispatcher));
                win.OpenDroppedFiles(new[] { path });
                PumpUntil(win, () => HasAction(win, "提取待办"));
                Must(win.Data.Items.Count == 0, "photo does not auto-schedule");
                Shot(win, "image-ocr");
                Click(win, "提取待办");
                Click(win, "确认提醒");
                Must(win.Data.Items.Single().At == DateTime.Today.AddDays(1).AddHours(15), "dropped file to confirmed task");
            }
            finally
            {
                win.Close();
                SynchronizationContext.SetSynchronizationContext(original);
                File.Delete(path);
            }
        }
    }
}
