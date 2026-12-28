using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// One snapshot per menu opening. Read display data and decode photos for just one page.
internal sealed class CornerWindows : IDisposable {
    internal const int PageSize = 4;
    internal const int Footer = 76;
    internal sealed class Row : IDisposable {
        internal readonly WindowProfile Window;
        internal readonly int ProcessId;
        internal readonly bool Current, SignedIn;
        internal readonly string LoginStamp;
        internal readonly string Title, Detail, Label;
        internal readonly Profile Card;
        internal readonly SavedLaunch Ticket;
        readonly Slots slots;
        readonly string stamp;
        internal System.Drawing.Bitmap Photo;
        internal Row(WindowProfile window, int pid, int current, string cards, Slots main) {
            Window = window;
            ProcessId = pid;
            Current = pid != 0 && pid == current;
            slots = window.Primary || window.Saved ? main : new Slots(window.Home);
            int number = window.Saved ? -window.Id : slots.Current();
            bool present = slots.Exists(number);
            SignedIn = present;
            if (window.Saved && pid == 0) Ticket = SavedLaunch.Inspect(main, number);
            if (present) LoginStamp = ChatRoute.Stamp(window.Saved ? main.FileFor(number) : slots.live);
            if (pid == 0 && Ticket == null) stamp = slots.ProfileStamp();
            Card = Profile.Load(number, window.Primary || window.Saved ? cards : Path.Combine(window.Root, "card"), slots);
            if (Ticket != null) Ticket.Validate(main);
            string name = Card.Name;
            bool named = !String.IsNullOrEmpty(name) && name != "Аккаунт " + number;
            Title = named ? name : window.Primary && !present ? "Основной аккаунт" :
                window.Primary || window.Saved ? "Аккаунт " + number : window.Title;
            Label = Card.Label == "Локальный " + number ? "" : Card.Label;
            string status = Current ? "Текущий аккаунт" : pid != 0 ? "Перейти к окну" :
                !present ? "Продолжить вход" : "Открыть в новом окне";
            Detail = Label.Length > 0 ? status + " · " + Label : status;
            Photo = Card.Photo();
        }
        internal void ValidateLaunch() {
            if (Current || ProcessId != 0) throw new IOException("Этот аккаунт уже открыт.");
            if (Ticket != null) { Ticket.Validate(slots); return; }
            if (stamp == "!" || stamp != slots.ProfileStamp() || slots.Pending)
                throw new IOException("Данные аккаунта изменились. Нажмите F5 и выберите аккаунт заново.");
        }
        internal string Caption(bool choosing) {
            if (!choosing) return Detail;
            return Current ? "Чаты из этого аккаунта" : !SignedIn ? "Сначала войдите в аккаунт" :
                   ProcessId == 0 ? "Скопировать и открыть" : "Скопировать в это окно";
        }
        internal void RefreshPhoto() {
            var next = Card.Photo();
            if (next == null) return;
            Dispose();
            Photo = next;
        }
        public void Dispose() {
            if (Photo != null) Photo.Dispose();
            Photo = null;
        }
    }

    readonly List<WindowProfile> windows;
    readonly Dictionary<int, int> processes = new Dictionary<int, int>();
    readonly string cards;
    readonly Slots main;
    readonly int target;
    internal readonly WindowProfile Sender;
    internal readonly string SenderStamp;
    internal readonly int SenderPid;
    internal readonly List<Row> Rows = new List<Row>();
    internal int Page { get; private set; }
    internal int Pages { get { return (windows.Count - 1) / PageSize + 1; } }
    internal bool CanCopy { get { return Count > 1 && SenderStamp != null; } }
    internal int Height { get { return CornerLayout.ListHeight(Rows.Count) + (CanCopy ? Footer : 52); } }
    internal string Counter {
        get { return Pages > 1 ? (Page + 1) + "/" + Pages : ""; }
    }

    internal CornerWindows(WindowProfiles profiles, int current, string mainCards)
        : this(profiles, current, mainCards, p => p.Running(), WindowRuntime.VisibleApps) {}

    internal CornerWindows(WindowProfiles profiles, int current, string mainCards,
                           Func<WindowProfile, int> running, Func<List<int>> visible) {
        cards = mainCards;
        target = current;
        main = new Slots(profiles.MainHome);
        if (main.Pending) throw new IOException("Смена прервалась. Откройте настройки и нажмите «Восстановить».");
        int primary = main.Current();
        var all = profiles.All();
        windows = new List<WindowProfile> { profiles.Get(1) };
        var extra = new HashSet<int>();
        var visibleApps = new Lazy<List<int>>(visible);
        foreach (var p in all) {
            if (p.Primary) continue;
            int pid = running(p);
            if (pid != 0 && !extra.Add(pid)) throw new IOException("Список изменился. Откройте его заново.");
            processes[p.Id] = pid;
        }
        // List saved sign-ins even before they have a separate profile. Never
        // offer the active primary slot twice. Hide closed, unfinished logins.
        for (int n = 1; n <= Slots.Count; ++n) {
            int pid;
            if (!processes.TryGetValue(-n, out pid)) processes[-n] = 0;
            if (n != primary && (main.Exists(n) || ShowsLogin(pid, visibleApps))) windows.Add(profiles.SavedProfile(n));
        }
        foreach (var p in all) {
            if (p.Primary || p.Saved) continue;
            if (Files.Present(Path.Combine(p.Home, "auth.json"), false) || ShowsLogin(processes[p.Id], visibleApps))
                windows.Add(p);
        }
        // The standard launch does not create an instance record.
        processes[1] = current != 0 && !extra.Contains(current) ? current :
            visibleApps.Value.FirstOrDefault(pid => !extra.Contains(pid));
        int index = windows.FindIndex(w => current != 0 && processes[w.Id] == current);
        if (index >= 0) {
            Sender = windows[index];
            SenderPid = current;
            SenderStamp = ChatRoute.Stamp(Path.Combine(Sender.Home, "auth.json"));
        }
        ShowPage(Math.Max(0, index) / PageSize);
    }

    // Closing a sign-in screen can leave a tray process running. It isn't
    // a saved account and shouldn't displace an actual choice on the first page.
    bool ShowsLogin(int pid, Lazy<List<int>> visible) {
        return pid != 0 && (pid == target || visible.Value.Contains(pid));
    }

    internal int IndexOf(int id) { return windows.FindIndex(w => w.Id == id); }
    internal int Count { get { return windows.Count; } }

    internal void ShowPage(int page) {
        if (page < 0 || page >= Pages) throw new ArgumentOutOfRangeException("page");
        Clear();
        try {
            Page = page;
            foreach (var p in windows.Skip(page * PageSize).Take(PageSize))
                Rows.Add(new Row(p, processes[p.Id], target, cards, main));
        } catch { Clear(); throw; }
    }

    void Clear() {
        foreach (var row in Rows) row.Dispose();
        Rows.Clear();
    }
    public void Dispose() { Clear(); }
}

// A null row explicitly requests a fresh sign-in. A null choice means no pending launch.
internal sealed class WindowChoice {
    internal readonly CornerWindows.Row Row;
    internal WindowChoice(CornerWindows.Row row) { Row = row; }
    internal int Id { get { return Row == null ? 0 : Row.Window.Id; } }
    internal SavedLaunch Ticket { get { return Row == null ? null : Row.Ticket; } }
    internal string Title { get { return Row == null ? "Другой аккаунт" : Row.Title; } }
    internal string ActionText { get { return Row == null ? "Перейти ко входу" : "Открыть"; } }
    internal string Note {
        get {
            if (Row == null) return "Войдите в ChatGPT в новом окне. Проверьте, какой аккаунт выбран в браузере.";
            if (Ticket != null && Ticket.FirstUse)
                return "Файл входа переместится в отдельную папку в DesktopLogins. Основной вход сохранится.";
            return "Профиль откроется в отдельном окне. Текущий сеанс останется открыт.";
        }
    }
    internal void Validate() { if (Row != null) Row.ValidateLaunch(); }
}
