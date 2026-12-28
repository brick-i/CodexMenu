using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Tests {
    static int passes;
    static string root;
    static void Expect(bool value, string name) {
        if (!value) throw new Exception("FAIL: " + name);
        passes++;
    }
    static void Blocked(Action action, string name) {
        try { action(); }
        catch (IOException) { passes++; return; }
        catch (InvalidDataException) { passes++; return; }
        throw new Exception("Unexpected success: " + name);
    }
    static string NewFolder() {
        string path = Path.Combine(root, "Тест " + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(path);
        return path;
    }
    static Slots Fixture(bool active, bool next) {
        var s = new Slots(NewFolder());
        Directory.CreateDirectory(s.dir);
        if (active) File.WriteAllText(s.live, "demo-A");
        if (next) File.WriteAllText(s.FileFor(2), "demo-B");
        return s;
    }
    static void CheckStart(Slots s, bool active, bool next) {
        Expect(s.Current() == 1 && !s.Pending && !File.Exists(s.FileFor(1)), "original marker and positions");
        Expect(active ? File.ReadAllText(s.live) == "demo-A" : !File.Exists(s.live), "original live");
        Expect(next ? File.ReadAllText(s.FileFor(2)) == "demo-B" : !File.Exists(s.FileFor(2)), "original saved");
    }
    static void Interrupt(Slots s, int phase) {
        File.WriteAllText(s.pending, "1 2 " + Slots.Identity(s.live) + " " + Slots.Identity(s.FileFor(2)));
        if (phase >= 1 && File.Exists(s.live)) File.Move(s.live, s.FileFor(1));
        if (phase >= 2 && File.Exists(s.FileFor(2))) File.Move(s.FileFor(2), s.live);
        if (phase >= 3) File.WriteAllText(s.marker, "2");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateHardLink(string link, string target, IntPtr reserved);

    static void SlotTests() {
        var s = Fixture(true, false);
        Expect(s.Current() == 1 && s.Exists(1) && !s.Exists(2), "initial state");
        Blocked(() => s.Check(1), "already current");
        Blocked(() => s.Check(5), "range");
        Blocked(() => s.Switch(2, 3, false), "stale active");
        Blocked(() => s.Switch(1, 2, true), "stale destination");
        s.Switch(1, 2, false);
        Expect(s.Current() == 2 && !s.Exists(2) && s.Exists(1), "first empty slot");
        Blocked(() => s.Switch(2, 3, false), "two empty slots");
        s.Switch(2, 1, true);
        CheckStart(s, true, false);
        File.WriteAllText(s.FileFor(2), "demo-B");
        s.Switch(1, 2, true);
        Expect(s.Current() == 2 && File.ReadAllText(s.live) == "demo-B" &&
               File.ReadAllText(s.FileFor(1)) == "demo-A", "switch saved");
        s.Switch(2, 1, true);
        CheckStart(s, true, true);
        File.WriteAllText(s.FileFor(1), "conflict");
        Blocked(() => s.Switch(1, 2, true), "old slot conflict");
        Expect(File.ReadAllText(s.FileFor(1)) == "conflict", "preserve conflict");
        File.Delete(s.FileFor(1));
        File.WriteAllText(s.marker, "999");
        Blocked(() => s.Current(), "invalid active number");
        File.WriteAllText(s.marker, "1");
        using (File.Open(s.marker, FileMode.Open, FileAccess.Read, FileShare.Read))
            Blocked(() => s.Switch(1, 2, true), "rollback on marker failure");
        CheckStart(s, true, true);
        using (File.Open(Path.Combine(s.dir, "switch.lock"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            Blocked(() => s.Switch(1, 2, true), "exclusive lock");
        CheckStart(s, true, true);
        if (CreateHardLink(Path.Combine(s.dir, "other"), s.live, IntPtr.Zero))
            Blocked(() => s.Switch(1, 2, true), "ambiguous hard link");
        else Console.WriteLine("Hard-link check skipped: unsupported volume.");
        foreach (bool active in new[] {true, false})
        foreach (bool next in new[] {true, false}) {
            if (!active && !next) continue;
            for (int phase = 0; phase <= 3; phase++) {
                s = Fixture(active, next);
                Interrupt(s, phase);
                Blocked(() => s.Check(3), "pending blocks other switches");
                s.CheckRecovery();
                Expect(s.Pending, "recovery preflight makes no changes");
                s.Recover();
                if (phase < 3) CheckStart(s, active, next);
                else {
                    Expect(s.Current() == 2 && !s.Pending && !File.Exists(s.FileFor(2)), "finish committed");
                    Expect(active ? File.ReadAllText(s.FileFor(1)) == "demo-A" : !s.Exists(1), "committed old file");
                    Expect(next ? File.ReadAllText(s.live) == "demo-B" : !s.Exists(2), "committed new file");
                }
            }
        }
        s = Fixture(true, true);
        Interrupt(s, 1);
        File.WriteAllText(s.live, "unexpected");
        Blocked(() => s.CheckRecovery(), "preflight rejects unexpected login");
        Blocked(() => s.Recover(), "no overwrite on recovery");
        Expect(File.ReadAllText(s.live) == "unexpected" && s.Pending && File.ReadAllText(s.FileFor(1)) == "demo-A",
               "unrelated file preserved");
        File.WriteAllText(s.pending, "broken");
        Blocked(() => s.Recover(), "broken journal");
    }

    static void ProjectTests() {
        string project = NewFolder(), backups = NewFolder();
        var p = new Project(project);
        Expect(!p.Existing && !p.Configured, "empty project");
        p.Apply(true, backups);
        p = new Project(project);
        string file = p.FileName;
        string original = File.ReadAllText(file);
        Expect(p.Configured && original.Contains(Project.Command), "new action");
        p.Apply(true, backups);
        Expect(File.ReadAllText(file) == original && Directory.GetFiles(backups).Length == 0, "no duplicate");
        p.Apply(false, backups);
        Expect(!new Project(project).Configured && File.ReadAllText(file).Contains("[setup]"), "remove generated action");
        foreach (string newline in new[] {"\n", "\r\n"})
        foreach (bool bom in new[] {true, false})
        foreach (bool tail in new[] {true, false}) {
            string body = "version = 1" + newline + "# Сменить аккаунт" + newline + "[setup]" + newline +
                         "script = \"echo demo\"" + (tail ? newline : "");
            File.WriteAllText(file, body, new UTF8Encoding(bom));
            byte[] baseline = File.ReadAllBytes(file);
            var prior = Directory.GetFiles(backups);
            new Project(project).Apply(true, backups);
            string backup = Directory.GetFiles(backups).Except(prior).Single();
            Expect(File.ReadAllBytes(backup).SequenceEqual(baseline), "original bytes backed up");
            Expect(File.ReadAllText(file).Contains(newline + "[[actions]]" + newline), "line endings retained");
            new Project(project).Apply(false, backups);
            Expect(File.ReadAllBytes(file).SequenceEqual(baseline), "round trip: BOM, final newline and CRLF");
        }
        File.WriteAllText(file, original.Replace("\n", "\r\n"));
        Expect(new Project(project).Configured, "recognize v1 CRLF");
        File.WriteAllText(file, original.Replace("icon = \"tool\"", "icon = \"run\""));
        Blocked(() => new Project(project), "custom modifications protected");
        File.WriteAllText(file, original + original);
        Blocked(() => new Project(project), "multiple markers");
        File.WriteAllText(file, "script = \"\"\"\n" + original + "\"\"\"\n");
        Blocked(() => new Project(project), "block inside multiline script");
        File.WriteAllText(file, "name = 'Сменить аккаунт'\n");
        Blocked(() => new Project(project), "manual action");
        File.WriteAllText(file, "version = 1\n");
        var plan = new Project(project);
        File.WriteAllText(file, "version = 2\n");
        Blocked(() => plan.Apply(true, backups), "concurrent edit");
        Expect(File.ReadAllText(file) == "version = 2\n", "concurrent edit preserved");
        File.Move(file, Path.ChangeExtension(file, "other.toml"));
        Blocked(() => new Project(project), "other TOML");
        var empty = new Project(NewFolder());
        Directory.CreateDirectory(Path.GetDirectoryName(empty.FileName));
        File.WriteAllText(Path.ChangeExtension(empty.FileName, "other.toml"), "version = 1");
        Blocked(() => empty.Apply(true, backups), "other TOML created after preview");
        Expect(!File.Exists(empty.FileName), "no second environment");
        string installer = NewFolder(), dest = NewFolder();
        string menu = Path.Combine(installer, "Menu.exe"), setup = Path.Combine(installer, "Setup.exe");
        File.WriteAllText(menu, "menu-stub");
        Blocked(() => Installer.Install(menu, setup, dest), "incomplete distribution");
        File.WriteAllText(setup, "worker-stub");
        Installer.Install(menu, setup, dest);
        Expect(File.ReadAllText(Path.Combine(dest, "Menu.exe")) == "menu-stub" &&
               File.ReadAllText(Path.Combine(dest, "Apply.exe")) == "worker-stub", "paired install");
        File.WriteAllText(menu, "menu-new");
        File.WriteAllText(setup, "worker-new");
        using (File.Open(Path.Combine(dest, "Menu.exe"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Blocked(() => Installer.Install(menu, setup, dest), "locked menu");
        Expect(File.ReadAllText(Path.Combine(dest, "Apply.exe")) == "worker-stub", "worker rollback");
    }

    static void CardTests() {
        string dir = NewFolder();
        var card = new Profile(4, dir);
        Expect(card.Name == "Аккаунт 4", "fallback");
        using (var photo = new Bitmap(160, 160)) card.Save(" Демо ", "Тест\r\nввода", true, photo);
        var saved = new Profile(4, dir);
        Expect(saved.Name == "Демо" && saved.Label == "Тестввода", "UTF-8 labels");
        using (var image = saved.Photo()) Expect(image != null && image.Width == 160, "saved photo");
        saved.Save("Демо", "", true, null);
        Expect(saved.Photo() == null && !File.Exists(Path.Combine(dir, "3.png")), "photo removal");
        Expect(Profile.Clean("a\u001b\u202Eb", 5) == "ab", "control characters");
        Expect(Profile.Clean("a\U0001F331b", 2) == "a", "whole graphemes");
        File.WriteAllText(Path.Combine(dir, "3.png"), "broken");
        Expect(saved.Photo() == null && saved.Warning != null, "bad photo fallback");
    }

    static void PipeTest() {
        string path = NewFolder();
        string previous = Environment.GetEnvironmentVariable("CODEX_HOME");
        Environment.SetEnvironmentVariable("CODEX_HOME", path);
        try {
            var slots = new Slots(path);
            File.WriteAllText(slots.live, "demo-source");
            string pipe = "CodexMenu-test-" + Guid.NewGuid().ToString("N");
            string program = Application.ExecutablePath;
            Task<bool> received = null;
            Menu.Send(1, 4, false, program, pipe, () => {
                received = Task.Run(() => {
                    int old;
                    bool saved;
                    int n = Worker.Receive(slots, pipe, program, out old, out saved);
                    return old == 1 && n == 4 && !saved;
                });
            });
            Expect(received.Result, "named pipe request, process paths and acknowledgement");
            Expect(slots.Current() == 1 && File.ReadAllText(slots.live) == "demo-source", "receiving alone does not switch");
        } finally { Environment.SetEnvironmentVariable("CODEX_HOME", previous); }
    }

    [STAThread] static int Main(string[] args) {
        string output = Path.GetFullPath("obj");
        root = Path.Combine(output, "test-" + Guid.NewGuid().ToString("N").Substring(0, 16));
        Directory.CreateDirectory(root);
        try {
            SlotTests();
            ProjectTests();
            CardTests();
            ChatTests.Run(NewFolder(), Expect);
            CornerTests.Run(NewFolder(), Expect);
            WindowTests.Run(NewFolder(), Expect);
            ThemeTests.Run(NewFolder(), Expect);
            PipeTest();
            if (args.Contains("--history")) HistoryTests.Run(root, Expect);
            Expect(Worker.IsApp(@"C:\Program Files\WindowsApps\OpenAI.Codex_1.2_x64__xyz\app\Codex.exe"), "package path");
            Expect(Worker.IsApp(@"D:\WindowsApps\OpenAI.ChatGPT-Desktop_1.2_x64__xyz\app\ChatGPT.exe"), "second drive");
            Expect(!Worker.IsApp(@"C:\Tools\Codex.exe"), "standalone CLI excluded");
            Expect(!Worker.IsApp(@"C:\Program Files\WindowsApps\OpenAI.CodexPrimaryRuntime_abc\tool.exe"), "other package excluded");
            if (args.Contains("--preview")) {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Preview.CheckEditor(NewFolder(), Expect);
                CodexTheme.Current = ThemeTests.Oscurange();
                CornerTests.Preview(NewFolder(), Expect);
                WindowTests.Preview(NewFolder(), Expect);
                Preview.Run(NewFolder());
                Console.WriteLine("UI previews: obj");
            }
            Console.WriteLine("PASS: " + passes + " checks.");
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
        finally {
            if (Path.GetDirectoryName(Path.GetFullPath(root)) == output && Path.GetFileName(root).StartsWith("test-")) {
                for (int attempt = 0; Directory.Exists(root); attempt++) {
                    try { Directory.Delete(root, true); break; }
                    catch (IOException) {
                        if (attempt >= 16) { Console.WriteLine("Temporary test folder still held by Windows."); break; }
                        System.Threading.Thread.Sleep(125);
                    }
                }
            }
        }
    }
}
