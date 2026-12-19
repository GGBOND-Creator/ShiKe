using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private void CalendarOverview(DateTime start, List<Plan> entries)
        {
            bool yearly = calendarSpan == SpanKind.Year;
            var indexed = entries.ToLookup(p => p.At.Value.Date);
            int columns = yearly ? (Width >= 980 ? 4 : 3) : 7;
            int rows = yearly ? 12 / columns : (Availability.DayIndex(start) + DateTime.DaysInMonth(start.Year, start.Month) + 6) / 7;
            var cells = new UniformGrid
            {
                Columns = columns,
                Rows = rows,
                MinWidth = 0,
                MinHeight = rows * (yearly ? 165 : 24)
            };
            if (yearly)
            {
                for (int i = 0; i < 12; i++)
                {
                    DateTime month = start.AddMonths(i);
                    cells.Children.Add(MonthButton(month, indexed));
                }
            }
            else
            {
                var gridStart = Period.Start(start, SpanKind.Week);
                for (int i = 0; i < rows * 7; i++)
                {
                    DateTime day = gridStart.AddDays(i);
                    if (day.Month != start.Month)
                        cells.Children.Add(LabelText(day.Day.ToString(), 12, "#879CA5").Middle());
                    else
                        cells.Children.Add(DateButton(day, indexed[day].ToList()));
                }
            }
            var content = new DockPanel();
            if (!yearly)
            {
                var header = Equal(Weekdays.Select(w => LabelText("周" + w, 12, Dim, true).Middle()).ToArray());
                DockPanel.SetDock(header, Dock.Top);
                content.Children.Add(header.Space(0, 0, 0, 5));
            }
            content.Children.Add(cells);
            var scroll = new ScrollViewer
            {
                Content = content,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            if (yearly)
            {
                // 拖动时只调整行列，不重建月份按钮和对话框。
                scroll.SizeChanged += (s, e) =>
                {
                    int across = e.NewSize.Width >= 918 ? 4 : e.NewSize.Width >= 682 ? 3 : e.NewSize.Width >= 444 ? 2 : 1;
                    cells.Columns = across;
                    cells.Rows = 12 / across;
                    cells.MinWidth = 208 * across;
                    cells.MinHeight = cells.Rows * 165;
                };
            }
            ContentArea(scroll.Space(16, 0, 16));
        }

        private Button DateButton(DateTime day, List<Plan> items)
        {
            bool today = day == DateTime.Today;
            string accent = today ? "White" : Accent;
            var dateLabel = LabelText(today ? day.Day + "   今天" : day.Day.ToString(), 14, today ? "White" : Ink, true);
            var count = LabelText(items.Count == 0 ? "" : $"{items.Count} 项", 11, accent, true);
            var lines = Stack(Split(dateLabel, count));
            var item = items.FirstOrDefault(i => !i.Done) ?? items.FirstOrDefault();
            lines.Children.Add(LabelText(item == null ? "" : $"{item.At:HH:mm}  {item.Title}", 12,
                today ? "White" : item?.Done == true ? Dim : Accent).Space(0, 5));
            var dayButton = ButtonFor("查看 " + day.ToString("yyyy-MM-dd"), lines, () => Navigate(day, SpanKind.Week),
                today ? Accent : items.Count > 0 ? Pale : Inset, -1, 10, relief: today);
            var compact = Stack(LabelText(day.Day.ToString(), 13, today ? "White" : Ink, true).Middle(),
                items.Count == 0 ? null : LabelText($"{items.Count} 项", 10, accent, true).Middle());
            dayButton.SizeChanged += (s, e) =>
            {
                bool small = e.NewSize.Width < 77 || e.NewSize.Height < 50;
                dayButton.Content = small ? compact : lines;
                if (compact.Children.Count > 1)
                    compact.Children[1].Visibility = e.NewSize.Height < 34 ? Visibility.Collapsed : Visibility.Visible;
                dayButton.Padding = new Thickness(small ? 1 : 7, 0, small ? 1 : 7, 0);
            };
            dayButton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            string tip = items.Count == 0 ? "查看这一周" : string.Join("\n", items.Take(12).Select(x =>
                $"{x.At:HH:mm}  {x.Title}" + (string.IsNullOrWhiteSpace(x.Location) ? "" : " · " + x.Location)));
            if (items.Count > 12)
                tip += $"\n另有 {items.Count - 12} 项";
            return dayButton.Tool(tip).Space(2, 2, 2, 2);
        }

        private Button MonthButton(DateTime month, ILookup<DateTime, Plan> entries)
        {
            var dates = new UniformGrid { Rows = 7, Columns = 7, Height = 119, FirstColumn = 0 };
            foreach (var weekday in Weekdays)
                dates.Children.Add(LabelText(weekday, 10.5, Dim).Middle());
            for (int i = 0; i < Availability.DayIndex(month); i++)
                dates.Children.Add(new Border());
            int total = 0;
            for (var day = month; day.Month == month.Month; day = day.AddDays(1))
            {
                int count = entries[day].Count();
                total += count;
                bool today = day == DateTime.Today;
                string ink = today ? "White" : count > 0 ? Accent : Dim;
                var text = LabelText(day.Day.ToString(), 11, ink, today || count > 0).Middle();
                var tile = Card(text, today ? Accent : count > 0 ? TrackColor : "Transparent", 6);
                dates.Children.Add(tile.Space(2, 0, 2, 1));
            }
            bool current = month == Period.Start(DateTime.Today, SpanKind.Month);
            var title = Row(LabelText(month.ToString("yyyy 年 M 月"), 14, current ? Accent : Ink, true),
                current ? Card(LabelText("本月", 10.5, "White", true), Accent, 5, 3).Space(6) : null);
            var summary = LabelText(total == 0 ? "" : total + " 项", 12, Accent, true);
            var card = Stack(Split(title, summary), dates.Space(0, 4));
            var button = ButtonFor("打开 " + month.ToString("yyyy-MM"), card, () => Navigate(month, SpanKind.Month),
                current ? Pale : Raised, -1, 13);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return button.Space(4, 3, 4, 3);
        }
    }
}
