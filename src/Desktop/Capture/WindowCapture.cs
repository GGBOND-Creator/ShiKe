using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Shike
{
    static class WindowCapture
    {
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd, out int processId);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out R r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out R r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref Point p);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, uint attr, out int value, int cb);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [StructLayout(LayoutKind.Sequential)]
        struct R
        {
            public int L, T, Rt, B; public Rectangle Rect => Rectangle.FromLTRB(L, T, Rt, B);
        }
        public static bool Allowed(string process) => Regex.IsMatch(process ?? "", @"^(QQ|QQNT|WeChat|Weixin)$", RegexOptions.IgnoreCase);
        public static Rectangle Client(IntPtr h)
        {
            if (h == IntPtr.Zero || IsIconic(h) || !IsWindowVisible(h) || !GetClientRect(h, out var r))
                return Rectangle.Empty;
            Point p = Point.Empty;
            if (!ClientToScreen(h, ref p))
                return Rectangle.Empty;
            return new Rectangle(p, r.Rect.Size);
        }
        public static ChatBinding Pick(IntPtr h)
        {
            try
            {
                var rect = Client(h);
                if (rect.Width < 200 || rect.Height < 140 || GetWindowThreadProcessId(h, out int pid) == 0)
                    return null;
                using (var proc = Process.GetProcessById(pid))
                {
                    string process = proc.ProcessName;
                    if (!Allowed(process))
                        return null;
                    return new ChatBinding { Handle = h, Pid = pid, Born = proc.StartTime.Ticks, Size = rect.Size, App = process.StartsWith("Q", StringComparison.OrdinalIgnoreCase) ? "QQ" : "微信" };
                }
            }
            catch { return null; }
        }
        public static bool Visible(IntPtr h, Rectangle area)
        {
            if (!Client(h).Contains(area) || !System.Windows.Forms.Screen.AllScreens.Any(s => s.Bounds.Contains(area)))
                return false;
            if (DwmGetWindowAttribute(h, 14, out int hidden, 4) == 0 && hidden != 0)
                return false;
            var scan = h;
            int guard = 0;
            while ((scan = GetWindow(scan, 3)) != IntPtr.Zero)
            {
                if (++guard > 1200)
                    return false;
                if (!IsWindowVisible(scan) || IsIconic(scan) || !GetWindowRect(scan, out var bounds) || !area.IntersectsWith(bounds.Rect))
                    continue;
                if (DwmGetWindowAttribute(scan, 14, out int cloaked, 4) == 0 && cloaked != 0)
                    continue;
                return false;
            }
            return true;
        }
        public static Rectangle CheckedArea(ChatBinding target, Rectangle part)
        {
            if (GetWindowThreadProcessId(target.Handle, out int id) == 0 || id != target.Pid)
                throw new InvalidOperationException("原窗口已关闭，请重新框选");
            using (var proc = Process.GetProcessById(id))
                if (proc.StartTime.Ticks != target.Born)
                    throw new InvalidOperationException("原程序已关闭，请重新框选");
            var client = Client(target.Handle);
            if (client.IsEmpty)
                throw new InvalidOperationException("请显示原聊天窗口");
            if (client.Size != target.Size)
                throw new InvalidOperationException("窗口大小已变，请还原或重选");
            if (part.Width < 12 || part.Height < 8 || part.Width * part.Height > 8000000)
                throw new InvalidOperationException("请重选范围");
            part.Offset(client.Location);
            if (!Visible(target.Handle, part))
                throw new InvalidOperationException("选区被遮挡，移开遮挡后自动继续");
            return part;
        }
        public static Bitmap Take(Rectangle area)
        {
            var b = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
            try
            {
                using (var g = Graphics.FromImage(b))
                    g.CopyFromScreen(area.Location, Point.Empty, area.Size, CopyPixelOperation.SourceCopy);
                return b;
            }
            catch { b.Dispose(); throw; }
        }
        static Bitmap Region(ChatBinding w, Rectangle part)
        {
            var pos = CheckedArea(w, part);
            var b = Take(pos);
            try
            {
                if (CheckedArea(w, part) != pos)
                    throw new InvalidOperationException("窗口移动中");
                return b;
            }
            catch { b.Dispose(); throw; }
        }
        public static async Task<string> Register(ChatBinding w)
        {
            using (var b = Region(w, w.Header))
            {
                w.TitleDigest = Ocr.Fingerprint(b);
                var s = ChatIdentity.Name(await Ocr.Text(b).ConfigureAwait(false));
                if (!ChatIdentity.Valid(s))
                    throw new InvalidOperationException("对话名不清晰，请只框选完整的联系人或群名。");
                return s;
            }
        }
        public static CaptureResult Scan(ChatBinding w, Func<bool> active)
        {
            try
            {
                if (!active())
                    return new CaptureResult("已暂停");
                string header;
                using (var title = Region(w, w.Header))
                    header = Ocr.Fingerprint(title) == w.TitleDigest ? w.Name : null;
                if (header == null)
                    return new CaptureResult("标题已变，等原对话恢复");
                if (!active())
                    return new CaptureResult("已暂停");
                string digest = null;
                var body = ChatIdentity.Receive(w.Name, header, () =>
                {
                    using (var b = Region(w, w.Body))
                    {
                        digest = Ocr.Fingerprint(b);
                        if (digest == w.LastDigest || !active())
                            return "";
                        using (var t = Region(w, w.Header))
                            if (w.TitleDigest != Ocr.Fingerprint(t))
                                return null;
                        return Ocr.Text(b).GetAwaiter().GetResult();
                    }
                }, () =>
                {
                    if (!active())
                        return null;
                    using (var t = Region(w, w.Header))
                        return w.TitleDigest == Ocr.Fingerprint(t) ? w.Name : null;
                });
                if (body == null)
                    return new CaptureResult("对话切换中，已跳过");
                return new CaptureResult(String.IsNullOrWhiteSpace(body) && digest != w.LastDigest ? "没识别到文字，请检查选区" : "最近检查 " + DateTime.Now.ToString("HH:mm:ss")) { Message = body, Digest = digest };
            }
            catch (InvalidOperationException e) { return new CaptureResult(e.Message); }
            catch { return new CaptureResult("读取暂停，请检查窗口与中文 OCR"); }
        }
    }
}
