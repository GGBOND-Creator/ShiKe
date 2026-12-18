using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace Shike
{
    public static class ChatParser
    {
        // 明确日期、相对日期和星期分开解析，避免把聊天时间戳当成提醒时间。
        const string CalendarDate = @"(?:(?<yr>20\d{2})[年./-])?(?<mo>\d{1,2})[月./-](?<day>\d{1,2})[日号]?";
        const string RelativeDay = @"(?<relativeDay>大后天|后天|明天|明早|明晚|明日|今天|今晚|今日|今早)";
        const string Weekday = @"(?<week>下下|下|本|这)?(?:周|星期|礼拜)(?<wk>[一二三四五六日天1-7])";
        const string Dates = "(?:" + CalendarDate + "|" + RelativeDay + "|" + Weekday + ")";
        const string Part = @"(凌晨|清晨|早上|早晨|上午|中午|下午|傍晚|晚上|今晚|明晚|明早|今早|晚(?=[零一二三四五六七八九十两0-9]))";
        const string Number = @"[0-9]{1,2}|[零一二三四五六七八九十两]{1,3}";
        // 长单位优先，否则“三点一刻”中的“一”会被当成 1 分钟。
        const string ClockSuffix = @"(?<fraction>半|一刻|三刻)|(?<min>" + Number + @")分?";
        const string Times = @"(?<![\d.:])(?<hr>" + Number + @")(?::(?<min>\d{1,2})(?!\d)|[点时](?:" + ClockSuffix + @")?)";
        const string Act =
            @"组会|开会|会议|例会|答辩|汇报|提交|上交|交材料|交报告|交作业|交论文|交表|补交|发给|发我|截止|截稿|交稿|" +
            @"报名|面试|讲座|报到|集合|上课|考试|值班|培训|参加|签到|演示|讨论|检查|安排|记得|记住|别忘|务必|提醒|" +
            @"麻烦|尽快|填表|填写|回执|ddl|deadline|请.{0,12}(完成|交|发|到)|取快递|拿快递|预约|聚餐|碰面|出发|" +
            @"打卡|复诊|返校|出差|训练|跑步|取消|推迟|改期|延期|改到|改为";
        public static string Clean(string s)
        {
            s = (s ?? "").Normalize(NormalizationForm.FormKC).Replace("︰", ":").Replace("：", ":");
            s = Regex.Replace(s, @"[\u200b-\u200f\ufeff]", "").Trim();
            return Regex.Replace(s, @"(?<=[\u3400-\u9fff0-9:])\s+(?=[\u3400-\u9fffA-Za-z0-9:])|(?<=[A-Za-z])\s+(?=[\u3400-\u9fff])", "").Trim();
        }
        static int ParseNumber(string s)
        {
            if (int.TryParse(s, out int n))
                return n;
            s = s.Replace("两", "二");
            int i = s.IndexOf('十');
            if (i >= 0)
                return (i == 0 ? 1 : ParseNumber(s.Substring(0, i))) * 10 + (i + 1 == s.Length ? 0 : ParseNumber(s.Substring(i + 1)));
            if (s.Length == 2 && s[0] == '零')
                s = s.Substring(1);
            return s.Length == 1 ? "零一二三四五六七八九".IndexOf(s[0]) : -1;
        }
        static bool Has(string s, string pattern) => Regex.IsMatch(s, pattern, RegexOptions.IgnoreCase);
        private static bool ContinuesOnNextLine(string current, string next)
        {
            bool hasAction = Has(current, Act);
            bool hasDate = Has(current, Dates);
            bool hasTime = Has(current, Times);
            if (!hasAction && !hasDate && !hasTime)
                return false;

            // OCR 常把一条换行的通知分成「会议时间」和「要准备的材料」两行。
            if (Has(current, @"[,，、]|准备$|提前$|参加$|提交$|汇报$") &&
                Has(next, @"^(?:准备|提前|记得|请|数据|和|并|提交|地点|材料|PPT|报告|实验|在)"))
                return true;
            if (!hasAction && hasDate)
                return Has(next, Act) && !Has(next, Dates);
            return hasAction && !hasDate && !hasTime && Has(next, Dates) && Has(next, Times);
        }

        private static bool IsCandidate(string line)
        {
            bool dated = Has(line, Dates);
            if (!dated && Has(line, @"(已经|已)(完成|结束|发给|提交|上交|报到|开完)"))
                return false;
            if (Has(line, Act))
                return true;
            bool timed = Has(line, Times);
            if (!dated && !Has(line, Part) && (!timed || Has(line, @"^\d{1,2}:\d{2}")))
                return false;
            if (!Has(line, @"[\u4E00-\u9FA5a-zA-Z]{2,}"))
                return false;
            return timed || Has(line, @"作业|论文|实验|安排|见面|吃饭|课题|讲课|见$|取件|修改|返修|聚会|复习|排练|拍照|PPT|快递|拿|打印|资料|交费|缴费|通知|出门|出发|去|带|买|约");
        }

        public static List<Plan> Read(string input, DateTime now)
        {
            var result = new List<Plan>();
            if (String.IsNullOrWhiteSpace(input))
                return result;
            var lines = input.Substring(0, Math.Min(32000, input.Length)).Replace("\r", "\n").Split('\n')
             .Select(Clean).Where(s => s.Length > 0).SelectMany(s => Regex.Split(s, @"[;；。！？]|(?<=\D)[,，](?=(?:今天|明天|后天|下?周[一二三四五六日])(?:下午|晚上|上午|\d))"))
             .Select(s => s.Trim()).Where(s => s.Length > 0 && s.Length <= 600).ToList();
            for (int i = 0; i < lines.Count && result.Count < 30; i++)
            {
                string s = lines[i];
                s = Regex.Replace(s, @"^\d{1,2}:\d{2}(?::\d{2})?(?=(?:今天|明天|今晚|后天|下?周|本周|星期|下星期|明早|明晚))", "");
                if (Has(s, @"^(?:\d{1,2}:\d{1,2}(?::\d{1,2})?|(?:今天|昨天|星期[一二三四五六日])\d{1,2}:\d{2}|撤回了一条消息)$"))
                    continue;
                if (i + 1 < lines.Count && ContinuesOnNextLine(s, lines[i + 1]))
                    s += lines[++i];
                if (!IsCandidate(s))
                    continue;
                var p = Parse(s, now);
                if (!result.Any(x => x.Note == p.Note))
                    result.Add(p);
            }
            return result;
        }
        public static string PreparationTitle(string text)
        {
            if (!Has(text, @"组会|汇报|会议|答辩|报告|面试|讲座|开会|研讨|讨论|演示|开题"))
                return "";
            if (Has(text, "取消|暂缓|改到|延期|推迟|不必|不用|无需|不要"))
                return "";
            var action = Regex.Match(text, @"(?:准备|整理|制作|做好|带上|带好)([^。,，;；!?！？\n]{2,50})");
            if (!action.Success)
                return "";
            return "准备" + action.Groups[1].Value.TrimEnd('。', '！', '吧', '哦', '。', ',');
        }
        private static string CategoryFor(string text)
        {
            if (Has(text, "组会|实验|课题|论文|导师|学术|开题|答辩|仿真"))
                return "科研";
            if (Has(text, "健身|跑步|慢跑|训练|游泳|羽毛球|骑行"))
                return "健身";
            if (Has(text, "作业|考试|复习|课程|上课|听课|讲座"))
                return "学习";
            if (Has(text, "吃饭|取件|快递|聚餐|午饭|晚饭|采购|买菜"))
                return "生活";
            return "临时";
        }

        private static int ReadMinutes(Match clock)
        {
            switch (clock.Groups["fraction"].Value)
            {
                case "一刻":
                    return 15;
                case "半":
                    return 30;
                case "三刻":
                    return 45;
                default:
                    var minutes = clock.Groups["min"];
                    return minutes.Success ? ParseNumber(minutes.Value) : 0;
            }
        }

        private static DateTime? ReadDate(Match dateMatch, DateTime now)
        {
            DateTime date = now.Date;
            if (dateMatch.Groups["mo"].Success)
            {
                var explicitYear = dateMatch.Groups["yr"];
                int year = explicitYear.Success ? int.Parse(explicitYear.Value) : now.Year;
                try
                {
                    date = new DateTime(year, ParseNumber(dateMatch.Groups["mo"].Value), ParseNumber(dateMatch.Groups["day"].Value));
                    if (!explicitYear.Success && date < now.Date.AddMonths(-6))
                        date = date.AddYears(1);
                }
                catch (ArgumentOutOfRangeException) { return null; }
            }
            else if (dateMatch.Groups["wk"].Success)
            {
                string weekday = dateMatch.Groups["wk"].Value;
                int day = "一二三四五六日".IndexOf(weekday.Replace('天', '日')[0]);
                if (day < 0)
                    day = int.Parse(weekday) - 1;
                int offset = day - Availability.DayIndex(now);
                string weekPrefix = dateMatch.Groups["week"].Value;
                if (weekPrefix.StartsWith("下"))
                    offset += 7 * weekPrefix.Length;
                if (weekPrefix == "" && offset < 0)
                    offset += 7;
                date = date.AddDays(offset);
            }
            else if (dateMatch.Success)
            {
                var relativeDay = dateMatch.Groups["relativeDay"].Value;
                date = date.AddDays(relativeDay == "大后天" ? 3 : relativeDay == "后天" ? 2 : relativeDay.StartsWith("明") ? 1 : 0);
            }
            return date;
        }

        public static Plan Parse(string raw, DateTime now)
        {
            var message = Clean(raw);
            var dateMatch = Regex.Match(message, Dates);
            var date = ReadDate(dateMatch, now);

            // “周五十点”先识别周五，剩下的十点才是钟点。
            string withoutDates = Regex.Replace(message, Dates, " ");
            var clocks = Regex.Matches(withoutDates, Times);
            var clock = clocks.Count == 0 ? Match.Empty : clocks[0];
            bool invalid = !date.HasValue;
            int hour = 9, minute = 0;
            bool evening = Has(message, "晚上|今晚|明晚|傍晚|晚(?=[零一二三四五六七八九十两0-9])");
            bool afternoon = Has(message, "下午");
            if (clock.Success)
            {
                hour = ParseNumber(clock.Groups["hr"].Value);
                minute = ReadMinutes(clock);
                if ((evening || afternoon || Has(message, "中午") && hour < 5) && hour > 0 && hour < 12)
                    hour += 12;
                if (hour == 12 && message.Contains("凌晨"))
                    hour = 0;
                invalid |= hour < 0 || hour > 23 || minute < 0 || minute >= 60;
            }
            else
                hour = evening ? 19 : afternoon ? 14 : Has(message, "中午") ? 12 : 9;

            // 可以预填时间，但有歧义时同时给出需要核对的原因。
            string flag = invalid ? "日期或时间有误" : !dateMatch.Success ? "核对日期" : !clock.Success ? "时间待定" : "";
            if (clock.Success && hour > 0 && hour <= 7 && !Has(message, Part) && !clock.Groups["hr"].Value.StartsWith("0"))
                flag = "核对上下午";
            if (Regex.Matches(message, Dates).Count > 1 || clocks.Count > 1)
                flag = "有多个时间";
            if (Has(message, "取消|推迟|改期|延期|改到|改为|暂缓|作废|不用|不必|不开|延后"))
                flag = "变更待核实";

            var pattern = Repeat.Once;
            if (!invalid && clocks.Count == 1 && (flag == "" || flag == "核对日期")
                && !Has(message, "仅限|截至|共.{0,3}次|直到|暂停|取消|本月|不再|隔周"))
            {
                if (Has(message, @"每(?:周|星期|礼拜)[一二三四五六日天1-7](?!次)"))
                    pattern = Repeat.Weekly;
                else if (Has(message, @"每个?工作日|周一至周五"))
                    pattern = Repeat.Weekdays;
                else if (Has(message, @"每天|每日|每晚"))
                    pattern = Repeat.Daily;
            }

            DateTime? at = invalid || !dateMatch.Success && !clock.Success ? (DateTime?)null : date.Value.AddHours(hour).AddMinutes(minute);
            if (pattern != Repeat.Once && at.HasValue)
            {
                flag = "";
                while (at.Value <= now || !ScheduleSeries.Matches(pattern, at.Value, at.Value))
                    at = at.Value.AddDays(pattern == Repeat.Weekly ? 7 : 1);
            }
            var title = Regex.Replace(message, @"每个?工作日|周一至周五|每[天日晚]|每(?=周|星期|礼拜)", "");
            title = Regex.Replace(title, Dates + "|" + Part + "|" + Times, "");
            title = Regex.Replace(title, @"^(?:[,:、，。！\s]|通知|请大家|请各位|请于|记得|别忘了|请|提醒|务必|上午|下午|晚上|之前|前|于)+", "").Trim(' ', ',', '，', '。');
            if (title == "开组会")
                title = "组会";
            if (title.Length < 2)
                title = message;
            return new Plan
            {
                Title = title.Length <= 70 ? title : title.Substring(0, 70),
                Category = CategoryFor(message),
                Note = message.Length <= 450 ? message : message.Substring(0, 450),
                At = at,
                Pattern = pattern,
                Flag = flag,
                Uncertain = flag != ""
            };
        }
    }
}
