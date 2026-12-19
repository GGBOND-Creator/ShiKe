using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static Shike.StyleKit;

namespace Shike
{
    sealed partial class Desk
    {
        private void ApplyAppearance()
        {
            SetPalette(Data.DarkMode, Data.ThemeIndex);
            if (Resources.MergedDictionaries.Count == 0)
                Resources.MergedDictionaries.Add(ControlStyles);
            foreach (string key in new[] { Ink, Dim, Paper, Raised, Soft, Outline, Pale, Accent, Inset, KeyLight, Recess, KeyFace })
                Resources[key] = BrushOf(key);
            surface.Background = BrushOf(Shell);
            surface.BorderBrush = BrushOf(Rim);
            Opacity = Data.OpacityPercent >= 75 && Data.OpacityPercent <= 100 ? Data.OpacityPercent / 100.0 : 1;
            SetTextQuality(surface, Opacity == 1);
        }

        private void Appearance()
        {
            Reset("appearance");
            Bar("外观设置", Settings);
            void Choose(bool dark, int color, int opacity)
            {
                Data.DarkMode = dark;
                Data.ThemeIndex = color;
                Data.OpacityPercent = opacity;
                ApplyAppearance();
                Save();
                Appearance();
            }
            Button Mode(string name, Symbol icon, bool dark)
            {
                bool active = Data.DarkMode == dark;
                string color = active ? "White" : Ink;
                return ButtonFor(name, Row(Glyph(icon, 16, color).Space(0, 0, 8), LabelText(name, 13, color, true)),
                    () => Choose(dark, Data.ThemeIndex, Data.OpacityPercent), active ? Accent : Inset, 40);
            }
            var modes = Equal(Mode("浅色", Symbol.Sun, false).Space(0, 0, 4), Mode("深色", Symbol.Moon, true).Space(4));
            Button SwatchButton(int i)
            {
                bool active = ValidTheme(Data.ThemeIndex) == i;
                var disk = Card(active ? Glyph(Symbol.Check, 12, "White").Middle() : null, "Transparent", 12);
                disk.Background = Swatch(i);
                disk.Width = disk.Height = 22;
                var title = ThemeNames[i];
                var body = Row(disk.Space(0, 0, 7), LabelText(title, 13, active ? Accent : Ink, active));
                return ButtonFor(title, body, () => Choose(Data.DarkMode, i, Data.OpacityPercent),
                    active ? Pale : Inset, 42, 2);
            }
            var colors = Equal(SwatchButton(0).Space(0, 0, 4), SwatchButton(1).Space(3, 0, 3), SwatchButton(2).Space(4));
            var value = LabelText(Data.OpacityPercent + "%", 14, Accent, true);
            var slider = new Slider
            {
                Minimum = 75,
                Maximum = 100,
                TickFrequency = 5,
                IsSnapToTickEnabled = true,
                SmallChange = 5,
                LargeChange = 5,
                Value = Opacity * 100,
                IsMoveToPointEnabled = true,
                Foreground = BrushOf(Accent)
            };
            AutomationProperties.SetName(slider, "窗口不透明度");
            slider.ValueChanged += (s, e) =>
            {
                Data.OpacityPercent = (int)Math.Round(e.NewValue);
                Opacity = Data.OpacityPercent / 100.0;
                SetTextQuality(surface, Opacity == 1);
                value.Text = Data.OpacityPercent + "%";
                Save();
            };
            var preview = Stack(LabelText("19:00 – 19:30", 13, DialText, true),
                LabelText("组会", 18, "White", true).Space(0, 3),
                Row(Glyph(Symbol.Location, 14, DialText), LabelText("科研楼 302", 12, DialText).Space(4)).Space(0, 3));
            preview.VerticalAlignment = VerticalAlignment.Center;
            var sample = Lift(Card(Split(preview, new ScheduleDial(DateTime.Today.AddHours(19), 76)),
                DialPanel, 14, 13), true);
            var body = Stack(LabelText("明暗模式", 13, Dim, true), modes.Space(0, 8),
                LabelText("主题色", 13, Dim, true).Space(0, 16), colors.Space(0, 8),
                Split(LabelText("窗口不透明度", 13, Dim, true), value).Space(0, 18),
                slider.Space(0, 9), LabelText("外观预览", 13, Dim, true).Space(0, 16), sample.Space(0, 8, 0, 12));
            var reset = ActionButton("恢复默认", Symbol.None, () => Choose(false, 0, 100));
            var finish = ActionButton("返回浮窗", Symbol.None, Home, true);
            DockIn(Equal(reset.Space(0, 0, 5), finish.Space(5)).Space(18, 10, 18, 17), Dock.Bottom);
            ContentArea(Scroll(body.Space(18, 5, 18, 0)));
        }
    }
}
