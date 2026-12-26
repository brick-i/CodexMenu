using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Linq;

internal static class ThemeTests {
    const string Example = @"[desktop]
appearanceTheme = ""system""
accessibilityHighContrast = ""system""
[desktop.appearanceDarkChromeTheme]
accent = ""#f9b98c"" # custom accent
ink = ""#e6e6e6""
surface = ""#0b0b0f""
contrast = 60
[desktop.appearanceDarkChromeTheme.fonts]
[desktop.appearanceLightChromeTheme]
surface = '#f6f7fa'
ink = '#242531'
accent = '#7b47bd'
fonts = { ui = 'Arial', code = 'Consolas' }
";

    static CodexTheme Parse(string text, bool dark) {
        return new CodexTheme(ThemeValues.Read(new StringReader(text)), dark, false);
    }
    internal static CodexTheme Oscurange() { return Parse(Example, true); }
    internal static CodexTheme Light() { return Parse(Example, false); }
    internal static CodexTheme Contrast() {
        return Parse(Example.Replace("accessibilityHighContrast = \"system\"", "accessibilityHighContrast = \"high\""), true);
    }
    static bool Is(Color c, int rgb) { return (c.ToArgb() & 0xFFFFFF) == rgb; }

    internal static void Run(string root, Action<bool, string> expect) {
        var dark = Oscurange();
        expect(Is(dark.Accent, 0xF9B98C) && Is(dark.Background, 0x0B0B0F) && Is(dark.Ink, 0xE6E6E6),
               "custom colors match the selected dark preset");
        expect(dark.Family == "Segoe UI" && !dark.HighContrast && dark.Dark, "system UI font and mode");
        var light = Light();
        expect(Is(light.Accent, 0x7B47BD) && light.Family == "Arial" && !light.Dark, "system switches to the light profile");
        var forced = Parse(Example.Replace("appearanceTheme = \"system\"", "appearanceTheme = \"light\""), true);
        expect(!forced.Dark && forced.Accent == light.Accent, "explicit light overrides Windows dark");
        var high = Contrast();
        expect(high.HighContrast && CodexTheme.Ratio(high.Outline, high.Surface) > 4,
               "extra contrast when requested");
        var fonts = Parse(@"desktop.appearanceTheme='dark'
[desktop.appearanceDarkChromeTheme.fonts]
ui = 'NoSuchFontXYZ'
[desktop.appearanceDarkChromeTheme.fonts.uiFace]
family = 'Arial'
[desktop]
sansFontSize = 16
usePointerCursors = true
[desktop.appearanceDarkChromeTheme.semanticColors]
accent = '#123456'", false);
        expect(fonts.Dark && fonts.Size == 16 && fonts.Hand && fonts.Family == "Arial" && Is(fonts.Accent, 0x339cff),
               "selected font face and size, ignoring other theme sections");
        var other = Parse(@"[desktop]
appearanceDarkChromeTheme = { surface = '#101019', ink = '#fefefe', accent = '#abcdef', fonts = { ui = 'Arial' } }", true);
        expect(Is(other.Accent, 0xABCDEF) && other.Family == "Arial" && Is(other.Background, 0x101019), "inline theme");
        string ignored = "description = \"\"\"\n[desktop]\nappearanceTheme = 'light'\n\"\"\"\n" +
            "[other]\nappearanceTheme = 'light'\n[desktop]\nunknown = 'private'\nsansFontSize=900\n" +
            "[desktop.appearanceDarkChromeTheme]\naccent='nonsense'\n[desktop.appearanceDarkChromeTheme.fonts]\nui='Missing family 109'";
        var values = ThemeValues.Read(new StringReader(ignored));
        var fallback = new CodexTheme(values, true, false);
        expect(values["unknown"] == null && values["appearanceTheme"] == null, "unrelated and multiline text not retained");
        expect(fallback.Dark && fallback.Size == 14 && fallback.Family == "Segoe UI" && Is(fallback.Accent, 0x339cff),
               "invalid size, missing font and invalid accent have safe defaults");
        var collision = Parse(@"[desktop.appearanceDarkChromeTheme]
surface='#303030'
ink='#303030'
accent='#303030'", true);
        foreach (var t in new[] { dark, light, high, collision, forced, other, fallback }) {
            expect(CodexTheme.Ratio(t.Ink, t.Surface) >= 4.5, "legible foreground");
            expect(CodexTheme.Ratio(t.AccentText, t.Surface) >= 4.5, "legible accent label");
            expect(CodexTheme.Ratio(t.AccentInk, t.Accent) >= 4.5, "legible confirmation button");
        }

        string path = Path.Combine(root, "config.toml");
        File.WriteAllText(path, Example, new UTF8Encoding(true));
        var original = File.ReadAllBytes(path);
        var monitor = new ThemeMonitor(path);
        var saved = CodexTheme.Current;
        try {
            expect(monitor.Refresh(true, false) && CodexTheme.Current.Accent == dark.Accent, "load local theme");
            expect(!monitor.Refresh(true, false), "no repaint on unchanged settings");
            expect(monitor.Refresh(false, false) && CodexTheme.Current.Accent == light.Accent, "react to system dark/light");
            expect(monitor.Refresh(true, true) && CodexTheme.Current.HighContrast, "follow system contrast");
            expect(original.SequenceEqual(File.ReadAllBytes(path)), "theme source unchanged");
            File.WriteAllText(path, Example.Replace("#f9b98c", "#b981ef") + "\n# update\n");
            expect(monitor.Refresh(true, false) && Is(CodexTheme.Current.Accent, 0xb981ef), "read changed configuration");
            File.WriteAllText(path, "");
            expect(!monitor.Refresh(true, false) && Is(CodexTheme.Current.Accent, 0xb981ef), "hold color while writing");
        } finally { CodexTheme.Current = saved; }

        var presence = new CornerPresence();
        expect(!presence.Hold(false, true, 0), "known foreground changes have zero grace delay");
        expect(presence.Hold(true, true, 2) && presence.Hold(true, true, 29), "brief missing focus preserves the button");
        expect(!presence.Hold(true, true, 42), "unresolved handoff is bounded");
        expect(!presence.Hold(true, false, 50), "startup never waits for a previous frame");
    }
}
