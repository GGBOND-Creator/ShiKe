using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private readonly ScheduleHistory history = new ScheduleHistory();
        private Button undoButton;
        private string routineText = "";

        private Button UndoButton()
        {
            undoButton = ButtonFor("撤销", Row(Glyph(Symbol.Undo, 13, Accent).Space(0, 0, 5),
                LabelText("撤销", 12, Accent, true)), UndoSchedule, Pale, 28, 7);
            UpdateUndoButton();
            return undoButton;
        }

        private void UpdateUndoButton()
        {
            if (undoButton == null)
                return;
            undoButton.IsEnabled = history.Next != null;
            undoButton.Tool(history.Next == null ? "暂无可撤销的日程操作" : $"撤销{history.Next}   Ctrl + Z");
            ToolTipService.SetShowOnDisabled(undoButton, true);
        }

        private void OnScheduleChanged(IEnumerable<string> ids)
        {
            foreach (var id in ids)
                if (alarms.TryGetValue(id, out var stale))
                    stale.Close();
            UpdateUndoButton();
        }

        private void UndoShortcut(object sender, KeyEventArgs e)
        {
            if (!e.IsRepeat && !(e.OriginalSource is TextBoxBase) && TryUndoKey(e.Key, Keyboard.Modifiers, Keyboard.FocusedElement))
                e.Handled = true;
        }

        internal bool TryUndoKey(Key key, ModifierKeys modifiers, IInputElement focus)
        {
            if (modifiers != ModifierKeys.Control || key != Key.Z || history.Next == null)
                return false;
            if (panel != "home" && panel != "calendar" && panel != "routines")
                return false;
            if (focus is TextBoxBase || focus is PasswordBox || focus is ComboBox)
                return false;
            UndoSchedule();
            return true;
        }

        private void UndoSchedule()
        {
            var label = history.Next;
            if (!history.Undo(Data, Save))
                return;
            // 已预览的 AI 建议可能还引用撤销前的对象。保留用户正在写的内容。
            linkedItem = null;
            if (pendingChat != null)
            {
                pendingChat = null;
                chatPreview.Clear();
                chatAnswer = "日程已撤销，请重新生成建议。";
                if (chatText.Length == 0)
                    chatText = chatQuestion;
            }
            else if (label.StartsWith("AI", StringComparison.Ordinal) && HasChatReply)
                chatAnswer = "已撤销" + label;
            if (panel == "calendar")
                calendarFeedback = "已撤销" + label;
            else
                ShowFeedback("已撤销" + label);
            if (panel == "routines")
                Routines();
            else
                RefreshConversation();
        }
    }
}
