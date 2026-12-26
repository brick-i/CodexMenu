using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class Project {
    public const string Command = "& \"$env:LOCALAPPDATA\\CodexMenu\\Menu.exe\"";
    const string Header = "version = 1\nname = \"Local\"\n\n[setup]\nscript = \"\"\n";
    const string Begin = "# CodexMenu v1";
    const string End = "# End CodexMenu";
    const string Block = Begin + "\n[[actions]]\nname = \"Сменить аккаунт\"\nicon = \"tool\"\ncommand = '" + Command + "'\nplatform = \"win32\"\n" + End;
    static readonly UTF8Encoding Utf = new UTF8Encoding(false, true);
    public readonly string FileName, Root;
    readonly string folder, content;
    readonly byte[] original;
    readonly int start, length;
    public bool Configured { get { return length > 0; } }
    public bool Existing { get { return original != null; } }

    public Project(string path) {
        if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path, @"^[A-Za-z]:[\\/]"))
            throw new IOException("Выберите локальную папку проекта.");
        Root = new DirectoryInfo(path).FullName;
        folder = Path.Combine(Root, ".codex", "environments");
        FileName = Path.Combine(folder, "environment.toml");
        Files.CheckFolders(folder);
        if (!Directory.Exists(Root)) throw new DirectoryNotFoundException("Папка проекта не найдена.");
        if (!Files.Present(FileName, false)) {
            if (Directory.Exists(folder) && Directory.GetFiles(folder, "*.toml").Length != 0)
                throw new IOException("Здесь есть другое окружение. Добавьте команду вручную через меню проекта.");
            content = "";
            return;
        }
        if (new FileInfo(FileName).Length > 4 * 1024 * 1024)
            throw new IOException("Файл окружения слишком большой. Добавьте команду вручную.");
        original = File.ReadAllBytes(FileName);
        content = Utf.GetString(original);
        string body = content.TrimStart('\uFEFF');
        int offset = content.Length - body.Length;
        var starts = Regex.Matches(body, @"(?m)^[ \t]*# CodexMenu v1[ \t]*\r?$");
        var ends = Regex.Matches(body, @"(?m)^[ \t]*# End CodexMenu[ \t]*\r?$");
        if (starts.Count == 0 && ends.Count == 0) {
            if (Regex.IsMatch(body, @"(?im)^[ \t]*(name\s*=\s*['""]Сменить аккаунт['""]|command\s*=.*CodexMenu\\+Menu\.exe)"))
                throw new IOException("Похожее действие уже есть. Проверьте его через меню проекта. Команду можно скопировать ниже.");
            return;
        }
        const string changed = "Блок Codex Menu изменён или повторяется. Проверьте его в настройках проекта.";
        if (starts.Count != 1 || ends.Count != 1 || starts[0].Index >= ends[0].Index) throw new IOException(changed);
        int a = starts[0].Index, b = ends[0].Index + ends[0].Length;
        // A pasted example inside a multiline setup script is not a managed action.
        string prefix = body.Substring(0, a);
        if (Regex.Matches(prefix, "\"\"\"").Count % 2 != 0 || Regex.Matches(prefix, "'''").Count % 2 != 0)
            throw new IOException(changed);
        string[] lines = body.Substring(a, b - a).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        if (!lines.SequenceEqual(Block.Split('\n'))) throw new IOException(changed);
        // Keep the separator if another section has since been appended directly below the action.
        bool follows = b < body.Length && b + 1 < body.Length;
        if (b < body.Length && body[b] == '\n') b++;
        if (a > 0 && body[a - 1] == '\n' && (!follows || a == 1 || body[a - 2] == '\n' ||
            (a >= 3 && body[a - 2] == '\r' && body[a - 3] == '\n'))) {
            a--;
            if (a > 0 && body[a - 1] == '\r') a--;
        }
        start = offset + a;
        length = b - a;
    }

    public string Apply(bool add, string backupDir) {
        if (add == Configured) return add ? "Действие уже настроено." : "Действие не найдено.";
        string newline = content.Contains("\r\n") ? "\r\n" : "\n";
        string text = content;
        if (add) {
            if (String.IsNullOrWhiteSpace(text.TrimStart('\uFEFF'))) text += Header.Replace("\n", newline);
            text += newline + Block.Replace("\n", newline) + newline;
        } else text = text.Remove(start, length);

        Files.CheckFolders(folder);
        if (!Directory.Exists(Root)) throw new IOException("Папка проекта исчезла.");
        Directory.CreateDirectory(folder);
        if (!Existing && Directory.GetFiles(folder, "*.toml").Length != 0)
            throw new IOException("В папке появилось другое окружение. Проверьте проект ещё раз.");
        if (Existing && (!Files.Present(FileName, false) || !original.SequenceEqual(File.ReadAllBytes(FileName))))
            throw new IOException("Настройки изменились. Откройте проект в настройщике заново.");
        string backup = null;
        if (Existing) {
            Files.CheckFolders(backupDir);
            Directory.CreateDirectory(backupDir);
            string prefix = new DirectoryInfo(Root).Name.Replace(':', '_').Replace('\\', '_');
            if (prefix.Length > 50) prefix = prefix.Substring(0, 50);
            backup = Path.Combine(backupDir, prefix + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")
                                  + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".toml");
            Files.Write(backup, original, false);
        }
        string temp = Files.Stage(FileName, Utf.GetBytes(text));
        try {
            if (Existing) {
                if (!Files.Present(FileName, false) || !original.SequenceEqual(File.ReadAllBytes(FileName)))
                    throw new IOException("Настройки изменились. Откройте проект в настройщике заново.");
                File.Replace(temp, FileName, null);
            } else File.Move(temp, FileName);
        } finally { if (File.Exists(temp)) File.Delete(temp); }

        string message = add ? "Действие добавлено. Заново откройте проект в Codex." : "Действие удалено. Карточки и входы сохранены.";
        return message + (backup == null ? "" : "\n\nРезервная копия\n" + backup);
    }
}

internal static class Installer {
    public static string Local {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexMenu"); }
    }
    public static string Backups { get { return Path.Combine(Local, "Backups"); } }

    public static void Install(string sourceMenu, string sourceSetup, string dest) {
        if (!Files.Present(sourceMenu, false) || !Files.Present(sourceSetup, false))
            throw new FileNotFoundException("Распакуйте Menu.exe и Setup.exe в одну папку.");
        Files.CheckFolders(dest);
        Directory.CreateDirectory(dest);
        string menu = Path.Combine(dest, "Menu.exe"), worker = Path.Combine(dest, "Apply.exe");
        byte[] newMenu = File.ReadAllBytes(sourceMenu), newWorker = File.ReadAllBytes(sourceSetup);
        byte[] oldWorker = Files.Present(worker, false) ? File.ReadAllBytes(worker) : null;
        bool updateMenu = !Files.Present(menu, false) || !newMenu.SequenceEqual(File.ReadAllBytes(menu));
        bool updateWorker = oldWorker == null || !newWorker.SequenceEqual(oldWorker);
        if (updateWorker) Files.Write(worker, newWorker, true);
        try {
            if (updateMenu) Files.Write(menu, newMenu, true);
        } catch {
            if (updateWorker) {
                if (oldWorker == null) File.Delete(worker);
                else Files.Write(worker, oldWorker, true);
            }
            throw;
        }
    }
}
