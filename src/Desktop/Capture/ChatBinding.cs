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
    static class ChatIdentity
    {
        public static string Name(string s) => Regex.Replace((s ?? "").Normalize(NormalizationForm.FormKC).Trim(), @"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])", "").Trim();
        public static bool Valid(string s)
        {
            var name = Name(s);
            return name.Length >= 2 && name.Length <= 65 && !name.Contains("\n") &&
             !Regex.IsMatch(name, @"^(?:微信|WeChat|Weixin|QQ(?:NT)?|腾讯QQ|联系人|会话|消息|群聊|聊天|搜索|文件|通讯录|\d{1,3})$", RegexOptions.IgnoreCase);
        }
        public static bool Match(string expected, string actual) => Valid(expected) && String.Equals(Name(expected), Name(actual), StringComparison.Ordinal);
        public static string Receive(string expected, string first, Func<string> read, Func<string> check)
        {
            if (!Match(expected, first))
                return null;
            var body = read();
            return Match(expected, check()) ? body : null;
        }
    }
    sealed class ChatBinding
    {
        public IntPtr Handle;
        public int Pid;
        public long Born;
        public Size Size;
        public Rectangle Header = Rectangle.Empty, Body = Rectangle.Empty;
        public string App, Name = "", TitleDigest, LastDigest = "", State = "等待读取";
        public volatile bool Paused = false;
        public string Source => App + " · " + Name;
    }
    sealed class CaptureResult
    {
        public string State, Message, Digest;
        public CaptureResult(string state)
        {
            State = state;
        }
    }
}
