using System;
using System.IO;
using System.Linq;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Shike
{
    static partial class Check
    {
        private static TextBox NamedField(Desk win, string name)
        {
            win.UpdateLayout();
            return Elements(win).OfType<TextBox>().Single(t => AutomationProperties.GetName(t) == name);
        }

        private static void CalendarWindowChecks()
        {
            var book = new Journal { Sound = false };
            var win = new Desk(book, () => { });
            win.Show();
            try
            {
                Click(win, "日历");
                Click(win, "周期计划");
                NamedField(win, "周期要求").Text = "每周三晚七点读书会";
                Click(win, "识别并核对");
                Shot(win, "repeat-edit");
                Must(book.Items.Count == 0, "local parse also requires confirmation");
                Click(win, "确认提醒");
                var rule = book.Series.Single();
                Must(rule.Template.Pattern == Repeat.Weekly && rule.Template.At.Value.Hour == 19 && !rule.Template.Silent,
                    "save recurring meeting inside Shike");
                Click(win, "下一周");
                Must(HasAction(win, "编辑 读书会"), "weekly occurrence appears in next week");
                Click(win, "周期计划");
                Shot(win, "routines");
                Must(HasAction(win, "停止重复") && HasAction(win, "跳过一次"), "persistent schedule controls");
                Click(win, "返回");
                Click(win, "返回");
                win.UpdateLayout();
                Must(Elements(win).OfType<Button>().Count(b => AutomationProperties.GetName(b) == "查看 读书会") == 1,
                    "only one upcoming card per series");
            }
            finally { win.Close(); }
        }

        private static void ConnectionWindowChecks()
        {
            var file = Path.Combine(Path.GetTempPath(), "mock-" + Guid.NewGuid().ToString("N") + ".bin");
            var win = new Desk(new Journal { Sound = false }, () => { }) { ConnectionPath = file };
            win.Show();
            try
            {
                Click(win, "AI 计划");
                NamedField(win, "计划要求").Text = "准备读书会";
                Click(win, "AI 接口设置");
                Click(win, "OpenAI / 中转站");
                NamedField(win, "Base URL").Text = "https://relay.example.org/tenant/v1";
                NamedField(win, "模型 ID").Text = "planner-demo";
                Shot(win, "relay");
                var secret = Elements(win).OfType<PasswordBox>().Single();
                secret.Password = "fake-secret-one";
                NamedField(win, "Base URL").Text = "https://relay.example.net/v1";
                Must(secret.Password == "", "editing destination clears the credential field");
                secret.Password = "fake-secret-two";
                Click(win, "DeepSeek");
                Shot(win, "deepseek");
                Must(NamedField(win, "Base URL").IsReadOnly && Elements(win).OfType<PasswordBox>().Single().Password == "",
                    "DeepSeek has an independent credential");
                Click(win, "OpenAI / 中转站");
                Click(win, "保存并使用");
                Must(AiConnections.Load(file).Relay.Secret == "fake-secret-two" && NamedField(win, "计划要求").Text == "准备读书会",
                    "save relay encrypted while preserving planner input");
                Click(win, "返回");
                Must(HasAction(win, "收起 AI 对话"), "default chat open after API configuration");
                Click(win, "提醒设置");
                Must(HasAction(win, "AI 接口设置"), "direct settings shortcut");
            }
            finally
            {
                win.Close();
                if (File.Exists(file))
                    File.Delete(file);
            }
        }
    }
}
