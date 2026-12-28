using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

internal static class CornerTests {
    const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
    const string Window = "Chrome_WidgetWin_1";
    static void Reject(Action action, string message, Action<bool, string> expect) {
        try { action(); }
        catch (IOException) { expect(true, message); return; }
        throw new Exception("Unexpected success: " + message);
    }

    static Rectangle Pill(CornerLayout layout) {
        Rectangle r = layout.Pill;
        r.Offset(layout.Window.Location);
        return r;
    }

    internal static void Run(string root, Action<bool, string> expect) {
        expect(CornerHost.Matches(Family, "ChatGPT", Window), "unified app");
        expect(CornerHost.Matches(Family, "Codex", Window), "earlier desktop app");
        expect(!CornerHost.Matches(Family, "ChatGPT", "ConsoleWindowClass"), "console excluded");
        expect(!CornerHost.Matches(Family, "Other", Window), "other process excluded");
        expect(!CornerHost.Matches(Family + "x", "ChatGPT", Window), "lookalike package excluded");
        expect(!CornerHost.Matches("", "ChatGPT", Window), "unpackaged application excluded");

        var screen = new Rectangle(0, 0, 1919, 1033);
        var anchor = new CornerLayout(screen, 96, false, 0);
        expect(!anchor.Compact && Rectangle.FromLTRB(1705, 930, 1906, 1011).Contains(anchor.Window),
               "pill inside requested red rectangle");
        bool fits = true, stationary = true, separate = true;
        foreach (int dpi in new[] { 96, 120, 144, 168, 192, 216, 240, 288 }) {
            foreach (bool left in new[] { true, false }) {
                foreach (var size in new[] { new Size(460, 420), new Size(840, 640), new Size(1270, 820), new Size(1920, 1040) }) {
                    var r = new Rectangle(-2100, -105, CornerLayout.Pixels(size.Width, dpi), CornerLayout.Pixels(size.Height, dpi));
                    var closed = new CornerLayout(r, dpi, left, 0);
                    foreach (var h in Enumerable.Range(1, CornerWindows.PageSize)
                             .SelectMany(n => new[] { CornerLayout.ListHeight(n), CornerLayout.ListHeight(n) + CornerWindows.Footer })
                             .Concat(new[] { CornerLayout.ConfirmHeight, CornerLayout.ConfirmHeight + 44, CornerPopup.ChatHeight })) {
                        var open = new CornerLayout(r, dpi, left, h, h == CornerPopup.ChatHeight ? CornerPopup.ChatWidth : CornerLayout.PanelWidth);
                        fits &= r.Contains(open.Window) && r.Contains(closed.Window) &&
                                open.Compact == (size.Width < 1360) && (left ? open.Window.Left < r.Left + r.Width / 2 :
                                open.Window.Right > r.Left + r.Width / 2);
                        stationary &= Pill(closed) == Pill(open);
                        separate &= !open.Panel.IntersectsWith(open.Pill);
                    }
                }
            }
        }
        expect(fits, "704 combinations of window size, monitor scale, menu height and side");
        expect(stationary && separate, "opening panel preserves button position and gap");
        string options = Path.Combine(root, "prefs");
        expect(!CornerOptions.IsLeft(options) && !Directory.Exists(options), "right corner by default, no writes");
        CornerOptions.Save(options, true);
        expect(CornerOptions.IsLeft(options), "remember left position");
        CornerOptions.Save(options, false);
        expect(!CornerOptions.IsLeft(options), "remember right position");

        string cards = Path.Combine(root, "profiles");
        var slots = new Slots(Path.Combine(root, "demo"));
        Directory.CreateDirectory(slots.dir);
        using (var state = new CornerAccounts(slots, cards)) {
            expect(state.Rows.Count == 1 && state.Get(1).Current && !state.Get(1).Saved, "signed out");
            Reject(() => state.Validate(2), "can't switch between two empty slots", expect);
        }
        string active = ChatTests.Example("\"name\":\"Ирина Демо\"");
        File.WriteAllText(slots.live, active);
        File.WriteAllText(slots.FileFor(3), ChatTests.Example("\"name\":\"Alex Test\""));
        using (var state = new CornerAccounts(slots, cards)) {
            expect(state.SavedCount == 2 && state.Rows.Count == 3, "one add row for two empty slots");
            expect(state.Get(1).Title == "Ирина Демо" && state.Get(3).Title == "Alex Test", "ChatGPT display names");
            expect(state.Validate(2) == state.Rows.Last() && !state.Get(2).Saved, "first available slot");
            expect(state.Validate(3).Saved && state.Get(3).Number == 3, "preserve noncontiguous slot ids");
            Reject(() => state.Validate(1), "active entry can't be selected again", expect);
            Reject(() => state.Validate(4), "unlisted number not selectable", expect);
            File.WriteAllText(slots.FileFor(4), "new");
            Reject(() => state.Validate(3), "stale snapshot canceled before switch", expect);
        }
        File.WriteAllText(slots.FileFor(2), "demo-2");
        using (var state = new CornerAccounts(slots, cards)) {
            expect(state.SavedCount == 4 && state.Rows.Count == 4 && state.Rows.All(x => x.Saved), "no add row when full");
        }
        File.WriteAllText(slots.pending, "invalid");
        Reject(() => { using (var state = new CornerAccounts(slots, cards)) {} }, "pending journal is never ignored", expect);
        expect(File.ReadAllText(slots.live) == active && !File.Exists(slots.marker), "view and validation leave sign-ins alone");
    }

    internal static CornerButton Find(CornerForm form, string name) {
        return form.Controls.OfType<CornerButton>().Concat(form.Popup.Controls.OfType<CornerButton>()).Single(b => b.AccessibleName.StartsWith(name, StringComparison.Ordinal));
    }
    internal static void Click(CornerForm form, string name) {
        Find(form, name).PerformClick();
        Application.DoEvents();
    }

    internal static void PressThenDismiss(CornerForm form, bool releaseFirst) {
        var button = Find(form, "Свернуть аккаунты");
        // A real press may deactivate the separate popup before MouseUp/Click is dispatched.
        // Raise the events on our own test control only. No desktop input or external windows.
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var mouse = new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0);
        button.GetType().GetMethod("OnMouseDown", flags).Invoke(button, new object[] { mouse });
        form.Popup.Dismiss();
        Application.DoEvents();
        var release = button.GetType().GetMethod("OnMouseUp", flags);
        if (releaseFirst) release.Invoke(button, new object[] { mouse });
        button.PerformClick();
        if (!releaseFirst) release.Invoke(button, new object[] { mouse });
        Application.DoEvents();
    }

    internal static void Escape(CornerForm form) { Key(form, Keys.Escape); }
    internal static void Key(CornerForm form, Keys key) {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        form.Popup.GetType().GetMethod("ProcessCmdKey", flags).Invoke(form.Popup, new object[] { new Message(), key });
        Application.DoEvents();
    }

    static bool PumpUntil(Func<bool> done) {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < 2000) {
            Application.DoEvents();
            if (!done()) Thread.Sleep(1);
        }
        return done();
    }

    // Both windows and the native test event stream belong to the isolated test process.
    static void CheckNotifications(CornerForm button, Action<bool, string> expect) {
        using (var target = new Form { StartPosition = FormStartPosition.Manual,
                ShowInTaskbar = false, Opacity = 0, Bounds = new Rectangle(-17000, -17000, 1200, 750) })
        using (var process = Process.GetCurrentProcess()) {
            target.Show();
            Application.DoEvents();
            int calls = 0;
            using (var events = new WindowEvents(button, () => calls++)) {
                events.Follow(target.Handle, process.Id);
                expect(events.Listening && events.Tracking, "WinEvent registration");
                for (int i = 0; i < 10; i++) events.Request();
                expect(calls == 0, "callbacks defer processing until after the native event");
                Application.DoEvents();
                expect(calls == 1, "one repaint for an event burst");
                calls = 0;
                var elapsed = Stopwatch.StartNew();
                target.Left += 30;
                expect(PumpUntil(() => calls > 0), "move notification delivered without polling");
                Console.WriteLine("Synthetic move notification: " + elapsed.ElapsedMilliseconds + " ms");
                target.Hide();
                expect(PumpUntil(() => events.Leaving == target.Handle), "window hide notification");
                target.Show();
                expect(PumpUntil(() => events.Leaving == IntPtr.Zero), "window restore notification");
            }
        }
    }

    // Render the actual controls, in a hidden demo form, exclusively with fake profiles.
    static void RenderPart(Form part, Rectangle frame, Graphics g, int inset) {
        using (var raw = new Bitmap(part.Width, part.Height)) {
            part.DrawToBitmap(raw, part.ClientRectangle);
            var restore = g.Save();
            g.TranslateTransform(inset + part.Left - frame.Left, inset + part.Top - frame.Top);
            g.SetClip(part.Region, System.Drawing.Drawing2D.CombineMode.Replace);
            g.DrawImageUnscaled(raw, 0, 0);
            g.Restore(restore);
        }
    }

    internal static void Render(CornerForm form, string file) {
        var frame = form.Expanded ? Rectangle.Union(form.Bounds, form.Popup.Bounds) : form.Bounds;
        int inset = form.Frame.Px(24);
        using (var picture = new Bitmap(frame.Width + 2 * inset, frame.Height + 2 * inset)) {
            using (var g = Graphics.FromImage(picture)) {
                g.Clear(CodexTheme.Current.Background);
                RenderPart(form, frame, g, inset);
                if (form.Expanded) RenderPart(form.Popup, frame, g, inset);
            }
            picture.Save(Path.Combine("obj", file + ".png"), ImageFormat.Png);
        }
    }

    internal static void Preview(string root, Action<bool, string> expect) {
        string cards = Path.Combine(root, "cards");
        var slots = new Slots(Path.Combine(root, "home"));
        Directory.CreateDirectory(slots.dir);
        string live = ChatTests.Example("\"name\":\"Ирина Демина\"");
        File.WriteAllText(slots.live, live);
        File.WriteAllText(slots.FileFor(2), ChatTests.Example("\"name\":\"Алексей Л.\""));
        File.WriteAllText(slots.FileFor(3), ChatTests.Example("\"name\":\"Даниил Орлов\""));
        new Profile(2, cards).Save("Аккаунт 2", "Студия", false, null);
        new Profile(3, cards).Save("Аккаунт 3", "Рабочий профиль", false, null);
        int selected = 0, reads = 0, options = 0;
        using (var form = new CornerForm(() => { reads++; return new CornerAccounts(slots, cards); },
               (state, n) => { selected = state.Validate(n).Number; }, () => {}, () => { options++; })) {
            var area = new Rectangle(-18000, -18000, 1919, 1033);
            form.Opacity = 0;
            form.TopMost = false;
            form.Follow(area, 96, false);
            form.Show();
            Application.DoEvents();
            expect(!form.ShowInTaskbar && !form.Expanded && reads == 0, "button alone never loads profiles");
            CheckNotifications(form, expect);
            Render(form, "corner-button");
            int hideEvents = 0, recreated = 0;
            form.VisibleChanged += (sender, args) => { if (!form.Visible) hideEvents++; };
            form.HandleDestroyed += (sender, args) => recreated++;
            IntPtr buttonHandle = Find(form, "Аккаунты").Handle;
            Rectangle fixedBounds = form.Bounds;
            Click(form, "Аккаунты");
            expect(form.Expanded && reads == 1 && !Find(form, "Ирина").Enabled, "click opens list; current disabled");
            Render(form, "corner");
            var dark = CodexTheme.Current;
            CodexTheme.Current = ThemeTests.Light();
            form.ApplyTheme();
            Render(form, "corner-light");
            expect(form.Popup.Visible && form.Popup.BackColor == CodexTheme.Current.Surface, "repaint open list on theme change");
            CodexTheme.Current = ThemeTests.Contrast();
            form.ApplyTheme();
            Render(form, "corner-contrast");
            CodexTheme.Current = dark;
            form.ApplyTheme();
            int before = reads;
            PressThenDismiss(form, false);
            expect(!form.Expanded && form.Visible && reads == before, "focus loss before release must not reopen accounts");
            Click(form, "Аккаунты");
            PressThenDismiss(form, true);
            expect(!form.Expanded && form.Visible && reads == before + 1, "late click after MouseUp must not reopen accounts");
            Click(form, "Аккаунты");
            Click(form, "Закрыть список");
            expect(!form.Expanded && form.Visible && selected == 0, "title bar close leaves the pill visible");
            Click(form, "Аккаунты");
            Escape(form);
            expect(!form.Expanded && form.Visible && selected == 0, "Esc closes the list");
            Click(form, "Аккаунты");
            Click(form, "Алексей");
            Click(form, "Закрыть список");
            expect(!form.Expanded && !form.Confirming && selected == 0, "X closes confirmation without switching");
            Click(form, "Аккаунты");
            for (int cycle = 0; cycle < 30; cycle++) {
                if (cycle % 2 == 0) Click(form, "Свернуть аккаунты");
                else form.Popup.Dismiss();
                expect(form.Visible && !form.Expanded && !form.Popup.Visible && form.Bounds == fixedBounds, "close list in place");
                Click(form, "Аккаунты");
            }
            expect(hideEvents == 0 && recreated == 0 && Find(form, "Свернуть аккаунты").Handle == buttonHandle,
                   "no button visibility or handle changes after repeated opens, closes and theme changes");
            expect(form.Popup.Bottom < form.Top && form.Popup.Right == form.Right, "separate popup stays aligned");

            Click(form, "Параметры");
            expect(options == 1, "options entry invokes handler");
            form.Follow(new Rectangle(-23000, -12000, 2880, 1550), 144, false);
            Render(form, "corner-150");
            form.Follow(new Rectangle(-23000, -12000, 850, 620), 96, false);
            Render(form, "corner-compact");
            form.Follow(area, 96, false);
            Click(form, "Добавить аккаунт");
            expect(form.Confirming && selected == 0, "add requires confirmation");
            Render(form, "corner-add");
            Click(form, "Добавить");
            expect(selected == 0, "double-click cannot confirm restart");
            Click(form, "Отмена");
            expect(form.Expanded && !form.Confirming && selected == 0, "cancel returns to accounts");
            Click(form, "Алексей");
            Render(form, "corner-switch");
            Thread.Sleep(SystemInformation.DoubleClickTime + 20);
            Click(form, "Сменить");
            expect(selected == 2, "explicit confirm routes fake request to the selected slot");
            form.Dismiss();
            expect(!form.Visible && !form.Expanded, "dismiss clears profiles");
            form.Show();
            Click(form, "Аккаунты");
            Click(form, "Добавить аккаунт");
            Thread.Sleep(SystemInformation.DoubleClickTime + 20);
            Click(form, "Добавить");
            expect(selected == 4, "add maps to first free slot");
            form.Dismiss();
            form.Show();
            Click(form, "Аккаунты");
            Click(form, "Даниил");
            File.WriteAllText(slots.FileFor(3), "changed");
            Thread.Sleep(SystemInformation.DoubleClickTime + 20);
            Click(form, "Сменить");
            expect(!form.Confirming && Find(form, "Закрыть список") != null && selected == 4, "late change aborts confirm");
            Render(form, "corner-stale");
            form.Dismiss();
            File.WriteAllText(slots.pending, "test");
            form.Show();
            Click(form, "Аккаунты");
            expect(Find(form, "Настроить") != null, "pending menu offers recovery path");
            form.Dismiss();
            expect(File.ReadAllText(slots.live) == live && !File.Exists(slots.marker), "no actual switch during UI tests");
        }
    }
}
