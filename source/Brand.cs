using System;
using System.Drawing;
using System.Drawing.Drawing2D;

internal static class Brand {
    public static GraphicsPath Round(RectangleF rect, float r) {
        var path = new GraphicsPath();
        float d = r * 2;
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Draw(Graphics g, Rectangle rect) {
        Draw(g, rect, Color.FromArgb(61, 198, 169), Color.FromArgb(12, 49, 45));
    }
    internal static void Draw(Graphics g, Rectangle rect, Color accent, Color ink) {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(rect.X, rect.Y);
        g.ScaleTransform(rect.Width / 48f, rect.Height / 48f);
        using (var shape = Round(new RectangleF(1, 1, 46, 46), 13))
        using (var brush = new LinearGradientBrush(new Point(4, 1), new Point(40, 47),
                                                  Color.FromArgb((accent.R+255)/2, (accent.G+255)/2, (accent.B+255)/2), accent))
            g.FillPath(brush, shape);
        using (var pen = new Pen(ink, 3.5f)) {
            pen.LineJoin = LineJoin.Round;
            pen.StartCap = pen.EndCap = LineCap.Round;
            g.DrawLines(pen, new[] { new Point(12, 18), new Point(34, 18), new Point(28, 12) });
            g.DrawLines(pen, new[] { new Point(36, 30), new Point(14, 30), new Point(20, 36) });
        }
        g.Restore(state);
    }
}
