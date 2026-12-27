using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// Positive IDs are the ordinary launch (1) and independent sign-ins (2+).
// Negative IDs are reserved solely for existing, non-current saved slots (-1 through -4).
internal sealed class WindowProfile {
    internal readonly int Id;
    internal readonly string Root, Home, UserData, Marker, Instance, LabelFile;
    internal bool Primary { get { return Id == 1; } }
    internal bool Saved { get { return Id < 0; } }
    internal string Signature { get { return Saved ? "CodexMenuSlot/" + (-Id) : "CodexMenuWindow/" + Id; } }
    internal static bool ExtraId(int id) { return id >= 2 || (id < 0 && id >= -Slots.Count); }
    internal WindowProfile(int id, string root, string home) {
        if (id != 1 && !ExtraId(id)) throw new ArgumentOutOfRangeException("id");
        Id = id;
        Root = root;
        Home = home;
        if (Primary) return;
        UserData = Path.Combine(root, "user-data");
        Marker = Path.Combine(root, "profile.txt");
        Instance = Path.Combine(root, "running.txt");
        LabelFile = Path.Combine(root, "label.txt");
    }
    internal string Title {
        get {
            if (Primary) return "Основной аккаунт";
            if (Saved) return "Аккаунт " + (-Id);
            if (Files.Present(LabelFile, false)) {
                string value = Profile.Clean(Files.ReadSmall(LabelFile, 1024), 48);
                if (value.Length != 0) return value;
            }
            return "Профиль " + Id;
        }
    }

    internal void SaveTitle(string name) {
        if (Primary || Saved) throw new InvalidOperationException();
        Files.CheckFolders(Root);
        Files.WriteText(LabelFile, Profile.Clean(name, 48), true);
    }
    internal void Check() {
        if (Primary) throw new IOException("Для основного окна используйте обычный запуск ChatGPT.");
        Files.CheckFolders(Home);
        Files.CheckFolders(UserData);
        if (!Files.Present(Marker, false) || Files.ReadSmall(Marker, 64) != Signature ||
            !Directory.Exists(Home) || !Directory.Exists(UserData))
            throw new IOException("Не удалось проверить папку профиля. Вход не изменён.");
    }
    internal string Request(string nonce) {
        Guid guid;
        if (!Guid.TryParseExact(nonce, "N", out guid) || guid.ToString("N") != nonce)
            throw new InvalidDataException("Неверный номер запуска.");
        return Path.Combine(Root, "start-" + nonce + ".txt");
    }

    internal static bool ReadStamp(string data, out int pid, out long ticks) {
        pid = 0;
        ticks = 0;
        string[] fields = data.Split(' ');
        return fields.Length == 2 && Int32.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out pid) &&
            pid > 0 && Int64.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) && ticks > 0;
    }
    internal int Running() {
        if (Primary || !Files.Present(Instance, false)) return 0;
        int pid; long ticks;
        if (!ReadStamp(Files.ReadSmall(Instance, 80), out pid, out ticks)) return 0;
        return WindowRuntime.SameApp(pid, ticks) ? pid : 0;
    }
    internal void Record(int pid, long ticks) {
        if (pid <= 0 || ticks <= 0 || Primary) throw new InvalidDataException("Не удалось определить окно.");
        Files.WriteText(Instance, pid.ToString(CultureInfo.InvariantCulture) + " " +
                        ticks.ToString(CultureInfo.InvariantCulture), true);
    }
}

internal sealed class WindowProfiles {
    internal readonly string Folder, MainHome;
    internal static string DefaultFolder {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex-menu", "windows"); }
    }
    internal WindowProfiles() : this(DefaultFolder, Slots.Root()) {}
    internal WindowProfiles(string folder, string primary) {
        Folder = Path.GetFullPath(folder);
        MainHome = Path.GetFullPath(primary);
    }
    internal WindowProfile Get(int id) {
        if (id == 1) return new WindowProfile(1, null, MainHome);
        if (id < 2) throw new IOException("Неверный номер окна.");
        var root = Path.Combine(Folder, "window-" + id.ToString(CultureInfo.InvariantCulture));
        if (Within(root, MainHome) || Within(MainHome, root))
            throw new IOException("Основной CODEX_HOME пересекается с дополнительным профилем.");
        return new WindowProfile(id, root, Path.Combine(root, "home"));
    }
    internal WindowProfile SavedProfile(int slot) {
        var main = new Slots(MainHome);
        return new WindowProfile(-slot, main.SavedFolder(slot), main.SavedHome(slot));
    }
    internal WindowProfile ById(int id) {
        if (id < 0 && WindowProfile.ExtraId(id)) return SavedProfile(-id);
        return Get(id);
    }
    static bool Within(string a, string b) {
        return (a.TrimEnd('\\') + "\\").StartsWith(b.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }
    internal List<WindowProfile> All() {
        var result = new List<WindowProfile> { Get(1) };
        for (int n = 1; n <= Slots.Count; ++n) {
            var profile = SavedProfile(n);
            Files.CheckFolders(profile.Root);
            if (!Files.Present(profile.Marker, false)) continue;
            profile.Check();
            result.Add(profile);
        }
        Files.CheckFolders(Folder);
        if (!Directory.Exists(Folder)) return result;
        foreach (var path in Directory.EnumerateDirectories(Folder, "window-*")) {
            string name = Path.GetFileName(path);
            int id;
            if (name.Length <= 7 || !Int32.TryParse(name.Substring(7), NumberStyles.None, CultureInfo.InvariantCulture, out id) || id < 2)
                continue;
            var profile = Get(id);
            if (!String.Equals(path, profile.Root, StringComparison.OrdinalIgnoreCase)) continue;
            Files.CheckFolders(path);
            if (!Files.Present(profile.Marker, false)) continue;
            profile.Check();
            result.Add(profile);
        }
        return result.OrderBy(p => p.Primary ? 0 : p.Saved ? 1 : 2).ThenBy(p => Math.Abs(p.Id)).ToList();
    }

    // Call while holding Program.SwitchLock. Only create empty directories and a new local
    // storage setting. No copies, hard links or imports from an existing sign-in or config.
    internal WindowProfile New() {
        var list = All();
        Directory.CreateDirectory(Folder);
        int id = checked(list.Max(item => item.Id) + 1);
        var p = Get(id);
        while (Directory.Exists(p.Root) || File.Exists(p.Root)) p = Get(checked(++id));
        Initialize(p);
        return p;
    }

    internal static void Initialize(WindowProfile p) {
        if (p.Primary) throw new InvalidOperationException();
        Files.CheckFolders(p.Root);
        if (Directory.Exists(p.Root) || File.Exists(p.Root))
            throw new IOException("Папка профиля уже существует. Проверьте её перед повторным запуском.");
        Directory.CreateDirectory(p.Root);
        Files.CheckFolders(p.Root);
        Directory.CreateDirectory(p.Home);
        Directory.CreateDirectory(p.UserData);
        Files.CheckFolders(p.Home);
        Files.CheckFolders(p.UserData);
        Files.WriteText(Path.Combine(p.Home, "config.toml"), "cli_auth_credentials_store = \"file\"\r\n", false);
        Files.WriteText(p.Marker, p.Signature, false);
        p.Check();
    }

    internal WindowProfile ForProcess(int pid) {
        if (pid != 0) {
            foreach (var p in All()) if (!p.Primary && p.Running() == pid) return p;
        }
        return Get(1);
    }

    internal static void GuardLegacySwitch() {
        new WindowProfiles().CheckExclusive(p => p.Running(), WindowRuntime.VisibleApps);
    }
    internal void CheckExclusive(Func<WindowProfile, int> running, Func<List<int>> visible) {
        var location = new DirectoryInfo(MainHome);
        if (location.Name.Equals("home", StringComparison.OrdinalIgnoreCase) && location.Parent != null) {
            string marker = Path.Combine(location.Parent.FullName, "profile.txt");
            if (Files.Present(marker, false)) {
                string kind = Files.ReadSmall(marker, 64);
                if (kind.StartsWith("CodexMenuSlot/", StringComparison.Ordinal) ||
                    kind.StartsWith("CodexMenuWindow/", StringComparison.Ordinal))
                    throw new IOException("Смена с перезапуском доступна только из основного профиля.");
            }
        }
        if (All().Any(p => !p.Primary && running(p) != 0) || visible().Distinct().Count() > 1)
            throw new IOException("Открыты дополнительные окна. Выберите нужный профиль в меню «Аккаунты». Для смены основного входа с перезапуском сначала закройте дополнительные окна.");
    }
}
