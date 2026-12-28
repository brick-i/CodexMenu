using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Runs in the user's session. Standalone settings and terminal actions still share the switch lock.
internal sealed class CornerSession : IDisposable {
    // Keep the 2.2 session key so updating never starts two overlays.
    const string StateName = @"Local\CodexMenu_Corner_22";
    readonly EventWaitHandle showing;
    readonly CornerHost host = new CornerHost();
    readonly CornerForm form;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 500 };
    readonly WindowEvents events;
    readonly CornerPresence presence = new CornerPresence();
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    ThemeMonitor theme = new ThemeMonitor();
    int themeProcess;
    readonly NotifyIcon tray;
    readonly Icon icon;
    readonly ContextMenuStrip menu;
    Font menuFont;
    readonly ToolStripMenuItem move;
    bool left, busy, stopping, lostFocus, opening;

    // One bit for diagnostics, with no window titles, account data, log file or IPC commands.
    internal static int Status() {
        try {
            using (var state = EventWaitHandle.OpenExisting(StateName)) return state.WaitOne(0) ? 0 : 2;
        } catch (WaitHandleCannotBeOpenedException) { return 3; }
          catch (UnauthorizedAccessException) { return 4; }
    }

    internal static void Run() {
        bool first;
        using (var running = new EventWaitHandle(false, EventResetMode.ManualReset, StateName, out first)) {
            if (!first) {
                MessageBox.Show("Codex Menu уже запущен. Перейдите в основное окно ChatGPT или откройте меню значка Codex Menu в трее.",
                                "Codex Menu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (var session = new CornerSession(running)) {
                session.Tick();
                session.timer.Start();
                Application.Run();
            }
        }
    }

    CornerSession(EventWaitHandle state) {
        showing = state;
        left = CornerOptions.IsLeft(Installer.Local);
        form = new CornerForm(() => new CornerAccounts(new Slots(Slots.Root()), Profile.Folder),
                              Switch, Settings, Options);
        form.Popup.LoadWindows = () => new CornerWindows(new WindowProfiles(), host.TargetProcess, Profile.Folder);
        form.Popup.OpenWindow = OpenWindow;
        form.Popup.CopyChats = CopyChats;
        form.VisibleChanged += (s, e) => {
            if (form.Visible) showing.Set(); else showing.Reset();
        };
        menu = new ContextMenuStrip { ShowImageMargin = false, Renderer = new CornerMenuRenderer() };
        var picker = menu.Items.Add("Новое окно…", null, (s, e) => PickWindow());
        var legacy = menu.Items.Add("Смена входа с перезапуском…", null, (s, e) => {
            if (!busy && !opening && form.Visible) {
                lostFocus = false;
                form.Popup.OpenLegacy();
            }
        });
        menu.Items.Add("Настроить аккаунты…", null, (s, e) => Settings());
        move = new ToolStripMenuItem();
        move.Click += (s, e) => MoveSide();
        menu.Items.Add(move);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Закрыть Codex Menu", null, (s, e) => Stop());
        menu.Opening += (s, e) => {
            e.Cancel = busy || stopping || opening;
            picker.Text = form.Visible ? "Аккаунты" : "Новое окно…";
            legacy.Visible = form.Visible;
            move.Text = left ? "Переместить вправо" : "Переместить влево";
        };
        form.ContextMenuStrip = menu;
        icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray = new NotifyIcon {
            Text = "Codex Menu · Аккаунты", Icon = icon ?? SystemIcons.Application, ContextMenuStrip = menu, Visible = true
        };
        tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Options(); };
        events = new WindowEvents(form, Tick);
        form.Popup.Deactivate += (s, e) => { if (!busy && !stopping) { lostFocus = true; events.Request(); } };
        menu.Closed += (s, e) => events.Request();
        timer.Tick += (s, e) => { RefreshTheme(); Tick(); };
        theme.Refresh();
        form.ApplyTheme();
        StyleMenu();
    }

    void StyleMenu() {
        var style = CodexTheme.Current;
        var previous = menuFont;
        menuFont = style.FontAt(style.Size * Ui.S(100) / 100f, false);
        menu.Font = menuFont;
        menu.BackColor = style.Surface;
        menu.ForeColor = style.Ink;
        foreach (ToolStripItem item in menu.Items) {
            if (item is ToolStripMenuItem) item.Padding = new Padding(6, 5, 6, 5);
        }
        if (previous != null) previous.Dispose();
    }

    void RefreshTheme() {
        if (stopping || busy || menu.Visible || !theme.Refresh()) return;
        form.ApplyTheme();
        StyleMenu();
    }

    void Tick() {
        if (stopping || busy || menu.Visible) return;
        Rectangle bounds;
        int dpi;
        bool changed;
        bool found = host.TryRead(form.Handle, form.Popup.IsHandleCreated ? form.Popup.Handle : IntPtr.Zero,
                                  out bounds, out dpi, out changed);
        bool leaving = events.Leaving != IntPtr.Zero && events.Leaving == host.Target;
        if (presence.Hold(host.NoForeground && !leaving, form.Visible, clock.ElapsedMilliseconds)) {
            timer.Interval = 20;
            return;
        }
        events.Follow(host.Target, host.TargetProcess);
        // A foreground event can precede a restored window's first valid client rectangle.
        timer.Interval = !found && events.JustActivated ? 16 :
                         events.Listening && (!found || events.Tracking) ? 500 : 32;
        if (!found || leaving) {
            form.Dismiss();
            lostFocus = false;
            return;
        }
        // A click on our own button belongs to Toggle, even if Windows has already
        // delivered Deactivate for the popup. Do not also process it as an outside click.
        if (changed || (lostFocus && !host.PopupActive && !form.Bounds.Contains(Cursor.Position)))
            form.Popup.Dismiss();
        lostFocus = false;
        if (themeProcess != host.TargetProcess) {
            themeProcess = host.TargetProcess;
            try {
                var active = new WindowProfiles().ForProcess(themeProcess);
                theme = new ThemeMonitor(System.IO.Path.Combine(active.Home, "config.toml"));
            } catch (Exception) { theme = new ThemeMonitor(); }
            RefreshTheme();
        }
        form.Follow(bounds, dpi, left);
        if (!form.Visible) form.Show();
    }

    // The standalone chooser is only needed when the tray has no visible host.
    void PickWindow() {
        if (busy || stopping || opening) return;
        if (form.Visible) {
            lostFocus = false;
            form.Popup.OpenList();
            return;
        }
        busy = true;
        int id, pid;
        SavedLaunch ticket;
        try {
            using (var accounts = new CornerWindows(new WindowProfiles(), 0, Profile.Folder))
            using (var picker = new AccountPicker(accounts, null)) {
                if (picker.ShowDialog() != DialogResult.OK) return;
                id = picker.SelectedId;
                pid = picker.SelectedPid;
                ticket = picker.Ticket;
            }
        } catch (Exception ex) { Notify(ex); return; }
        finally { busy = false; events.Request(); }
        OpenWindow(id, pid, ticket);
    }

    async void OpenWindow(int id, int processId, SavedLaunch ticket) {
        if (busy || stopping || opening) return;
        opening = true;
        try {
            var profiles = new WindowProfiles();
            if (processId != 0) {
                if (profiles.ForProcess(processId).Id != id)
                    throw new System.IO.IOException("Список окон изменился. Откройте его заново.");
                WindowRuntime.Activate(processId);
                form.Popup.Dismiss();
                return;
            }
            form.Popup.Dismiss();
            form.StatusText = "Запуск…";
            form.Enabled = false;
            tray.Text = "Codex Menu · Запуск окна…";
            await Task.Run(() => WindowRuntime.Open(profiles, id, ticket));
            themeProcess = 0;
        } catch (Exception ex) { form.Popup.Dismiss(); Notify(ex); }
        finally {
            form.StatusText = null;
            form.Enabled = true;
            tray.Text = "Codex Menu · Аккаунты";
            opening = false;
            events.Request();
        }
    }

    async void CopyChats(ChatRoute route, ChatEntry[] chats) {
        if (busy || stopping || opening || chats.Length == 0) return;
        opening = true;
        int completed = 0;
        try {
            form.StatusText = chats.Length == 1 ? "Копирую…" : "Чаты 0/" + chats.Length;
            form.Enabled = false;
            tray.Text = "Codex Menu · Копирование чатов";
            await Task.Run(() => ChatTransfer.Copy(route, chats, n => {
                completed = n;
                form.Invoke((Action)(() => {
                    form.StatusText = n < chats.Length ? "Чаты " + n + "/" + chats.Length :
                        route.Opens && !route.FirstUse ? "Запуск…" : "Готово";
                    tray.Text = "Codex Menu · Скопировано " + n + " из " + chats.Length;
                }));
            }));
            tray.ShowBalloonTip(5000, "Codex Menu", "Скопировано чатов — " + completed +
                ". Найдите их по слову «Копия» в другом профиле.", ToolTipIcon.Info);
            themeProcess = 0;
        } catch (Exception ex) {
            string note = ex is System.IO.IOException ? ex.Message : "Не удалось завершить копирование.";
            Notify(new System.IO.IOException(note + "\n\nПодтверждено копий — " + completed + " из " + chats.Length +
                ". Проверьте другой профиль перед повтором. Оригиналы сохранены."));
        } finally {
            form.StatusText = null;
            form.Enabled = true;
            tray.Text = "Codex Menu · Аккаунты";
            opening = false;
            events.Request();
        }
    }

    void Options() {
        if (!busy && !stopping) menu.Show(Cursor.Position);
    }
    void MoveSide() {
        if (busy) return;
        form.Popup.Dismiss();
        try { CornerOptions.Save(Installer.Local, !left); left = !left; events.Request(); }
        catch (Exception ex) { Notify(ex); }
    }

    static Mutex TakeLock() {
        bool first;
        var mutex = new Mutex(true, Program.SwitchLock, out first);
        if (first) return mutex;
        mutex.Dispose();
        throw new InvalidOperationException("Закройте окно настройки Codex Menu или дождитесь окончания переключения.");
    }
    static void Notify(Exception error) {
        MessageBox.Show(error.Message, "Codex Menu", MessageBoxButtons.OK,
                        error is OperationCanceledException ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    void Settings() {
        if (busy || stopping) return;
        busy = true;
        form.Dismiss();
        try {
            using (var mutex = TakeLock()) {
                try { using (var desktop = new Desktop(Profile.Folder, Slots.Root)) desktop.ShowDialog(); }
                finally { mutex.ReleaseMutex(); }
            }
        } catch (Exception ex) { Notify(ex); }
        finally { busy = false; events.Request(); }
    }

    async void Switch(CornerAccounts accounts, int target) {
        if (busy || stopping) return;
        busy = true;
        try {
            using (var mutex = TakeLock()) {
                try {
                    var row = accounts.Validate(target);
                    var slots = accounts.Slots;
                    int old = accounts.Current;
                    bool saved = row.Saved;
                    form.Dismiss();
                    tray.Text = "Codex Menu · Переключение…";
                    Func<string, bool> ask = message => (bool)form.Invoke((Func<bool>)(() => Worker.ConfirmClose(null, message)));
                    await Task.Run(() => Worker.Change(slots, old, target, saved, message => {}, ask));
                } finally { mutex.ReleaseMutex(); }
            }
        } catch (Exception ex) { form.Dismiss(); Notify(ex); }
        finally { tray.Text = "Codex Menu · Аккаунты"; busy = false; events.Request(); }
    }

    void Stop() {
        if (busy || opening) return;
        stopping = true;
        timer.Stop();
        tray.Visible = false;
        form.Dismiss();
        Application.ExitThread();
    }

    public void Dispose() {
        stopping = true;
        events.Dispose();
        timer.Dispose();
        tray.Dispose();
        menu.Dispose();
        if (menuFont != null) menuFont.Dispose();
        form.Dispose();
        if (icon != null) icon.Dispose();
    }
}
