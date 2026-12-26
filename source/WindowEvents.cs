using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Windows sends these notifications to our own UI thread. No DLL, input monitoring or
// access to control contents. Subscribe to geometry changes only for the active package.
internal sealed class WindowEvents : IDisposable {
    const uint Foreground = 3, MinimizeStart = 0x16, MinimizeEnd = 0x17;
    const uint Destroy = 0x8001, Show = 0x8002, Hide = 0x8003, Location = 0x800b;
    const uint SkipOwnProcess = 2; // WINEVENT_OUTOFCONTEXT is zero.
    delegate void Notify(IntPtr subscription, uint kind, IntPtr window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module,
        Notify notify, uint pid, uint threadId, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);

    readonly Control dispatcher;
    readonly Action refresh;
    readonly Notify receive;
    readonly System.Diagnostics.Stopwatch activation = System.Diagnostics.Stopwatch.StartNew();
    IntPtr focus, movement, visibility, minimized, tracked;
    int process, queued;
    bool stopped;

    internal bool Listening { get { return focus != IntPtr.Zero; } }
    internal bool JustActivated { get { return activation.ElapsedMilliseconds < 180; } }
    internal bool Tracking { get { return movement != IntPtr.Zero && visibility != IntPtr.Zero && minimized != IntPtr.Zero; } }
    internal IntPtr Leaving { get; private set; }

    internal WindowEvents(Control owner, Action sync) {
        if (owner.Handle == IntPtr.Zero) throw new InvalidOperationException("Не удалось создать окно кнопки.");
        dispatcher = owner;
        refresh = sync;
        receive = OnEvent;
        focus = Subscribe(Foreground, Foreground, 0);
    }
    IntPtr Subscribe(uint min, uint max, int pid) {
#if MENU_TESTS
        // Restrict test subscriptions to the synthetic windows in Tests.exe.
        using (var test = System.Diagnostics.Process.GetCurrentProcess())
            return SetWinEventHook(min, max, IntPtr.Zero, receive, (uint)test.Id, 0, 0);
#else
        return SetWinEventHook(min, max, IntPtr.Zero, receive, (uint)pid, 0, SkipOwnProcess);
#endif
    }
    static void Clear(ref IntPtr handle) {
        if (handle != IntPtr.Zero) { UnhookWinEvent(handle); handle = IntPtr.Zero; }
    }

    internal void Follow(IntPtr window, int pid) {
        tracked = window;
        if (process == pid) return;
        Clear(ref movement);
        Clear(ref visibility);
        Clear(ref minimized);
        process = pid;
        if (stopped || pid == 0) return;
        movement = Subscribe(Location, Location, pid);
        visibility = Subscribe(Destroy, Hide, pid);
        minimized = Subscribe(MinimizeStart, MinimizeEnd, pid);
    }

    void OnEvent(IntPtr subscription, uint kind, IntPtr window, int obj, int child, uint thread, uint time) {
        if (stopped) return;
        if (kind == Foreground) {
            activation.Restart();
            Leaving = IntPtr.Zero;
            Request();
            return;
        }
        if (window == IntPtr.Zero || window != tracked) return;
        if (kind >= Destroy && (obj != 0 || child != 0)) return;
        if (kind == MinimizeStart || kind == Destroy || kind == Hide) Leaving = window;
        else if (kind == MinimizeEnd || kind == Show) Leaving = IntPtr.Zero;
        Request();
    }

    // Collapse bursts into one update after the native callback returns, not a delayed poll.
    internal void Request() {
        if (stopped || Interlocked.Exchange(ref queued, 1) != 0) return;
        try {
            dispatcher.BeginInvoke((Action)(() => {
                Interlocked.Exchange(ref queued, 0);
                if (!stopped) refresh();
            }));
        } catch (InvalidOperationException) { Interlocked.Exchange(ref queued, 0); }
    }

    public void Dispose() {
        stopped = true;
        Clear(ref focus);
        Clear(ref movement);
        Clear(ref visibility);
        Clear(ref minimized);
        GC.KeepAlive(receive);
    }
}

// Hold the last frame for a short, bounded hand-off only when Windows reports no
// foreground handle. A known application switch must always hide the button immediately.
internal sealed class CornerPresence {
    long lostAt = -1;
    internal bool Hold(bool noForeground, bool visible, long now) {
        if (!noForeground || !visible) { lostAt = -1; return false; }
        if (lostAt < 0) lostAt = now;
        return now - lostAt < 40;
    }
}
