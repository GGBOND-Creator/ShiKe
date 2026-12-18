using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Shike
{
    static class Ocr
    {
        internal sealed class Line
        {
            public string Text
            {
                get;
            }
            public double CenterY
            {
                get;
            }
            public double Height
            {
                get;
            }

            public Line(string text, double centerY, double height)
            {
                Text = text;
                CenterY = centerY;
                Height = height;
            }
        }

        public static async Task<string> Text(Bitmap b, double scale = 1.5)
        {
            var lines = await Lines(b, 0, scale).ConfigureAwait(false);
            return string.Join("\n", lines.Select(line => line.Text));
        }

        public static async Task<List<Line>> Lines(Bitmap b, int top, double scale = 1.5)
        {
            var engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("zh-Hans-CN"));
            if (engine == null)
                throw new InvalidOperationException("请先在 Windows 安装简体中文 OCR。");
            double k = Math.Min(scale, Math.Min(3500d / b.Width, 3500d / b.Height));
            int w = Math.Max(1, (int)(k * b.Width)), h = Math.Max(1, (int)(k * b.Height));
            using (var scaled = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.White);
                    g.DrawImage(b, 0, 0, w, h);
                }
                byte[] data = Pixels(scaled);
                using (var img = SoftwareBitmap.CreateCopyFromBuffer(data.AsBuffer(), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore))
                {
                    var result = await engine.RecognizeAsync(img).AsTask().ConfigureAwait(false);
                    // 映射回整张原图的纵坐标，方便比较相邻两块中重复识别的行。
                    var lines = new List<Line>();
                    double ratio = (double)b.Height / h;
                    foreach (var line in result.Lines)
                    {
                        if (line.Words.Count == 0)
                            continue;
                        var word = line.Words[0].BoundingRect;
                        double center = top + (word.Y + word.Height / 2) * ratio;
                        lines.Add(new Line(line.Text, center, word.Height * ratio));
                    }
                    return lines;
                }
            }
        }
        static byte[] Pixels(Bitmap b)
        {
            var box = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var data = new byte[box.Stride * b.Height];
                Marshal.Copy(box.Scan0, data, 0, data.Length);
                return data;
            }
            finally { b.UnlockBits(box); }
        }
        public static string Fingerprint(Bitmap b)
        {
            using (var h = SHA256.Create())
                return Convert.ToBase64String(h.ComputeHash(Pixels(b)));
        }
    }
}
