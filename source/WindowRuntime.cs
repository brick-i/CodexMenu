using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class WindowRuntime {
    internal const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetCurrentPackageFamilyName(ref int length, StringBuilder name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetCurrentPackagePath(ref int length, StringBuilder path);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);

    internal static bool SameApp(int pid, long ticks) {
        try {
            using (var app = Process.GetProcessById(pid))
            using (var self = Process.GetCurrentProcess()) {
                return !app.HasExited && app.SessionId == self.SessionId &&
                       (ticks == 0 || app.StartTime.ToUniversalTime().Ticks == ticks) &&
                       (String.Equals(app.ProcessName, "ChatGPT", StringComparison.OrdinalIgnoreCase) ||
                        String.Equals(app.ProcessName, "Codex", StringComparison.OrdinalIgnoreCase)) &&
                       Worker.IsApp(Worker.ImagePath(pid));
            }
        } catch (ArgumentException) { return false; }
          catch (InvalidOperationException) { return false; }
          catch (System.ComponentModel.Win32Exception) { return false; }
    }

    internal static List<int> VisibleApps() {
        var ids = new List<int>();
        foreach (string name in new[] { "ChatGPT", "Codex" }) {
            foreach (var app in Process.GetProcessesByName(name)) using (app) {
                try {
                    if (app.MainWindowHandle != IntPtr.Zero && SameApp(app.Id, 0)) ids.Add(app.Id);
                } catch (InvalidOperationException) {}
                  catch (System.ComponentModel.Win32Exception) {}
            }
        }
        return ids;
    }

    // Only on a user's click on an existing window. Never send keys or interact with page content.
    internal static void Activate(int pid) {
        if (!SameApp(pid, 0)) throw new IOException("Окно уже закрыто. Откройте список заново.");
        using (var app = Process.GetProcessById(pid)) {
            IntPtr target = app.MainWindowHandle;
            if (target == IntPtr.Zero) throw new IOException("Профиль работает в фоне. Откройте ChatGPT через значок в трее или полностью закройте этот профиль и выберите его снова.");
            if (IsIconic(target)) ShowWindowAsync(target, 9);
            SetForegroundWindow(target);
        }
    }

    internal static ProcessStartInfo Configure(string entry, WindowProfile p) {
        p.Check();
        var info = new ProcessStartInfo(entry, "--user-data-dir=\"" + p.UserData + "\"") {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(entry)
        };
        // These overrides belong to this one child. Never change the user's environment.
        info.EnvironmentVariables["CODEX_HOME"] = p.Home;
        info.EnvironmentVariables["CODEX_SQLITE_HOME"] = p.Home;
        info.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"] = p.UserData;
        foreach (string key in new[] { "OPENAI_API_KEY", "CODEX_API_KEY", "OPENAI_ACCESS_TOKEN",
                                       "CODEX_THREAD_ID", "CODEXMENU_EXE", "CODEXMENU_ARGS" })
            info.EnvironmentVariables.Remove(key);
        return info;
    }

    static string AppEntry() {
        int length = 256;
        var name = new StringBuilder(length);
        if (GetCurrentPackageFamilyName(ref length, name) != 0 ||
            !String.Equals(name.ToString(), Family, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Не удалось открыть приложение из Microsoft Store.");
        length = 32768;
        var path = new StringBuilder(length);
        if (GetCurrentPackagePath(ref length, path) != 0) throw new IOException("Не найдена папка приложения.");
        foreach (var file in new[] { "ChatGPT.exe", "Codex.exe" }) {
            string entry = Path.Combine(path.ToString(), "app", file);
            if (Worker.IsApp(entry) && File.Exists(entry)) return entry;
        }
        throw new IOException("В пакете не найден ChatGPT.");
    }

    // A package-scoped invocation is strictly limited to the installed app and a previously
    // created numeric profile. The command line never contains sign-in data or a shell script.
    internal static int PackageWorker(string[] args) {
        string request = null;
        try {
            int id;
            if (args.Length != 3 || !Int32.TryParse(args[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out id)
                || !WindowProfile.ExtraId(id) || args[1] != id.ToString(CultureInfo.InvariantCulture)) return 10;
            var profiles = new WindowProfiles();
            var p = profiles.ById(id);
            p.Check();
            string path = p.Request(args[2]);
            if (!Files.Present(path, false) || File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddSeconds(-40)) return 11;
            string state = Files.ReadSmall(path, 160);
            if (p.Saved ? !state.StartsWith("slot ", StringComparison.Ordinal) : state != "start") return 11;
            request = path;
            string entry = AppEntry();
            if (p.Running() != 0) { Files.WriteText(request, "active", true); return 0; }
            var config = Configure(entry, p);
            Process child = null;
            Action start = () => {
                child = Process.Start(config);
                if (child == null) throw new IOException();
            };
            try {
                if (p.Saved) SavedLaunch.Start(profiles, p, state.Substring(5), start);
                else start();
                p.Record(child.Id, child.StartTime.ToUniversalTime().Ticks);
                Files.WriteText(request, "started", true);
            } finally { if (child != null) child.Dispose(); }
            return 0;
        } catch (Exception) {
            if (request != null) {
                try { Files.WriteText(request, "failed", true); } catch (Exception) {}
            }
            return 12;
        }
    }

    internal static ProcessStartInfo PackageRequest(string exe, int id, string nonce) {
        Guid guid;
        if (!WindowProfile.ExtraId(id) || !Guid.TryParseExact(nonce, "N", out guid) || guid.ToString("N") != nonce)
            throw new InvalidDataException("Неверные параметры окна.");
        const string script = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; " +
            "Invoke-CommandInDesktopPackage -PackageFamilyName '" + Family +
            "' -AppId 'App' -Command $env:CODEXMENU_EXE -Args $env:CODEXMENU_ARGS -PreventBreakaway";
        string powershell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var info = new ProcessStartInfo(powershell, "-NoProfile -NonInteractive -Command \"" + script + "\"") {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.EnvironmentVariables["CODEXMENU_EXE"] = exe;
        info.EnvironmentVariables["CODEXMENU_ARGS"] = "--profile-worker " +
            id.ToString(CultureInfo.InvariantCulture) + " " + nonce;
        return info;
    }

    static void Launch(WindowProfile p, SavedLaunch saved) {
        p.Check();
        string nonce = Guid.NewGuid().ToString("N");
        string path = p.Request(nonce);
        Files.WriteText(path, saved == null ? "start" : "slot " + saved.Stamp, false);
        try {
            using (var shell = Process.Start(PackageRequest(typeof(WindowRuntime).Assembly.Location, p.Id, nonce))) {
                shell.BeginOutputReadLine();
                shell.BeginErrorReadLine();
                if (!shell.WaitForExit(15000) || shell.ExitCode != 0)
                    throw new IOException("Windows не запустила дополнительное окно. Проверьте установку ChatGPT из Microsoft Store.");
            }
            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 12000) {
                string state = Files.ReadSmall(path, 160);
                if (state == "failed") throw new IOException("Не удалось запустить ChatGPT в отдельном профиле.");
                if (state == "active" || state == "started") {
                    if (p.Running() != 0) return;
                }
                Thread.Sleep(100);
            }
            throw new IOException("Windows не подтвердила запуск окна. Основной вход не изменён.");
        } finally { if (Files.Present(path, false)) File.Delete(path); }
    }

    internal static WindowProfile Open(WindowProfiles windows, int id, SavedLaunch saved = null) {
        bool first;
        using (var gate = new Mutex(true, Program.SwitchLock, out first)) {
            if (!first) throw new IOException("Сначала закройте настройщик или дождитесь завершения переключения.");
            try {
                if ((id < 0 && (saved == null || saved.Slot != -id)) || (id >= 0 && saved != null))
                    throw new IOException("Сначала выберите сохранённый аккаунт.");
                var p = saved != null ? saved.Prepare(windows) : id == 0 ? windows.New() : windows.Get(id);
                if (p.Primary) {
                    using (Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                                         @"shell:AppsFolder\" + Family + "!App")) {}
                } else if (p.Running() == 0) {
                    ProfileNetwork.Apply(windows.MainHome, p);
                    Launch(p, saved);
                }
                return p;
            } finally { gate.ReleaseMutex(); }
        }
    }
}
