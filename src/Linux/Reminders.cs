using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Shike;

internal sealed partial class PlannerWindow
{
    private void CheckReminders(DateTime now)
    {
        foreach (var pair in alarms.ToArray())
            if (!book.Items.Any(p => p.Id == pair.Key && !p.Done && p.Planned && !p.Silent))
                pair.Value.Close();

        bool changed = false;
        foreach (var item in book.Items)
        {
            int alert = TimerRules.Alert(item, now);
            if (alert == TimerRules.None) continue;
            if (alarms.TryGetValue(item.Id, out var previous)) previous.Close();
            item.Snooze = null;
            item.Fired = now >= item.At ? TimerRules.Due : TimerRules.Advance;
            ShowAlarm(item, now);
            changed = true;
        }
        if (!changed) return;
        Save();
        if (!book.Sound) return;
        try
        {
            using var ding = Process.Start(new ProcessStartInfo("/usr/bin/canberra-gtk-play", "-i message-new-instant")
                { UseShellExecute = false });
        }
        catch (System.ComponentModel.Win32Exception) { /* 没有桌面音效组件，弹窗仍可用。 */ }
    }

    private void ShowAlarm(Plan item, DateTime now)
    {
        var popup = new Window
        {
            Title = "拾刻提醒", Width = 364, SizeToContent = SizeToContent.Height, MaxHeight = 460,
            CanResize = false, Topmost = true, Background = Paper, FontFamily = Typeface,
            RequestedThemeVariant = RequestedThemeVariant, WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        void SaveAction(bool done)
        {
            if (!book.Items.Contains(item) || item.Done) { popup.Close(); return; }
            if (!Change(done ? "完成事项" : "稍后提醒", () =>
            {
                if (done) item.MarkDone(true, clock());
                else TimerRules.Hold(item, clock());
            })) return;
            popup.Close();
            RefreshPage();
        }
        string state = item.At > now ? "即将开始" : "到时间了";
        var body = Stack(12, Text($"{state}    {item.At:M 月 d 日 HH:mm}", 14, Accent, true),
            Text(item.Title, 20, Ink, true, true),
            string.IsNullOrWhiteSpace(item.Location) ? null : Text(item.Location, 14, Muted, wrap: true),
            Equal(KeyButton("稍后提醒", () => SaveAction(false)), KeyButton("完成", () => SaveAction(true), true)));
        body.Margin = new Thickness(18);
        popup.Content = Scroll(body);
        alarms.Add(item.Id, popup);
        popup.Closed += (_, _) => alarms.Remove(item.Id);
        popup.Show();
    }
}
