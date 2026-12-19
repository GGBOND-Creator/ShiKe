using System;
using System.Text;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
#if NETFRAMEWORK
using System.Web.Script.Serialization;
#else
using JavaScriptSerializer = Shike.PlanJson;
#endif
using System.Collections.Generic;

namespace Shike
{
    /// <summary>读取 study-plan 的单次 events 子集。遇到未支持的排程指令时整份拒绝，避免漏掉事项。</summary>
    public static class PlanFile
    {
        private const int SizeLimit = 512 * 1024;
        private static readonly Regex Fence = new Regex(
            @"^\x60{3}study-plan[ \t]*\r?\n(?<data>[\s\S]*?)^\x60{3}[ \t]*\r?$", RegexOptions.Multiline);

        public static List<Plan> Load(string path)
        {
            if (new FileInfo(path).Length > SizeLimit)
                throw new FormatException("文件不能超过 512 KB。");
            return Parse(File.ReadAllText(path, new UTF8Encoding(false, true)));
        }

        public static List<Plan> Parse(string markdown)
        {
            var matches = Fence.Matches(markdown);
            if (matches.Count != 1)
                throw new FormatException("需要且只能有一个 study-plan 代码块。");

            var data = matches[0].Groups["data"].Value;
            var root = ParseObject(data);
            var json = new JavaScriptSerializer();
            CheckFields(root, "schema id name start_date deadline category goal events color");
            Integer(root, "schema", 1, 1);
            string id = Required(root, "id", 80);
            string name = Required(root, "name", 60);
            string category = Optional(root, "category", 12) ?? "日常";
            DateTime first = Date(Required(root, "start_date", 10));
            var deadline = Optional(root, "deadline", 10);
            DateTime last = deadline == null ? DateTime.MaxValue : Date(deadline);
            if (!root.TryGetValue("events", out var entries) || !(entries is object[] events) || events.Length < 1 || events.Length > 200)
                throw new FormatException("每份计划需要 1 到 200 条 events。");

            var result = new List<Plan>();
            for (int index = 0; index < events.Length; index++)
            {
                try
                {
                    var item = events[index] as Dictionary<string, object>;
                    if (item == null)
                        throw new FormatException("事项应为 JSON 对象。");
                    var draft = ReadEvent(item, first, last);
                    draft.Category = category;
                    draft.Source = "计划 · " + name;
                    draft.ImportKey = Journal.Hash(id + "\n" + json.Serialize(item));
                    result.Add(draft);
                }
                catch (FormatException ex)
                {
                    throw new FormatException("第 " + (index + 1) + " 项，" + ex.Message, ex);
                }
            }
            return result;
        }

        internal static Dictionary<string, object> ParseObject(string data)
        {
            if (string.IsNullOrWhiteSpace(data) || data.Length > SizeLimit)
                throw new FormatException("计划为空或超过长度限制。");
            var json = new JavaScriptSerializer { MaxJsonLength = SizeLimit, RecursionLimit = 12 };
            try
            {
                return json.DeserializeObject(data) as Dictionary<string, object>
                    ?? throw new FormatException("计划必须是 JSON 对象。");
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                throw new FormatException("计划的 JSON 格式不正确。", ex);
            }
        }

        internal static Plan ReadEvent(Dictionary<string, object> data, DateTime first, DateTime last)
        {
            CheckFields(data, "id date title minutes time remind detail location");
            DateTime date = Date(Required(data, "date", 10));
            if (date < first || date > last)
                throw new FormatException("日期超出计划范围。");
            var time = Optional(data, "time", 5);
            var location = Optional(data, "location", 80);
            var detail = Optional(data, "detail", 400);
            var plan = new Plan
            {
                Title = Required(data, "title", 130),
                Minutes = Integer(data, "minutes", 1, 600),
                Location = location ?? "",
                Note = detail ?? "",
                Flexible = time == null,
                Earliest = date,
                Due = date.AddDays(1)
            };
            if (time != null)
                plan.At = Availability.Clock(date, time);
            if (data.TryGetValue("remind", out object lead))
            {
                if (lead is bool enabled && !enabled)
                    plan.Silent = true;
                else
                    plan.Lead = Integer(data, "remind", 0, 1440);
            }
            return plan;
        }

        private static DateTime Date(string text)
        {
            if (!DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                || date.Year < 2000 || date.Year > 2199)
                throw new FormatException("日期请使用 2000 至 2199 年间的 yyyy-MM-dd 格式。");
            return date;
        }

        internal static void CheckFields(Dictionary<string, object> data, string allowed)
        {
            var unsupported = data.Keys.Except(allowed.Split(' ')).FirstOrDefault();
            if (unsupported != null)
                throw new FormatException("当前不支持字段 " + unsupported + "，请先展开为单次事项。");
        }

        private static string Optional(Dictionary<string, object> obj, string key, int max) =>
            obj.ContainsKey(key) ? Required(obj, key, max) : null;

        internal static string Required(Dictionary<string, object> obj, string key, int max)
        {
            if (!obj.TryGetValue(key, out object value) || !(value is string s) || string.IsNullOrWhiteSpace(s) || s.Length > max)
                throw new FormatException(key + " 应为 1 到 " + max + " 个字符的文本。");
            return s.Trim();
        }

        private static int Integer(Dictionary<string, object> obj, string key, int min, int max)
        {
            if (!obj.TryGetValue(key, out object value) || !(value is int n) || n < min || n > max)
                throw new FormatException(key + " 应为 " + min + " 到 " + max + " 的整数。");
            return n;
        }
    }
}
