using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

// A one-time, user-initiated import from the visible profile page. No browser storage or scripts.
internal static class ProfilePage {
    public const string Address = "https://chatgpt.com/profile";
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flag);

    internal sealed class Item {
        public Rectangle Bounds;
        public string Text;
        public bool Image, Heading, Button;
        public Item(Rectangle bounds, string text, bool image, bool heading, bool button) {
            Bounds = bounds;
            Text = Profile.Clean(text ?? "", 110);
            Image = image;
            Heading = heading;
            Button = button;
        }
    }

    internal sealed class Match {
        public Rectangle Area;
        public string Name;
        public int Rank;
    }

    internal sealed class Result : IDisposable {
        public string Name;
        public Bitmap Image;
        public void Dispose() { if (Image != null) { Image.Dispose(); Image = null; } }
    }

    internal static bool IsOwnProfile(string url) {
        Uri u;
        return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == "https" && u.Host == "chatgpt.com" &&
               u.IsDefaultPort && u.UserInfo.Length == 0 && u.Fragment.Length == 0 && u.Query.Length == 0 &&
               (u.AbsolutePath == "/profile" || u.AbsolutePath == "/profile/") && u.IsWellFormedOriginalString();
    }

    static bool AvatarLabel(string text) {
        string s = text.ToLowerInvariant();
        return s.Contains("avatar") || s.Contains("profile photo") || s.Contains("profile image") ||
               s.Contains("profile picture") || s.Contains("аватар") || s.Contains("фото профиля") ||
               s.Contains("изображение профиля");
    }

    static bool LooksLikeName(string name) {
        if (name.Length == 0 || name.Length > 96 || name.Contains("@") || name.Contains("://") ||
            !name.Any(Char.IsLetter) || AvatarLabel(name)) return false;
        string s = name.ToLowerInvariant();
        return !new[] {"chatgpt", "profile", "профиль", "edit profile", "изменить профиль", "настройки",
                       "settings", "share", "поделиться", "activity", "активность", "showcase", "витрина",
                       "log in", "sign in", "войти", "new chat", "новый чат"}.Contains(s);
    }

    static bool Square(Rectangle page, Rectangle box, double zoom) {
        return page.Contains(box) && box.Width >= 44 * zoom && box.Width <= Math.Min(420, 230 * zoom) &&
               Math.Abs(box.Width - box.Height) <= 0.1 * box.Width && box.Top <= page.Y + page.Height * .65;
    }

    static bool Nearby(Rectangle photo, Rectangle text, double zoom) {
        bool below = text.Top >= photo.Bottom - 8 * zoom && text.Top < photo.Bottom + 130 * zoom &&
                     Math.Abs(text.Left + text.Width / 2 - photo.Left - photo.Width / 2) <= 190 * zoom;
        bool beside = text.Left >= photo.Right - 8 * zoom && text.Left < photo.Right + 120 * zoom &&
                      text.Top >= photo.Y - 30 * zoom && text.Top < photo.Bottom + 50 * zoom;
        return below || beside;
    }

    internal static Match Pick(Rectangle page, List<Item> items, double zoom) {
        var matches = new List<Match>();
        foreach (var image in items.Where(t => t.Image || t.Button)) {
            var box = image.Bounds;
            bool labeled = AvatarLabel(image.Text);
            if (!Square(page, box, zoom) || (image.Button && !labeled)) continue;
            var near = items.Where(t => !t.Image && !t.Button && page.Contains(t.Bounds) &&
                                       Nearby(box, t.Bounds, zoom)).ToList();
            bool handle = near.Any(t => t.Text.StartsWith("@", StringComparison.Ordinal) && t.Text.Length > 1);
            var title = near.Where(t => LooksLikeName(t.Text) && (t.Heading || t.Bounds.Height >= 19 * zoom))
                            .OrderByDescending(t => t.Heading).ThenByDescending(t => t.Bounds.Height).FirstOrDefault();
            if (!labeled && (!handle || title == null)) continue;
            if (title == null && !handle) continue;
            matches.Add(new Match {
                Area = box, Name = title == null ? null : title.Text,
                Rank = (labeled ? 8 : 0) + (handle ? 4 : 0) + (title != null ? 2 : 0) + (image.Image ? 1 : 0)
            });
        }
        var best = matches.OrderByDescending(x => x.Rank).FirstOrDefault();
        if (best == null || matches.Any(x => x.Rank == best.Rank && x.Area != best.Area)) return null;
        return best;
    }

    static bool Browser(IntPtr window) {
        if (window == IntPtr.Zero) return false;
        int pid;
        GetWindowThreadProcessId(window, out pid);
        using (var app = Process.GetProcessById(pid)) {
            string process = app.ProcessName.ToLowerInvariant();
            return process == "msedge" || process == "chrome" || process == "brave" || process == "firefox";
        }
    }

    static Rectangle Bounds(System.Windows.Rect b) {
        if (b.IsEmpty || b.Width > 32768 || b.Height > 32768) return Rectangle.Empty;
        return Rectangle.Round(new RectangleF((float)b.X, (float)b.Y, (float)b.Width, (float)b.Height));
    }

    static bool PageIsActive(IntPtr window, AutomationElement document) {
        return window == GetForegroundWindow() && document != null && !document.Current.IsOffscreen &&
               IsOwnProfile(document.GetCurrentPropertyValue(ValuePattern.ValueProperty, true) as string);
    }

    static AutomationElement Document(IntPtr window) {
        if (!Browser(window)) return null;
        var app = AutomationElement.FromHandle(window);
        var document = app.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
            new PropertyCondition(AutomationElement.IsOffscreenProperty, false)));
        return PageIsActive(window, document) ? document : null;
    }

    static Match Locate(AutomationElement doc, double zoom) {
        var page = Bounds(doc.Current.BoundingRectangle);
        var visible = new PropertyCondition(AutomationElement.IsOffscreenProperty, false);
        var images = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Image),
                                     new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        var types = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
                                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group),
                                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Hyperlink));
        // Fetch layout once. Ask for the text only on avatar candidates and immediately adjacent captions.
        var request = new CacheRequest { TreeScope = TreeScope.Element };
        request.Add(AutomationElement.BoundingRectangleProperty);
        request.Add(AutomationElement.ControlTypeProperty);
        request.Add(AutomationElement.HeadingLevelProperty);
        AutomationElementCollection candidates;
        using (request.Activate())
            candidates = doc.FindAll(TreeScope.Descendants, new AndCondition(visible, new OrCondition(images, types)));
        var entries = new List<Item>();
        foreach (AutomationElement element in candidates) {
            var type = element.Cached.ControlType;
            if (type != ControlType.Button && type != ControlType.Image) continue;
            Rectangle rect = Bounds(element.Cached.BoundingRectangle);
            if (!Square(page, rect, zoom)) continue;
            bool button = type == ControlType.Button;
            string label = element.Current.Name;
            if (!button || AvatarLabel(label)) entries.Add(new Item(rect, label, !button, false, button));
        }
        if (entries.Count == 0) return null;
        foreach (AutomationElement element in candidates) {
            var type = element.Cached.ControlType;
            if (type == ControlType.Button || type == ControlType.Image) continue;
            Rectangle rect = Bounds(element.Cached.BoundingRectangle);
            if (rect.Height < 9 * zoom || rect.Height > 80 * zoom || !entries.Any(i =>
                (i.Image || i.Button) && Nearby(i.Bounds, rect, zoom))) continue;
            object level = element.GetCachedPropertyValue(AutomationElement.HeadingLevelProperty, true);
            int kind = level is IConvertible ? Convert.ToInt32(level) : 0;
            bool heading = kind >= 80051 && kind <= 80059;
            if (type == ControlType.Group && !heading) continue;
            entries.Add(new Item(rect, element.Current.Name, false, heading, false));
        }
        return Pick(page, entries, zoom);
    }

    static bool ClearView(IntPtr window, Rectangle box) {
        foreach (var x in new[] { box.Left + 1, box.Left + box.Width / 2, box.Right - 2 })
        foreach (var y in new[] { box.Top + 1, box.Top + box.Height / 2, box.Bottom - 2 })
            if (GetAncestor(WindowFromPoint(new Point(x, y)), 2) != window) return false;
        return true;
    }

    static Result TryRead(double zoom, CancellationToken token) {
        IntPtr window = GetForegroundWindow();
        var doc = Document(window);
        if (doc == null || token.IsCancellationRequested) return null;
        var first = Locate(doc, zoom);
        if (first == null || token.WaitHandle.WaitOne(650) || !PageIsActive(window, doc)) return null;
        var stable = Locate(doc, zoom);
        if (stable == null || stable.Area != first.Area || stable.Name != first.Name) return null;
        Rectangle box = stable.Area;
        if (token.IsCancellationRequested || !PageIsActive(window, doc)) return null;
        using (var region = new Bitmap(box.Width, box.Height)) {
            if (GetForegroundWindow() != window || !ClearView(window, box) || token.IsCancellationRequested) return null;
            using (var g = Graphics.FromImage(region))
                g.CopyFromScreen(box.Location, Point.Empty, box.Size, CopyPixelOperation.SourceCopy);
            if (token.IsCancellationRequested || !PageIsActive(window, doc) || !ClearView(window, box) ||
                token.IsCancellationRequested) return null;
            return new Result { Name = stable.Name, Image = new Bitmap(region, 160, 160) };
        }
    }

    internal static async Task<Result> ReadVisible(double zoom, CancellationToken token) {
        while (!token.IsCancellationRequested) {
            await Task.Delay(750, token).ConfigureAwait(false);
            try {
                var result = TryRead(zoom, token);
                if (result != null) return result;
            } catch (Exception) {
                // A tab may still be loading or may have closed. Do not retain diagnostic page content.
            }
        }
        return null;
    }
}
