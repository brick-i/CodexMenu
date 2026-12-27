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
            (p, h, f) => p.Pill(Frame != null && Frame.Compact, Expanded, h, f));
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
            using (var shape = Brand.Round(ClientRectangle, Frame.Px(13))) Region = new Region(shape);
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

internal sealed class CornerPopup : Form {
    readonly Func<CornerAccounts> load;
    readonly Action<CornerAccounts, int> commit;
    readonly Action settings;
    readonly Action options;
    readonly Stopwatch confirmation = new Stopwatch();
    CancellationTokenSource pictures;
    CornerAccounts accounts;
    CornerWindows windows;
    internal Func<CornerWindows> LoadWindows;
    internal Action<int, int> OpenWindow;
    CornerAccounts.Row choice;
    string problem;
    Rectangle host;
    int dpi;
    bool left;
    internal bool Expanded { get { return accounts != null || windows != null || problem != null; } }
    internal bool Confirming { get { return choice != null; } }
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
        int h = !Expanded ? 0 : Confirming || problem != null ? 230 :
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
        if (pictures != null) { pictures.Cancel(); pictures.Dispose(); pictures = null; }
        if (accounts != null) { accounts.Dispose(); accounts = null; }
        if (windows != null) { windows.Dispose(); windows = null; }
        choice = null;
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
        if (windows == null || windows.Page + change < 0 || windows.Page + change >= windows.Pages) return;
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
    void Back() {
        choice = null;
        confirmation.Reset();
        Rebuild();
    }

    void Confirm() {
        // A second mouse-up from double-clicking a row must never confirm the restart.
        if (choice == null || confirmation.ElapsedMilliseconds < SystemInformation.DoubleClickTime) return;
        try {
            accounts.Validate(choice.Number);
            commit(accounts, choice.Number);
        } catch (Exception ex) { Forget(); problem = ex.Message; Rebuild(); }
    }

    CornerButton Button(Rectangle rect, string accessible, Action click, Action<CornerPaint, bool, bool> draw) {
        var control = new CornerButton(rect, dpi, accessible, click, draw) { TabIndex = Controls.Count };
        Controls.Add(control);
        return control;
    }

    void BuildWindows() {
        int y = CornerLayout.RowTop;
        foreach (var item in windows.Rows) {
            var row = item;
            var rect = new Rectangle(Frame.Px(9), Frame.Px(y), Frame.Px(268), Frame.Px(48));
            Button(rect, row.Title + ", " + row.Detail, row.Current ? null :
                (Action)(() => OpenWindow(row.Window.Id, row.ProcessId)), (p, h, f) => p.WindowRow(row, h, f));
            y += CornerLayout.RowHeight;
        }
        y = windows.Height - CornerWindows.Footer;
        bool many = windows.Pages > 1;
        Button(new Rectangle(Frame.Px(12), Frame.Px(y), Frame.Px(many ? 178 : 262), Frame.Px(36)),
               "Новое окно", () => OpenWindow(0, 0), (p, h, f) => p.NewWindow(h, f));
        if (many) {
            bool prev = windows.Page > 0, next = windows.Page + 1 < windows.Pages;
            Button(new Rectangle(Frame.Px(196), Frame.Px(y), Frame.Px(36), Frame.Px(36)),
                   "Предыдущая страница", prev ? (Action)(() => Page(-1)) : null,
                   (p, h, f) => p.PageButton(false, prev, h, f));
            Button(new Rectangle(Frame.Px(238), Frame.Px(y), Frame.Px(36), Frame.Px(36)),
                   "Следующая страница", next ? (Action)(() => Page(1)) : null,
                   (p, h, f) => p.PageButton(true, next, h, f));
        }
    }

    void BuildHeader() {
        Button(new Rectangle(Frame.Px(206), Frame.Px(9), Frame.Px(32), Frame.Px(32)),
               "Параметры Codex Menu", options, (p, h, f) => p.More(h, f));
    }

    void Rebuild() {
        SuspendLayout();
        try {
            Frame = LayoutForState();
            while (Controls.Count > 0) Controls[0].Dispose();
            Bounds = Frame.PopupBounds;
            using (var shape = Brand.Round(Frame.Panel, Frame.Px(15))) Region = new Region(shape);
            if (Confirming || problem != null) {
                bool error = problem != null;
                string cancel = error ? "Закрыть" : "Отмена";
                string ok = error ? "Настроить" : choice.Saved ? "Сменить" : "Добавить";
                Button(new Rectangle(Frame.Px(14), Frame.Px(180), Frame.Px(120), Frame.Px(36)),
                       cancel, error ? (Action)Dismiss : Back, (p, h, f) => p.Action(cancel, false, h, f));
                Button(new Rectangle(Frame.Px(142), Frame.Px(180), Frame.Px(130), Frame.Px(36)),
                       ok, error ? settings : Confirm, (p, h, f) => p.Action(ok, true, h, f));
            } else if (windows != null) {
                BuildWindows();
                BuildHeader();
            } else if (accounts != null) {
                int y = CornerLayout.RowTop;
                foreach (var item in accounts.Rows) {
                    var row = item;
                    var rect = new Rectangle(Frame.Px(9), Frame.Px(y), Frame.Px(268), Frame.Px(48));
                    Button(rect, row.Title + ", " + row.Detail, row.Current ? null : (Action)(() => Choose(row.Number)),
                           (p, h, f) => p.Row(row, h, f));
                    y += CornerLayout.RowHeight;
                }
                BuildHeader();
            }
            Button(new Rectangle(Frame.Px(242), Frame.Px(9), Frame.Px(32), Frame.Px(32)),
                   "Закрыть список", Dismiss, (p, h, f) => p.CloseIcon(h, f));
        } finally { ResumeLayout(false); }
        if (Expanded && Visible) SelectNextControl(null, true, true, false, false);
        Invalidate(true);
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        if (Frame == null || !Expanded) return;
        var p = new CornerPaint(e.Graphics, Frame.Panel, dpi);
        if (problem != null) p.Problem(problem);
        else if (choice != null) p.Question(choice);
        else if (windows != null) p.Header("Аккаунты", windows.Counter);
        else p.Header("Смена входа", accounts.SavedCount + " из " + Slots.Count);
    }

    protected override void OnMouseWheel(MouseEventArgs e) {
        if (windows != null && e.Delta != 0) Page(e.Delta < 0 ? 1 : -1);
        else base.OnMouseWheel(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        if (key == Keys.Escape) {
            if (Confirming) Back(); else Dismiss();
            return true;
        }
        if (Expanded && !Confirming) {
            if (key == Keys.F5) {
                if (windows != null || (problem != null && LoadWindows != null)) ShowWindows(true);
                else LoadRows(true);
                return true;
            }
            if (windows != null) {
                if (key == Keys.PageUp || key == Keys.Left) { Page(-1); return true; }
                if (key == Keys.PageDown || key == Keys.Right) { Page(1); return true; }
                if (key == (Keys.Control | Keys.N)) { OpenWindow(0, 0); return true; }
            }
            if (key == Keys.Up || key == Keys.Down) {
                SelectNextControl(ActiveControl, key == Keys.Down, true, false, true);
                return true;
            }
            int n = key >= Keys.NumPad1 && key <= Keys.NumPad4 ? key - Keys.NumPad0 : key - Keys.D0;
            if (accounts != null && n >= 1 && n <= Slots.Count) { Choose(n); return true; }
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
