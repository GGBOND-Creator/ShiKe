using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Shike
{
    public static class StoragePaths
    {
        public static readonly string Root = Environment.GetEnvironmentVariable("SHIKE_DATA_HOME") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "Shike");
        public static readonly string Agenda = Path.Combine(Root, "agenda.bin");
        public static readonly string InboxFolder = Path.Combine(Root, "Inbox");
    }

    /// <summary>
    /// 命令行只交付加密草稿。桌面进程是日程库的唯一写入者。
    /// 先保存日程再删除信封，中途断电时可依赖 ImportKey 重放。
    /// </summary>
    public static class Inbox
    {
        public static string Enqueue(string folder, List<Plan> plans)
        {
            var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".queue");
            Vault.Save(path, new Journal { Items = plans });
            return path;
        }

        public static int Receive(string folder, Journal book, Func<bool> save)
        {
            if (!Directory.Exists(folder))
                return 0;
            int total = 0;
            foreach (string path in Directory.EnumerateFiles(folder, "*.queue").Take(12))
            {
                var drafts = Vault.Load(path).Items;
                int count = book.Import(drafts);
                if (count != 0 && !save())
                {
                    book.Items.RemoveRange(book.Items.Count - count, count);
                    break;
                }
                total += count;
                File.Delete(path);
            }
            return total;
        }
    }
}
