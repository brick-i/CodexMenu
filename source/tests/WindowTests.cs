using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

// The runtime is not started in tests. No package activation, credential access or actual account changes.
internal static class WindowTests {
    static void Reject(Action action, string message, Action<bool, string> expect) {
        try { action(); }
        catch (InvalidDataException) { expect(true, message); return; }
        catch (IOException) { expect(true, message); return; }
        throw new Exception("Unexpected success: " + message);
    }
    static WindowProfiles Create(string parent) {
        return new WindowProfiles(Path.Combine(parent, "окна & profiles"), Path.Combine(parent, "normal"));
    }
    static List<int> Visible() { return new List<int> { 100, 200 }; }

    static List<ChatEntry> Entries() {
        return new[] { "План поездки в Казань", "Прототип редактора", "Список покупок", "Наброски для новой обложки",
                       "Исправить навигацию", "Длинное название для проверки переполнения заголовка в узком окне", "Поиск билетов" }
            .Select((title, i) => new ChatEntry(Guid.NewGuid().ToString("D"), title,
                i == 1 || i == 4 ? @"C:\Demo\Studio" : @"C:\Demo\Личное", 1782777600 - i * 86400)).ToList();
    }

    static void CheckSelection(Action<bool, string> expect) {
        var all = Entries();
        var state = new ChatSelection(all);
        state.Toggle(0);
        state.Move(1);
        state.Toggle(0);
        expect(state.Count == 2 && state.Page == 1 && state.At(3) == null, "selection crosses pages without phantom rows");
        state.Filter("  STUDIO ");
        expect(state.Page == 0 && state.Pages == 1 && state.At(0) == all[1] && state.Checked(state.At(1)), "project search preserves selection");
        state.Filter("missing");
        expect(state.Pages == 0 && state.Chosen().SequenceEqual(new[] { all[0], all[4] }), "empty search preserves hidden choices");
        state.Filter("поездки");
        state.Toggle(0);
        expect(state.Chosen().Single() == all[4], "remove one filtered chat");
        expect(Ui.Initials("Ирина Демина", 1) == "ИД" && Ui.Initials("Профиль 10", 2) == "10", "initials and numbered profile fallback");
    }

    static void CheckProxyFlag(string root, Action<bool, string> expect) {
        const string flag = "respect_system_proxy = true";
        const string baseConfig = "cli_auth_credentials_store = \"file\"\r\n";
        expect(ProfileNetwork.OptedIn("[features]\n" + flag + " # yes\n[desktop]\n"), "opt-in under features");
        expect(ProfileNetwork.OptedIn("features.respect_system_proxy=true\n"), "opt-in with dotted key");
        expect(!ProfileNetwork.OptedIn("[desktop]\n" + flag + "\n") &&
               !ProfileNetwork.OptedIn("[features]\n# " + flag + "\n") &&
               !ProfileNetwork.OptedIn("[features]\nrespect_system_proxy = false\n") &&
               !ProfileNetwork.OptedIn("x=\"\"\"\n[features]\n" + flag + "\n\"\"\""), "ignore unrelated or ambiguous settings");
        foreach (var original in new[] { baseConfig, baseConfig + "\r\n[features]\r\n[desktop]\r\n",
                   baseConfig + "[features] # note", baseConfig + "[features]\nkey = true\n[other]\na = 4\n" }) {
            string updated = ProfileNetwork.WithDefault(original);
            expect(ProfileNetwork.OptedIn(updated) && ProfileNetwork.WithDefault(updated) == updated &&
                   updated.Contains(baseConfig), "insert once without replacing file-based auth setting");
        }
        foreach (var original in new[] { "[features]\nrespect_system_proxy = false\n", "features = { other = true }",
                 "[\"features\"]\n", "multiline = \"\"\"\n[features]\n\"\"\"\n", "features.respect_system_proxy=false" })
            expect(ProfileNetwork.WithDefault(original) == original, "preserve explicit local settings and complex TOML");
        var profiles = Create(root);
        Directory.CreateDirectory(profiles.MainHome);
        var config = Path.Combine(profiles.MainHome, "config.toml");
        File.WriteAllText(config, "name = \"private-demo\"\n[features]\n" + flag + "\n");
        var profile = profiles.New();
        var extra = Path.Combine(profile.Home, "config.toml");
        ProfileNetwork.Apply(profiles.MainHome, profile);
        string result = File.ReadAllText(extra);
        expect(ProfileNetwork.OptedIn(result) && !result.Contains("private-demo") &&
               File.ReadAllText(config).Contains("private-demo"), "only one network switch can be inherited");
        File.WriteAllText(extra, baseConfig + "[features]\nrespect_system_proxy = false\n");
        ProfileNetwork.Apply(profiles.MainHome, profile);
        expect(!ProfileNetwork.OptedIn(File.ReadAllText(extra)), "explicit profile override is kept");
        File.WriteAllText(config, "[features]\nrespect_system_proxy = false\n");
        File.WriteAllText(extra, baseConfig);
        ProfileNetwork.Apply(profiles.MainHome, profile);
        expect(File.ReadAllText(extra) == baseConfig, "no implicit proxy if main did not opt in");
    }

    internal static void Run(string root, Action<bool, string> expect) {
        CheckSelection(expect);
        CheckProxyFlag(Path.Combine(root, "network"), expect);
        SavedAccountTests(Path.Combine(root, "tickets"), expect);
        var profiles = Create(root);
        Directory.CreateDirectory(profiles.MainHome);
        var main = new Slots(profiles.MainHome);
        File.WriteAllText(main.live, "fake-main");
        File.WriteAllText(Path.Combine(profiles.MainHome, "config.toml"), "# fake main settings");
        expect(profiles.All().Count == 1 && !Directory.Exists(profiles.Folder), "no writes on startup");
        var first = profiles.New();
        expect(first.Id == 2 && first.Title == "Профиль 2", "secondary numbering starts at two");
        expect(Directory.GetFiles(first.Home).Length == 1 && Directory.GetFileSystemEntries(first.UserData).Length == 0,
               "new window has no inherited sessions or browser files");
        expect(File.ReadAllText(Path.Combine(first.Home, "config.toml")).Trim() == "cli_auth_credentials_store = \"file\"",
               "separate file-based home instead of shared credential storage");
        expect(!File.Exists(Path.Combine(first.Home, "auth.json")), "no sign-in is copied");
        first.SaveTitle("  Анна\r\n Тест  ");
        expect(profiles.Get(2).Title == "Анна Тест", "clean per-profile label");
        first.SaveTitle("");
        expect(first.Title == "Профиль 2", "reset optional label");
        var skipped = profiles.Get(3);
        Directory.CreateDirectory(skipped.Root);
        File.WriteAllText(Path.Combine(skipped.Root, "keep"), "test");
        expect(profiles.New().Id == 4 && !profiles.All().Any(x => x.Id == 3), "unmanaged folders untouched");
        for (int i = 0; i < 10; ++i) profiles.New();
        var all = profiles.All();
        expect(all.Count == 13 && all.Last().Id == 14 && all[2].Id == 4, "no four-profile cap and stable numeric order");
        expect(all.Select(p => p.Home).Distinct().Count() == all.Count &&
               all.Select(p => p.UserData).Distinct().Count() == all.Count, "distinct homes and browser data");
        Reject(() => profiles.Get(-1), "invalid index", expect);
        Reject(() => new WindowProfiles(profiles.Folder, first.Home).Get(2), "overlapping home", expect);
        Reject(() => first.Request(@"..\..\other"), "non-numeric request path", expect);
        Reject(() => WindowRuntime.Configure("test", profiles.Get(1)), "primary never launched with profile flags", expect);
        int id; long ticks;
        expect(!WindowProfile.ReadStamp("1 0", out id, out ticks) && !WindowProfile.ReadStamp("-1 1", out id, out ticks)
               && !WindowProfile.ReadStamp("1 2 3", out id, out ticks) && WindowProfile.ReadStamp("33 444", out id, out ticks)
               && id == 33 && ticks == 444, "PID and start stamp validation");
        first.Record(33, 444);
        expect(first.Running() == 0, "stale PID is ignored");
        string previous = Environment.GetEnvironmentVariable("CODEX_HOME");
        var child = WindowRuntime.Configure(Path.Combine(root, "Mock.exe"), first);
        expect(!child.UseShellExecute && child.Arguments == "--user-data-dir=\"" + first.UserData + "\"",
               "one properly quoted user data argument");
        expect(child.EnvironmentVariables["CODEX_HOME"] == first.Home &&
               child.EnvironmentVariables["CODEX_SQLITE_HOME"] == first.Home &&
               child.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"] == first.UserData, "three child overrides");
        expect(!child.EnvironmentVariables.ContainsKey("CODEX_API_KEY") && !child.EnvironmentVariables.ContainsKey("OPENAI_API_KEY")
               && Environment.GetEnvironmentVariable("CODEX_HOME") == previous, "no API keys or parent environment changes");
        string nonce = Guid.NewGuid().ToString("N");
        string exe = Path.Combine(root, "a & b's", "CodexMenu.exe");
        var helper = WindowRuntime.PackageRequest(exe, 2, nonce);
        expect(helper.CreateNoWindow && !helper.UseShellExecute && !helper.Arguments.Contains(exe) &&
               helper.EnvironmentVariables["CODEXMENU_EXE"] == exe && helper.EnvironmentVariables["CODEXMENU_ARGS"] ==
               "--profile-worker 2 " + nonce, "launcher values never become shell code");
        Reject(() => WindowRuntime.PackageRequest(exe, 1, nonce), "cannot start main as secondary", expect);
        Reject(() => WindowRuntime.PackageRequest(exe, 2, "text & other"), "only GUID requests", expect);
        expect(WindowRuntime.PackageWorker(new[] { "--profile-worker", "0", "bogus" }) == 10, "reject malformed worker");
        Reject(() => profiles.CheckExclusive(p => p.Id == 2 ? 200 : 0, () => new List<int>()),
               "block legacy close for background profile", expect);
        Reject(() => profiles.CheckExclusive(p => 0, Visible), "block legacy close when multiple app processes exist", expect);
        profiles.CheckExclusive(p => 0, () => new List<int> { 100 });
        expect(File.ReadAllText(main.live) == "fake-main" && !Directory.Exists(main.dir), "main sign-in left alone");
        using (var hidden = new CornerWindows(profiles, 100, root, p => p.Id == 2 ? 200 : 0, () => new List<int> { 100 }))
            expect(hidden.Count == 1, "an unfinished hidden sign-in is not a saved account");
        using (var shown = new CornerWindows(profiles, 100, root, p => p.Id == 2 ? 200 : 0, Visible))
            expect(shown.Count == 2, "visible sign-in still reachable");
        Reject(() => new WindowProfiles(profiles.Folder, first.Home).CheckExclusive(p => 0, () => new List<int> { 100 }),
               "a terminal in an extra profile cannot restart the main app", expect);
        using (var state = new CornerWindows(profiles, 1300, root, p => p.Id * 100,
            () => all.Select(p => p.Id * 100).ToList())) {
            expect(state.Pages == 4 && state.Page == 2 && state.Rows.Last().Window.Id == 13 && state.Rows.Last().Current,
                   "first page shown contains the selected window even with holes");
            state.ShowPage(0);
            expect(state.Rows.First().ProcessId == 100 && !state.Rows.First().Current, "recognize main from a secondary");
            state.ShowPage(3);
            expect(state.Rows.Count == 1 && state.Rows[0].Window.Id == 14, "last page reachable");
        }
        using (var state = new CornerWindows(profiles, 200, root, p => p.Id == 2 ? 200 : 0, () => new List<int> { 200 })) {
            expect(state.Rows.First().ProcessId == 0 && state.Rows[1].Current, "main can be closed independently");
        }
        File.WriteAllText(first.Marker, "mismatch");
        Reject(() => first.Check(), "mismatched marker", expect);
        Reject(() => WindowRuntime.Configure("Mock.exe", first), "malformed profiles cannot launch", expect);
    }

    static void SavedAccountTests(string root, Action<bool, string> expect) {
        var profiles = Create(root);
        var main = new Slots(profiles.MainHome);
        Directory.CreateDirectory(main.dir);
        string first = ChatTests.Example("\"name\":\"Demo One\"");
        string second = ChatTests.Example("\"name\":\"Demo Two\"");
        File.WriteAllText(main.live, first);
        File.WriteAllText(main.FileFor(2), second);
        string mainId = Slots.Identity(main.live), slotId = Slots.Identity(main.FileFor(2));
        var empty = profiles.New();
        using (var state = new CornerWindows(profiles, 100, root, p => 0, Visible)) {
            expect(state.Count == 2 && state.Rows[0].Current && state.Rows[1].Title == "Demo Two",
                   "saved slot shown instead of a closed blank profile");
            expect(state.Rows[1].Ticket.Slot == 2 && state.Rows[1].Ticket.FirstUse, "slot maps to its own account");
            expect(!Directory.Exists(main.SavedFolder(2)) && File.Exists(main.FlatFile(2)), "read-only picker");
        }
        Reject(() => SavedLaunch.Inspect(main, 1), "primary sign-in never relocated", expect);
        Reject(() => SavedLaunch.Inspect(main, 3), "uninitialized saved slot rejected", expect);
        Reject(() => WindowRuntime.PackageRequest("demo", -5, Guid.NewGuid().ToString("N")), "unknown slot rejected", expect);
        var ticket = SavedLaunch.Inspect(main, 2);
        File.WriteAllText(main.pending, "fake");
        Reject(() => ticket.Prepare(profiles), "pending switch prevents secondary launch", expect);
        File.Delete(main.pending);
        var account = ticket.Prepare(profiles);
        expect(account.Saved && account.Id == -2 && account.Root == main.SavedFolder(2) &&
               profiles.ById(account.Id).Root == account.Root, "slot key maps to the correct isolated profile");
        expect(account.Home != empty.Home && account.UserData != empty.UserData && !File.Exists(Path.Combine(account.Home, "auth.json")),
               "no changes before worker startup");
        int launches = 0;
        Action launch = () => {
            launches++;
            expect(File.ReadAllText(main.live) == first && Slots.Identity(main.live) == mainId, "main unchanged during launch");
            expect(main.FileFor(2) == Path.Combine(account.Home, "auth.json") && Slots.Identity(main.FileFor(2)) == slotId,
                   "secondary sees original file identity");
            expect(!File.Exists(main.FlatFile(2)) && !File.Exists(Path.Combine(empty.Home, "auth.json")), "no sign-in copies");
        };
        Reject(() => SavedLaunch.Start(profiles, account, "bogus", launch), "wrong ticket rejected", expect);
        Reject(() => SavedLaunch.Start(profiles, empty, ticket.Stamp, launch), "wrong profile rejected", expect);
        using (File.Open(Path.Combine(main.dir, "switch.lock"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            Reject(() => SavedLaunch.Start(profiles, account, ticket.Stamp, launch), "legacy switch lock respected", expect);
        expect(launches == 0, "no premature starts");
        Reject(() => SavedLaunch.Start(profiles, account, ticket.Stamp, () => {
            launch();
            throw new IOException("fake launch failure");
        }), "failed process creation", expect);
        expect(Slots.Identity(main.FlatFile(2)) == slotId && !File.Exists(Path.Combine(account.Home, "auth.json")),
               "failed launch restores original slot");
        SavedLaunch.Start(profiles, account, ticket.Stamp, launch);
        var repeat = SavedLaunch.Inspect(main, 2);
        expect(!repeat.FirstUse && main.Exists(2) && main.Current() == 1, "saved account remains available after launch");
        SavedLaunch.Start(profiles, account, repeat.Stamp, launch);
        expect(launches == 3 && File.ReadAllText(main.FileFor(2)) == second, "repeat launch reuses the same home");
        using (var state = new CornerWindows(profiles, 200, root, p => p.Id == -2 ? 200 : 0, Visible)) {
            expect(state.Count == 2 && state.Rows[1].Current && state.Rows[1].Title == "Demo Two",
                   "running saved profile shown once and selected");
        }
        using (var legacy = new CornerAccounts(main, root))
            expect(legacy.Validate(2).Title == "Demo Two", "legacy picker still sees the same account");
        Reject(() => profiles.CheckExclusive(p => p.Id == -2 ? 200 : 0, () => new List<int>()),
               "legacy close blocked for a running saved slot", expect);
        File.WriteAllText(main.FlatFile(2), "external state");
        Reject(() => main.FileFor(2), "refuse duplicate sign-ins", expect);
        File.Delete(main.FlatFile(2));
        File.WriteAllText(main.FileFor(2), "demo-token-refreshed");
        Reject(() => repeat.Validate(main), "changed sign-in invalidates stale picker", expect);
        main.Switch(1, 2, true);
        expect(main.Current() == 2 && File.ReadAllText(main.live) == "demo-token-refreshed" &&
               File.ReadAllText(main.FileFor(1)) == first, "legacy switch uses latest sign-in");
        Reject(() => ticket.Prepare(profiles), "cannot open the same current account in parallel", expect);
        main.Switch(2, 1, true);
        expect(main.Current() == 1 && File.ReadAllText(main.live) == first &&
               File.ReadAllText(main.FileFor(2)) == "demo-token-refreshed", "main and saved account still recoverable");
        var again = SavedLaunch.Inspect(main, 2);
        SavedLaunch.Start(profiles, again.Prepare(profiles), again.Stamp, () => {});
        expect(File.ReadAllText(main.FileFor(2)) == "demo-token-refreshed", "secondary can be reused after legacy round trip");
    }

    static Button FindPicker(AccountPicker picker, string name) {
        return picker.Controls.OfType<Button>().Single(b => b.AccessibleName != null &&
            b.AccessibleName.StartsWith(name, StringComparison.Ordinal));
    }
    static void ShowPicker(AccountPicker picker) {
        picker.StartPosition = FormStartPosition.Manual;
        picker.Location = new Point(-16000, -16000);
        picker.ShowInTaskbar = false;
        picker.Opacity = 0;
        picker.Show();
        Application.DoEvents();
    }
    static void DrawPicker(AccountPicker picker, string file) {
        using (var image = new Bitmap(picker.Width, picker.Height)) {
            picker.DrawToBitmap(image, new Rectangle(0, 0, picker.Width, picker.Height));
            image.Save(Path.Combine("obj", file + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    static void CheckPicker(string root, Action<bool, string> expect) {
        var profiles = Create(root);
        var main = new Slots(profiles.MainHome);
        Directory.CreateDirectory(main.dir);
        File.WriteAllText(main.live, ChatTests.Example("\"name\":\"Ирина Демина\""));
        File.WriteAllText(main.FileFor(3), ChatTests.Example("\"name\":\"Алексей Л.\""));
        var empty = profiles.New();
        Func<CornerWindows> options = () => new CornerWindows(profiles, 100, root, p => 0, Visible);
        using (var state = options())
        using (var picker = new AccountPicker(state, null)) {
            ShowPicker(picker);
            expect(!FindPicker(picker, "Ирина").Enabled && !FindPicker(picker, "Открыть").Enabled,
                "current account disabled and launch requires explicit choice");
            DrawPicker(picker, "picker-first");
            FindPicker(picker, "Алексей").PerformClick();
            expect(FindPicker(picker, "Открыть").Enabled && picker.DialogResult == DialogResult.None,
                "selecting a saved account does not launch it");
            DrawPicker(picker, "picker");
            FindPicker(picker, "Открыть").PerformClick();
            expect(picker.DialogResult == DialogResult.OK && picker.SelectedId == -3 && picker.SelectedPid == 0 &&
                   picker.Ticket.Slot == 3 && picker.Ticket.FirstUse, "selected account passed to launcher after confirmation");
        }
        using (var state = options())
        using (var picker = new AccountPicker(state, -3)) {
            ShowPicker(picker);
            expect(FindPicker(picker, "Открыть").Enabled, "direct click preselects the intended profile");
            FindPicker(picker, "Отмена").PerformClick();
            expect(picker.DialogResult == DialogResult.Cancel && picker.Ticket == null, "cancel has no launch ticket");
        }
        using (var state = options())
        using (var picker = new AccountPicker(state, null)) {
            ShowPicker(picker);
            FindPicker(picker, "Войти в другой").PerformClick();
            FindPicker(picker, "Перейти ко входу").PerformClick();
            expect(picker.DialogResult == DialogResult.OK && picker.SelectedId == 0 && picker.Ticket == null,
                   "fresh sign-in is a separate choice");
        }
        expect(File.Exists(main.FlatFile(3)) && !Directory.Exists(main.SavedFolder(3)) && profiles.All().Count == 2 &&
               !File.Exists(Path.Combine(empty.Home, "auth.json")), "dialog never modifies real or demo credentials");
        for (int i = 0; i < 7; i++) {
            var profile = profiles.New();
            File.WriteAllText(Path.Combine(profile.Home, "auth.json"), "demo");
        }
        using (var state = options())
        using (var picker = new AccountPicker(state, 9)) {
            ShowPicker(picker);
            expect(state.Page == 2 && FindPicker(picker, "Открыть").Enabled, "preselection on last page");
            FindPicker(picker, "Предыдущая").PerformClick();
            expect(state.Page == 1 && !FindPicker(picker, "Открыть").Enabled, "no off-page selections");
            DrawPicker(picker, "picker-page");
            FindPicker(picker, "Профиль 7").PerformClick();
            FindPicker(picker, "Открыть").PerformClick();
            expect(picker.SelectedId == 7, "picker supports accounts beyond four slots");
        }
    }

    static void WaitFor(Func<bool> done) {
        var t = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && t.ElapsedMilliseconds < 3000) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
        if (!done()) throw new Exception("Picker did not reach expected state");
    }

    static void CheckChatMenu(CornerForm form, Action<bool, string> expect) {
        var entries = Entries();
        int calls = 0;
        var popup = form.Popup;
        var fixedPosition = form.Bounds;
        var original = popup.Handle;
        Action<string> click = name => CornerTests.Click(form, name);
        popup.ReadChats = (r, token) => entries;
        popup.CopyChats = (r, data) => {
            calls++;
            expect(r.Sender.Id == 1 && r.Recipient.Id == 2 && !r.Opens && data.SequenceEqual(new[] { entries[0], entries[4] }),
                   "two checked chats, correct recipient and no new window");
        };
        click("Копировать чаты");
        CornerTests.Render(form, "recipients");
        expect(!CornerTests.Find(form, "Ирина").Enabled && !popup.PickingChats, "sender never a recipient");
        click("Алексей");
        WaitFor(() => popup.Controls.OfType<TextBox>().Any());
        expect(popup.PickingChats && !CornerTests.Find(form, "Далее").Enabled, "requires explicit selection");
        click("План поездки");
        expect((CornerTests.Find(form, "План поездки").AccessibilityObject.State & AccessibleStates.Checked) != 0, "announces checked chat");
        CornerTests.Render(form, "chats");
        form.Follow(new Rectangle(-18000, -18000, 690, 630), 144, true);
        CornerTests.Render(form, "chats-150");
        expect(form.Bounds.Width == 60 && popup.Width == 600 && CornerTests.Find(form, "Далее (1)").Enabled,
               "smallest supported host at 150 percent keeps choice and compact anchor");
        form.Follow(new Rectangle(-18000, -18000, 1919, 1033), 96, false);
        click("Следующие чаты");
        click("Исправить");
        var input = popup.Controls.OfType<TextBox>().Single();
        input.Text = "пустой поиск";
        expect(CornerTests.Find(form, "Далее (2)").Enabled, "search keeps selection across pages");
        CornerTests.Render(form, "chats-empty");
        input.Text = "studio";
        var dark = CodexTheme.Current;
        CodexTheme.Current = ThemeTests.Light();
        form.ApplyTheme();
        CornerTests.Render(form, "chats-light");
        expect(popup.Controls.OfType<TextBox>().Single().Text == "studio" && CornerTests.Find(form, "Далее (2)").Enabled,
               "theme change keeps search and checked items");
        CodexTheme.Current = dark;
        form.ApplyTheme();
        click("Далее");
        expect(popup.ReviewingChats && calls == 0 && popup.AccessibleDescription.Contains("Алексей"), "recipient review required");
        CornerTests.Render(form, "chats-review");
        click("Скопировать");
        expect(calls == 0 && form.Expanded, "double-click cannot confirm transfer");
        CornerTests.Escape(form);
        expect(!popup.ReviewingChats && popup.PickingChats && CornerTests.Find(form, "Далее (2)").Enabled, "back retains selected chats");
        click("Далее");
        System.Threading.Thread.Sleep(SystemInformation.DoubleClickTime + 20);
        click("Скопировать");
        expect(!form.Expanded && calls == 1 && popup.Handle == original && form.Bounds == fixedPosition, "one submission in the same popup");
        form.StatusText = "Чаты 1/3";
        form.Enabled = false;
        expect(!CornerTests.Find(form, "Чаты 1/3").Enabled && form.Bounds == fixedPosition, "busy button reports progress without moving");
        CornerTests.Render(form, "chats-progress");
        form.StatusText = null;
        form.Enabled = true;
        click("Аккаунты");
        click("Даниил");
        click("Выбрать чаты");
        WaitFor(() => popup.Controls.OfType<TextBox>().Any());
        click("Список покупок");
        click("План поездки");
        click("Прототип редактора");
        click("Далее");
        expect(CornerTests.Find(form, "Открыть и скопировать").Enabled, "discloses new launch");
        expect(popup.AccessibleDescription.Contains("Прототип редактора") &&
               !popup.AccessibleDescription.Contains("Список покупок"), "review shows the first two selected titles");
        CornerTests.Render(form, "chats-batch");
        click("Следующие выбранные");
        expect(popup.AccessibleDescription.Contains("Список покупок") &&
               !CornerTests.Find(form, "Следующие выбранные").Enabled && calls == 1, "last selected title is available without submitting");
        CornerTests.Key(form, Keys.PageUp);
        expect(popup.AccessibleDescription.Contains("План поездки") && !CornerTests.Find(form, "Предыдущие выбранные").Enabled,
               "review can return to the first page by keyboard");
        CornerTests.Escape(form);
        CornerTests.Escape(form);
        expect(form.Confirming && !popup.PickingChats && calls == 1, "escape restores launch choice without copying");
        CornerTests.Escape(form);
        CornerTests.Key(form, Keys.Control | Keys.T);
        popup.ReadChats = (r, token) => new List<ChatEntry>();
        click("Алексей");
        WaitFor(() => popup.Controls.OfType<CornerButton>().Any(b => b.AccessibleName == "Обновить список"));
        CornerTests.Render(form, "chats-none");
        popup.ReadChats = (r, token) => { throw new IOException("Список чатов временно недоступен."); };
        click("Обновить список");
        WaitFor(() => popup.Controls.OfType<CornerButton>().Any(b => b.AccessibleName == "Обновить список"));
        CornerTests.Render(form, "chats-error");
        popup.ReadChats = (r, token) => { System.Threading.Thread.Sleep(75); return entries; };
        click("Обновить список");
        click("Свернуть аккаунты");
        System.Threading.Thread.Sleep(100);
        Application.DoEvents();
        expect(!form.Expanded && calls == 1 && !popup.PickingChats, "late load cannot resurrect the menu");
        click("Аккаунты");
    }

    internal static void Preview(string root, Action<bool, string> expect) {
        string cards = Path.Combine(root, "cards");
        var profiles = Create(root);
        var slots = new Slots(profiles.MainHome);
        Directory.CreateDirectory(slots.dir);
        string live = ChatTests.Example("\"name\":\"Ирина Демина\"");
        File.WriteAllText(slots.live, live);
        CheckPicker(Path.Combine(root, "pick"), expect);
        int id = -1, pid = -1, current = 100, requests = 0;
        SavedLaunch sent = null;
        Action wait = () => System.Threading.Thread.Sleep(SystemInformation.DoubleClickTime + 25);
        using (var form = new CornerForm(() => new CornerAccounts(slots, cards),
               (state, n) => { throw new Exception("Unexpected switch"); }, () => {}, () => {})) {
            form.Popup.LoadWindows = () => new CornerWindows(profiles, current, cards, p => p.Id == 2 ? 200 : 0, Visible);
            form.Popup.OpenWindow = (n, process, ticket) => {
                requests++; id = n; pid = process; sent = ticket; form.Popup.Dismiss();
            };
            form.Opacity = 0;
            form.TopMost = false;
            var area = new Rectangle(-18000, -18000, 1919, 1033);
            form.Follow(area, 96, false);
            form.Show();
            Application.DoEvents();
            Action<string> click = name => CornerTests.Click(form, name);
            click("Аккаунты");
            expect(!CornerTests.Find(form, "Ирина").Enabled && CornerTests.Find(form, "Добавить аккаунт").Enabled,
                   "main window plus new window action");
            CornerTests.Render(form, "windows-first");
            IntPtr popupHandle = form.Popup.Handle;
            click("Добавить аккаунт");
            expect(requests == 0 && form.Confirming && form.Popup.Handle == popupHandle, "add confirms in place");
            CornerTests.Render(form, "windows-add");
            click("Отмена");
            expect(form.Expanded && !form.Confirming && form.Popup.ActiveControl == CornerTests.Find(form, "Добавить"),
                   "cancel restores the original action");
            CornerTests.Key(form, Keys.Control | Keys.N);
            expect(form.Confirming && form.Popup.ActiveControl == CornerTests.Find(form, "Отмена"),
                   "Ctrl+N asks first and focuses cancel");
            wait();
            CornerTests.Key(form, Keys.Right);
            CornerTests.Key(form, Keys.Enter);
            expect(id == 0 && pid == 0 && !form.Expanded && profiles.All().Count == 1, "new window routes once to fake handler");
            var second = profiles.New();
            var third = profiles.New();
            File.WriteAllText(Path.Combine(second.Home, "auth.json"), ChatTests.Example("\"name\":\"Алексей Л.\""));
            File.WriteAllText(Path.Combine(third.Home, "auth.json"), ChatTests.Example("\"name\":\"Даниил Орлов\""));
            click("Аккаунты");
            CornerTests.Render(form, "windows");
            CheckChatMenu(form, expect);
            var dark = CodexTheme.Current;
            CodexTheme.Current = ThemeTests.Light();
            form.ApplyTheme();
            CornerTests.Render(form, "windows-light");
            CodexTheme.Current = dark;
            form.ApplyTheme();
            click("Алексей");
            expect(id == 2 && pid == 200 && !form.Expanded, "activate existing second profile");
            click("Аккаунты");
            click("Даниил");
            click("Открыть");
            expect(form.Confirming && requests == 2 && form.Popup.Handle == popupHandle,
                   "row click and double click cannot launch or open another dialog");
            CornerTests.Render(form, "windows-confirm");
            CornerTests.Key(form, Keys.Escape);
            expect(form.Expanded && !form.Confirming && form.Popup.ActiveControl == CornerTests.Find(form, "Даниил"),
                   "Esc returns focus to pending profile");
            click("Даниил");
            wait();
            click("Открыть");
            expect(id == 3 && pid == 0 && !form.Expanded, "open a closed third profile");
            expect(sent == null && requests == 3, "no slot ticket on regular launch");
            current = 200;
            click("Аккаунты");
            expect(!CornerTests.Find(form, "Алексей").Enabled, "highlight correct window");
            click("Ирина");
            expect(id == 1 && pid == 100, "return to primary");
            click("Аккаунты");
            expect(!form.Popup.Controls.OfType<Button>().Any(b => b.AccessibleName == "Окна"), "no Windows tab");
            form.Popup.OpenLegacy();
            Application.DoEvents();
            expect(CornerTests.Find(form, "Добавить аккаунт").Enabled, "legacy slots accessible separately");
            CornerTests.Render(form, "slots");
            CornerTests.Escape(form);
            click("Аккаунты");
            CornerTests.PressThenDismiss(form, false);
            expect(!form.Expanded && form.Visible, "second click closes new list after focus loss");
            File.WriteAllText(slots.FileFor(4), ChatTests.Example("\"name\":\"Елена Морозова\""));
            click("Аккаунты");
            click("Елена");
            expect(form.Confirming && form.Popup.AccessibleDescription.Contains("DesktopLogins"), "first-use migration disclosed");
            CornerTests.Render(form, "windows-transfer");
            form.Popup.ReadChats = (r, token) => Entries();
            click("Выбрать чаты");
            WaitFor(() => form.Popup.Controls.OfType<TextBox>().Any());
            click("План поездки");
            click("Список покупок");
            click("Далее");
            expect(form.Popup.AccessibleDescription.Contains("DesktopLogins") && !Directory.Exists(slots.SavedFolder(4)),
                   "first-use transfer review discloses migration without moving a file");
            CornerTests.Render(form, "chats-migrate");
            click("Свернуть аккаунты");
            expect(!form.Expanded && requests == 4 && !Directory.Exists(slots.SavedFolder(4)), "dismiss cancels migration");
            click("Аккаунты");
            click("Елена");
            wait();
            click("Открыть");
            expect(id == -4 && sent != null && sent.Slot == 4 && sent.FirstUse && requests == 5,
                   "explicit inline confirmation passes the saved ticket exactly once");
            click("Аккаунты");
            click("Елена");
            File.WriteAllText(slots.FileFor(4), "changed");
            wait();
            click("Открыть");
            expect(!form.Confirming && form.Expanded && requests == 5 && !Directory.Exists(slots.SavedFolder(4)),
                   "reject stale saved account before any launch");
            CornerTests.Escape(form);
            File.Delete(slots.FileFor(4));
            for (int i = 0; i < 7; ++i) {
                var demo = profiles.New();
                File.WriteAllText(Path.Combine(demo.Home, "auth.json"), "demo");
            }
            click("Аккаунты");
            var fixedPosition = form.Bounds;
            click("Следующая страница");
            CornerTests.Render(form, "windows-page");
            var pos = CornerTests.Find(form, "Предыдущая страница").PointToScreen(Point.Empty);
            click("Следующая страница");
            expect(CornerTests.Find(form, "Предыдущая страница").PointToScreen(Point.Empty) == pos, "pager stays still on short last page");
            expect(!CornerTests.Find(form, "Следующая страница").Enabled &&
                   CornerTests.Find(form, "Профиль 10").Enabled && form.Bounds == fixedPosition, "last page without a jump");
            click("Предыдущая страница");
            click("Профиль 6");
            CornerTests.Key(form, Keys.PageDown);
            CornerTests.Key(form, Keys.Control | Keys.N);
            expect(form.Confirming && form.Popup.AccessibleDescription.StartsWith("Профиль 6"),
                   "confirming blocks accidental pagination and add");
            click("Отмена");
            expect(form.Popup.ActiveControl == CornerTests.Find(form, "Профиль 6"), "cancel restores page and focus");
            click("Профиль 6");
            wait();
            click("Открыть");
            expect(id == 6 && pid == 0, "profile beyond legacy slot range");
            click("Аккаунты");
            CornerTests.Escape(form);
            expect(form.Visible && !form.Expanded && File.ReadAllText(slots.live) == live, "Esc cleans up without switching");
        }
    }
}
