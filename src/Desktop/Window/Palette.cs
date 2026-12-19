using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Shike
{
    internal static partial class StyleKit
    {
        // 控件通过用途取色，深色下的强调文字和实色按钮使用不同亮度。
        public const string Ink = nameof(Ink), Dim = nameof(Dim), Soft = nameof(Soft);
        public const string Accent = nameof(Accent), Pale = nameof(Pale), TrackColor = nameof(TrackColor);
        public const string Paper = nameof(Paper), Raised = nameof(Raised), Inset = nameof(Inset);
        public const string Outline = nameof(Outline), Sun = nameof(Sun), Sand = nameof(Sand);
        public const string Solid = nameof(Solid);
        public const string Shell = nameof(Shell), Rim = nameof(Rim), Recess = nameof(Recess);
        public const string KeyFace = nameof(KeyFace), KeyEdge = nameof(KeyEdge), KeyLight = nameof(KeyLight);
        public const string ButtonFace = nameof(ButtonFace), ButtonEdge = nameof(ButtonEdge);
        public const string DialPanel = nameof(DialPanel), DialLight = nameof(DialLight), DialText = nameof(DialText);
        public const string DialBase = nameof(DialBase), DialHand = nameof(DialHand);

        public static readonly string[] ThemeNames = { "松绿", "靛蓝", "鸢紫" };
        private static readonly string[] Solids = { "#047864", "#3259BF", "#7544AD" };
        private static readonly string[] Bright = { "#68E2C0", "#A9C4FF", "#DAB7FF" };
        private static readonly string[] Highlights = { "#88FFCF", "#B7DAFF", "#F0CEFF" };
        private static readonly string[] LightTints = { "#E5F5EF", "#EAF0FF", "#F3EBFF" };
        private static readonly string[] DarkTints = { "#193D3B", "#243553", "#392E50" };
        private static readonly string[] LightTracks = { "#B7DECF", "#C5D5FA", "#DECBF5" };
        private static readonly string[] DarkTracks = { "#28534D", "#324975", "#503E6D" };
        private static readonly Dictionary<string, Brush> colors = new Dictionary<string, Brush>();

        public static int ValidTheme(int index) => index >= 0 && index < ThemeNames.Length ? index : 0;
        public static Brush Swatch(int i) => BrushOf(Solids[i]);

        public static void SetPalette(bool dark, int index)
        {
            colors.Clear();
            int i = ValidTheme(index);
            colors[Ink] = BrushOf(dark ? "#F3F8FF" : "#112936");
            colors[Dim] = BrushOf(dark ? "#B2C7D8" : "#4B6373");
            colors[Soft] = BrushOf(dark ? "#374C5E" : "#D4E0E8");
            colors[Outline] = BrushOf(dark ? "#61798C" : "#A7BCCA");
            colors[Paper] = BrushOf(dark ? "#13202C" : "#F1F5F8");
            colors[Raised] = BrushOf(dark ? "#273B4B" : "White");
            colors[Inset] = BrushOf(dark ? "#182736" : "#E6EDF3");
            colors[Sun] = BrushOf(dark ? "#FFC181" : "#99500F");
            colors[Sand] = BrushOf(dark ? "#473523" : "#FFF2DF");
            colors[Accent] = BrushOf(dark ? Bright[i] : Solids[i]);
            colors[Solid] = Swatch(i);
            colors[Pale] = BrushOf(dark ? DarkTints[i] : LightTints[i]);
            colors[TrackColor] = BrushOf(dark ? DarkTracks[i] : LightTracks[i]);
            // 光从左上方照入。凹槽反转亮暗顺序，投影与文字分开绘制。
            colors[Shell] = Gradient(dark ? "#203140" : "#FDFEFF", Paper);
            colors[Rim] = Gradient(dark ? "#587084" : "#FFFFFF", dark ? "#30475D" : "#BDCCD9");
            colors[Recess] = Gradient(dark ? "#0D1926" : "#DCE5ED", Inset);
            colors[KeyFace] = Gradient(dark ? "#354D60" : "#FFFFFF", dark ? "#283D4F" : "#EAF0F5");
            colors[KeyEdge] = BrushOf(dark ? "#08111C" : "#B7C8D5");
            colors[KeyLight] = Gradient(dark ? "#39FFFFFF" : "#BCFFFFFF", "#12071429");
            colors[ButtonFace] = Gradient(Tint(Solid, .055), Tint(Solid, -.12));
            colors[ButtonEdge] = Tint(Solid, -.36);
            colors[DialPanel] = Gradient(Tint(Solid, dark ? -.14 : -.06), Tint(Solid, dark ? -.64 : -.47), true);
            colors[DialBase] = Tint(Solid, -.62);
            colors[DialText] = Tint(Solid, .84);
            colors[DialLight] = BrushOf(Highlights[i]);
            colors[DialHand] = BrushOf("#FFCF79");
        }

        private static SolidColorBrush Tint(string code, double fraction)
        {
            Color c = ((SolidColorBrush)BrushOf(code)).Color;
            byte Mix(byte b) => (byte)Math.Round(b + Math.Abs(fraction) * ((fraction > 0 ? 255 : 0) - b));
            var tint = new SolidColorBrush(Color.FromRgb(Mix(c.R), Mix(c.G), Mix(c.B)));
            tint.Freeze();
            return tint;
        }

        private static LinearGradientBrush Gradient(string top, string bottom) =>
            Gradient(BrushOf(top), BrushOf(bottom));

        private static LinearGradientBrush Gradient(Brush top, Brush bottom, bool diagonal = false)
        {
            var result = new LinearGradientBrush(((SolidColorBrush)top).Color, ((SolidColorBrush)bottom).Color,
                new Point(), new Point(diagonal ? 1 : 0, 1));
            result.Freeze();
            return result;
        }

        public static Brush BrushOf(string code)
        {
            if (colors.TryGetValue(code, out var known))
                return known;
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(code);
            brush.Freeze();
            colors[code] = brush;
            return brush;
        }

        private static Brush FillOf(string bg) =>
            BrushOf(bg == Accent ? Solid : bg == "White" ? Raised : bg);
    }
}
