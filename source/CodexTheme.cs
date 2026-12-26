using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

// A resolved theme is immutable. Only the UI thread swaps Current, between paints.
internal sealed class CodexTheme {
    internal static CodexTheme Current = new CodexTheme(new ThemeValues(), true, false);
    internal readonly Color Background, Surface, Outline, Hover, Selected, Accent, AccentText,
                            AccentInk, AccentHover, Ink, Secondary, Warning, Error, Muted;
    internal readonly bool Dark, HighContrast;
    internal readonly string Family;
    internal readonly int Size;
    internal readonly bool Hand;

    static Color RGB(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
    static Color Parse(string value, int fallback) {
        int n;
        return RGB(value != null && value.Length == 7 && value[0] == '#' &&
                   Int32.TryParse(value.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n)
                   ? n : fallback);
    }
    static int Channel(int a, int b, double amount) { return (int)Math.Round(a + (b - a) * amount); }
    internal static Color Mix(Color a, Color b, double amount) {
        return Color.FromArgb(Channel(a.R, b.R, amount), Channel(a.G, b.G, amount), Channel(a.B, b.B, amount));
    }
    static double Linear(int c) {
        double n = c / 255.0;
        return n <= .04045 ? n / 12.92 : Math.Pow((n + .055) / 1.055, 2.4);
    }
    static double Luminance(Color c) {
        return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
    }
    internal static double Ratio(Color a, Color b) {
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
    static Color Strongest(Color bg) {
        return Ratio(Color.Black, bg) > Ratio(Color.White, bg) ? Color.Black : Color.White;
    }
    internal static Color Legible(Color desired, Color bg, double minimum) {
        if (Ratio(desired, bg) >= minimum) return desired;
        Color end = Strongest(bg);
        for (int i = 1; i < 20; i++) {
            var c = Mix(desired, end, .05 * i);
            if (Ratio(c, bg) >= minimum) return c;
        }
        return end;
    }

    static string FontName(string face, string configured) {
        foreach (string value in new[] { face, configured }) {
            if (String.IsNullOrWhiteSpace(value)) continue;
            foreach (string entry in value.Split(',')) {
                string name = entry.Trim().Trim('"', '\'').Trim();
                if (name.Length == 0 || name.Length > 90 || name.IndexOfAny(new[] {'\\','/',':','\0'}) >= 0) continue;
                if (name == "system-ui" || name == "system" || name == "default") return "Segoe UI";
                try {
                    using (var f = new FontFamily(name))
                        if (f.IsStyleAvailable(FontStyle.Regular)) return f.Name;
                } catch (ArgumentException) {}
            }
        }
        return "Segoe UI";
    }

    internal CodexTheme(ThemeValues values, bool windowsDark, bool windowsHighContrast) {
        string mode = values["appearanceTheme"], accessibility = values["accessibilityHighContrast"];
        Dark = mode == "dark" || (mode != "light" && windowsDark);
        bool systemColors = windowsHighContrast && (accessibility == null || accessibility == "system");
        HighContrast = systemColors || accessibility == "true" || accessibility == "high";
        string prefix = Dark ? "appearanceDarkChromeTheme." : "appearanceLightChromeTheme.";
        Color surface = Parse(values[prefix + "surface"], Dark ? 0x181818 : 0xffffff);
        Color ink = Parse(values[prefix + "ink"], Dark ? 0xffffff : 0x1a1c1f);
        Color accent = Parse(values[prefix + "accent"], 0x339cff);
        int contrast = values.Number(prefix + "contrast", 0, 100, Dark ? 60 : 45);
        Background = systemColors ? SystemColors.Window : surface;
        Accent = systemColors ? SystemColors.Highlight : accent;
        Ink = Legible(systemColors ? SystemColors.WindowText : ink, Background, HighContrast ? 7 : 4.5);
        // Slight elevation follows the user's actual surface, including tinted light themes.
        bool low = Luminance(Background) < .24;
        Surface = systemColors ? Background : low ? Mix(Background, Ink, .082) : Mix(Background, Color.White, .35);
        Ink = Legible(Ink, Surface, HighContrast ? 7 : 4.5);
        Outline = Mix(Surface, Ink, HighContrast ? .67 : .045 + contrast * .0008);
        Hover = Mix(Surface, Ink, HighContrast ? .16 : .085);
        Selected = Mix(Surface, Accent, HighContrast ? .22 : low ? .12 : .085);
        Secondary = Legible(Mix(Surface, Ink, HighContrast ? .88 : .66), Surface, HighContrast ? 7 : 4.5);
        Muted = Legible(Mix(Surface, Ink, .48), Surface, 3.0);
        AccentText = Legible(Accent, Surface, 4.5);
        AccentInk = Strongest(Accent);
        AccentHover = Mix(Accent, AccentInk.R == 0 ? Color.White : Color.Black, .12);
        Warning = Legible(RGB(low ? 0xF5C779 : 0x895500), Surface, 4.5);
        Error = Legible(RGB(low ? 0xFFA8A8 : 0xAF2727), Surface, 4.5);
        Family = FontName(values[prefix + "fonts.uiFace.family"], values[prefix + "fonts.ui"]);
        Size = values.Number("sansFontSize", 11, 16, 14);
        Hand = values["usePointerCursors"] == "true";
    }

    internal Font FontAt(float pixels, bool bold) {
        bool semibold = bold && String.Equals(Family, "Segoe UI", StringComparison.OrdinalIgnoreCase);
        try {
            return new Font(semibold ? "Segoe UI Semibold" : Family, pixels,
                            bold && !semibold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        } catch (ArgumentException) {
            return new Font("Segoe UI", pixels, FontStyle.Regular, GraphicsUnit.Pixel);
        }
    }
}
