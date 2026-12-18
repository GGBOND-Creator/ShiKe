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
            var days = new Grid { MinWidth = 880 };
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
            ContentArea(container.Space(16, 0, 16, 0));
        }

        private Border DayColumn(DateTime day, List<Plan> items)
        {
            bool today = day == DateTime.Today;
            var dates = Split(LabelText("周" + Weekdays[Availability.DayIndex(day)], 13, today ? Accent : Dim, true),
                LabelText(day.ToString("MM.dd"), 14, today ? Accent : Ink, true)).Space(9, 11, 9, 8);
            var body = new DockPanel();
            DockPanel.SetDock(dates, Dock.Top);
            body.Children.Add(dates);

            var stack = Stack();
            foreach (var item in items)
                stack.Children.Add(WeekItem(item));
            var add = ButtonFor("添加 " + day.ToString("MM-dd"), Glyph("\uE710", 14, Dim), () =>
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

            var box = Card(body, today ? "#E5F4EF" : "#F0F4F6", 12);
            box.BorderBrush = BrushOf(today ? "#84CAB7" : "#E8EEF0");
            box.BorderThickness = new Thickness(1);
            return box.Space(3, 0, 3);
        }

        private Button WeekItem(Plan item)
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
            var content = Stack(clock, name.Space(0, 5), PlaceLine(item), category.Space(0, 8)).Space(8, 9, 6, 10);
            var button = ButtonFor("编辑 " + item.Title, content, () => Edit(item, backToCalendar: true), "White", -1, 0);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return button.Tool(ItemDescription(item) + "\n" + item.Source).Space(0, 0, 0, 6);
        }
    }
}
