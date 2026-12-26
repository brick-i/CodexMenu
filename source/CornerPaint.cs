using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Pixel coordinates for this monitor only. No global change to Setup's DPI or theme.
internal sealed class CornerPaint {
    readonly Graphics g;
    readonly int dpi;
    readonly Rectangle box;
    internal static readonly Color Surface = Ui.Hex(0x1D1D20), Line = Ui.Hex(0x39393E), Dim = Ui.Hex(0xABABB4),
        Ink = Ui.Hex(0xF5F5F6), Soft = Ui.Hex(0x2D2D32), Mint = Ui.Hex(0x80E5C4), Dark = Ui.Hex(0x0F352C);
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
        using (var font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size * dpi / 96f, FontStyle.Regular, GraphicsUnit.Pixel))
            TextRenderer.DrawText(g, text, font, rect, ink, flags);
    }
    void Symbol(string type, int x, int y, Color ink) {
        var state = g.Save();
        g.TranslateTransform(box.Left + S(x), box.Top + S(y));
        g.ScaleTransform(dpi / 96f, dpi / 96f);
        using (var p = new Pen(ink, 1.65f)) {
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
        Box(box, 14, hot ? Ui.Hex(0x303036) : Ui.Hex(0x202024), focused ? Mint : hot ? Ui.Hex(0x53535B) : Line);
        Symbol("accounts", compact ? 22 : 24, 22, Mint);
        if (!compact) {
            Text("Аккаунты", R(44, 1, 84, 41), 14, Ink, true, false, false);
            Symbol(open ? "down" : "up", 144, 22, Dim);
        }
    }

    internal void Header(string title, string count) {
        Box(box, 16, Surface, Line);
        Brand.Draw(g, R(16, 15, 20, 20));
        Text(title, R(46, 7, count == null ? 225 : 136, 35), 14, Ink, true, false, false);
        if (count != null) Text(count, R(184, 7, 51, 35), 12, Dim, false, true, false);
        using (var p = new Pen(Line)) g.DrawLine(p, S(14), S(47), box.Right - S(14), S(47));
    }

    internal void More(bool hot, bool focused) {
        if (hot || focused) Box(box, 8, Soft, focused ? Mint : Soft);
        Symbol("more", 16, 16, hot ? Ink : Dim);
    }

    internal void Row(CornerAccounts.Row row, bool hot, bool focused) {
        Color fill = hot ? Soft : row.Current ? Ui.Hex(0x20332F) : Surface;
        if (hot || row.Current || focused) Box(box, 10, fill, focused ? Mint : fill);
        var icon = R(9, 8, 32, 32);
        if (row.Saved) {
            Ui.Avatar(g, icon, row.Card, row.Photo, row.Title);
        } else {
            using (var pen = new Pen(Line, Math.Max(1, S(1)))) g.DrawEllipse(pen, icon);
            Symbol(row.Current ? "accounts" : "plus", 25, 24, Dim);
        }
        Text(row.Title, R(52, 4, 182, 21), 14, Ink, true, false, false);
        Text(row.Detail, R(52, 24, 182, 19), 12, row.Current && row.Saved ? Mint : Dim, false, false, false);
        if (row.Current && row.Saved) Symbol("check", 249, 24, Mint);
        else if (!row.Current) Text(row.Number.ToString(), R(237, 7, 24, 32), 12, Dim, false, true, false);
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
        Color fill = primary ? hot ? Ui.Hex(0xA3F2D9) : Mint : hot ? Line : Soft;
        Box(box, 9, fill, focused ? Ink : fill);
        Text(label, box, 13, primary ? Dark : Ink, true, true, false);
    }
}

internal sealed class CornerButton : Button {
    readonly Action<CornerPaint, bool, bool> draw;
    readonly int dpi;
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
        Cursor = click != null ? Cursors.Hand : Cursors.Default;
        BackColor = CornerPaint.Surface;
        if (click != null) Click += (s, e) => click();
        else { Enabled = false; AccessibleRole = AccessibleRole.StaticText; }
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(BackColor);
        draw(new CornerPaint(e.Graphics, ClientRectangle, dpi), Enabled && hover, Focused && ShowFocusCues);
    }
}
