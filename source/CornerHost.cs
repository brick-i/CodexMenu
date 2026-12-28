using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Passive window geometry only. No UI tree, screenshots, input hooks or changes to ChatGPT.
internal sealed class CornerHost {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetPackageFamilyName(IntPtr process, ref int length, StringBuilder name);

    IntPtr last;
    int lastPid;
    bool accepted;
    internal IntPtr Target { get { return accepted ? last : IntPtr.Zero; } }
    internal int TargetProcess { get { return accepted ? lastPid : 0; } }
    internal bool NoForeground { get; private set; }
    internal bool PopupActive { get; private set; }
    internal static void UseMonitorDpi() {
        try { SetThreadDpiAwarenessContext(new IntPtr(-4)); }
        catch (EntryPointNotFoundException) {}
    }

    internal static bool Matches(string family, string process, string windowClass) {
        return String.Equals(family, "OpenAI.Codex_2p2nqsd0c76g0", StringComparison.OrdinalIgnoreCase) &&
            (String.Equals(process, "ChatGPT", StringComparison.OrdinalIgnoreCase) ||
             String.Equals(process, "Codex", StringComparison.OrdinalIgnoreCase)) &&
            windowClass == "Chrome_WidgetWin_1";
    }

    static bool IsChatWindow(IntPtr window, int pid) {
        var kind = new StringBuilder(128);
        if (GetClassName(window, kind, kind.Capacity) == 0 || kind.ToString() != "Chrome_WidgetWin_1") return false;
        IntPtr handle = OpenProcess(0x1000, false, pid);
        if (handle == IntPtr.Zero) return false;
        try {
            int length = 128;
            var family = new StringBuilder(length);
            if (GetPackageFamilyName(handle, ref length, family) != 0) return false;
            using (var p = Process.GetProcessById(pid)) return Matches(family.ToString(), p.ProcessName, kind.ToString());
        } catch (ArgumentException) { return false; }
          catch (InvalidOperationException) { return false; }
          catch (System.ComponentModel.Win32Exception) { return false; }
        finally { CloseHandle(handle); }
    }

    // Only the foreground app and our own open menu are eligible. Never follow a background chat.
    internal bool TryRead(IntPtr own, IntPtr popup, out Rectangle bounds, out int dpi, out bool changed) {
        bounds = Rectangle.Empty;
        dpi = 96;
        changed = false;
        IntPtr active = GetForegroundWindow();
        NoForeground = active == IntPtr.Zero;
        PopupActive = !NoForeground && active == popup;
        bool ours = PopupActive || (!NoForeground && active == own);
        IntPtr host = ours ? last : active;
        int pid;
        if (host == IntPtr.Zero || IsIconic(host) || !IsWindowVisible(host) ||
            GetWindowThreadProcessId(host, out pid) == 0) return false;
        if (last != host || lastPid != pid) {
            if (ours) return false;
            changed = true;
            last = host;
            lastPid = pid;
            accepted = IsChatWindow(host, pid);
        }
        if (!accepted) return false;
        Rect rect;
        var pos = Point.Empty;
        if (!GetClientRect(host, out rect) || !ClientToScreen(host, ref pos)) return false;
        bounds = new Rectangle(pos.X, pos.Y, rect.Right - rect.Left, rect.Bottom - rect.Top);
        dpi = GetDpiForWindow(host);
        if (dpi < 72 || dpi > 768) return false;
        bounds.Intersect(Screen.FromRectangle(bounds).WorkingArea);
        return bounds.Width >= CornerLayout.Pixels(460, dpi) && bounds.Height >= CornerLayout.Pixels(420, dpi);
    }
}

internal sealed class CornerLayout {
    internal const int PanelWidth = 324, RowHeight = 56, RowTop = 48, Gap = 8;
    internal const int RowInset = 8, RowWidth = PanelWidth - 2 * RowInset;
    internal const int ConfirmHeight = 238;
    internal readonly int Dpi;
    internal readonly bool Compact;
    internal readonly Rectangle Window, Pill, Panel;
    internal Rectangle PillBounds { get { var r = Pill; r.Offset(Window.Location); return r; } }
    internal Rectangle PopupBounds { get { var r = Panel; r.Offset(Window.Location); return r; } }
    internal static int Pixels(int value, int dpi) { return (int)Math.Round(value * (double)dpi / 96); }
    internal int Px(int value) { return Pixels(value, Dpi); }
    internal static int ListHeight(int rows) { return RowTop + rows * RowHeight + 8; }

    internal CornerLayout(Rectangle client, int dpi, bool left, int menuHeight, int panelWidth = PanelWidth) {
        Dpi = dpi;
        Compact = client.Width < Px(1360);
        int bw = Px(Compact ? 40 : 150), bh = Px(40);
        // Keep clear of the composer on small windows and of the profile in the left corner.
        int bottom = Px(left ? 63 : client.Width < Px(1150) ? 128 : 26);
        bottom = Math.Min(bottom, client.Height - Px(ListHeight(CornerWindows.PageSize) + CornerWindows.Footer) - Px(Gap) - bh - Px(10));
        int inset = Px(left ? 16 : 24);
        int width = menuHeight > 0 ? Px(panelWidth) : bw;
        int height = menuHeight > 0 ? Px(menuHeight) + Px(Gap) + bh : bh;
        int x = left ? client.Left + inset : client.Right - inset - width;
        int y = Math.Max(client.Top + Px(10), client.Bottom - bottom - height);
        Window = new Rectangle(x, y, width, height);
        Pill = new Rectangle(left ? 0 : width - bw, height - bh, bw, bh);
        Panel = menuHeight > 0 ? new Rectangle(0, 0, width, Px(menuHeight)) : Rectangle.Empty;
    }
}
