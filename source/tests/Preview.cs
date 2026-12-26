using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Linq;
using System.Threading;
using System.Diagnostics;

internal static class Preview {
    static void Open(Form form) {
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-16000, -16000);
        form.ShowInTaskbar = false;
        form.Opacity = 0;
        form.Show();
        Application.DoEvents();
    }

    static bool WaitFor(Func<bool> done) {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.ElapsedMilliseconds < 5500) {
            Application.DoEvents();
            Thread.Sleep(20);
        }
        return done();
    }

    public static void CheckEditor(string root, Action<bool, string> expect) {
        string cards = Path.Combine(root, "cards");
        string home = Path.Combine(root, "home");
        Directory.CreateDirectory(home);
        var slots = new Slots(home);
        new Profile(1, cards).Save("Старое имя", "Подпись", false, null);
        using (var desktop = new Desktop(cards, () => home)) {
            Open(desktop);
            var row = desktop.Controls.OfType<AccountRow>().First(r => r.Card.Number == 1);
            expect(row.Card.Name == "Старое имя", "manual before login");
            File.WriteAllText(slots.live, ChatTests.Example("\"name\":\"Ирина Демо\""));
            expect(WaitFor(() => row.Card.Name == "Ирина Демо"), "live refresh while open");
            using (var editor = new CardEditor(row.Card, slots)) {
                Open(editor);
                var inputs = editor.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<TextBox>());
                var name = inputs.Single(t => t.AccessibleName == "Имя");
                var check = editor.Controls.OfType<CheckBox>().Single();
                expect(name.ReadOnly && name.Text == "Ирина Демо", "automatic editor value");
                check.Checked = false;
                expect(!name.ReadOnly && name.Text == "Старое имя", "keep manual name");
                check.Checked = true;
                expect(name.ReadOnly && name.Text == "Ирина Демо", "toggle automatic back on");
                editor.Controls.OfType<ActionButton>().Single(b => b.Text == "Сохранить").PerformClick();
                expect(editor.DialogResult == DialogResult.OK, "save editor with auto mode");
                expect(new Profile(1, cards).LocalName == "Старое имя", "do not persist remote name");
            }
            File.Delete(slots.live);
            expect(WaitFor(() => row.Card.Name == "Старое имя"), "logout restores manual fallback");
        }
    }

    static void Render(Form form, string name) {
        using (form) {
            Open(form);
            form.PerformLayout();
            form.Update();
            using (var picture = new Bitmap(form.Width, form.Height)) {
                form.DrawToBitmap(picture, new Rectangle(0, 0, form.Width, form.Height));
                picture.Save(Path.Combine("obj", name + ".png"), ImageFormat.Png);
            }
            form.Hide();
        }
    }

    public static void Run(string root) {
        string cards = Path.Combine(root, "cards");
        string home = Path.Combine(root, "home");
        string project = Path.Combine(root, "Пример проекта");
        Directory.CreateDirectory(home);
        Directory.CreateDirectory(project);
        var slots = new Slots(home);
        Render(new Desktop(cards, () => home), "empty");
        Directory.CreateDirectory(slots.dir);
        File.WriteAllText(slots.live, "demo-a");
        File.WriteAllText(slots.FileFor(2), "demo-b");
        new Profile(1, cards).Save("Основной", "Личные проекты", false, null);
        new Profile(2, cards).Save("Студия", "Рабочий аккаунт", false, null);
        new Profile(3, cards).Save("Разработка", "Тестовое окружение", false, null);
        Render(new Desktop(cards, () => home), "accounts");
        Render(new CardEditor(new Profile(1, cards)), "editor");
        Render(new ProjectDialog(project), "project");
        File.WriteAllText(slots.live, ChatTests.Example("\"name\":\"Ирина Демина\",\"picture\":\"" + ChatTests.Sample + "\""));
        File.WriteAllText(slots.FileFor(2), ChatTests.Example("\"name\":\"Алексей Л.\",\"picture\":\"" + ChatTests.Sample + "\""));
        File.WriteAllText(slots.FileFor(3), ChatTests.Example("\"name\":\"Даниил Орлов\""));
        for (int n = 1; n <= 2; n++) {
            var profile = new Profile(n, cards);
            profile.Save(profile.LocalName, "", false, null);
            profile.LoadChat(slots);
            using (var http = new System.Net.Http.HttpClient(new ChatTests.Images(n == 1 ? Color.Teal : Color.SlateBlue)))
                if (!profile.Avatar.Update(false, System.Threading.CancellationToken.None, http).Result)
                    throw new Exception("Test avatar not ready.");
        }
        Render(new Desktop(cards, () => home), "chatgpt");
        Render(new CardEditor(Profile.Load(1, cards, slots), slots), "linked");
        Render(new CardEditor(Profile.Load(3, cards, slots), slots), "partial");
        File.WriteAllText(slots.pending, "invalid");
        Render(new Desktop(cards, () => home), "pending");
    }
}
