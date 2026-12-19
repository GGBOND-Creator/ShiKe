using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Shike
{
    static partial class Check
    {
        private static void DragDivider(Desk win, double move)
        {
            win.UpdateLayout();
            var bar = Elements(win).OfType<GridSplitter>().Single(b => b.IsVisible);
            bar.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
            bar.RaiseEvent(new DragDeltaEventArgs(0, move) { RoutedEvent = Thumb.DragDeltaEvent });
            win.UpdateLayout();
            bar.RaiseEvent(new DragCompletedEventArgs(0, move, false) { RoutedEvent = Thumb.DragCompletedEvent });
            win.UpdateLayout();
        }

        private static FrameworkElement NamedPane(Desk win, string name)
        {
            win.UpdateLayout();
            return Elements(win).OfType<FrameworkElement>().Single(e => AutomationProperties.GetName(e) == name);
        }

        private static void SplitWindowChecks()
        {
            var book = new Journal { Pin = false, Sound = false, ShowAssistant = true };
            book.WindowSizes["home"] = new SavedWindowSize { Width = 726, Height = 590 };
            book.WindowSizes["calendar"] = new SavedWindowSize { Width = 1110, Height = 802 };
            int saves = 0;
            var win = new Desk(book, () => saves++);
            win.Show();
            try
            {
                var outer = (win.Width, win.Height, win.Left, win.Top);
                Must(Math.Abs(win.Width - 726) < 2 && Math.Abs(win.Height - 590) < 2, "migrate home dimensions");
                void Unmoved(string caption) =>
                    Must(outer == (win.Width, win.Height, win.Left, win.Top), "same frame on " + caption);
                double Chat() => NamedPane(win, "对话区").ActualHeight;
                double Agenda() => NamedPane(win, "日程显示区").ActualHeight;
                double first = Chat(), middle = Agenda();
                var draft = NamedField(win, "日程对话");
                double input = draft.ActualHeight;
                draft.Text = "核对一下明天的安排";
                DragDivider(win, -62);
                double resized = Chat();
                Must(resized > first + 55 && Agenda() < middle - 55 && draft.ActualHeight > input + 55, "divider resizes both panes");
                Must(saves > 0 && Math.Abs(resized + Agenda() - first - middle) < 2, "split saved without resizing outside");
                foreach (string action in new[] { "今日执行", "日程", "待确认", "已完成", "日历", "月视图", "年视图", "周视图" })
                {
                    Click(win, action);
                    Unmoved(action);
                    Must(Math.Abs(Chat() - resized) < 2 && NamedField(win, "日程对话").Text == draft.Text, "shared divider and draft " + action);
                }
                Click(win, "收起 AI 对话");
                Must(Agenda() > middle + first && !HasAction(win, "发送"), "collapse gives full space to calendar");
                Click(win, "展开 AI 对话");
                Must(Math.Abs(Chat() - resized) < 2, "reopen split height");
                Click(win, "返回");
                foreach (string action in new[] { "添加", "返回", "AI 计划", "AI 接口设置", "返回", "返回", "提醒设置", "外观设置", "返回浮窗" })
                {
                    Click(win, action);
                    Unmoved(action);
                }
                Must(Math.Abs(Chat() - resized) < 2, "restore split after forms");
                var reopened = new Desk(book, () => { });
                reopened.Show();
                try
                {
                    Must(Math.Abs(NamedPane(reopened, "对话区").ActualHeight - resized) < 2, "reopen saved split");
                }
                finally { reopened.Close(); }
                DragDivider(win, -2000);
                Must(Agenda() >= 245, "schedule cannot disappear");
                DragDivider(win, 2000);
                Must(Chat() >= 115 && Chat() < first, "chat remains usable at minimum");
                Unmoved("split limits");
            }
            finally { win.Close(); }
        }
    }
}
