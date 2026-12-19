using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace Shike
{
    /// <summary>把文件和剪贴板图片转成同一种只读画面。原文件可立即移动或删除。</summary>
    internal static class ImageInput
    {
        private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };
        public static string Filter => string.Join(";", Extensions.Select(ext => "*" + ext));
        public static bool Supports(string path) =>
            Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

        private const long MaxFileSize = 32 * 1024 * 1024;
        private const long MaxPixels = 25_000_000;

        public static BitmapSource Open(string path)
        {
            if (!Supports(path))
                throw new InvalidDataException("请选择 PNG、JPG、BMP、GIF 或 TIFF 图片。");

            using (var input = File.OpenRead(path))
                return Decode(input);
        }

        internal static BitmapSource Decode(Stream input)
        {
            if (input.Length > MaxFileSize)
                throw new InvalidDataException("图片超过 32 MB，请裁剪后再试。");
            if (input.Length == 0)
                throw new InvalidDataException("图片文件为空，请重新选择。");
            input.Position = 0;
            // 先读尺寸，确认内存开销后再解码首帧。按相机记录的方向旋转照片。
            var options = BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile;
            var decoder = BitmapDecoder.Create(input, options, BitmapCacheOption.None);
            return Snapshot(decoder.Frames[0], decoder is JpegBitmapDecoder);
        }

        private static BitmapSource OrientPhoto(BitmapFrame frame)
        {
            ushort orientation = 1;
            try
            {
                if (frame.Metadata is BitmapMetadata metadata &&
                    metadata.GetQuery("/app1/ifd/{ushort=274}") is ushort value)
                    orientation = value;
            }
            catch (NotSupportedException) { return frame; }
            catch (ArgumentException) { return frame; }

            // EXIF 2、4、5、7 包括镜像，正交变换不会改变文字的宽高比。
            Transform transform;
            switch (orientation)
            {
                case 2:
                    transform = new ScaleTransform(-1, 1);
                    break;
                case 3:
                    transform = new RotateTransform(180);
                    break;
                case 4:
                    transform = new ScaleTransform(1, -1);
                    break;
                case 5:
                    transform = new MatrixTransform(0, 1, 1, 0, 0, 0);
                    break;
                case 6:
                    transform = new RotateTransform(90);
                    break;
                case 7:
                    transform = new MatrixTransform(0, -1, -1, 0, 0, 0);
                    break;
                case 8:
                    transform = new RotateTransform(270);
                    break;
                default:
                    return frame;
            }
            return new TransformedBitmap(frame, transform);
        }

        public static BitmapSource Snapshot(BitmapSource source, bool rotatePhoto = false)
        {
            if (source == null || source.PixelHeight < 8 || source.PixelWidth < 8)
                throw new InvalidDataException("图片太小，请换一张清晰的截图。");
            if ((long)source.PixelWidth * source.PixelHeight > MaxPixels)
                throw new InvalidDataException("图片超过 2500 万像素，请只截取有文字的区域。");

            if (rotatePhoto && source is BitmapFrame frame)
                source = OrientPhoto(frame);
            var pixels = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var snapshot = new WriteableBitmap(pixels);
            snapshot.Freeze();
            return snapshot;
        }

        // Windows 中文 OCR 常在每两个汉字间插入空格。保留换行和英文单词之间的空格。
        internal static string JoinLines(string text) =>
            Regex.Replace(text, @"(?<=[\u3400-\u9fff])[ \t]+(?=[\u3400-\u9fff])", "").Trim();

        public static async Task<string> ReadAsync(BitmapSource image, CancellationToken cancellation)
        {
            const int sectionHeight = 2800;
            const int overlap = 128;
            int height = image.PixelHeight;
            int count = (height + sectionHeight - 1) / sectionHeight;
            var result = new List<Ocr.Line>();

            // 长截图分块读取。最外侧容易出现半行文字，中间留一段供两次识别相互补全。
            for (int i = 0; i < count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                int start = (int)((long)height * i / count);
                int end = (int)((long)height * (i + 1) / count);
                int top = Math.Max(0, start - overlap);
                int bottom = Math.Min(height, end + overlap);
                var area = new Int32Rect(0, top, image.PixelWidth, bottom - top);
                using (var part = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
                {
                    var bounds = new Rectangle(0, 0, area.Width, area.Height);
                    var buffer = part.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        image.CopyPixels(area, buffer.Scan0, buffer.Stride * buffer.Height, buffer.Stride);
                    }
                    finally { part.UnlockBits(buffer); }

                    var lines = await Ocr.Lines(part, top).ConfigureAwait(false);
                    var safeLines = lines.Where(line => line.CenterY >= start - overlap / 2
                        && line.CenterY < end + overlap / 2);
                    AppendSection(result, safeLines, start - overlap);
                }
            }
            return JoinLines(string.Join("\n", result.Select(line => line.Text)));
        }

        internal static void AppendSection(List<Ocr.Line> result, IEnumerable<Ocr.Line> lines, int overlapTop)
        {
            // OCR 会把同一行定位在接缝的不同侧。只在重叠区按内容和行距配对一次，
            // 不对全图去重，以免误删课表、清单中本来就重复的文字。
            var previous = result.Where(line => line.CenterY >= overlapTop).ToList();
            foreach (var line in lines)
            {
                var duplicate = previous.FirstOrDefault(old =>
                    Math.Abs(old.CenterY - line.CenterY) <= Math.Max(old.Height, line.Height)
                    && JoinLines(old.Text) == JoinLines(line.Text));
                if (duplicate == null)
                    result.Add(line);
                else
                    previous.Remove(duplicate);
            }
        }
    }
}
