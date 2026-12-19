using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Shike
{
    /// <summary>只在当前进程中保留最近的日程操作。一次批量写入只占一步。</summary>
    public sealed class ScheduleHistory
    {
        private const int Limit = 20;
        private readonly List<Change> undo = new List<Change>();
        public string Next => undo.LastOrDefault()?.Title;
        public event Action<IEnumerable<string>> Applied;

        public Change Begin(Journal book, string title) => new Change(this, book, title);

        public bool Undo(Journal book, Func<bool> save)
        {
            var last = undo.LastOrDefault();
            if (last == null || last.Book != book)
                return false;
            // 撤销本身也要能回滚。写盘失败后仍允许重试同一步。
            var rollback = Begin(book, last.Title);
            last.Restore();
            if (!rollback.Store(save))
                return false;
            undo.RemoveAt(undo.Count - 1);
            Applied?.Invoke(rollback.Changed);
            last.AfterUndo?.Invoke();
            return true;
        }

        public sealed class Change
        {
            internal readonly Journal Book;
            internal readonly string Title;
            internal Action AfterUndo
            {
                get; private set;
            }
            internal readonly HashSet<string> Changed = new HashSet<string>();
            private readonly ScheduleHistory owner;
            private readonly List<(int Index, Plan Value)> before;
            private readonly List<ScheduleSeries> rules;
            private readonly List<string> fingerprints;
            private string[] hours;
            private readonly HashSet<string> newSeries = new HashSet<string>();
            private readonly HashSet<string> keepReminder = new HashSet<string>();
            private List<string> addedKeys;
            private bool rulesChanged;

            // Plan 是扁平记录。只比较引用发生变化或字段值改变的行，新增字段也能随之撤销。
            private static readonly FieldInfo[] Fields = typeof(Plan).GetFields(BindingFlags.Public | BindingFlags.Instance);

            internal Change(ScheduleHistory owner, Journal book, string title)
            {
                this.owner = owner;
                Book = book;
                Title = title;
                before = book.Items.Select((p, i) => (i, p.Copy())).ToList();
                rules = book.Series.Select(r => new ScheduleSeries
                {
                    Template = r.Template.Copy(),
                    Skipped = r.Skipped.ToList()
                }).ToList();
                fingerprints = book.History.ToList();
                hours = book.Hours.ToArray();
            }

            private static bool Same(Plan a, Plan b) => Fields.All(f => Equals(f.GetValue(a), f.GetValue(b)));

            // 提交时丢掉相同的行。之后的对话采集、提醒触发、窗口与外观设置都独立保留。
            private void FindChanges()
            {
                var after = Book.Items.ToDictionary(p => p.Id);
                for (int i = before.Count - 1; i >= 0; i--)
                {
                    var old = before[i].Value;
                    if (after.TryGetValue(old.Id, out var item))
                    {
                        after.Remove(old.Id);
                        if (Same(old, item))
                        {
                            before.RemoveAt(i);
                            continue;
                        }
                        if (old.At == item.At && old.Lead == item.Lead && old.Fired == item.Fired
                            && old.Snooze == item.Snooze && old.Silent == item.Silent)
                            keepReminder.Add(old.Id);
                    }
                    Changed.Add(old.Id);
                }
                Changed.UnionWith(after.Keys);
                rulesChanged = rules.Count != Book.Series.Count || rules.Where((r, i) =>
                    !Same(r.Template, Book.Series[i].Template) || !r.Skipped.SequenceEqual(Book.Series[i].Skipped)).Any();
                if (rulesChanged)
                    newSeries.UnionWith(Book.Series.Select(r => r.Template.Id).Except(rules.Select(r => r.Template.Id)));
                else
                    rules.Clear();
                addedKeys = Book.History.Except(fingerprints).ToList();
                var remaining = new HashSet<string>(Book.History);
                fingerprints.RemoveAll(remaining.Contains);
                if (hours.SequenceEqual(Book.Hours))
                    hours = null;
            }

            internal bool Store(Func<bool> save)
            {
                FindChanges();
                bool stored = false;
                try
                {
                    return stored = save();
                }
                finally { if (!stored) Restore(); }
            }

            public bool Commit(Func<bool> save, Action afterUndo = null)
            {
                if (!Store(save))
                    return false;
                if (Changed.Count == 0 && !rulesChanged && addedKeys.Count == 0 && fingerprints.Count == 0 && hours == null)
                    return true;
                AfterUndo = afterUndo;
                owner.undo.Add(this);
                if (owner.undo.Count > Limit)
                    owner.undo.RemoveAt(0);
                owner.Applied?.Invoke(Changed);
                return true;
            }

            internal void Restore()
            {
                // 用户可能在创建周期后浏览了远期周历，也要一并移除这条规则新生成的场次。
                var current = Book.Items.Where(p => Changed.Contains(p.Id)).ToDictionary(p => p.Id);
                Book.Items.RemoveAll(p => Changed.Contains(p.Id) || newSeries.Contains(p.SeriesId));
                foreach (var row in before)
                {
                    var old = row.Value;
                    if (current.TryGetValue(old.Id, out var existing))
                    {
                        int fired = existing.Fired;
                        var snooze = existing.Snooze;
                        foreach (var field in Fields)
                            field.SetValue(existing, field.GetValue(old));
                        if (keepReminder.Contains(old.Id))
                        {
                            existing.Fired = fired;
                            existing.Snooze = snooze;
                        }
                        old = existing;
                    }
                    Book.Items.Insert(Math.Min(row.Index, Book.Items.Count), old);
                }
                if (rulesChanged)
                {
                    Book.Series.Clear();
                    Book.Series.AddRange(rules);
                }
                if (hours != null)
                    Book.Hours = hours;
                Book.History.RemoveAll(addedKeys.Contains);
                Book.History.InsertRange(0, fingerprints.Except(Book.History).ToList());
                if (Book.History.Count > 800)
                    Book.History.RemoveRange(0, Book.History.Count - 800);
            }
        }
    }
}
