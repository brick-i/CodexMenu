using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

// An immutable route is bound to the two login files seen when the menu opened.
// Only file identity and metadata are compared. Never read or duplicate credentials.
internal sealed class ChatRoute {
    internal readonly WindowProfile Sender, Recipient;
    internal readonly int SenderPid, RecipientPid;
    internal readonly string Name;
    internal readonly SavedLaunch Ticket;
    readonly string sourceStamp, targetStamp;
    internal bool FirstUse { get { return Ticket != null && Ticket.FirstUse; } }
    internal bool Opens { get { return RecipientPid == 0; } }

    internal static string Stamp(string path) {
        Files.CheckFolders(Path.GetDirectoryName(path));
        if (!Files.Present(path, false)) return null;
        var file = new FileInfo(path);
        return Slots.Identity(path) + "/" + file.LastWriteTimeUtc.Ticks.ToString("X") + "/" + file.Length.ToString("X");
    }
    internal ChatRoute(CornerWindows windows, CornerWindows.Row row) {
        if (!windows.CanCopy || !windows.Rows.Contains(row) || row.Current || !row.SignedIn ||
            row.LoginStamp == null || windows.Sender.Id == row.Window.Id)
            throw new IOException("Выберите другой аккаунт, в котором уже выполнен вход.");
        Sender = windows.Sender;
        SenderPid = windows.SenderPid;
        Recipient = row.Window;
        RecipientPid = row.ProcessId;
        Ticket = row.Ticket;
        Name = row.Title;
        sourceStamp = windows.SenderStamp;
        targetStamp = row.LoginStamp;
        if (String.Equals(Sender.Home, Recipient.Home, StringComparison.OrdinalIgnoreCase) || sourceStamp == targetStamp)
            throw new IOException("Укажите другой профиль.");
    }

    internal void Validate(WindowProfiles profiles, bool migrated) {
        if (!Sender.Primary) Sender.Check();
        if (Stamp(Path.Combine(Sender.Home, "auth.json")) != sourceStamp) throw Changed();
        if (FirstUse && !migrated) {
            var slots = new Slots(profiles.MainHome);
            Ticket.Validate(slots);
            if (Stamp(slots.FlatFile(Ticket.Slot)) != targetStamp) throw Changed();
        } else {
            if (!Recipient.Primary) Recipient.Check();
            if (Stamp(Path.Combine(Recipient.Home, "auth.json")) != targetStamp) throw Changed();
        }
    }
    static IOException Changed() {
        return new IOException("Вход в одном из профилей изменился. Откройте список аккаунтов заново.");
    }
}

internal static class ChatTransfer {
    internal static List<ChatEntry> List(ChatRoute route, CancellationToken token) {
        var profiles = new WindowProfiles();
        route.Validate(profiles, false);
        string cli = ChatServer.InstalledCli(route.SenderPid);
        using (var server = new ChatServer(cli, route.Sender.Home, token)) {
            var list = ChatHistory.List(server);
            route.Validate(profiles, false);
            return list;
        }
    }

    internal static void Copy(ChatRoute route, ChatEntry[] selection, Action<int> progress) {
        var profiles = new WindowProfiles();
        string cli = ChatServer.InstalledCli(route.SenderPid);
        Copy(profiles, cli, route, selection, progress,
            () => WindowRuntime.Open(profiles, route.Recipient.Id, route.Ticket));
    }

    internal static void Copy(WindowProfiles profiles, string cli, ChatRoute route, ChatEntry[] selection,
                              Action<int> progress, Action launch) {
        if (selection.Length == 0 || selection.Select(c => c.Id).Distinct().Count() != selection.Length)
            throw new IOException("Выберите чаты для копирования.");
        route.Validate(profiles, false);
        using (var server = new ChatServer(cli, route.Sender.Home, CancellationToken.None)) {
            // Recheck account visibility just before reading selected content.
            var available = ChatHistory.List(server).ToDictionary(c => c.Id);
            if (selection.Any(c => !available.ContainsKey(c.Id)))
                throw new IOException("Список чатов изменился. Выберите чаты заново.");
            // A legacy slot has no destination home until the confirmed launch
            // creates one. All other closed profiles get the copies before startup.
            if (route.FirstUse) launch();
            bool acquired;
            using (var gate = new Mutex(true, Program.SwitchLock, out acquired)) {
                if (!acquired) throw new IOException("Сначала закройте настройщик или дождитесь окончания смены входа.");
                try {
                    Action check = () => route.Validate(profiles, true);
                    int done = 0;
                    foreach (var choice in selection) {
                        check();
                        var entry = available[choice.Id];
                        int messages;
                        byte[] text = ChatHistory.Read(server, entry, out messages);
                        ChatHistory.Write(cli, route.Recipient.Home, entry, text, messages, check, CancellationToken.None);
                        progress(++done);
                    }
                } finally { gate.ReleaseMutex(); }
            }
        }
        if (route.Opens && !route.FirstUse) {
            route.Validate(profiles, true);
            launch();
        }
    }
}

// Selection lives only for the open popup. Filtering and paging never drop checked IDs.
internal sealed class ChatSelection {
    internal const int PageSize = 4;
    readonly List<ChatEntry> all;
    readonly HashSet<string> selected = new HashSet<string>();
    List<ChatEntry> matches;
    internal string Query { get; private set; }
    internal int Page { get; private set; }
    internal int Pages { get { return (matches.Count + PageSize - 1) / PageSize; } }
    internal int Count { get { return selected.Count; } }
    internal int Total { get { return all.Count; } }
    internal ChatSelection(List<ChatEntry> entries) { all = entries; Filter(""); }
    internal void Filter(string query) {
        Query = query;
        string key = query.Trim();
        matches = key.Length == 0 ? all : all.Where(c =>
            c.Title.IndexOf(key, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
            c.Detail.IndexOf(key, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
        Page = 0;
    }
    internal void Move(int delta) { Page = Math.Max(0, Math.Min(Pages - 1, Page + delta)); }
    internal ChatEntry At(int i) {
        int n = Page * PageSize + i;
        return i >= 0 && i < PageSize && n < matches.Count ? matches[n] : null;
    }
    internal bool Checked(ChatEntry chat) { return selected.Contains(chat.Id); }
    internal void Toggle(int i) {
        var entry = At(i);
        if (entry != null && !selected.Add(entry.Id)) selected.Remove(entry.Id);
    }
    internal ChatEntry[] Chosen() { return all.Where(Checked).ToArray(); }
}
