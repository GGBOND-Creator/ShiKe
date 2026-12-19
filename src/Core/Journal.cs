using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Shike
{
    public sealed class SavedWindowSize
    {
        public double Width;
        public double Height;
    }

    public sealed partial class Journal
    {
        public List<Plan> Items = new List<Plan>();
        public List<string> History = new List<string>();
        public string[] Hours = Availability.DefaultHours();
        public bool Pin = true;
        public bool Sound = true;
        public bool? ShowAssistant;
        public bool PreferToday;
        public bool DarkMode;
        public int ThemeIndex;
        public int OpacityPercent = 100;
        public double ChatHeight;
        public Dictionary<string, SavedWindowSize> WindowSizes = new Dictionary<string, SavedWindowSize>();
        public double X = -100000;
        public double Y = -100000;

        [OnDeserialized]
        private void Upgrade(StreamingContext context)
        {
            if (OpacityPercent < 75 || OpacityPercent > 100)
                OpacityPercent = 100;
            if (Hours == null || Hours.Length != 7)
                Hours = Availability.DefaultHours();
            if (Series == null)
                Series = new List<ScheduleSeries>();
            if (WindowSizes == null)
                WindowSizes = new Dictionary<string, SavedWindowSize>();
        }

        // 消息指纹不保存额外原文。同一窗口反复显示的旧消息不应再次进入收件箱。
        public int Ingest(string source, IEnumerable<Plan> plans, DateTime now)
        {
            int count = 0;
            foreach (var plan in plans)
            {
                var text = plan.Note.Length > 0 ? plan.Note : plan.Title;
                var key = Hash(source + "\n" + Regex.Replace(text, @"[\p{P}\s]", ""));
                if (History.Contains(key))
                    continue;
                if (Items.Any(x => !x.Done && x.At == plan.At && x.Source == source && x.Title == plan.Title))
                    continue;

                plan.Source = source;
                Items.Add(plan);
                count++;
                History.Add(key);
                if (History.Count > 800)
                    History.RemoveAt(0);
            }
            return count;
        }

        // 同一外部事件改了时间时生成一条新草稿，保留已经确认的原提醒。
        public int Import(IEnumerable<Plan> drafts)
        {
            int count = 0;
            foreach (var item in drafts)
            {
                if (string.IsNullOrEmpty(item.ImportKey))
                    throw new FormatException("缺少导入标识。");
                if (Items.Any(p => p.ImportKey == item.ImportKey))
                    continue;

                var similar = Items.FirstOrDefault(p => !p.Done && p.Title == item.Title && p.Source == item.Source
                    && (p.At ?? p.Earliest)?.Date == (item.At ?? item.Earliest)?.Date);
                if (similar != null)
                {
                    item.Uncertain = true;
                    item.Flag = "同名任务，请核对";
                }
                item.Planned = false;
                Items.Add(item);
                count++;
            }
            return count;
        }

        public static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
    }
}
