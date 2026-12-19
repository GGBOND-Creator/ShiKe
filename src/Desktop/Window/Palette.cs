using System;
using System.Collections.Generic;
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
        private const string Solid = nameof(Solid);

        public static readonly string[] ThemeNames = { "松绿", "靛蓝", "鸢紫" };
        private static readonly string[] Solids = { "#047864", "#3259BF", "#7544AD" };
        private static readonly string[] Bright = { "#68E2C0", "#A9C4FF", "#DAB7FF" };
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
            colors[Ink] = BrushOf(dark ? "#F1F6FB" : "#152D38");
            colors[Dim] = BrushOf(dark ? "#ABC0CE" : "#516976");
            colors[Soft] = BrushOf(dark ? "#334651" : "#DFE9ED");
            colors[Outline] = BrushOf(dark ? "#586E7E" : "#ACC5CF");
            colors[Paper] = BrushOf(dark ? "#141F29" : "#FBFCFE");
            colors[Raised] = BrushOf(dark ? "#243440" : "White");
            colors[Inset] = BrushOf(dark ? "#1E2D39" : "#EDF2F6");
            colors[Sun] = BrushOf(dark ? "#FFC181" : "#99500F");
            colors[Sand] = BrushOf(dark ? "#473523" : "#FFF2DF");
            colors[Accent] = BrushOf(dark ? Bright[i] : Solids[i]);
            colors[Solid] = Swatch(i);
            colors[Pale] = BrushOf(dark ? DarkTints[i] : LightTints[i]);
            colors[TrackColor] = BrushOf(dark ? DarkTracks[i] : LightTracks[i]);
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
