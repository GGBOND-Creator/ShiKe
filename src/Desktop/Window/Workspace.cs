using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        // 外框只负责定位和整体缩放。分隔条只改变内部行高，顶部保留可滚动的日程区。
        private const double DefaultChatHeight = 162;
        private const double MinChatHeight = 146;
        private const double MinAgendaHeight = 268;
        private const double HandleHeight = 14;
        private readonly Grid workspace = new Grid();
        private Action<Size> paneResized;
        private void OnPaneSize(Action<Size> arrange)
        {
            paneResized += arrange;
            arrange(frame.RenderSize);
        }
        private readonly Border conversation = new Border();
        private readonly RowDefinition scheduleRow = new RowDefinition();
        private readonly RowDefinition handleRow = new RowDefinition();
        private readonly RowDefinition chatRow = new RowDefinition();
        private readonly GridSplitter handle = new GridSplitter
        {
            ResizeDirection = GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Cursor = Cursors.SizeNS,
            KeyboardIncrement = 12,
            Focusable = true
        };

        private void BuildWorkspace()
        {
            surface.Child = workspace;
            frame.SizeChanged += (s, e) => paneResized?.Invoke(e.NewSize);
            workspace.RowDefinitions.Add(scheduleRow);
            workspace.RowDefinitions.Add(handleRow);
            workspace.RowDefinitions.Add(chatRow);
            AutomationProperties.SetName(frame, "日程显示区");
            AutomationProperties.SetName(handle, "调整日程与对话高度");
            AutomationProperties.SetName(conversation, "对话区");
            Grid.SetRow(handle, 1);
            Grid.SetRow(conversation, 2);
            workspace.Children.Add(frame);
            workspace.Children.Add(handle);
            workspace.Children.Add(conversation);
            handle.Tool("上下拖动调整日程和对话高度 · 双击恢复 · 可用 ↑ ↓ 键");
            handle.DragCompleted += (s, e) =>
            {
                if (!e.Canceled)
                    SaveSplit();
            };
            handle.KeyUp += (s, e) =>
            {
                if (e.Key == Key.Up || e.Key == Key.Down)
                    SaveSplit();
            };
            handle.MouseDoubleClick += (s, e) =>
            {
                e.Handled = true;
                Data.ChatHeight = 0;
                ApplySplit();
                Save();
            };
            workspace.SizeChanged += (s, e) =>
            {
                if (e.HeightChanged && handle.Visibility == Visibility.Visible)
                    ApplySplit();
            };
        }

        private void SaveSplit()
        {
            if (handle.Visibility != Visibility.Visible)
                return;
            Data.ChatHeight = chatRow.Height.Value;
            Save();
        }

        private void ApplySplit()
        {
            var available = workspace.ActualHeight > 0 ? workspace.ActualHeight : Height - 2 * (PaperMargin + 1);
            // 外框暂时变小时只限制本次显示，放大后仍恢复用户选择的高度。
            var maximum = Math.Max(MinChatHeight, available - HandleHeight - MinAgendaHeight);
            var preferred = Data.ChatHeight >= MinChatHeight ? Data.ChatHeight : DefaultChatHeight;
            chatRow.MaxHeight = maximum;
            chatRow.Height = new GridLength(Math.Min(preferred, maximum));
        }

        private void LayoutConversation()
        {
            updateComposer = null;
            ClosePhotoPreview();
            bool show = !tiny && (panel == "home" || panel == "calendar") && ShowAssistant;
            handle.Visibility = conversation.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            scheduleRow.MinHeight = show ? MinAgendaHeight : 0;
            handleRow.Height = new GridLength(show ? HandleHeight : 0);
            chatRow.MinHeight = show ? MinChatHeight : 0;
            if (show)
                ApplySplit();
            else
                chatRow.Height = new GridLength(0);
            conversation.Child = show ? ChatBox().Space(15, 0, 15, 8) : null;
        }

        private static bool IconToolbar(Size size) => size.Height < 412 && size.Width < 618;

        private Button HomeAction(string name, string icon, Action action, bool primary = false)
        {
            var tint = primary ? "White" : Ink;
            var label = LabelText(name, 13, tint, true).Space(6);
            var button = ButtonFor(name, Row(Glyph(icon, 15, tint), label), action, primary ? Accent : Inset, 36, 3).Tool(name);
            OnPaneSize(size =>
            {
                label.Visibility = IconToolbar(size) ? Visibility.Collapsed : Visibility.Visible;
                button.Height = size.Height < 412 ? 31 : 36;
            });
            return button;
        }

        private FrameworkElement HomeTools(Grid controls, Grid options)
        {
            var tools = new Grid();
            tools.ColumnDefinitions.Add(new ColumnDefinition());
            tools.ColumnDefinitions.Add(new ColumnDefinition());
            tools.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tools.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tools.Children.Add(controls);
            tools.Children.Add(options);
            OnPaneSize(size =>
            {
                bool inline = size.Width >= 618 || IconToolbar(size);
                Grid.SetColumnSpan(controls, inline ? 1 : 2);
                Grid.SetColumnSpan(options, inline ? 1 : 2);
                Grid.SetColumn(options, inline ? 1 : 0);
                Grid.SetRow(options, inline ? 0 : 1);
                options.Margin = inline ? new Thickness(7, 0, 0, 0) : new Thickness(0, 3, 0, 0);
            });
            return Stack(Line().Space(0, 0, 0, 7), tools).Space(15, 0, 15, ShowAssistant ? 1 : 8);
        }
    }
}
