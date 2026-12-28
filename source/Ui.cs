using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using System.Runtime.InteropServices;

internal static class Ui {
    public static Color Hex(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
    static CodexTheme Theme { get { return CodexTheme.Current; } }
    internal static Color Bg { get { return Theme.Background; } }
    internal static Color Tile { get { return Theme.Surface; } }
    internal static Color Edge { get { return Theme.Outline; } }
    internal static Color Hover { get { return Theme.Hover; } }
    internal static Color Ink { get { return Theme.Ink; } }
    internal static Color Sub { get { return Theme.Secondary; } }
    internal static Color Accent { get { return Theme.AccentText; } }
    internal static Color Selected { get { return Theme.Selected; } }
    internal static Color Gold { get { return Theme.Warning; } }
    internal static Color Red { get { return Theme.Error; } }
    static readonly float Scale = GetScale();
    static float GetScale() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
    public static int S(int x) { return (int)Math.Round(x * Scale); }
    public static Rectangle R(int x, int y, int w, int h) { return new Rectangle(S(x), S(y), S(w), S(h)); }
    public static Font Face(float size, bool semibold) {
        return Theme.FontAt(size * Scale, semibold);
    }
    public static void Text(Graphics g, string value, Rectangle box, Color color, float size, bool bold, bool center) {
        using (var font = Face(size, bold))
            TextRenderer.DrawText(g, value, font, box, color, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                (center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
    }
    public static void Box(Graphics g, Rectangle rect, int radius, Color fill, Color border) {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float width = Math.Max(1f, Scale);
        using (var path = Brand.Round(new RectangleF(rect.X + width / 2, rect.Y + width / 2,
                    rect.Width - width, rect.Height - width), S(radius)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(border, width)) {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }
    }

    internal static string Initials(string name, int number) {
        if (String.IsNullOrWhiteSpace(name)) return "?";
        if (name == "Аккаунт " + number) return number.ToString();
        if (name.StartsWith("Профиль ", StringComparison.Ordinal)) {
            int index;
            if (Int32.TryParse(name.Substring(8), out index) && index > 0 && index < 1000)
                return index.ToString();
        }
        var words = name.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        string first = StringInfo.GetNextTextElement(words[0]);
        if (words.Length > 1) first += StringInfo.GetNextTextElement(words[words.Length - 1]);
        return first.ToUpperInvariant();
    }

    public static void Avatar(Graphics g, Rectangle rect, Profile card, Bitmap photo, string name) {
        // The tint follows the profile theme. Initials remain stable across pages.
        Color neutral = CodexTheme.Mix(Theme.Surface, Theme.Ink, Theme.Dark ? .10 : .08);
        int tint = String.IsNullOrEmpty(name) ? 0 : name[0] % 4;
        Color fill = CodexTheme.Mix(neutral, Theme.Accent, .055 + tint * .046);
        Color letterInk = CodexTheme.Legible(CodexTheme.Mix(Theme.Ink, Theme.AccentText, .45),
                                              fill, Theme.HighContrast ? 7 : 4.5);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var background = new SolidBrush(fill)) g.FillEllipse(background, rect);
        if (photo != null) {
            var state = g.Save();
            using (var clip = new GraphicsPath()) {
                clip.AddEllipse(rect);
                g.SetClip(clip);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(photo, rect);
            }
            g.Restore(state);
        } else {
            string label = Initials(name, card.Number);
            int length = new StringInfo(label).LengthInTextElements;
            Text(g, label, rect, letterInk, rect.Width / Scale * (length == 1 ? .44f : length == 2 ? .35f : .30f), true, true);
        }
    }

    public static void Glyph(Graphics g, string name, int cx, int cy, Color ink) {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(cx, cy);
        g.ScaleTransform(Scale, Scale);
        using (var pen = new Pen(ink, 1.65f)) {
            pen.LineJoin = LineJoin.Round;
            pen.StartCap = pen.EndCap = LineCap.Round;
            if (name == "edit") {
                g.DrawPolygon(pen, new[] { new Point(-7,7), new Point(-6,3), new Point(4,-7),
                    new Point(7,-4), new Point(-3,6) });
                g.DrawLine(pen, 2, -5, 5, -2);
            } else if (name == "refresh") {
                g.DrawArc(pen, -7, -7, 14, 14, -33, 302);
                g.DrawLines(pen, new[] { new Point(6,-8), new Point(6,-3), new Point(1,-3) });
            } else if (name == "folder") {
                g.DrawPolygon(pen, new[] { new Point(-9,-7), new Point(-3,-7), new Point(0,-4),
                    new Point(9,-4), new Point(9,7), new Point(-9,7) });
                g.DrawLine(pen, -9, -1, 9, -1);
            }
        }
        g.Restore(state);
    }
}

internal enum Kind { Main, Normal, Quiet, Remove, Edit, Refresh }

internal class ActionButton : Button {
    public Kind Kind;
    protected bool Hovered, Pressed;
    public ActionButton() {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = CodexTheme.Current.Hand ? Cursors.Hand : Cursors.Default;
        UseMnemonic = false;
        TabStop = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { Hovered = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { Hovered = Pressed = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { Pressed = true; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected bool HasFocus { get { return Focused && ShowFocusCues; } }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.Clear(BackColor);
        bool main = Kind == Kind.Main;
        bool quiet = Kind == Kind.Edit || Kind == Kind.Quiet || Kind == Kind.Refresh;
        Color bg = main ? CodexTheme.Current.Accent : quiet ? BackColor : Ui.Tile;
        Color fg = main ? CodexTheme.Current.AccentInk : Kind == Kind.Remove ? Ui.Red : quiet ? Ui.Sub : Ui.Ink;
        if (!Enabled) { bg = quiet ? BackColor : Ui.Tile; fg = Ui.Sub; }
        else if (Pressed) bg = main ? CodexTheme.Current.AccentHover : Ui.Edge;
        else if (Hovered || HasFocus) {
            bg = main ? CodexTheme.Current.AccentHover : Ui.Hover;
            if (quiet) fg = Ui.Ink;
        }
        fg = CodexTheme.Legible(fg, bg, 4.5);
        var border = HasFocus ? fg : main || quiet ? bg : Ui.Edge;
        Ui.Box(g, ClientRectangle, 10, bg, border);
        if (Kind == Kind.Edit || Kind == Kind.Refresh)
            Ui.Glyph(g, Kind == Kind.Edit ? "edit" : "refresh", Width / 2, Height / 2, fg);
        else Ui.Text(g, Text, ClientRectangle, fg, 14, true, true);
    }
}

internal class ScreenForm : Form {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    protected readonly ToolTip Tips = new ToolTip { InitialDelay = 350, ReshowDelay = 100, AutoPopDelay = 8000 };
    readonly Font face;
    readonly Icon appIcon;
    internal ScreenForm(string title, int width, int height) {
        AutoScaleMode = AutoScaleMode.None;
        Text = title;
        BackColor = Ui.Bg;
        ForeColor = Ui.Ink;
        face = Ui.Face(14, false);
        Font = face;
        appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Icon = appIcon;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        KeyPreview = true;
        DoubleBuffered = true;
        int available = Screen.FromPoint(Cursor.Position).WorkingArea.Height - SystemInformation.CaptionHeight - Ui.S(32);
        AutoScroll = true;
        ClientSize = new Size(Ui.S(width) + (Ui.S(height) > available ? SystemInformation.VerticalScrollBarWidth : 0),
                              Math.Min(Ui.S(height), Math.Max(250, available)));
        AutoScrollMinSize = new Size(Ui.S(width), Ui.S(height));
    }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int on = CodexTheme.Current.Dark ? 1 : 0;
        try { DwmSetWindowAttribute(Handle, 20, ref on, 4); }
        catch (DllNotFoundException) {} catch (EntryPointNotFoundException) {}
    }
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        e.Graphics.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        PaintSurface(e.Graphics);
    }
    protected virtual void PaintSurface(Graphics g) {}
    protected Label LabelAt(string text, int x, int y, int w, int h, int size, bool bold, Color color) {
        var l = new Label { Text = text, Bounds = Ui.R(x, y, w, h), Font = Ui.Face(size, bold),
                            UseMnemonic = false, ForeColor = color, AutoEllipsis = true };
        Controls.Add(l);
        return l;
    }
    protected ActionButton ButtonAt(string text, int x, int y, int w, int h, Kind kind, Action click) {
        var b = new ActionButton { Text = text, Bounds = Ui.R(x, y, w, h), Kind = kind, BackColor = Ui.Bg, AccessibleName = text };
        b.Click += (s, e) => click();
        Controls.Add(b);
        return b;
    }
    protected TextBox Field(string text, string label, int x, int y, int w, int maxLength) {
        var box = new Panel { Bounds = Ui.R(x, y, w, 42), BackColor = Ui.Bg };
        var input = new TextBox { Text = text, Bounds = Ui.R(12, 10, w - 24, 23), Font = Ui.Face(15, false),
                                  ForeColor = Ui.Ink, BackColor = Ui.Tile, MaxLength = maxLength,
                                  AccessibleName = label, BorderStyle = BorderStyle.None };
        box.Paint += (s, e) => Ui.Box(e.Graphics, box.ClientRectangle, 8, Ui.Tile, input.Focused ? Ui.Accent : Ui.Edge);
        input.Enter += (s, e) => box.Invalidate();
        input.Leave += (s, e) => box.Invalidate();
        box.Controls.Add(input);
        Controls.Add(box);
        return input;
    }
    protected void Error(Exception ex) {
        MessageBox.Show(this, ex.Message, "Codex Menu", MessageBoxButtons.OK,
                        ex is OperationCanceledException ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }
    protected override void Dispose(bool disposing) {
        if (disposing) {
            Tips.Dispose();
            foreach (Control c in Controls) {
                if (c is Label) c.Font.Dispose();
                if (c is Panel) foreach (Control input in c.Controls) input.Font.Dispose();
            }
            face.Dispose();
            if (appIcon != null) appIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
