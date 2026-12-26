using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

// A snapshot belongs to one open menu. Never keep a sign-in or its contents here.
internal sealed class CornerAccounts : IDisposable {
    internal sealed class Row : IDisposable {
        internal readonly Profile Card;
        internal readonly bool Current, Saved;
        internal Bitmap Photo;
        internal int Number { get { return Card.Number; } }
        internal string Title {
            get {
                if (!Saved) return Current ? "Нет активного входа" : "Добавить аккаунт";
                return Card.Name;
            }
        }
        internal string Detail {
            get {
                if (!Saved) return Current ? "Войдите в Codex" : "Вход после перезапуска";
                string label = Card.DisplayLabel;
                if (Current) return "Текущий аккаунт";
                return label == "Локальный " + Number ? "Слот " + Number : label;
            }
        }
        internal Row(Profile card, bool current, bool saved) {
            Card = card;
            Current = current;
            Saved = saved;
            if (saved) Photo = card.Photo();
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

    internal readonly Slots Slots;
    internal readonly List<Row> Rows = new List<Row>();
    internal readonly int Current, SavedCount;
    readonly string stamp;

    internal CornerAccounts(Slots slots, string cards) {
        Slots = slots;
        if (slots.Pending) throw new IOException("Смена прервалась. Откройте настройки и нажмите «Восстановить».");
        stamp = slots.ProfileStamp();
        Current = slots.Current();
        int empty = 0;
        try {
            for (int n = 1; n <= Slots.Count; n++) {
                bool saved = slots.Exists(n);
                if (saved) SavedCount++;
                if (!saved && n != Current) {
                    if (empty == 0) empty = n;
                    continue;
                }
                Rows.Add(new Row(Profile.Load(n, cards, slots), n == Current, saved));
            }
            // Only offer the next free slot. Keep the actual slot number, even with holes.
            if (empty != 0 && slots.Exists(Current))
                Rows.Add(new Row(new Profile(empty, cards), false, false));
            CheckUnchanged();
        } catch { Dispose(); throw; }
    }

    internal Row Get(int number) {
        return Rows.Find(row => row.Number == number);
    }

    internal void CheckUnchanged() {
        if (stamp == "!" || Slots.ProfileStamp() != stamp || Slots.Pending || Slots.Current() != Current)
            throw new IOException("Список аккаунтов изменился. Откройте его заново.");
    }

    internal Row Validate(int number) {
        CheckUnchanged();
        Row row = Get(number);
        if (row == null || row.Current || row.Saved != Slots.Exists(number))
            throw new IOException("Выберите другой аккаунт.");
        Slots.Check(number);
        return row;
    }

    public void Dispose() {
        foreach (var row in Rows) row.Dispose();
    }
}

internal static class CornerOptions {
    const string FileName = "corner-side.txt";
    internal static bool IsLeft(string folder) {
        try {
            Files.CheckFolders(folder);
            string file = Path.Combine(folder, FileName);
            return Files.Present(file, false) && Files.ReadSmall(file, 16).Trim() == "left";
        } catch (IOException) { return false; }
          catch (UnauthorizedAccessException) { return false; }
    }

    internal static void Save(string folder, bool left) {
        Files.CheckFolders(folder);
        Directory.CreateDirectory(folder);
        Files.WriteText(Path.Combine(folder, FileName), left ? "left" : "right", true);
    }
}
