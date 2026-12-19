using System;
namespace Shike
{
    static partial class Check
    {
        // 用虚构数据录制文档截图，不碰用户日程库。
        static void SampleWeek(Desk window)
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SHIKE_PREVIEWS")))
                return;
            var monday = DateTime.Today.AddDays(-Availability.DayIndex(DateTime.Today));
            window.Data.Items.Clear();
            void Add(int index, int hour, int minute, string title, string category, int minutes, bool flexible = false)
            {
                var start = monday.AddDays(index).AddHours(hour).AddMinutes(minute);
                window.Data.Items.Add(new Plan
                {
                    Title = title,
                    Category = category,
                    Minutes = minutes,
                    Planned = true,
                    At = start,
                    Flexible = flexible,
                    Done = start.Date < DateTime.Today
                });
            }
            Add(0, 9, 0, "阅读两篇论文", "科研", 60, true);
            Add(0, 14, 0, "整理读书笔记", "学习", 40, true);
            Add(1, 10, 0, "核对实验结果", "科研", 50, true);
            Add(1, 16, 0, "小组讨论", "科研", 45);
            Add(1, 19, 0, "看展览", "生活", 60);
            Add(2, 9, 30, "统计学习课程", "学习", 60);
            Add(2, 19, 0, "游泳", "健身", 45);
            Add(3, 9, 0, "绘制对比图", "科研", 50, true);
            Add(3, 14, 0, "准备周会材料", "科研", 60, true);
            Add(3, 18, 30, "取快递", "生活", 15);
            Add(4, 10, 0, "汇报彩排", "科研", 40, true);
            Add(4, 15, 0, "课题组周会", "科研", 60);
            Add(4, 19, 30, "慢跑", "健身", 30);
            Add(5, 10, 0, "图书馆还书", "生活", 20);
            Add(5, 15, 30, "羽毛球", "健身", 60);
            Add(6, 19, 0, "回顾这一周", "生活", 30);
            window.Data.Items.Add(new Plan { Title = "预约会议室", Source = "手动导入" });
            window.Width = 1070;
            window.Height = 650;
            window.Home();
            Click(window, "日历");
            Shot(window, "example-week");
        }
    }
}
