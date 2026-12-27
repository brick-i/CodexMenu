using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static class Files {
    public static bool Present(string path, bool folder) {
        FileAttributes attr;
        try { attr = File.GetAttributes(path); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        if ((attr & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Обнаружена ссылка. Выберите обычный файл или папку.\n" + path);
        if (((attr & FileAttributes.Directory) != 0) != folder)
            throw new IOException("Неверный тип файла или папки.\n" + path);
        return true;
    }

    public static void CheckFolders(string dir) {
        for (var d = new DirectoryInfo(dir); d != null; d = d.Parent)
            Present(d.FullName, true);
    }

    public static string ReadSmall(string file, int maxBytes) {
        using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            if (stream.Length > maxBytes) throw new InvalidDataException("Слишком большой файл.\n" + file);
            using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                return reader.ReadToEnd();
        }
    }

    public static string Stage(string file, byte[] bytes) {
        string temp = Path.Combine(Path.GetDirectoryName(file), Path.GetRandomFileName());
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try {
            using (stream) {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            return temp;
        } catch { File.Delete(temp); throw; }
    }

    public static void Write(string file, byte[] bytes, bool replace) {
        string temp = Stage(file, bytes);
        try {
            if (replace && Present(file, false)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static void WriteText(string file, string text, bool replace) {
        Write(file, new UTF8Encoding(false, true).GetBytes(text), replace);
    }
}

public sealed class Slots {
    public const int Count = 4;
    public readonly string dir, live, marker, pending;
    readonly string root;
    public Slots(string path) {
        root = Path.GetFullPath(path);
        dir = Path.Combine(root, "DesktopLogins");
        live = Path.Combine(root, "auth.json");
        marker = Path.Combine(dir, "active");
        pending = Path.Combine(dir, "pending-v2");
        Files.CheckFolders(dir);
    }

    public static string Root() {
        string path = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (String.IsNullOrWhiteSpace(path))
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        if (!System.Text.RegularExpressions.Regex.IsMatch(path, @"^[A-Za-z]:[\\/]"))
            throw new IOException("Задайте абсолютный локальный путь в CODEX_HOME.");
        return Path.GetFullPath(path);
    }

    public static string PipeName() {
        using (var self = Process.GetCurrentProcess())
        using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
            return "CodexMenu-v2-" + id.User.Value + "-" + self.SessionId;
    }

    static int Valid(int number) {
        if (number < 1 || number > Count) throw new InvalidDataException("Неверный номер аккаунта.");
        return number;
    }

    internal string SavedFolder(int n) { return Path.Combine(dir, "profiles", "slot-" + Valid(n)); }
    internal string SavedHome(int n) { return Path.Combine(SavedFolder(n), "home"); }
    internal string FlatFile(int n) { return Path.Combine(dir, "slot-" + Valid(n) + ".json"); }
    // A saved account has exactly one sign-in file. After the user opens a saved
    // slot in parallel, the app may refresh that file in its own CODEX_HOME.
    public string FileFor(int n) {
        string original = FlatFile(n);
        string home = SavedHome(n);
        Files.CheckFolders(home);
        string separate = Path.Combine(home, "auth.json");
        if (!Files.Present(separate, false)) return original;
        if (Files.Present(original, false)) throw Conflict();
        string markerFile = Path.Combine(SavedFolder(n), "profile.txt");
        if (!Files.Present(markerFile, false) || Files.ReadSmall(markerFile, 64) != "CodexMenuSlot/" + n)
            throw new IOException("Не удалось проверить сохранённый профиль. Файлы входа оставлены на месте.");
        return separate;
    }

    public int Current() {
        if (!Files.Present(marker, false)) return 1;
        int n;
        if (!Int32.TryParse(Files.ReadSmall(marker, 64), out n))
            throw new InvalidDataException("Повреждён номер входа в DesktopLogins\\active.");
        return Valid(n);
    }

    public bool Pending { get { return Files.Present(pending, false); } }
    public bool Exists(int n) { return Files.Present(Valid(n) == Current() ? live : FileFor(n), false); }

    // The open window checks file metadata. It only reloads profiles after a change.
    internal string ProfileStamp() {
        var result = new StringBuilder();
        try {
            Files.CheckFolders(dir);
            foreach (string file in new[] { marker, pending, live, FileFor(1), FileFor(2), FileFor(3), FileFor(4) }) {
                if (Files.Present(file, false)) {
                    var item = new FileInfo(file);
                    result.Append(item.LastWriteTimeUtc.Ticks).Append('/').Append(item.Length);
                }
                result.Append('|');
            }
        } catch (Exception) { return "!"; }
        return result.ToString();
    }

    public void Check(int n) {
        Files.CheckFolders(dir);
        if (Pending) throw new IOException("Сначала восстановите незавершённое переключение.");
        int old = Current();
        if (Valid(n) == old) throw new IOException("Этот аккаунт уже выбран.");
        if (Files.Present(FileFor(old), false))
            throw new IOException("В DesktopLogins уже есть файл выбранного аккаунта. Проверьте папку. Ничего не перезаписано.");
        bool hasLive = Files.Present(live, false);
        bool hasTarget = Files.Present(FileFor(n), false);
        if (!hasLive && !hasTarget)
            throw new IOException("Сначала войдите в Codex. Если вы уже вошли, проверьте CODEX_HOME и файловое хранение входа.");
        if (hasLive) Identity(live);
        if (hasTarget) Identity(FileFor(n));
    }

    // Only volume and file indexes enter the journal. Never read or duplicate login contents.
    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoNative {
        public uint attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME created, accessed, written;
        public uint volume, sizeHigh, sizeLow, links, indexHigh, indexLow;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h, out FileInfoNative info);

    internal static string Identity(string path) {
        if (!Files.Present(path, false)) return "-";
        using (var h = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero)) {
            FileInfoNative info;
            if (h.IsInvalid || !GetFileInformationByHandle(h, out info) || info.links != 1 ||
                (info.attributes & (uint)FileAttributes.ReparsePoint) != 0 ||
                (info.indexHigh == 0 && info.indexLow == 0))
                throw new IOException("Нельзя однозначно определить файл входа. Проверьте права и ссылки.");
            return info.volume.ToString("X8") + info.indexHigh.ToString("X8") + info.indexLow.ToString("X8");
        }
    }

    internal FileStream Lock() {
        Files.CheckFolders(dir);
        if (!Directory.Exists(root)) throw new IOException("Не найдена папка Codex. Сначала войдите в Codex.");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "switch.lock");
        Files.Present(file, false);
        try {
            return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        } catch (IOException) { throw new IOException("Переключение занято. Закройте другие экземпляры и повторите."); }
    }

    public void Switch(int old, int n, bool expectedSaved) {
        using (Lock()) {
            Check(n);
            if (old != Current() || Exists(n) != expectedSaved)
                throw new IOException("Список аккаунтов изменился. Повторите выбор.");
            string oldId = Identity(live), newId = Identity(FileFor(n));
            if (oldId == newId) throw Conflict();
            Files.WriteText(pending, old + " " + n + " " + oldId + " " + newId, false);
            try {
                if (oldId != "-") File.Move(live, FileFor(old));
                if (newId != "-") File.Move(FileFor(n), live);
                if (Current() != old || Identity(live) != newId || Identity(FileFor(old)) != oldId ||
                    Identity(FileFor(n)) != "-") throw Conflict();
                Files.WriteText(marker, n.ToString(), true);
            } catch (Exception problem) {
                try { ResolvePending(true); }
                catch (Exception recovery) {
                    throw new IOException("Сбой переключения. Откройте восстановление в Setup.exe.\n" + recovery.Message, problem);
                }
                throw;
            }
            try { File.Delete(pending); }
            catch (Exception ex) { throw new IOException("Вход выбран. Завершите восстановление в Setup.exe.\n" + ex.Message); }
        }
    }

    static IOException Conflict() {
        return new IOException("Файлы входа изменились или журнал повреждён. Автоматическое восстановление остановлено. Сохраните auth.json и DesktopLogins перед ручной проверкой.");
    }

    public void CheckRecovery() { ResolvePending(false); }

    public void Recover() { using (Lock()) ResolvePending(true); }

    // Also accepts an interrupted rollback. Check every position before moving anything.
    void ResolvePending(bool apply) {
        if (!Pending) throw new IOException("Нет незавершённых переключений.");
        string[] fields = Files.ReadSmall(pending, 256).Split(' ');
        int old, n;
        if (fields.Length != 4 || !Int32.TryParse(fields[0], out old) || !Int32.TryParse(fields[1], out n)
            || Valid(old) == Valid(n) || fields[2] == fields[3]) throw Conflict();
        string a = fields[2], b = fields[3];
        int current = Current();
        string now = Identity(live), from = Identity(FileFor(old)), to = Identity(FileFor(n));
        bool before = now == a && from == "-" && to == b;
        bool between = now == "-" && from == a && to == b;
        bool after = now == b && from == a && to == "-";
        if (current == old && (before || between || after)) {
            if (apply && !before) {
                if (after && b != "-") File.Move(live, FileFor(n));
                if (a != "-") File.Move(FileFor(old), live);
            }
        } else if (current != n || !after) throw Conflict();
        if (apply) File.Delete(pending);
    }
}
