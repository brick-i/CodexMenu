using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;

internal sealed class ProjectDialog : ScreenForm {
    readonly TextBox path;
    readonly Label state;
    readonly ActionButton add, remove, copy;
    readonly Timer debounce = new Timer { Interval = 300 };
    Project preview;
    public string SelectedPath { get { return path.Text.Trim().Trim('"'); } }

    public ProjectDialog(string initial) : base("Настройка проекта", 536, 508) {
        LabelAt("Действие в проекте", 24, 20, 480, 38, 23, true, Ui.Ink);
        LabelAt("Выберите корневую папку проекта или перетащите её сюда.", 24, 65, 488, 40, 14, false, Ui.Sub);
        path = Field(initial, "Папка проекта", 24, 109, 360, 1024);
        ButtonAt("Обзор…", 394, 109, 118, 42, Kind.Normal, Browse);
        state = LabelAt("", 24, 168, 488, 76, 14, false, Ui.Sub);
        add = ButtonAt("Добавить действие", 24, 249, 272, 44, Kind.Main, () => Configure(true));
        remove = ButtonAt("Убрать действие", 308, 249, 204, 44, Kind.Remove, () => Configure(false));
        LabelAt("Команда для PowerShell", 24, 342, 480, 26, 16, true, Ui.Ink);
        LabelAt(Project.Command, 24, 376, 488, 39, 14, false, Ui.Sub);
        copy = ButtonAt("Скопировать команду", 24, 435, 232, 44, Kind.Normal, CopyCommand);
        ButtonAt("Резервные копии", 268, 435, 244, 44, Kind.Normal, OpenBackups);
        AllowDrop = true;
        DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
        DragDrop += (s, e) => {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length == 1) path.Text = files[0];
        };
        path.TextChanged += (s, e) => {
            debounce.Stop();
            add.Enabled = remove.Enabled = false;
            debounce.Start();
        };
        debounce.Tick += (s, e) => { debounce.Stop(); Inspect(); };
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Inspect();
    }

    protected override void PaintSurface(Graphics g) {
        using (var pen = new Pen(Ui.Edge)) g.DrawLine(pen, Ui.S(24), Ui.S(319), Ui.S(512), Ui.S(319));
    }

    void Browse() {
        using (var picker = new FolderBrowserDialog { Description = "Корневая папка проекта Codex", ShowNewFolderButton = false }) {
            if (Directory.Exists(SelectedPath)) picker.SelectedPath = SelectedPath;
            if (picker.ShowDialog(this) == DialogResult.OK) path.Text = picker.SelectedPath;
        }
    }

    void Inspect() {
        preview = null;
        state.ForeColor = Ui.Sub;
        add.Enabled = remove.Enabled = false;
        add.Text = "Добавить действие";
        try {
            if (SelectedPath.Length == 0) {
                state.Text = "Действие «Сменить аккаунт» появится в меню проекта Codex. Файл .codex\\environments\\environment.toml может попасть в Git.";
                return;
            }
            preview = new Project(SelectedPath);
            state.ForeColor = Ui.Accent;
            if (preview.Configured) {
                state.Text = "Действие уже добавлено. Можно обновить файлы меню для всех проектов или убрать действие из этой папки.";
                add.Text = "Обновить меню";
            } else {
                state.Text = preview.Existing ? "Найден environment.toml. Перед изменением программа создаст резервную копию."
                                              : "Программа создаст .codex\\environments\\environment.toml в выбранном проекте.";
            }
            add.Enabled = true;
            remove.Enabled = preview.Configured;
        } catch (Exception ex) { state.Text = ex.Message; state.ForeColor = Ui.Gold; }
        finally { Tips.SetToolTip(state, state.Text); }
    }

    void Configure(bool install) {
        if (preview == null) return;
        try {
            bool updateOnly = install && preview.Configured;
            string message = updateOnly ? "Обновить Menu.exe и Apply.exe для всех подключённых проектов?\n" + Installer.Local :
                (install ? "Добавить действие" : "Убрать действие") + " «Сменить аккаунт»?\n\n" + preview.FileName +
                "\n\nЭтот файл может попасть в Git. Данные аккаунтов в него не записываются.";
            if (MessageBox.Show(this, message, "Настройка проекта", MessageBoxButtons.OKCancel,
                                MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            if (install) InstallMenu();
            string result = updateOnly ? "Меню обновлено. Файл проекта не изменён." : preview.Apply(install, Installer.Backups);
            if (install) result += "\n\nПеред запуском действия закройте Setup.exe.";
            MessageBox.Show(this, result, "Codex Menu", MessageBoxButtons.OK, MessageBoxIcon.Information);
        } catch (Exception ex) { Error(ex); }
        finally { Inspect(); }
    }

    static void InstallMenu() {
        Installer.Install(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Menu.exe"), Application.ExecutablePath, Installer.Local);
    }

    void CopyCommand() {
        try {
            string menu = Path.Combine(Installer.Local, "Menu.exe"), apply = Path.Combine(Installer.Local, "Apply.exe");
            bool installed = Files.Present(menu, false) && Files.Present(apply, false);
            if (!installed || FileVersionInfo.GetVersionInfo(menu).FileVersion != Application.ProductVersion ||
                FileVersionInfo.GetVersionInfo(apply).FileVersion != Application.ProductVersion) {
                string action = installed ? "Обновить меню для всех проектов?" : "Установить меню для ручного запуска?";
                if (MessageBox.Show(this, action + "\n\n" + Installer.Local +
                                   "\n\nНастройки проекта останутся без изменений.", "Codex Menu",
                                   MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                InstallMenu();
            }
            Clipboard.SetText(Project.Command);
            copy.Text = "Скопировано";
        } catch (Exception ex) { Error(ex); }
    }

    void OpenBackups() {
        try {
            if (!Directory.Exists(Installer.Backups)) {
                MessageBox.Show(this, "Резервных копий пока нет.", "Codex Menu");
                return;
            }
            using (Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                                 "\"" + Installer.Backups + "\"")) {}
        } catch (Exception ex) { Error(ex); }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) debounce.Dispose();
        base.Dispose(disposing);
    }
}
