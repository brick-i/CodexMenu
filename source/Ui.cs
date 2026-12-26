using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using System.Runtime.InteropServices;

internal static class Ui {
    public static Color Hex(int rgb) { return Color.FromArgb(255, Color.FromArgb(rgb)); }
    public static readonly Color Bg = Hex(0x151719), Tile = Hex(0x212427), Hover = Hex(0x2A2E32), Edge = Hex(0x34383D);
    public static readonly Color Ink = Hex(0xF5F7F9), Sub = Hex(0xA7AFBA), Mint = Hex(0x78E5BF), Deep = Hex(0x103A31);
    public static readonly Color Selected = Hex(0x1B302B), Gold = Hex(0xF5C779), Red = Hex(0xFFAAA9);
    static readonly float Scale = GetScale();
    static float GetScale() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
    public static int S(int x) { return (int)Math.Round(x * Scale); }
    public static Rectangle R(int x, int y, int w, int h) { return new Rectangle(S(x), S(y), S(w), S(h)); }
    public static Font Face(float size, bool semibold) {
        return new Font(semibold ? "Segoe UI Semibold" : "Segoe UI", size * Scale, FontStyle.Regular, GraphicsUnit.Pixel);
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

    public static void Avatar(Graphics g, Rectangle rect, Profile card, Bitmap photo, string name) {
        int[] inks = { 0x90E7CE, 0xC4B4FF, 0xFFCA8D, 0x99D4FF };
        int[] fills = { 0x254E46, 0x423958, 0x553F30, 0x27465E };
        int i = card.Number - 1;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var background = new SolidBrush(Hex(fills[i]))) g.FillEllipse(background, rect);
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
            string letter = String.IsNullOrWhiteSpace(name) ? "?" : StringInfo.GetNextTextElement(name.Trim()).ToUpperInvariant();
            if (name == "Аккаунт " + card.Number) letter = card.Number.ToString();
            Text(g, letter, rect, Hex(inks[i]), rect.Width / Scale * .45f, true, true);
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
        Cursor = Cursors.Hand;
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
        Color bg = main ? Ui.Mint : quiet ? BackColor : Ui.Tile;
        Color fg = main ? Ui.Deep : Kind == Kind.Remove ? Ui.Red : quiet ? Ui.Sub : Ui.Ink;
        if (!Enabled) { bg = quiet ? BackColor : Ui.Tile; fg = Ui.Hex(0x77808A); }
        else if (Pressed) bg = main ? Ui.Hex(0x55C6A0) : Ui.Edge;
        else if (Hovered || HasFocus) {
            bg = main ? Ui.Hex(0x9BF4D6) : Ui.Hover;
            if (quiet) fg = Ui.Ink;
        }
        var border = HasFocus ? Ui.Ink : main || quiet ? bg : Ui.Edge;
        Ui.Box(g, ClientRectangle, 9, bg, border);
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
        int on = 1;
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
        box.Paint += (s, e) => Ui.Box(e.Graphics, box.ClientRectangle, 8, Ui.Tile, input.Focused ? Ui.Mint : Ui.Edge);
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
