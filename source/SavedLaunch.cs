using System;
using System.Globalization;
using System.IO;

// A ticket covers just one inactive slot. It contains filesystem metadata, never
// a username, token, or any of the contents of an account file.
internal sealed class SavedLaunch {
    internal readonly int Slot;
    internal readonly string Stamp;
    internal readonly bool FirstUse;
    SavedLaunch(int n, string key, bool migrate) { Slot = n; Stamp = key; FirstUse = migrate; }

    internal static SavedLaunch Inspect(Slots slots, int slot) {
        if (slots.Pending || slots.Current() == slot) throw Changed();
        string path = slots.FileFor(slot);
        string identity = Slots.Identity(path);
        if (identity == "-") throw Changed();
        var info = new FileInfo(path);
        string stamp = String.Join("/", slots.Current().ToString(CultureInfo.InvariantCulture), identity,
            info.LastWriteTimeUtc.Ticks.ToString("X"), info.Length.ToString("X"));
        return new SavedLaunch(slot, stamp, path == slots.FlatFile(slot));
    }
    static IOException Changed() {
        return new IOException("Сохранённый вход изменился. Откройте список аккаунтов заново.");
    }

    internal void Validate(Slots slots) {
        if (Inspect(slots, Slot).Stamp != Stamp) throw Changed();
    }

    internal WindowProfile Prepare(WindowProfiles profiles) {
        var main = new Slots(profiles.MainHome);
        Validate(main);
        var p = profiles.SavedProfile(Slot);
        Files.CheckFolders(p.Root);
        if (!Directory.Exists(p.Root)) WindowProfiles.Initialize(p);
        p.Check();
        return p;
    }

    // Only the package worker calls this, after Windows accepts the request and
    // the installed executable has been located. A rename on the same volume
    // preserves the file and its ACL. The main account is never a source.
    internal static void Start(WindowProfiles profiles, WindowProfile p, string expected, Action launch) {
        if (!p.Saved) throw Changed();
        var main = new Slots(profiles.MainHome);
        using (main.Lock()) {
            int n = -p.Id;
            var target = profiles.SavedProfile(n);
            if (target.Root != p.Root || target.Home != p.Home) throw Changed();
            target.Check();
            if (p.Running() != 0) throw Changed();
            var ticket = Inspect(main, n);
            if (ticket.Stamp != expected) throw Changed();
            string origin = main.FlatFile(n);
            string destination = Path.Combine(target.Home, "auth.json");
            if (ticket.FirstUse) {
                if (Files.Present(destination, false)) throw Changed();
                File.Move(origin, destination);
            }
            try {
                ticket.Validate(main);
                launch();
            } catch {
                // A failed process creation can be undone. Never roll back a
                // running process or overwrite a concurrent sign-in change.
                if (ticket.FirstUse && p.Running() == 0 && !Files.Present(origin, false) &&
                    !main.Pending && main.Current() != n && Inspect(main, n).Stamp == ticket.Stamp)
                    File.Move(destination, origin);
                throw;
            }
        }
    }
}
