using System;
using System.Linq;
using System.Windows;

namespace Shike
{
    sealed partial class Desk
    {
        void Paste()
        {
            try
            {
                if (panel != "home")
                {
                    MessageBox.Show(this, "请先完成当前操作，再导入新消息。", "拾刻");
                    return;
                }
                Reveal();
                if (Clipboard.ContainsFileDropList())
                {
                    OpenDroppedFiles(Clipboard.GetFileDropList().Cast<string>().ToArray());
                    return;
                }
                if (Clipboard.ContainsImage())
                {
                    // 剪贴板属于当前 UI 线程，先取得快照，再交给后台识别。
                    var snapshot = ImageInput.Snapshot(Clipboard.GetImage());
                    _ = ReadImageAsync(() => snapshot);
                    return;
                }
                if (Clipboard.ContainsText())
                {
                    Import(Clipboard.GetText());
                    return;
                }
                MessageBox.Show(this, "请先复制文字或截图，或点「导入图片」选择文件。", "拾刻");
            }
            catch (System.IO.InvalidDataException ex) { MessageBox.Show(this, ex.Message, "拾刻"); }
            catch { MessageBox.Show(this, "无法读取剪贴板，请重新复制文字或截图。", "拾刻"); }
        }

        public void Import(string raw, string source = "手动导入")
        {
            if (string.IsNullOrWhiteSpace(raw))
                return;
            tiny = false;
            Fit();
            notice = "";
            var now = DateTime.Now;
            var list = ChatParser.Read(raw, now);
            if (list.Count == 0)
            {
                if (raw.Length > 500)
                {
                    MessageBox.Show(this, "未找到明确的事项。请只复制需要安排的那句话。", "拾刻");
                    return;
                }
                list.Add(ChatParser.Parse(raw, now));
            }
            if (list.Count == 1)
            {
                var p = list[0];
                p.Source = source;
                var prior = Data.Items.FirstOrDefault(x => !x.Done && x.Note == p.Note);
                if (prior != null)
                {
                    tab = Index(prior);
                    Edit(prior, "这条内容已存在，可直接修改。");
                    return;
                }
                Edit(p);
                return;
            }
            var change = history.Begin(Data, "导入消息");
            int count = Data.Ingest(source, list, now);
            if (!change.Commit(Save))
                return;
            notice = count == 0 ? "这些事项已导入" : $"已提取 {count} 条，等你核对";
            tab = 1;
            Home();
        }
    }
}
