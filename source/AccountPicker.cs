using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// A user must explicitly choose and confirm a saved sign-in or request a fresh
// sign-in. Opening this dialog is read-only and does not create a profile.
internal sealed class AccountPicker : ScreenForm {
    sealed class Option : ActionButton {
        internal readonly CornerWindows.Row Row;
        internal bool Chosen;
        internal Option(CornerWindows.Row row, int y) {
            Row = row;
            BackColor = Ui.Bg;
            Bounds = Ui.R(20, y, 392, 58);
            Enabled = row == null || !row.Current;
            AccessibleName = row == null ? "Войти в другой аккаунт" : row.Title + ", " + row.Detail;
            AccessibleRole = AccessibleRole.RadioButton;
        }

        protected override void OnPaint(PaintEventArgs e) {
            var g = e.Graphics;
            g.Clear(Ui.Bg);
            Color fill = Chosen ? Ui.Selected : Enabled && Hovered ? Ui.Hover : Ui.Tile;
            Ui.Box(g, ClientRectangle, 11, fill, HasFocus ? Ui.Ink : Chosen ? Ui.Accent : Ui.Edge);
            if (Row != null) {
                Ui.Avatar(g, Ui.R(12, 11, 36, 36), Row.Card, Row.Photo, Row.Title);
                Ui.Text(g, Row.Title, Ui.R(60, 6, 285, 23), Ui.Ink, 15, true, false);
                Ui.Text(g, Row.Detail, Ui.R(60, 29, 285, 22), Chosen ? Ui.Accent : Ui.Sub, 13, false, false);
            } else {
                using (var pen = new Pen(Ui.Accent, Math.Max(1, Ui.S(2)))) {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, Ui.S(23), Ui.S(29), Ui.S(37), Ui.S(29));
                    g.DrawLine(pen, Ui.S(30), Ui.S(22), Ui.S(30), Ui.S(36));
                }
                Ui.Text(g, "Войти в другой аккаунт", Ui.R(60, 0, 285, 58), Ui.Ink, 14, true, false);
            }
            if (!Enabled) return;
            using (var pen = new Pen(Chosen ? Ui.Accent : Ui.Sub, Math.Max(1, Ui.S(1))))
                g.DrawEllipse(pen, Ui.R(356, 21, 16, 16));
            if (Chosen) using (var brush = new SolidBrush(Ui.Accent)) g.FillEllipse(brush, Ui.R(360, 25, 8, 8));
        }
    }

    readonly CornerWindows list;
    readonly List<Option> buttons = new List<Option>();
    readonly Label hint, page;
    readonly ActionButton open, previous, next;
    readonly int count;
    CancellationTokenSource pictures;
    Option selected;
    internal int SelectedId { get; private set; }
    internal int SelectedPid { get; private set; }
    internal SavedLaunch Ticket { get; private set; }

    internal AccountPicker(CornerWindows accounts, int? initial)
        : base("Новое окно · Codex Menu", 432, 282 + Math.Min(CornerWindows.PageSize, accounts.Count) * 64) {
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        list = accounts;
        count = Math.Min(CornerWindows.PageSize, list.Count);
        int bottom = 72 + count * 64;
        LabelAt("Выберите аккаунт", 20, 14, 274, 42, 22, true, Ui.Ink);
        if (list.Pages > 1) {
            previous = ButtonAt("‹", 295, 17, 32, 34, Kind.Normal, () => MovePage(-1));
            previous.AccessibleName = "Предыдущая страница";
            page = LabelAt("", 327, 17, 53, 34, 13, false, Ui.Sub);
            page.TextAlign = ContentAlignment.MiddleCenter;
            next = ButtonAt("›", 380, 17, 32, 34, Kind.Normal, () => MovePage(1));
            next.AccessibleName = "Следующая страница";
        }
        hint = LabelAt("", 23, bottom + 65, 386, 69, 13, false, Ui.Sub);
        var cancel = ButtonAt("Отмена", 20, bottom + 144, 126, 44, Kind.Normal, () => DialogResult = DialogResult.Cancel);
        open = ButtonAt("Открыть", 156, bottom + 144, 256, 44, Kind.Main, Confirm);
        open.TabIndex = 5;
        cancel.TabIndex = 6;
        CancelButton = cancel;
        AcceptButton = open;
        SelectedId = Int32.MinValue;
        if (initial.HasValue) {
            int index = list.IndexOf(initial.Value);
            if (index >= 0) list.ShowPage(index / CornerWindows.PageSize);
        }
        Populate(initial);
        Shown += (s, e) => { LoadPhotos(); FocusFirst(); };
    }

    void Populate(int? initial) {
        StopPhotos();
        foreach (var b in buttons) b.Dispose();
        buttons.Clear();
        selected = null;
        if (page != null) {
            page.Text = list.Counter;
            previous.Enabled = list.Page != 0;
            next.Enabled = list.Page + 1 < list.Pages;
        }
        int i = 0;
        foreach (var row in list.Rows) {
            var b = AddOption(row, i++);
            if (b.Enabled && initial.HasValue && row.Window.Id == initial.Value) selected = b;
        }
        AddOption(null, count);
        SelectOption(selected);
    }
    Option AddOption(CornerWindows.Row row, int index) {
        var option = new Option(row, 68 + index * 64) { TabIndex = index };
        option.Click += (s, e) => SelectOption(option);
        buttons.Add(option);
        Controls.Add(option);
        return option;
    }
    void FocusFirst() {
        var target = selected ?? buttons.First(b => b.Enabled);
        target.Focus();
    }
    void SelectOption(Option option) {
        selected = option;
        foreach (var b in buttons) {
            b.Chosen = b == selected;
            b.AccessibleDescription = b.Chosen ? "Выбран" : "";
            b.Invalidate();
        }
        open.Enabled = option != null;
        var row = option == null ? null : option.Row;
        open.Text = option == null ? "Открыть" : row == null ? "Перейти ко входу" :
            row.ProcessId != 0 ? "Перейти" : "Открыть";
        open.AccessibleName = open.Text;
        if (option == null) hint.Text = "Выберите сохранённый аккаунт или войдите в другой. Текущий сеанс останется открыт.";
        else if (row == null) hint.Text = "Войдите в ChatGPT в отдельном профиле. Убедитесь, что в браузере выбран нужный аккаунт.";
        else if (row.ProcessId != 0) hint.Text = "Этот аккаунт уже открыт. Перейдите к нему без повторного запуска.";
        else if (row.Ticket != null && row.Ticket.FirstUse)
            hint.Text = "Файл входа выбранного аккаунта переместится в его отдельную папку в DesktopLogins. Основной вход останется на месте.";
        else hint.Text = "Откроется выбранный профиль. Текущий сеанс останется открыт.";
    }
    void Confirm() {
        if (selected == null || !selected.Enabled) return;
        var row = selected.Row;
        SelectedId = row == null ? 0 : row.Window.Id;
        SelectedPid = row == null ? 0 : row.ProcessId;
        Ticket = row == null ? null : row.Ticket;
        DialogResult = DialogResult.OK;
    }
    void MovePage(int distance) {
        int n = list.Page + distance;
        if (n < 0 || n >= list.Pages) return;
        try {
            StopPhotos();
            list.ShowPage(n);
            Populate(null);
            LoadPhotos();
            FocusFirst();
        } catch (Exception ex) { Error(ex); DialogResult = DialogResult.Cancel; }
    }
    void StopPhotos() {
        if (pictures != null) { pictures.Cancel(); pictures.Dispose(); pictures = null; }
    }
    void LoadPhotos() {
        pictures = new CancellationTokenSource();
        foreach (var b in buttons) if (b.Row != null && b.Row.Card.Avatar != null) Fetch(b, pictures.Token);
    }
    async void Fetch(Option option, CancellationToken token) {
        bool ok = await Task.Run(() => option.Row.Card.Avatar.Update(false, token));
        if (!ok || token.IsCancellationRequested || IsDisposed || option.IsDisposed) return;
        option.Row.RefreshPhoto();
        option.Invalidate();
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        if (key == Keys.PageUp || key == Keys.PageDown) { MovePage(key == Keys.PageDown ? 1 : -1); return true; }
        if (key == Keys.Up || key == Keys.Down) {
            SelectNextControl(ActiveControl, key == Keys.Down, true, false, true);
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }
    protected override void Dispose(bool disposing) {
        if (disposing) StopPhotos();
        base.Dispose(disposing);
    }
}
