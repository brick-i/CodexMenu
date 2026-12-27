using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

internal sealed class CornerMenuRenderer : ToolStripRenderer {
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {
        e.Graphics.Clear(CodexTheme.Current.Surface);
    }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
        using (var pen = new Pen(CodexTheme.Current.Outline)) {
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
    }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
        if (!e.Item.Selected) return;
        var r = new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Brand.Round(r, 6))
        using (var brush = new SolidBrush(CodexTheme.Current.Hover)) e.Graphics.FillPath(brush, path);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
        e.TextColor = CodexTheme.Current.Ink;
        base.OnRenderItemText(e);
    }
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
        int y = e.Item.Height / 2;
        using (var pen = new Pen(CodexTheme.Current.Outline)) e.Graphics.DrawLine(pen, 6, y, e.Item.Width - 6, y);
    }
}

// All geometry is in device pixels for the current host monitor.
internal sealed class CornerPaint {
    readonly Graphics g;
    readonly int dpi;
    readonly Rectangle box;
    static CodexTheme Theme { get { return CodexTheme.Current; } }
    internal static Color Surface { get { return Theme.Surface; } }
    static Color Line { get { return Theme.Outline; } }
    static Color Dim { get { return Theme.Secondary; } }
    static Color Ink { get { return Theme.Ink; } }
    static Color Soft { get { return Theme.Hover; } }
    static Color Accent { get { return Theme.AccentText; } }
    internal CornerPaint(Graphics graphics, Rectangle rect, int scale) {
        g = graphics;
        box = rect;
        dpi = scale;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    }
    int S(int n) { return CornerLayout.Pixels(n, dpi); }
    Rectangle R(int x, int y, int w, int h) { return new Rectangle(box.Left + S(x), box.Top + S(y), S(w), S(h)); }
    void Box(Rectangle rect, int radius, Color fill, Color outline) {
        float thick = Math.Max(1f, dpi / 96f);
        using (var shape = Brand.Round(new RectangleF(rect.X + thick / 2, rect.Y + thick / 2,
                           rect.Width - thick, rect.Height - thick), S(radius)))
        using (var bg = new SolidBrush(fill))
        using (var edge = new Pen(outline, thick)) {
            g.FillPath(bg, shape);
            g.DrawPath(edge, shape);
        }
    }
    void Text(string text, Rectangle rect, int size, Color ink, bool bold, bool center, bool wrap) {
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
            (wrap ? TextFormatFlags.WordBreak | TextFormatFlags.Top : TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter) |
            (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);
        float px = Math.Max(11, size + Theme.Size - 14);
        if (wrap) px = Math.Min(14, px);
        using (var font = Theme.FontAt(px * dpi / 96f, bold))
            TextRenderer.DrawText(g, text, font, rect, ink, flags);
    }
    void Symbol(string type, int x, int y, Color ink) {
        var state = g.Save();
        g.TranslateTransform(box.Left + S(x), box.Top + S(y));
        g.ScaleTransform(dpi / 96f, dpi / 96f);
        using (var p = new Pen(ink, Theme.HighContrast ? 1.9f : 1.4f)) {
            p.StartCap = p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            if (type == "accounts") {
                g.DrawEllipse(p, -6.5f, -8f, 7f, 7f);
                g.DrawBezier(p, -9f, 7f, -9f, .4f, 3f, .4f, 3f, 7f);
                g.DrawBezier(p, 4f, -7.5f, 8f, -7f, 8f, -2f, 4f, -1.5f);
                g.DrawBezier(p, 6f, 2f, 8f, 2.4f, 9f, 4f, 9f, 6.7f);
            } else if (type == "check") {
                g.DrawLines(p, new[] { new Point(-5, 0), new Point(-2, 3), new Point(5, -4) });
            } else if (type == "plus") {
                g.DrawLine(p, -6, 0, 6, 0);
                g.DrawLine(p, 0, -6, 0, 6);
            } else if (type == "close") {
                g.DrawLine(p, -4, -4, 4, 4);
                g.DrawLine(p, 4, -4, -4, 4);
            } else if (type == "previous" || type == "next") {
                int n = type == "previous" ? 1 : -1;
                g.DrawLines(p, new[] { new Point(2 * n, -4), new Point(-2 * n, 0), new Point(2 * n, 4) });
            } else if (type == "open") {
                g.DrawRectangle(p, -7, -5, 14, 11);
                g.DrawLine(p, -7, -2, 7, -2);
            } else if (type == "more") {
                using (var b = new SolidBrush(ink))
                    for (int i = -1; i <= 1; i++) g.FillEllipse(b, 5 * i - 1.3f, -1.3f, 2.6f, 2.6f);
            } else {
                int n = type == "up" ? 1 : -1;
                g.DrawLines(p, new[] { new Point(-4, 2 * n), new Point(0, -2 * n), new Point(4, 2 * n) });
            }
        }
        g.Restore(state);
    }

    internal void Pill(bool compact, bool open, bool hot, bool focused) {
        Box(box, 13, hot ? Soft : Surface, focused ? Accent : hot ? Theme.Muted : Line);
        Symbol("accounts", compact ? 20 : 21, 20, open ? Accent : Ink);
        if (!compact) {
            Text("Аккаунты", R(40, 0, 85, 39), 14, Ink, false, false, false);
            Symbol(open ? "down" : "up", 134, 20, open ? Accent : Dim);
        }
    }

    internal void Header(string title, string count) {
        Box(box, 15, Surface, Line);
        Text(title, R(17, 7, count == null ? 220 : 126, 34), 14, Ink, true, false, false);
        if (count != null) Text(count, R(146, 7, 54, 35), 12, Dim, false, true, false);
        using (var p = new Pen(Line)) g.DrawLine(p, S(14), S(47), box.Right - S(14), S(47));
    }

    internal void More(bool hot, bool focused) {
        if (hot || focused) Box(box, 8, Soft, focused ? Accent : Soft);
        Symbol("more", 16, 16, hot ? Ink : Dim);
    }

    internal void CloseIcon(bool hot, bool focused) {
        if (hot || focused) Box(box, 8, Soft, focused ? Accent : Soft);
        Symbol("close", 16, 16, hot ? Ink : Dim);
    }

    internal void Row(CornerAccounts.Row row, bool hot, bool focused) {
        Color fill = hot ? Soft : row.Current ? Theme.Selected : Surface;
        if (hot || row.Current || focused) Box(box, 10, fill, focused ? Accent : fill);
        var icon = R(9, 8, 32, 32);
        if (row.Saved) {
            Ui.Avatar(g, icon, row.Card, row.Photo, row.Title);
        } else {
            using (var pen = new Pen(Line, Math.Max(1, S(1)))) g.DrawEllipse(pen, icon);
            Symbol(row.Current ? "accounts" : "plus", 25, 24, Dim);
        }
        Text(row.Title, R(52, 4, 182, 21), 14, Ink, row.Current, false, false);
        Color detail = CodexTheme.Legible(row.Current && row.Saved ? Accent : Dim, fill, 4.5);
        Text(row.Detail, R(52, 24, 182, 19), 12, detail, false, false, false);
        if (row.Current && row.Saved) Symbol("check", 249, 24, Accent);
        else if (!row.Current) Text(row.Number.ToString(), R(237, 7, 24, 32), 12, Dim, false, true, false);
    }

    internal void WindowRow(CornerWindows.Row row, bool hot, bool focused) {
        Color fill = hot ? Soft : row.Current ? Theme.Selected : Surface;
        if (hot || row.Current || focused) Box(box, 10, fill, focused ? Accent : fill);
        Ui.Avatar(g, R(9, 8, 32, 32), row.Card, row.Photo, row.Title);
        Text(row.Title, R(52, 4, 182, 21), 14, Ink, row.Current, false, false);
        Color detail = CodexTheme.Legible(row.Current ? Accent : Dim, fill, 4.5);
        Text(row.Detail, R(52, 24, 182, 19), 12, detail, false, false, false);
        if (row.Current) Symbol("check", 249, 24, Accent);
        else if (row.ProcessId == 0) Symbol("open", 249, 24, Dim);
        else Symbol("next", 249, 24, Ink);
    }

    internal void NewWindow(bool hot, bool focused) {
        Color fill = hot ? Theme.AccentHover : Theme.Accent;
        Box(box, 10, fill, focused ? Ink : fill);
        Symbol("plus", box.Width * 48 / dpi - 54, 18, Theme.AccentInk);
        var label = box;
        label.X += S(10);
        Text("Новое окно", label, 13, Theme.AccentInk, true, true, false);
    }

    internal void PageButton(bool next, bool enabled, bool hot, bool focused) {
        if (hot || focused) Box(box, 9, Soft, focused ? Accent : Soft);
        Symbol(next ? "next" : "previous", 18, 18, enabled ? Ink : Theme.Muted);
    }

    internal void Question(CornerAccounts.Row row) {
        Header(row.Saved ? "Сменить аккаунт?" : "Добавить аккаунт?", null);
        Text(row.Saved ? row.Title : "Новый аккаунт · Слот " + row.Number, R(16, 56, 254, 25), 15, Ink, true, false, false);
        string body = "Сохраните работу. Codex и ChatGPT закроются. Задачи могут прерваться.";
        if (!row.Saved) body += "\nПосле перезапуска войдите в новый аккаунт.";
        Text(body, R(16, 88, 254, 99), 13, Dim, false, false, true);
    }
    internal void Problem(string message) {
        Header("Проверьте вход", null);
        Text(message, R(16, 62, 254, 112), 13, Dim, false, false, true);
    }

    internal void Action(string label, bool primary, bool hot, bool focused) {
        Color fill = primary ? hot ? Theme.AccentHover : Theme.Accent : hot ? Line : Soft;
        Box(box, 9, fill, focused ? Ink : fill);
        Text(label, box, 13, primary ? Theme.AccentInk : Ink, true, true, false);
    }
}

internal sealed class CornerButton : Button {
    internal Action Pressing;
    readonly Action<CornerPaint, bool, bool> draw;
    int dpi;
    bool hover;
    internal CornerButton(Rectangle bounds, int scale, string label, Action click, Action<CornerPaint, bool, bool> render) {
        dpi = scale;
        draw = render;
        Bounds = bounds;
        AccessibleName = label;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseMnemonic = false;
        TabStop = click != null;
        ApplyTheme();
        if (click != null) Click += (s, e) => click();
        else { Enabled = false; AccessibleRole = AccessibleRole.StaticText; }
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    internal void SetScale(int scale) { dpi = scale; }
    protected override void WndProc(ref Message m) {
        if (Pressing != null && m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }
    protected override void OnMouseDown(MouseEventArgs e) {
        if (e.Button == MouseButtons.Left && Pressing != null) Pressing();
        base.OnMouseDown(e);
    }
    internal void ApplyTheme() {
        BackColor = CornerPaint.Surface;
        Cursor = TabStop && CodexTheme.Current.Hand ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(BackColor);
        draw(new CornerPaint(e.Graphics, ClientRectangle, dpi), Enabled && hover, Focused && ShowFocusCues);
    }
}
