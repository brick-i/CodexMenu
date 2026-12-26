using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

// The app writes desktop appearance to TOML. Retain only the style fields below.
// Never serialize, modify or report configuration content, even on a parse error.
internal sealed class ThemeValues {
    const string Dark = "appearanceDarkChromeTheme.";
    const string Light = "appearanceLightChromeTheme.";
    readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
    internal string this[string key] {
        get { string value; return values.TryGetValue(key, out value) ? value : null; }
    }
    internal int Number(string key, int min, int max, int fallback) {
        int n;
        return Int32.TryParse(this[key], out n) && n >= min && n <= max ? n : fallback;
    }

    static bool Allowed(string key) {
        if (key == "appearanceTheme" || key == "accessibilityHighContrast" ||
            key == "sansFontSize" || key == "usePointerCursors") return true;
        if (key.StartsWith(Dark, StringComparison.Ordinal)) key = key.Substring(Dark.Length);
        else if (key.StartsWith(Light, StringComparison.Ordinal)) key = key.Substring(Light.Length);
        else return false;
        return key == "surface" || key == "ink" || key == "accent" || key == "contrast" ||
               key == "fonts.ui" || key == "fonts.uiFace.family";
    }

    // Ignore comments outside quotes and skip multiline text, including TOML-looking
    // examples embedded in unrelated settings.
    static string Line(string input, ref char multiline) {
        char quote = '\0';
        bool skip = multiline != '\0';
        for (int i = 0; i < input.Length; i++) {
            char c = input[i];
            if (multiline != '\0') {
                if (multiline == '"' && c == '\\') { i++; continue; }
                if (c == multiline && i+2 < input.Length && input[i+1] == c && input[i+2] == c) {
                    multiline = '\0'; i += 2;
                }
            } else if (quote != '\0') {
                if (quote == '"' && c == '\\') i++;
                else if (c == quote) quote = '\0';
            } else if (c == '#') return skip ? "" : input.Substring(0, i).Trim();
            else if (c == '"' || c == '\'') {
                if (i+2 < input.Length && input[i+1] == c && input[i+2] == c) {
                    skip = true; multiline = c; i += 2;
                } else quote = c;
            }
        }
        return skip || quote != '\0' ? "" : input.Trim();
    }

    static string Key(string value) {
        return value.Trim().Replace(" ", "").Replace("\t", "").Replace("\"", "").Replace("'", "");
    }
    void Assignment(string prefix, string input, int depth) {
        if (depth > 4) return;
        int eq = input.IndexOf('=');
        if (eq <= 0 || eq > 110) return;
        string key = prefix + Key(input.Substring(0, eq));
        if (!key.StartsWith("desktop.", StringComparison.Ordinal) && key != "desktop") return;
        string raw = input.Substring(eq + 1).Trim();
        if (raw.Length == 0) return;
        if (raw[0] == '{' && raw.EndsWith("}", StringComparison.Ordinal)) {
            int start = 1, nesting = 0;
            char quote = '\0';
            for (int i = 1; i < raw.Length; i++) {
                char c = raw[i];
                if (quote != '\0') {
                    if (quote == '"' && c == '\\') i++;
                    else if (c == quote) quote = '\0';
                } else if (c == '\'' || c == '"') quote = c;
                else if (c == '{' || c == '[') nesting++;
                else if ((c == ',' || c == '}') && nesting == 0) {
                    Assignment(key + ".", raw.Substring(start, i - start), depth + 1);
                    start = i + 1;
                } else if (c == '}' || c == ']') nesting--;
            }
            return;
        }
        if (key.Length <= 8 || raw.Length > 256) return;
        key = key.Substring(8);
        if (!Allowed(key)) return;
        if (raw.Length >= 2 && (raw[0] == '"' || raw[0] == '\'') && raw[raw.Length - 1] == raw[0])
            raw = raw.Substring(1, raw.Length - 2).Replace("\\\"", "\"");
        values[key] = raw;
    }

    internal static ThemeValues Read(TextReader reader) {
        var result = new ThemeValues();
        string section = "", input;
        char multiline = '\0';
        while ((input = reader.ReadLine()) != null) {
            var line = Line(input, ref multiline);
            if (line.Length == 0) continue;
            if (line[0] == '[') {
                section = line.EndsWith("]", StringComparison.Ordinal) && line.Length < 150 ?
                    Key(line.Substring(1, line.Length - 2)) + "." : "-";
                continue;
            }
            if (line.Length > 8192 || (section.Length == 0 && !line.StartsWith("desktop", StringComparison.Ordinal)) ||
                (section.Length != 0 && !section.StartsWith("desktop.", StringComparison.Ordinal))) continue;
            result.Assignment(section, line, 0);
        }
        return result;
    }
}

internal sealed class ThemeMonitor {
    string path;
    long stamp = -1;
    bool systemDark, systemContrast;
    readonly Stopwatch check = new Stopwatch();
    ThemeValues values = new ThemeValues();
    internal ThemeMonitor() {
        try { path = Path.Combine(Slots.Root(), "config.toml"); }
        catch (Exception) { path = null; }
    }
    internal ThemeMonitor(string config) { path = config; }

    static bool Dark() {
        try {
            object mode = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                                            "AppsUseLightTheme", 1);
            return mode is int && (int)mode == 0;
        } catch (Exception) { return false; }
    }

    internal bool Refresh() {
        if (check.IsRunning && check.ElapsedMilliseconds < 350) return false;
        check.Restart();
        return Refresh(Dark(), SystemInformation.HighContrast);
    }
    internal bool Refresh(bool dark, bool highContrast) {
        try {
            long next = 0;
            if (path != null && Files.Present(path, false)) {
                var file = new FileInfo(path);
                if (file.Length == 0 || file.Length > 4 * 1024 * 1024) return false;
                next = file.LastWriteTimeUtc.Ticks ^ (file.Length << 32);
            }
            if (next == stamp && systemDark == dark && systemContrast == highContrast) return false;
            if (next != stamp) {
                if (next == 0) values = new ThemeValues();
                else {
                    Files.CheckFolders(Path.GetDirectoryName(path));
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                        values = ThemeValues.Read(reader);
                }
            }
            var theme = new CodexTheme(values, dark, highContrast);
            stamp = next;
            systemDark = dark;
            systemContrast = highContrast;
            CodexTheme.Current = theme;
            return true;
        } catch (IOException) { return false; }
          catch (UnauthorizedAccessException) { return false; }
          catch (ArgumentException) { return false; }
          catch (System.Security.SecurityException) { return false; }
    }
}
