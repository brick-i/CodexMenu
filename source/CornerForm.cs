using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// The button's handle, bounds and visibility are independent of the popup.
// Closing, confirming, cancelling and refreshing never hide the button.
internal sealed class CornerForm : Form {
    internal readonly CornerPopup Popup;
    internal CornerLayout Frame { get; private set; }
    internal bool Expanded { get { return Popup.Expanded; } }
    internal bool Confirming { get { return Popup.Confirming; } }
    readonly CornerButton pill;
    Rectangle host;
    bool left, closeOnRelease;
    string statusText;
    internal string StatusText {
        get { return statusText; }
        set {
            if (value == statusText) return;
            statusText = value;
            pill.AccessibleName = value ?? (Expanded ? "Свернуть аккаунты" : "Аккаунты");
            pill.Invalidate();
        }
    }

    internal CornerForm(Func<CornerAccounts> source, Action<CornerAccounts, int> switchAccount,
                        Action showSettings, Action showOptions) {
        Text = "Codex Menu";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = CornerPaint.Surface;
        Popup = new CornerPopup(source, switchAccount, showSettings, showOptions);
        pill = new CornerButton(Rectangle.Empty, 96, "Аккаунты", Toggle,
            (p, h, f) => p.Pill(Frame != null && Frame.Compact, Expanded, h, f, StatusText));
        pill.TabStop = false;
        // Focus may move to the host before Button.Click fires. Freeze the intent on
        // press and make closing idempotent even if the popup is already gone.
        pill.Pressing = () => { closeOnRelease = Expanded; };
        Controls.Add(pill);
        Popup.VisibleChanged += (s, e) => {
            pill.AccessibleName = Popup.Visible ? "Свернуть аккаунты" : "Аккаунты";
            pill.Invalidate();
        };
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return cp;
        }
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }

    void Toggle() {
        bool close = closeOnRelease || Expanded;
        closeOnRelease = false;
        if (close) { Popup.Dismiss(); return; }
        Popup.ContextMenuStrip = ContextMenuStrip;
        Popup.TopMost = TopMost;
        if (Opacity == 0) Popup.Opacity = 0;
        Popup.OpenList();
    }

    internal void Follow(Rectangle area, int dpi, bool alignLeft) {
        if (Frame != null && host == area && Frame.Dpi == dpi && left == alignLeft) return;
        host = area;
        left = alignLeft;
        var next = new CornerLayout(area, dpi, left, 0);
        bool resize = Frame == null || Frame.Dpi != dpi || Frame.Compact != next.Compact;
        Frame = next;
        if (Bounds != Frame.PillBounds) Bounds = Frame.PillBounds;
        if (resize) {
            pill.SetScale(dpi);
            pill.Bounds = ClientRectangle;
            using (var shape = Brand.Round(ClientRectangle, Frame.Px(14))) Region = new Region(shape);
            pill.Invalidate();
        }
        Popup.Follow(area, dpi, alignLeft);
    }
    internal void ApplyTheme() {
        BackColor = CornerPaint.Surface;
        pill.ApplyTheme();
        Popup.ApplyTheme();
    }
    internal void Dismiss() {
        closeOnRelease = false;
        if (Visible) Hide();
        Popup.Dismiss();
    }
    protected override void Dispose(bool disposing) {
        if (disposing) Popup.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed partial class CornerPopup : Form {
    readonly Func<CornerAccounts> load;
    readonly Action<CornerAccounts, int> commit;
    readonly Action settings;
    readonly Action options;
    readonly Stopwatch confirmation = new Stopwatch();
    CancellationTokenSource pictures;
    CornerAccounts accounts;
    CornerWindows windows;
    internal Func<CornerWindows> LoadWindows;
    internal Action<int, int, SavedLaunch> OpenWindow;
    WindowChoice launch;
    CornerAccounts.Row choice;
    string problem;
    Rectangle host;
    int dpi;
    bool left;
    internal bool Expanded { get { return accounts != null || windows != null || problem != null; } }
    internal bool Confirming { get { return choice != null || launch != null; } }
    internal CornerLayout Frame { get; private set; }

    internal CornerPopup(Func<CornerAccounts> source, Action<CornerAccounts, int> switchAccount,
                        Action showSettings, Action showOptions) {
        load = source;
        commit = switchAccount;
        settings = showSettings;
        options = showOptions;
        Text = "Codex Menu";
        AccessibleName = "Аккаунты Codex Menu";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = CornerPaint.Surface;
    }

    protected override bool ShowWithoutActivation { get { return Opacity == 0; } }
    protected override CreateParams CreateParams {
        get {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x02000080; // WS_EX_TOOLWINDOW: no taskbar or Alt+Tab entry
            return cp;
        }
    }

    internal void Follow(Rectangle area, int scale, bool alignLeft) {
        if (area == host && scale == dpi && left == alignLeft) return;
        bool render = Frame == null || dpi != scale || left != alignLeft;
        host = area;
        dpi = scale;
        left = alignLeft;
        if (!Expanded) return;
        var next = LayoutForState();
        if (render || next.Pill != Frame.Pill || next.Panel != Frame.Panel) Rebuild();
        else { Frame = next; if (Bounds != next.PopupBounds) Bounds = next.PopupBounds; }
    }

    CornerLayout LayoutForState() {
        if (route != null) return new CornerLayout(host, dpi, left, ChatHeight, ChatWidth);
        int h = !Expanded ? 0 : OfferChats ? CornerLayout.ConfirmHeight + 44 : Confirming || problem != null ? CornerLayout.ConfirmHeight :
            windows != null ? windows.Height : CornerLayout.ListHeight(accounts.Rows.Count);
        return new CornerLayout(host, dpi, left, h);
    }

    internal void Dismiss() {
        if (Visible) Hide();
        if (Expanded) {
            Forget();
            while (Controls.Count > 0) Controls[0].Dispose();
        }
    }

    void Forget() {
        ForgetChats();
        choosingRecipient = false;
        if (pictures != null) { pictures.Cancel(); pictures.Dispose(); pictures = null; }
        if (accounts != null) { accounts.Dispose(); accounts = null; }
        if (windows != null) { windows.Dispose(); windows = null; }
        choice = null;
        launch = null;
        problem = null;
        confirmation.Reset();
    }

    void LoadRows(bool refresh) {
        Forget();
        try {
            accounts = load();
            pictures = new CancellationTokenSource();
            foreach (var row in accounts.Rows) {
                if (row.Saved && row.Card.Avatar != null)
                    UpdatePhoto(row.Card.Avatar, row.RefreshPhoto, refresh, pictures.Token);
            }
        } catch (Exception ex) { Forget(); problem = ex.Message; }
        Rebuild();
    }

    void ShowWindows(bool refresh) {
        Forget();
        try {
            windows = LoadWindows();
            WindowPhotos(refresh);
        } catch (Exception ex) { Forget(); problem = ex.Message; }
        Rebuild();
    }

    void WindowPhotos(bool refresh) {
        pictures = new CancellationTokenSource();
        foreach (var row in windows.Rows) {
            if (row.Card.Avatar != null)
                UpdatePhoto(row.Card.Avatar, row.RefreshPhoto, refresh, pictures.Token);
        }
    }

    void Page(int change) {
        if (Confirming || windows == null || windows.Page + change < 0 || windows.Page + change >= windows.Pages) return;
        try {
            pictures.Cancel();
            pictures.Dispose();
            pictures = null;
            windows.ShowPage(windows.Page + change);
            WindowPhotos(false);
        } catch (Exception ex) { Forget(); problem = ex.Message; }
        Rebuild();
    }

    async void UpdatePhoto(AvatarCache avatar, Action apply, bool refresh, CancellationToken token) {
        bool ok = await Task.Run(() => avatar.Update(refresh, token));
        if (!ok || token.IsCancellationRequested || IsDisposed) return;
        apply();
        Invalidate(true);
    }

    internal void OpenList() {
        if (LoadWindows == null) LoadRows(false);
        else ShowWindows(false);
        Show();
        if (Opacity != 0) Activate();
    }

    internal void OpenLegacy() {
        LoadRows(false);
        Show();
        if (Opacity != 0) Activate();
    }

    internal void ApplyTheme() {
        BackColor = CornerPaint.Surface;
        if (Expanded) Rebuild();
    }

    void Choose(int n) {
        if (accounts == null || choice != null) return;
        var row = accounts.Get(n);
        if (row == null || row.Current) return;
        try {
            choice = accounts.Validate(n);
            confirmation.Restart();
        } catch (Exception ex) { Forget(); problem = ex.Message; }
        Rebuild();
    }
    void ChooseWindow(CornerWindows.Row row) {
        if (windows == null || Confirming || (row != null && row.Current)) return;
        if (choosingRecipient) { if (row != null) ChooseChats(row); return; }
        if (row != null && row.ProcessId != 0) {
            OpenWindow(row.Window.Id, row.ProcessId, null);
            return;
        }
        launch = new WindowChoice(row);
        confirmation.Restart();
        Rebuild();
    }

    void Back() {
        object target = launch != null ? (object)launch.Row ?? "add" : (object)choice;
        launch = null;
        choice = null;
        confirmation.Reset();
        Rebuild(target);
    }

    void Confirm() {
        // A second mouse-up from double-clicking a row must never confirm the restart.
        if (!Confirming || confirmation.ElapsedMilliseconds < SystemInformation.DoubleClickTime) return;
        try {
            if (launch != null) {
                launch.Validate();
                OpenWindow(launch.Id, 0, launch.Ticket);
                return;
            }
            accounts.Validate(choice.Number);
            commit(accounts, choice.Number);
        } catch (Exception ex) { Forget(); problem = ex.Message; Rebuild(); }
    }

    CornerButton Button(Rectangle rect, string accessible, Action click, Action<CornerPaint, bool, bool> draw) {
        var control = new CornerButton(rect, dpi, accessible, click, draw) { TabIndex = Controls.Count };
        Controls.Add(control);
        return control;
    }

    Rectangle Area(int x, int y, int width, int height) {
        return Rectangle.FromLTRB(Frame.Px(x), Frame.Px(y), Frame.Px(x + width), Frame.Px(y + height));
    }

    Rectangle RowBounds(int y) {
        return Area(CornerLayout.RowInset, y, CornerLayout.RowWidth, CornerLayout.RowHeight);
    }
    void BuildWindows() {
        int y = CornerLayout.RowTop;
        foreach (var item in windows.Rows) {
            var row = item;
            bool disabled = row.Current || (choosingRecipient && !row.SignedIn);
            Button(RowBounds(y), row.Title + ", " + row.Caption(choosingRecipient), disabled ? null :
                (Action)(() => ChooseWindow(row)), (p, h, f) => p.WindowRow(row, choosingRecipient, h, f)).Tag = row;
            y += CornerLayout.RowHeight;
        }
        bool many = windows.Pages > 1;
        int foot = windows.CanCopy ? y + 43 : y + 9;
        if (choosingRecipient) {
            Button(Area(8, foot, many ? 164 : CornerLayout.RowWidth, 36), "Назад к аккаунтам", EndRecipients,
                   (p, h, f) => p.MenuItem("previous", "Назад", many ? "" : "Esc", h, f));
        } else {
            if (windows.CanCopy) {
                var copy = Button(Area(8, y + 7, CornerLayout.RowWidth, 36), "Копировать чаты", StartRecipients,
                              (p, h, f) => p.MenuItem("chats", "Копировать чаты", "Ctrl+T", h, f));
                copy.Tag = "copy";
                copy.AccessibleDescription = "Выбрать чаты из этого профиля и получателя. Ctrl+T";
            }
            var add = Button(Area(8, foot, many ? 164 : CornerLayout.RowWidth, 36), "Добавить аккаунт", () => ChooseWindow(null),
                          (p, h, f) => p.MenuItem("add-user", many ? "Добавить" : "Добавить аккаунт", many ? "" : "Ctrl+N", h, f));
            add.Tag = "add";
            add.AccessibleDescription = "Войти в ChatGPT в отдельном окне. Ctrl+N";
        }
        if (many) {
            bool prev = windows.Page > 0, next = windows.Page + 1 < windows.Pages;
            Button(Area(176, foot, 36, 36),
                   "Предыдущая страница", prev ? (Action)(() => Page(-1)) : null,
                   (p, h, f) => p.PageButton(false, prev, h, f)).Tag = "previous";
            Button(Area(280, foot, 36, 36),
                   "Следующая страница", next ? (Action)(() => Page(1)) : null,
                   (p, h, f) => p.PageButton(true, next, h, f)).Tag = "next";
            AccessibleDescription = "Страница " + (windows.Page + 1) + " из " + windows.Pages;
        }
    }

    void BuildHeader() {
        Button(Area(244, 8, 32, 32),
               "Параметры Codex Menu", options, (p, h, f) => p.More(h, f));
    }

    void Rebuild(object focusTarget = null) {
        if (focusTarget == null && ActiveControl != null) focusTarget = ActiveControl.Tag;
        SuspendLayout();
        try {
            Frame = LayoutForState();
            ReleaseSearch();
            while (Controls.Count > 0) Controls[0].Dispose();
            Bounds = Frame.PopupBounds;
            using (var shape = Brand.Round(Frame.Panel, Frame.Px(16))) Region = new Region(shape);
            AccessibleDescription = "";
            if (route != null) {
                BuildChats();
            } else if (Confirming || problem != null) {
                bool error = problem != null;
                string cancel = error ? "Закрыть" : "Отмена";
                string ok = error ? "Настроить" : launch != null ? launch.ActionText : choice.Saved ? "Сменить" : "Добавить";
                string description = error ? problem : launch != null ? launch.Title + ". " + launch.Note :
                    choice.Title + ". " + CornerPaint.RestartNote(choice);
                AccessibleDescription = description;
                int actionsY = OfferChats ? 228 : 184;
                Button(Area(14, actionsY, 108, 40), cancel, error ? (Action)Dismiss : Back,
                       (p, h, f) => p.Action(cancel, false, h, f)).Tag = "cancel";
                var action = Button(Area(130, actionsY, 180, 40), ok, error ? settings : Confirm,
                                    (p, h, f) => p.Action(ok, true, h, f));
                action.AccessibleDescription = description;
                action.Tag = "confirm";
                if (OfferChats) Button(Area(10, 178, 304, 38), "Выбрать чаты для копирования", () => ChooseChats(launch.Row),
                        (p, h, f) => p.MenuItem("chats", "Выбрать чаты", "Ctrl+T", h, f)).Tag = "pick";
            } else if (windows != null) {
                BuildWindows();
                if (!choosingRecipient) BuildHeader();
            } else if (accounts != null) {
                int y = CornerLayout.RowTop;
                foreach (var item in accounts.Rows) {
                    var row = item;
                    Button(RowBounds(y), row.Title + ", " + row.Detail, row.Current ? null : (Action)(() => Choose(row.Number)),
                           (p, h, f) => p.Row(row, h, f)).Tag = row;
                    y += CornerLayout.RowHeight;
                }
                BuildHeader();
            }
            Button(Area(route == null ? 280 : ChatWidth - 44, 8, 32, 32),
                   "Закрыть список", Dismiss, (p, h, f) => p.CloseIcon(h, f));
        } finally { ResumeLayout(false); }
        if (Expanded && Visible) {
            Control next = null;
            foreach (Control c in Controls)
                if (focusTarget != null && c.Enabled && Object.Equals(c.Tag, focusTarget)) { next = c; break; }
            if (next != null) ActiveControl = next;
            else SelectNextControl(null, true, true, false, false);
        }
        Invalidate(true);
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (Frame == null || !Expanded) return;
        var p = new CornerPaint(e.Graphics, Frame.Panel, dpi);
        if (route != null) PaintChats(p);
        else if (problem != null) p.Problem(problem);
        else if (choice != null) p.Question(choice);
        else if (launch != null) p.Launch(launch);
        else if (windows != null) p.WindowsHeader(windows.Counter, windows.CanCopy, choosingRecipient);
        else p.Header("Смена входа", accounts.SavedCount + " из " + Slots.Count);
    }

    protected override void OnMouseWheel(MouseEventArgs e) {
        if (route != null) MoveChats(e.Delta < 0 ? 1 : -1);
        else if (windows != null && e.Delta != 0) Page(e.Delta < 0 ? 1 : -1);
        else base.OnMouseWheel(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        if (route != null) return ChatKey(key) || base.ProcessCmdKey(ref msg, key);
        if (key == Keys.Escape) {
            if (Confirming) Back(); else if (choosingRecipient) EndRecipients(); else Dismiss();
            return true;
        }
        if (key == (Keys.Control | Keys.T) && OfferChats) { ChooseChats(launch.Row); return true; }
        if (Expanded && !Confirming) {
            if (key == Keys.F5) {
                if (windows != null || (problem != null && LoadWindows != null)) ShowWindows(true);
                else LoadRows(true);
                return true;
            }
            if (windows != null) {
                if (key == Keys.PageUp || key == Keys.Left) { Page(-1); return true; }
                if (key == Keys.PageDown || key == Keys.Right) { Page(1); return true; }
                if (key == (Keys.Control | Keys.N)) { ChooseWindow(null); return true; }
                if (key == (Keys.Control | Keys.T)) { StartRecipients(); return true; }
            }
            if (key == Keys.Up || key == Keys.Down) {
                SelectNextControl(ActiveControl, key == Keys.Down, true, false, true);
                return true;
            }
            int n = key >= Keys.NumPad1 && key <= Keys.NumPad4 ? key - Keys.NumPad0 : key - Keys.D0;
            if (accounts != null && n >= 1 && n <= Slots.Count) { Choose(n); return true; }
        }
        if (Confirming && (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down)) {
            ActiveControl = Controls[key == Keys.Right || key == Keys.Down ? 1 : 0];
            return true;
        }
        if (key == Keys.Enter && ActiveControl is CornerButton) {
            ((CornerButton)ActiveControl).PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Dismiss(); }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing) {
        if (disposing) Forget();
        base.Dispose(disposing);
    }
}
