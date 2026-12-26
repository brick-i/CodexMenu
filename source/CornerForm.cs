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
    bool left;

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
        if (Expanded) { Popup.Dismiss(); return; }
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
    CornerAccounts.Row choice;
    string problem;
    Rectangle host;
    int dpi;
    bool left;
    internal bool Expanded { get { return accounts != null || problem != null; } }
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
        int h = !Expanded ? 0 : Confirming || problem != null ? 230 : CornerLayout.ListHeight(accounts.Rows.Count);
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
                if (row.Saved && row.Card.Avatar != null) UpdatePhoto(accounts, row, refresh, pictures.Token);
            }
        } catch (Exception ex) { Forget(); problem = ex.Message; }
        Rebuild();
    }

    async void UpdatePhoto(CornerAccounts owner, CornerAccounts.Row row, bool refresh, CancellationToken token) {
        bool ok = await Task.Run(() => row.Card.Avatar.Update(refresh, token));
        if (!ok || token.IsCancellationRequested || IsDisposed || owner != accounts) return;
        row.RefreshPhoto();
        Invalidate(true);
    }

    internal void OpenList() {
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
            } else if (accounts != null) {
                int y = CornerLayout.RowTop;
                foreach (var item in accounts.Rows) {
                    var row = item;
                    var rect = new Rectangle(Frame.Px(9), Frame.Px(y), Frame.Px(268), Frame.Px(48));
                    Button(rect, row.Title + ", " + row.Detail, row.Current ? null : (Action)(() => Choose(row.Number)),
                           (p, h, f) => p.Row(row, h, f));
                    y += CornerLayout.RowHeight;
                }
                Button(new Rectangle(Frame.Px(242), Frame.Px(9), Frame.Px(32), Frame.Px(32)),
                       "Параметры Codex Menu", options, (p, h, f) => p.More(h, f));
            }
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
        else p.Header("Codex Menu", accounts.SavedCount + " из " + Slots.Count);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) {
        if (key == Keys.Escape) {
            if (Confirming) Back(); else Dismiss();
            return true;
        }
        if (Expanded && !Confirming) {
            if (key == Keys.F5) { LoadRows(true); return true; }
            if (key == Keys.Up || key == Keys.Down) {
                SelectNextControl(ActiveControl, key == Keys.Down, true, false, true);
                return true;
            }
            int n = key >= Keys.NumPad1 && key <= Keys.NumPad4 ? key - Keys.NumPad0 : key - Keys.D0;
            if (n >= 1 && n <= Slots.Count) { Choose(n); return true; }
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
