using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// Inherit one opt-in switch, never a proxy address, PAC URL, credentials or other
// configuration. The Codex client resolves the user's current OS route itself.
internal static class ProfileNetwork {
    const string Key = "respect_system_proxy";
    const string Enabled = Key + " = true";
    const int MaxBytes = 4 * 1024 * 1024;
    static readonly Regex Table = new Regex(@"^\[\s*features\s*\]\s*(?:#.*)?$");
    static readonly Regex Flag = new Regex(@"^respect_system_proxy\s*=\s*(true|false)\s*(?:#.*)?$");
    static readonly Regex Dotted = new Regex(@"^features\s*\.\s*respect_system_proxy\s*=\s*(true|false)\s*(?:#.*)?$");

    static bool Ambiguous(string text) {
        return text.Contains("\"\"\"") || text.Contains("'''") || text.IndexOf('\0') >= 0;
    }
    internal static bool OptedIn(string text) {
        if (Ambiguous(text)) return false;
        bool root = true, features = false;
        using (var input = new StringReader(text)) {
            string s;
            while ((s = input.ReadLine()) != null) {
                s = s.Trim();
                if (s.StartsWith("[", StringComparison.Ordinal)) {
                    root = false;
                    features = Table.IsMatch(s);
                    continue;
                }
                if (!root && !features) continue;
                Match flag = (root ? Dotted : Flag).Match(s);
                if (flag.Success) return flag.Groups[1].Value == "true";
            }
        }
        return false;
    }

    internal static bool InheritFrom(string home) {
        try {
            string file = Path.Combine(home, "config.toml");
            Files.CheckFolders(home);
            return Files.Present(file, false) && OptedIn(Files.ReadSmall(file, MaxBytes));
        } catch (IOException) { return false; }
          catch (InvalidDataException) { return false; }
          catch (UnauthorizedAccessException) { return false; }
          catch (ArgumentException) { return false; }
    }

    // Only fill a missing flag. Avoid inserting a second table, changing an
    // explicit false, or editing files containing complex TOML constructs.
    internal static string WithDefault(string text) {
        if (Ambiguous(text) || text.Contains(Key)) return text;
        int insertion = -1;
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        int pos = 0;
        while (pos < text.Length) {
            int end = text.IndexOf('\n', pos);
            if (end < 0) end = text.Length;
            string line = text.Substring(pos, end - pos).Trim();
            if (Table.IsMatch(line)) {
                if (insertion >= 0) return text;
                insertion = end;
            } else if (line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal) &&
                Regex.IsMatch(line, @"^(?:\[\[?\s*)?[""']?features[""']?\s*(?:\.|=|\])")) return text;
            pos = end + 1;
        }
        if (insertion < 0) return text + (text.EndsWith("\n", StringComparison.Ordinal) ? "" : nl) +
            nl + "[features]" + nl + Enabled + nl;
        if (insertion == text.Length) return text + nl + Enabled + nl;
        return text.Insert(insertion + 1, Enabled + nl);
    }

    internal static void Apply(string mainHome, WindowProfile p) {
        if (p.Primary || !InheritFrom(mainHome)) return;
        p.Check();
        if (p.Running() != 0) return;
        string path = Path.Combine(p.Home, "config.toml");
        if (!Files.Present(path, false)) return;
        // An existing profile can have its own preferences. Restrict changes
        // to the file-backed configuration created by this application.
        string before = Files.ReadSmall(path, MaxBytes);
        if (!Regex.IsMatch(before, @"(?m)^[ \t]*cli_auth_credentials_store[ \t]*=[ \t]*""file""[ \t]*\r?$")) return;
        string after = WithDefault(before);
        if (before == after) return;
        var utf8 = new UTF8Encoding(false, true);
        byte[] raw = File.ReadAllBytes(path);
        string initial = utf8.GetString(raw);
        if (initial != before && initial != "\uFEFF" + before)
            throw new IOException("Настройки изменились. Откройте список аккаунтов заново.");
        if (initial != before) after = "\uFEFF" + after;
        Files.Write(path, utf8.GetBytes(after), true);
    }
}
