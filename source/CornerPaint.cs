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
        float px = Math.Max(size <= 13 ? 12 : 13, size + Theme.Size - 14);
        if (wrap) px = Math.Min(15, px);
        using (var font = Theme.FontAt(px * dpi / 96f, bold))
            TextRenderer.DrawText(g, text, font, rect, ink, flags);
    }
    void Symbol(string type, int x, int y, Color ink) {
        var state = g.Save();
        g.TranslateTransform(box.Left + S(x), box.Top + S(y));
        g.ScaleTransform(dpi / 96f, dpi / 96f);
        using (var p = new Pen(ink, Theme.HighContrast ? 2.1f : 1.55f)) {
            p.StartCap = p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            if (type == "accounts") {
                g.DrawEllipse(p, -6.5f, -8f, 7f, 7f);
                g.DrawBezier(p, -9f, 7f, -9f, .4f, 3f, .4f, 3f, 7f);
                g.DrawBezier(p, 4f, -7.5f, 8f, -7f, 8f, -2f, 4f, -1.5f);
                g.DrawBezier(p, 6f, 2f, 8f, 2.4f, 9f, 4f, 9f, 6.7f);
            } else if (type == "check") {
                p.Width = 2;
                g.DrawLines(p, new[] { new Point(-5, 0), new Point(-2, 3), new Point(5, -4) });
            } else if (type == "plus") {
                g.DrawLine(p, -6, 0, 6, 0);
                g.DrawLine(p, 0, -6, 0, 6);
            } else if (type == "close") {
                g.DrawLine(p, -4.5f, -4.5f, 4.5f, 4.5f);
                g.DrawLine(p, 4.5f, -4.5f, -4.5f, 4.5f);
            } else if (type == "previous" || type == "next") {
                int n = type == "previous" ? 1 : -1;
                g.DrawLines(p, new[] { new Point(2 * n, -4), new Point(-2 * n, 0), new Point(2 * n, 4) });
            } else if (type == "open") {
                g.DrawRectangle(p, -7, -5, 14, 11);
                g.DrawLine(p, -7, -2, 7, -2);
            } else if (type == "chats") {
                g.DrawArc(p, -8, -7, 6, 6, 180, 90);
                g.DrawLine(p, -5, -7, 5, -7);
                g.DrawArc(p, 2, -7, 6, 6, 270, 90);
                g.DrawLine(p, 8, -4, 8, 1);
                g.DrawArc(p, 2, -2, 6, 6, 0, 90);
                g.DrawLines(p, new[] { new Point(5, 4), new Point(0, 4), new Point(-5, 8), new Point(-5, 4) });
                g.DrawArc(p, -8, -2, 6, 6, 90, 90);
                g.DrawLine(p, -8, 1, -8, -4);
                g.DrawLine(p, -3, -1.5f, 3, -1.5f);
            } else if (type == "search") {
                g.DrawEllipse(p, -7, -7, 11, 11);
                g.DrawLine(p, 2.5f, 2.5f, 7, 7);
            } else if (type == "switch") {
                g.DrawLine(p, -7, 0, 7, 0);
                g.DrawLines(p, new[] { new Point(2, -5), new Point(7, 0), new Point(2, 5) });
            } else if (type == "add-user") {
                g.DrawEllipse(p, -6.5f, -7, 6.5f, 6.5f);
                g.DrawBezier(p, -9, 7, -9, 1, 2, 1, 2, 7);
                g.DrawLine(p, 3, 0, 9, 0);
                g.DrawLine(p, 6, -3, 6, 3);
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

    Color On(Color ink, Color fill) {
        return CodexTheme.Legible(ink, fill, Theme.HighContrast ? 7 : 4.5);
    }
    void Rule(int y) {
        using (var p = new Pen(Line, Math.Max(1f, dpi / 96f)))
            g.DrawLine(p, box.Left + S(18), box.Top + S(y), box.Right - S(18), box.Top + S(y));
    }
    void Highlight(bool hot, bool focused) {
        if (hot || focused) Box(box, 10, Soft, focused ? Accent : Soft);
    }

    internal void Pill(bool compact, bool open, bool hot, bool focused, string status) {
        bool busy = status != null;
        Color fill = hot ? Soft : open ? Theme.Selected : Surface;
        Box(box, 14, fill, focused ? Accent : open ? CodexTheme.Mix(Line, Accent, .40) : hot ? Theme.Muted : Line);
        Symbol(busy ? "more" : "accounts", compact ? 20 : 22, 20, On(open || busy ? Accent : Ink, fill));
        if (!compact) {
            Text(status ?? "Аккаунты", R(37, 0, busy ? 102 : 82, 39), 14, On(Ink, fill), true, true, false);
            if (!busy) Symbol(open ? "down" : "up", 130, 20, On(open ? Accent : Dim, fill));
        }
    }

    internal void Header(string title, string count) {
        Box(box, 16, Surface, Line);
        Text(title, R(18, 0, count == null ? 258 : 150, 47), 16, Ink, true, false, false);
        if (!String.IsNullOrEmpty(count)) Text(count, R(168, 1, 70, 46), 13, Dim, false, true, false);
    }
    internal void WindowsHeader(string counter, bool copy, bool choosing) {
        Header(choosing ? "Кому скопировать чаты?" : "Аккаунты", null);
        int bottom = (int)Math.Round(box.Height * 96.0 / dpi);
        if (!String.IsNullOrEmpty(counter)) Text(counter, R(212, bottom - 41, 68, 36), 13, Dim, false, true, false);
        Rule(bottom - (copy ? 81 : 56));
        if (choosing) Text("Оригиналы останутся здесь", R(18, bottom - 78, 286, 34), 13, Dim, false, false, false);
    }

    internal void More(bool hot, bool focused) {
        Highlight(hot, focused);
        Symbol("more", 16, 16, hot ? Ink : Dim);
    }

    internal void CloseIcon(bool hot, bool focused) {
        Highlight(hot, focused);
        Symbol("close", 16, 16, hot ? Ink : Dim);
    }

    void Identity(Profile profile, Bitmap image, string title, string detail, bool current,
                  bool hot, bool focused, string glyph, int number) {
        Color fill = hot || focused ? Soft : Surface;
        Highlight(hot, focused);
        if (profile != null) Ui.Avatar(g, R(10, 10, 36, 36), profile, image, title);
        else Symbol(current ? "accounts" : "add-user", 28, 28, current ? Dim : Accent);
        Text(title, R(58, 5, 210, 24), 15, On(Ink, fill), true, false, false);
        Text(detail, R(58, 28, 210, 21), 13, On(current ? Accent : Dim, fill), false, false, false);
        if (current) {
            using (var brush = new SolidBrush(Theme.Accent)) g.FillEllipse(brush, R(276, 18, 20, 20));
            Symbol("check", 286, 28, Theme.AccentInk);
        }
        else if (number > 0) Text(number.ToString(), R(273, 8, 26, 40), 13, On(Dim, fill), false, true, false);
        else Symbol(glyph, 286, 28, On(hot || focused ? Ink : Dim, fill));
    }

    internal void Row(CornerAccounts.Row row, bool hot, bool focused) {
        Identity(row.Saved ? row.Card : null, row.Photo, row.Title, row.Detail, row.Current,
                 hot, focused, null, row.Number);
    }
    internal void WindowRow(CornerWindows.Row row, bool choosing, bool hot, bool focused) {
        Identity(row.Card, row.Photo, row.Title, row.Caption(choosing), row.Current, hot, focused,
                 choosing ? "next" : row.ProcessId == 0 ? "open" : "switch", 0);
    }

    internal void MenuItem(string glyph, string title, string key, bool hot, bool focused) {
        Highlight(hot, focused);
        Color fill = hot || focused ? Soft : Surface;
        Symbol(glyph, 28, 18, On(Ink, fill));
        Text(title, R(58, 0, key == "" ? 100 : 175, 36), 14, On(Ink, fill), false, false, false);
        if (key != "") Text(key, R(240, 0, 61, 36), 12, On(Dim, fill), false, true, false);
    }

    internal void ChatList(CornerWindows.Row recipient, string status, string counter, bool searchFocus) {
        Box(box, 16, Surface, Line);
        Text("Выберите чаты", R(18, 0, 152, 47), 16, Ink, true, false, false);
        Ui.Avatar(g, R(181, 12, 24, 24), recipient.Card, recipient.Photo, recipient.Title);
        Text(recipient.Title, R(214, 0, 136, 47), 13, Dim, false, false, false);
        if (counter != null) {
            Box(R(14, 47, 372, 36), 9, Theme.Background, searchFocus ? Accent : Line);
            Symbol("search", 34, 65, Dim);
            Text(counter, R(49, 299, 68, 39), 13, Dim, false, true, false);
            Rule(290);
        }
        if (!String.IsNullOrEmpty(status)) Text(status, R(22, 126, 356, 123), 14, Dim, false, true, true);
    }

    internal void ChatItem(ChatEntry entry, bool check, bool hot, bool focus) {
        if (entry == null) return;
        var fill = hot || focus ? Soft : Surface;
        Highlight(hot, focus);
        Box(R(12, 15, 18, 18), 5, check ? Theme.Accent : fill, check ? Theme.Accent : Theme.Muted);
        if (check) Symbol("check", 21, 24, Theme.AccentInk);
        Text(entry.Title, R(43, 2, 328, 23), 14, On(Ink, fill), true, false, false);
        Text(entry.Detail, R(43, 24, 328, 20), 12, On(Dim, fill), false, false, false);
    }

    internal void ReviewCopy(CornerWindows.Row to, string number, string note, bool firstUse, string first, string second, string page) {
        Box(box, 16, Surface, Line);
        Text("Скопировать " + number + "?", R(18, 0, 326, 50), 17, Ink, true, false, false);
        Ui.Avatar(g, R(20, 59, 40, 40), to.Card, to.Photo, to.Title);
        Text(to.Title, R(72, 53, 302, 26), 16, Ink, true, false, false);
        Text(to.ProcessId == 0 ? "Откроется новое окно" : "В уже открытое окно",
             R(72, 79, 300, 22), 13, Dim, false, false, false);
        Rule(110);
        int extra = second.Length > 0 || page.Length > 0 ? 23 : 0;
        int width = page.Length > 0 ? 205 : 331;
        Symbol("chats", 29, 131, Dim);
        Text(first, R(49, 119, width, 23), 14, Ink, true, false, false);
        if (second.Length > 0) Text(second, R(49, 142, width, 23), 14, Ink, false, false, false);
        if (page.Length > 0) Text(page, R(294, 124, 56, 36), 13, Dim, false, true, false);
        Text(note, R(19, 153 + extra, 362, 63), 13, Dim, false, false, true);
        if (firstUse) Text("Файл входа переместится в отдельную папку в DesktopLogins. Основной вход сохранится.",
                           R(19, 239, 362, 58), 13, Theme.Warning, false, false, true);
    }

    internal void PageButton(bool next, bool enabled, bool hot, bool focused) {
        Highlight(hot, focused);
        Symbol(next ? "next" : "previous", 18, 18, enabled ? Ink : Theme.Muted);
    }

    internal static string RestartNote(CornerAccounts.Row row) {
        return row.Saved ? "Сохраните работу. Codex и ChatGPT закроются. Задачи могут прерваться." :
            "Сохраните работу. Codex и ChatGPT закроются. После перезапуска войдите в новый аккаунт.";
    }
    void Summary(Profile card, Bitmap photo, string title, string subtitle, string note) {
        if (card != null) Ui.Avatar(g, R(18, 53, 40, 40), card, photo, title);
        else {
            using (var brush = new SolidBrush(Theme.Selected)) g.FillEllipse(brush, R(18, 53, 40, 40));
            Symbol("add-user", 38, 73, On(Accent, Theme.Selected));
        }
        Text(title, R(70, 50, 236, 24), 15, Ink, true, false, false);
        Text(subtitle, R(70, 73, 236, 22), 13, Dim, false, false, false);
        Text(note, R(18, 106, 288, 74), 14, Dim, false, false, true);
    }
    internal void Launch(WindowChoice launch) {
        var row = launch.Row;
        Header(row == null ? "Добавить аккаунт" : "Открыть в новом окне?", null);
        string sub = row == null ? "Новый вход в ChatGPT" : row.Label.Length > 0 ? row.Label :
            row.Window.Primary ? "Основной профиль" : "Сохранённый профиль";
        Summary(row == null ? null : row.Card, row == null ? null : row.Photo, launch.Title, sub, launch.Note);
    }
    internal void Question(CornerAccounts.Row row) {
        Header(row.Saved ? "Сменить аккаунт?" : "Добавить аккаунт?", null);
        Summary(row.Saved ? row.Card : null, row.Photo, row.Saved ? row.Title : "Аккаунт " + row.Number,
                "С перезапуском приложения", RestartNote(row));
    }
    internal void Problem(string message) {
        Header("Проверьте вход", null);
        Text(message, R(18, 57, 288, 117), 14, Dim, false, false, true);
    }
    internal void Action(string label, bool primary, bool hot, bool focused) {
        Color fill = primary ? hot ? Theme.AccentHover : Theme.Accent : hot ? Soft : Surface;
        Color ink = On(primary ? Theme.AccentInk : Ink, fill);
        Box(box, 10, fill, focused ? ink : primary ? fill : Line);
        Text(label, box, 14, ink, true, true, false);
    }
}

internal sealed class CornerButton : Button {
    internal Action Pressing;
    readonly Action<CornerPaint, bool, bool> draw;
    int dpi;
    bool hover, down;
    bool marked;
    internal void MarkChecked(bool value) {
        if (marked == value) return;
        marked = value;
        if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
    }
    protected override AccessibleObject CreateAccessibilityInstance() {
        return AccessibleRole == AccessibleRole.CheckButton ? new CheckInfo(this) : base.CreateAccessibilityInstance();
    }
    sealed class CheckInfo : ControlAccessibleObject {
        readonly CornerButton owner;
        internal CheckInfo(CornerButton button) : base(button) { owner = button; }
        public override AccessibleStates State {
            get { return base.State | (owner.marked ? AccessibleStates.Checked : AccessibleStates.None); }
        }
        public override string DefaultAction { get { return owner.marked ? "Снять выбор" : "Выбрать"; } }
        public override void DoDefaultAction() { owner.PerformClick(); }
    }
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
        if (e.Button == MouseButtons.Left) {
            if (Pressing != null) Pressing();
            down = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) {
        if (!Capture) { down = false; Invalidate(); }
        base.OnMouseCaptureChanged(e);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    internal void ApplyTheme() {
        BackColor = CornerPaint.Surface;
        Cursor = TabStop && CodexTheme.Current.Hand ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
        e.Graphics.Clear(BackColor);
        draw(new CornerPaint(e.Graphics, ClientRectangle, dpi), Enabled && hover, Enabled && (down || (Focused && ShowFocusCues)));
    }
}
