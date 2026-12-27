using System;
using System.IO;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Program {
    internal const string SwitchLock = @"Local\CodexLocalSwitcher_01";
    [STAThread] static void Main(string[] args) {
        string entry = Path.GetFileName(Application.ExecutablePath);
        bool corner = entry.Equals("CodexMenu.exe", StringComparison.OrdinalIgnoreCase);
        if (corner && args.Length > 0 && args[0] == "--profile-worker") {
            Environment.ExitCode = WindowRuntime.PackageWorker(args);
            return;
        }
        if (corner && args.Length == 1 && args[0] == "--status") {
            Environment.ExitCode = CornerSession.Status();
            return;
        }
        if (corner) CornerHost.UseMonitorDpi();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try {
            if (corner && args.Length == 1 && args[0] == "--new-window") {
                var profiles = new WindowProfiles();
                new ThemeMonitor().Refresh();
                using (var accounts = new CornerWindows(profiles, 0, Profile.Folder))
                using (var picker = new AccountPicker(accounts, null)) {
                    if (picker.ShowDialog() != DialogResult.OK) return;
                    if (picker.SelectedPid != 0) WindowRuntime.Activate(picker.SelectedPid);
                    else WindowRuntime.Open(profiles, picker.SelectedId, picker.Ticket);
                }
                return;
            }
            if (corner) { CornerSession.Run(); return; }
            bool first;
            using (var mutex = new Mutex(true, SwitchLock, out first)) {
                if (!first) {
                    MessageBox.Show("Уже открыто окно Codex Menu. Закройте его или предыдущий переключатель в трее.", "Codex Menu");
                    return;
                }
                if (entry.Equals("Apply.exe", StringComparison.OrdinalIgnoreCase))
                    Worker.Apply();
                else {
                    new ThemeMonitor().Refresh();
                    using (var desktop = new Desktop(Profile.Folder, Slots.Root)) Application.Run(desktop);
                }
            }
        } catch (Exception ex) { MessageBox.Show(ex.Message, "Codex Menu", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}

internal sealed class Desktop : ScreenForm {
    readonly AccountRow[] rows = new AccountRow[Slots.Count];
    readonly ActionButton[] edits = new ActionButton[Slots.Count];
    readonly ActionButton refresh, project, recovery;
    readonly Label hint;
    readonly string folder;
    readonly Func<string> getRoot;
    string lastProject = "";
    bool busy;
    Slots slots;
    CancellationTokenSource avatars;
    readonly System.Windows.Forms.Timer updates = new System.Windows.Forms.Timer { Interval = 2400 };
    string stamp;

    public Desktop(string cards, Func<string> root) : base("Управление аккаунтами", 536, 568) {
        StartPosition = FormStartPosition.CenterScreen;
        folder = cards;
        getRoot = root;
        LabelAt("Codex Menu", 74, 23, 254, 42, 26, true, Ui.Ink);
        hint = LabelAt("", 24, 78, 488, 44, 14, false, Ui.Sub);
        for (int i = 0; i < rows.Length; i++) {
            int index = i, y = 124 + i * 82;
            rows[i] = new AccountRow { Bounds = Ui.R(24, y, 488, 72) };
            rows[i].Click += (s, e) => Choose(index);
            Controls.Add(rows[i]);
            edits[i] = ButtonAt("Изменить карточку " + (i + 1), 443, 17, 38, 38, Kind.Edit, () => Edit(index));
            rows[i].Controls.Add(edits[i]);
            Tips.SetToolTip(edits[i], "Изменить имя, подпись и фото");
        }
        project = ButtonAt("Настроить", 380, 491, 132, 44, Kind.Main, Projects);
        refresh = ButtonAt("Обновить", 472, 23, 40, 40, Kind.Refresh, () => Reload(true));
        recovery = ButtonAt("Восстановить", 310, 24, 154, 38, Kind.Normal, () => Switch(0));
        Tips.SetToolTip(refresh, "Обновить профили ChatGPT и статусы (F5)");
        FormClosing += (s, e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        Activated += (s, e) => { if (!busy) Reload(); };
        updates.Tick += (s, e) => {
            if (!busy && Visible && Enabled && WindowState != FormWindowState.Minimized &&
                slots != null && stamp != slots.ProfileStamp()) Reload();
        };
        Shown += (s, e) => { if (avatars == null) Reload(); updates.Start(); };
        FormClosed += (s, e) => CancelPhotos();
        Reload();
    }

    protected override void PaintSurface(Graphics g) {
        Brand.Draw(g, Ui.R(24, 23, 42, 42), CodexTheme.Current.Accent, CodexTheme.Current.AccentInk);
        using (var pen = new Pen(Ui.Edge)) g.DrawLine(pen, Ui.S(24), Ui.S(467), Ui.S(512), Ui.S(467));
        Ui.Box(g, Ui.R(24, 491, 44, 44), 12, Ui.Tile, Ui.Edge);
        Ui.Glyph(g, "folder", Ui.S(46), Ui.S(513), Ui.Accent);
        Ui.Text(g, "Действие в проекте", Ui.R(82, 487, 278, 26), Ui.Ink, 16, true, false);
        Ui.Text(g, "Смена аккаунта из терминала Codex", Ui.R(82, 514, 292, 22), Ui.Sub, 13, false, false);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        if (!busy) {
            if (key == Keys.F5) { Reload(true); return true; }
            if (key == Keys.Escape) { Close(); return true; }
            int i = key >= Keys.NumPad1 && key <= Keys.NumPad4 ? key - Keys.NumPad1 : key - Keys.D1;
            if (i >= 0 && i < rows.Length && rows[i].Enabled) { Choose(i); return true; }
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    void CancelPhotos() {
        if (avatars == null) return;
        avatars.Cancel();
        avatars.Dispose();
        avatars = null;
    }

    protected override void Dispose(bool disposing) {
        if (disposing) { updates.Dispose(); CancelPhotos(); }
        base.Dispose(disposing);
    }

    async void Fetch(AccountRow row, Profile card, bool force, CancellationToken token) {
        bool ok = await Task.Run(() => card.Avatar.Update(force, token));
        if (token.IsCancellationRequested || IsDisposed || row.Card != card) return;
        if (ok) row.ReloadPhoto();
        else if (card.Avatar.Problem != null) Tips.SetToolTip(row, card.Avatar.Problem);
    }

    void Reload(bool force = false) {
        CancelPhotos();
        if (Visible && IsHandleCreated) avatars = new CancellationTokenSource();
        int active = 0;
        bool[] found = new bool[rows.Length];
        recovery.Visible = false;
        hint.ForeColor = Ui.Sub;
        slots = null;
        try {
            slots = new Slots(getRoot());
            stamp = slots.ProfileStamp();
            if (slots.Pending) {
                hint.Text = "Предыдущая смена прервалась. Восстановите вход перед продолжением.";
                hint.ForeColor = Ui.Gold;
                recovery.Visible = true;
            } else {
                int current = slots.Current();
                for (int i = 0; i < found.Length; i++) found[i] = slots.Exists(i + 1);
                active = current;
                hint.Text = found[current - 1] ? "Выберите аккаунт мышью или клавишами 1–4."
                                                : "Войдите в Codex или выберите сохранённый аккаунт.";
            }
        } catch (Exception ex) {
            hint.Text = ex.Message;
            hint.ForeColor = Ui.Gold;
        }
        Tips.SetToolTip(hint, hint.Text);
        for (int i = 0; i < rows.Length; i++) {
            var profile = Profile.Load(i + 1, folder, active == 0 ? null : slots);
            bool current = i + 1 == active;
            rows[i].Set(profile, current, found[i], active != 0);
            rows[i].Enabled = true;
            edits[i].BackColor = rows[i].Fill;
            string action = current ? "Изменить карточку" : found[i] ? "Переключиться" : "Войти в новый аккаунт";
            Tips.SetToolTip(rows[i], profile.Warning ?? (action + " (" + (i + 1) + ")\n" + profile.Name + " · " + profile.DisplayLabel));
            if (avatars != null && profile.Avatar != null) Fetch(rows[i], profile, force, avatars.Token);
        }
    }

    void Edit(int i) {
        if (busy) return;
        using (var editor = new CardEditor(rows[i].Card, slots)) editor.ShowDialog(this);
        Reload();
    }

    void Choose(int i) {
        if (busy || !rows[i].Enabled || !Array.Exists(rows, row => row.Current)) return;
        if (rows[i].Current) Edit(i);
        else Switch(i + 1);
    }

    void Projects() {
        using (var dialog = new ProjectDialog(lastProject)) {
            dialog.ShowDialog(this);
            lastProject = dialog.SelectedPath;
        }
    }

    async void Switch(int n) {
        if (busy) return;
        try {
            busy = true;
            Slots selected = slots;
            int old = 0;
            bool saved = false;
            string title = "Восстановить вход?";
            string body = "Программа проверит журнал и файлы незавершённого переключения.";
            if (n != 0) {
                if (selected.ProfileStamp() != stamp) throw new IOException("Список аккаунтов изменился. Повторите выбор.");
                selected.Check(n);
                old = selected.Current();
                if (!rows[old - 1].Current) throw new IOException("Активный вход изменился. Повторите выбор.");
                saved = selected.Exists(n);
                title = "Выбрать аккаунт " + n + " «" + rows[n - 1].Card.Name + "»?";
                body = "Сейчас выбран аккаунт " + old + " «" + rows[old - 1].Card.Name + "».";
                if (!saved) body += "\nПосле перезапуска потребуется войти в новый аккаунт.";
            }
            string prompt = title + "\n\n" + body + "\n\nСохраните работу. Codex и ChatGPT закроются. Задачи могут прерваться." +
                            "\nДля принудительного завершения потребуется отдельное согласие.";
            if (MessageBox.Show(this, prompt, "Codex Menu", MessageBoxButtons.YesNo,
                                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            CancelPhotos();
            foreach (Control control in Controls) if (control is Button) control.Enabled = false;
            hint.ForeColor = Ui.Accent;
            Action<string> status = message => Invoke((Action)(() => hint.Text = message));
            Func<string, bool> ask = message => (bool)Invoke((Func<bool>)(() => Worker.ConfirmClose(this, message)));
            await Task.Run(() => Worker.Change(selected, old, n, saved, status, ask));
            busy = false;
            Close();
        } catch (Exception ex) { Error(ex); }
        finally {
            busy = false;
            if (!IsDisposed) {
                foreach (Control control in Controls) if (control is Button) control.Enabled = true;
                Reload();
            }
        }
    }

}
