using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private void WeekColumns(DateTime monday, List<Plan> week)
        {
            var days = new Grid();
            for (int i = 0; i < 7; i++)
            {
                var day = monday.AddDays(i);
                days.ColumnDefinitions.Add(new ColumnDefinition());
                var column = DayColumn(day, week.Where(x => x.At.Value.Date == day).ToList());
                Grid.SetColumn(column, i);
                days.Children.Add(column);
            }
            var container = new ScrollViewer
            {
                Content = days,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var lastStep = DateTime.MinValue;
            container.SizeChanged += (s, e) =>
            {
                if (!e.WidthChanged)
                    return;
                // 窄窗按整列显示，横向滚动可以看到一周所有日期。
                var width = e.NewSize.Width;
                int columns = width >= 644 ? 7 : Math.Max(2, (int)(width / 106));
                days.Width = Math.Floor(width * 7 / columns);
                if (columns < 7)
                {
                    int focus = (calendarDate.Date - monday).Days;
                    double offset = Math.Max(0, focus - (columns - 1) / 2) * width / columns;
                    container.ScrollToHorizontalOffset(offset);
                }
            };
            container.PreviewDragOver += (s, e) =>
            {
                if (draggedPlan == null || (DateTime.UtcNow - lastStep).TotalMilliseconds < 70)
                    return;
                var x = e.GetPosition(container).X;
                int dx = x < 24 ? -22 : x > container.ViewportWidth - 24 ? 22 : 0;
                if (dx == 0)
                    return;
                container.ScrollToHorizontalOffset(container.HorizontalOffset + dx);
                lastStep = DateTime.UtcNow;
            };
            ContentArea(container.Space(16, 0, 16, 0));
        }

        private Border DayColumn(DateTime day, List<Plan> items)
        {
            bool today = day == DateTime.Today;
            var dates = Split(LabelText("周" + Weekdays[Availability.DayIndex(day)], 12, today ? Accent : Dim, true),
                LabelText(day.ToString("MM.dd"), 12, today ? Accent : Ink, true)).Space(7, 10, 7, 8);
            var body = new DockPanel();
            DockPanel.SetDock(dates, Dock.Top);
            body.Children.Add(dates);

            var stack = Stack();
            // 最低窗口配合对话区时，优先完整显示第一条日程的时刻和标题。
            Action<bool> compactCards = null;
            foreach (var item in items)
                stack.Children.Add(WeekItem(item, ref compactCards));
            bool? compact = null;
            body.SizeChanged += (s, e) =>
            {
                bool tight = e.NewSize.Height < 128;
                if (compact == tight)
                    return;
                compact = tight;
                dates.Margin = tight ? new Thickness(6, 4, 6, 4) : new Thickness(7, 10, 7, 8);
                compactCards?.Invoke(tight);
            };
            var add = ButtonFor("添加 " + day.ToString("MM-dd"), Glyph(Symbol.Add, 14, Dim), () =>
            {
                var date = day < DateTime.Today ? DateTime.Today : day;
                DateTime at = date.AddHours(9);
                if (at <= DateTime.Now)
                    at = DateTime.Now.AddMinutes(30);
                Edit(new Plan { At = at }, backToCalendar: true);
            }, "Transparent", 32).Tool("添加事项");
            if (day >= DateTime.Today)
                stack.Children.Add(add);
            body.Children.Add(Scroll(stack.Space(6, 0, 6, 5)));

            var box = Card(body, today ? Pale : Recess, 12);
            box.BorderBrush = BrushOf(today ? TrackColor : Soft);
            box.BorderThickness = new Thickness(1);
            AllowDayDrop(box, day);
            return box.Space(3, 0, 3);
        }

        private Button WeekItem(Plan item, ref Action<bool> compactCards)
        {
            var at = item.At.Value;
            var clock = LabelText(at.ToString("HH:mm") + " – " + at.AddMinutes(item.Minutes).ToString("HH:mm"), 11,
                item.Done ? Dim : Accent, true);
            var name = DescriptionText(item.Title, 13, item.Done ? Dim : Ink);
            name.FontWeight = FontWeights.SemiBold;
            name.MaxHeight = 66;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            if (item.Done)
                name.TextDecorations = TextDecorations.Strikethrough;
            string state = item.Done ? "已完成" : item.Pattern != Repeat.Once ? ScheduleSeries.Label(item.Pattern)
                : item.Flexible ? "弹性" : "固定";
            var category = LabelText(item.Category + " · " + state, 11, item.Done ? Accent : Dim);
            var details = Stack(PlaceLine(item), category.Space(0, 8));
            var content = Stack(clock, name, details);
            compactCards += compact =>
            {
                details.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                content.Margin = compact ? new Thickness(6, 3, 4, 3) : new Thickness(8, 9, 6, 10);
                name.Margin = new Thickness(0, compact ? 1 : 5, 0, 0);
                name.MaxHeight = compact ? 22 : 66;
            };
            var button = ButtonFor("编辑 " + item.Title, content, () => Edit(item, backToCalendar: true), "White", -1, 0);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var fullTime = clock.Text;
            button.SizeChanged += (s, e) =>
            {
                clock.Text = e.NewSize.Width < 103 ? at.ToString("HH:mm") : fullTime;
                category.Text = e.NewSize.Width < 92 ? state : item.Category + " · " + state;
            };
            if (!item.Done)
                EnablePlanDrag(button, item);
            return button.Tool(fullTime + "\n" + ItemDescription(item) + "\n" + item.Source +
                (item.Done ? "" : "\n拖到另一天只调整本次，原时刻不变")).Space(0, 0, 0, 6);
        }

        private const string PlanFormat = "Shike.Private.WeekMove";
        private Plan draggedPlan;

        private void EnablePlanDrag(Button button, Plan item)
        {
            Point? down = null;
            button.PreviewMouseLeftButtonDown += (s, e) => down = e.GetPosition(this);
            button.PreviewMouseLeftButtonUp += (s, e) => down = null;
            button.PreviewMouseMove += (s, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || !button.IsMouseCaptured || !down.HasValue)
                    return;
                var offset = e.GetPosition(this) - down.Value;
                if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance)
                    return;
                down = null;
                e.Handled = true;
                button.ReleaseMouseCapture();
                draggedPlan = item;
                try
                {
                    // 拖放数据只带空标记，标题、地点、备注均留在窗口内。
                    DragDrop.DoDragDrop(button, new DataObject(PlanFormat, "move"), DragDropEffects.Move);
                }
                finally { draggedPlan = null; }
            };
        }

        private void AllowDayDrop(Border box, DateTime day)
        {
            var original = box.BorderBrush;
            var background = box.Background;
            void ResetHint()
            {
                box.BorderBrush = original;
                box.Background = background;
            }
            box.AllowDrop = true;
            box.PreviewDragOver += (s, e) =>
            {
                if (draggedPlan == null || !e.Data.GetDataPresent(PlanFormat, false))
                    return;
                var at = draggedPlan.At.Value;
                bool allowed = day != at.Date && day + at.TimeOfDay > DateTime.Now;
                box.BorderBrush = allowed ? BrushOf(Accent) : original;
                box.Background = allowed ? BrushOf(TrackColor) : background;
                e.Effects = allowed ? DragDropEffects.Move : DragDropEffects.None;
                e.Handled = true;
            };
            box.PreviewDragLeave += (s, e) => ResetHint();
            box.PreviewDrop += (s, e) =>
            {
                ResetHint();
                if (draggedPlan == null || !e.Data.GetDataPresent(PlanFormat, false))
                    return;
                e.Handled = true;
                e.Effects = MoveWeekItem(draggedPlan, day) ? DragDropEffects.Move : DragDropEffects.None;
            };
        }

        internal bool MoveWeekItem(Plan item, DateTime day)
        {
            if (panel != "calendar" || calendarSpan != SpanKind.Week || !item.At.HasValue || day.Date == item.At.Value.Date)
                return false;
            bool moved = MoveOnce(item, day.Date + item.At.Value.TimeOfDay, DateTime.Now, out calendarFeedback);
            if (moved)
                calendarDate = day.Date;
            ShowCalendar();
            return moved;
        }
    }
}
