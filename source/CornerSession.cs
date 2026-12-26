using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Runs in the user's session. Standalone settings and terminal actions still share the switch lock.
internal sealed class CornerSession : IDisposable {
    const string StateName = @"Local\CodexMenu_Corner_22";
    readonly EventWaitHandle showing;
    readonly CornerHost host = new CornerHost();
    readonly CornerForm form;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 120 };
    readonly NotifyIcon tray;
    readonly Icon icon;
    readonly ContextMenuStrip menu;
    readonly ToolStripMenuItem move;
    bool left, busy, stopping, reset;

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
        form.VisibleChanged += (s, e) => {
            if (form.Visible) showing.Set(); else showing.Reset();
        };
        menu = new ContextMenuStrip { ShowImageMargin = false };
        menu.Items.Add("Настроить аккаунты…", null, (s, e) => Settings());
        move = new ToolStripMenuItem();
        move.Click += (s, e) => MoveSide();
        menu.Items.Add(move);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Закрыть Codex Menu", null, (s, e) => Stop());
        menu.Opening += (s, e) => {
            e.Cancel = busy || stopping;
            move.Text = left ? "Переместить вправо" : "Переместить влево";
        };
        form.ContextMenuStrip = menu;
        icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        tray = new NotifyIcon {
            Text = "Codex Menu · Аккаунты", Icon = icon ?? SystemIcons.Application, ContextMenuStrip = menu, Visible = true
        };
        tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Options(); };
        form.Deactivate += (s, e) => { if (!busy) reset = true; };
        timer.Tick += (s, e) => Tick();
    }

    void Tick() {
        if (stopping || busy || menu.Visible) return;
        Rectangle bounds;
        int dpi;
        bool changed;
        if (reset) {
            reset = false;
            form.Dismiss();
        }
        if (!host.TryRead(form.IsHandleCreated ? form.Handle : IntPtr.Zero, out bounds, out dpi, out changed)) {
            form.Dismiss();
            timer.Interval = 250;
            return;
        }
        if (changed) form.Dismiss();
        timer.Interval = 100;
        form.Follow(bounds, dpi, left);
        if (!form.Visible) form.Show();
    }

    void Options() {
        if (!busy && !stopping) menu.Show(Cursor.Position);
    }
    void MoveSide() {
        if (busy) return;
        form.Dismiss();
        try { CornerOptions.Save(Installer.Local, !left); left = !left; }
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
        finally { busy = false; }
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
        finally { tray.Text = "Codex Menu · Аккаунты"; busy = false; }
    }

    void Stop() {
        if (busy) return;
        stopping = true;
        timer.Stop();
        tray.Visible = false;
        form.Dismiss();
        Application.ExitThread();
    }

    public void Dispose() {
        stopping = true;
        timer.Dispose();
        tray.Dispose();
        menu.Dispose();
        form.Dispose();
        if (icon != null) icon.Dispose();
    }
}
