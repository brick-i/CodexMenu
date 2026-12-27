using System;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;
using System.Text.RegularExpressions;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;
using System.IO.Pipes;

internal static class Worker {
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out int pid);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int length);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    static string AppId() {
        string path = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        const string args = "-NoProfile -NonInteractive -Command \"Get-StartApps | Where-Object { $_.AppID -like 'OpenAI.Codex_*!*' } | Select-Object -ExpandProperty AppID -First 1\"";
        var config = new ProcessStartInfo(path, args) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        using (var p = Process.Start(config)) {
            var output = p.StandardOutput.ReadToEndAsync();
            p.BeginErrorReadLine();
            if (!p.WaitForExit(15000)) throw new IOException("Windows не ответила. Вход не изменён.");
            string id = output.Result.Trim();
            if (p.ExitCode != 0 || !Regex.IsMatch(id, @"^OpenAI\.Codex_[a-zA-Z0-9]+![a-zA-Z0-9._-]+$", RegexOptions.IgnoreCase))
                throw new IOException("В меню «Пуск» не найден пакет OpenAI.Codex. Вход не изменён.");
            return id;
        }
    }

    internal static string ImagePath(int pid) {
        IntPtr h = OpenProcess(4096, false, pid);
        if (h == IntPtr.Zero) return "";
        try {
            int length = 32768;
            var name = new StringBuilder(length);
            return QueryFullProcessImageName(h, 0, name, ref length) ? name.ToString() : "";
        } finally { CloseHandle(h); }
    }

    public static bool IsApp(string path) {
        return Regex.IsMatch(path, @"^[A-Z]:\\(?:Program Files\\)?WindowsApps\\OpenAI\.(?:Codex|ChatGPT(?:-Desktop)?)_[^\\]+\\(?:[^\\]+\\)*[^\\]+\.exe$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    sealed class Item {
        public int pid;
        public string path, label;
        public bool app;
        public long started;
    }

    static List<Item> Scan() {
        var list = new List<Item>();
        int session;
        using (var self = Process.GetCurrentProcess()) session = self.SessionId;
        foreach (var p in Process.GetProcesses()) using (p) {
            try {
                if (p.Id == 0 || p.SessionId != session) continue;
                string path = ImagePath(p.Id);
                bool app = IsApp(path);
                if (!app && !p.ProcessName.Equals("Codex", StringComparison.OrdinalIgnoreCase) &&
                    !(path.Length == 0 && p.ProcessName.Equals("ChatGPT", StringComparison.OrdinalIgnoreCase))) continue;
                if (p.HasExited) continue;
                list.Add(new Item { pid = p.Id, path = path, label = p.ProcessName + " (PID " + p.Id + ")",
                                    app = app, started = p.StartTime.Ticks });
            } catch (InvalidOperationException) {}
            catch (System.ComponentModel.Win32Exception) {
                if (IsApp(ImagePath(p.Id)) || p.ProcessName.Equals("Codex", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Нельзя проверить процесс " + p.Id + ". Закройте Codex вручную.");
            }
        }
        if (list.Any(i => !i.app))
            throw new IOException("Закройте отдельный CLI или расширение Codex и повторите. Вход не изменён.\n" +
                                  String.Join("\n", list.Where(i => !i.app).Select(i => i.label)));
        return list;
    }

    static void Close(Item item, bool force) {
        try {
            using (var p = Process.GetProcessById(item.pid)) {
                if (!item.app || p.HasExited || p.StartTime.Ticks != item.started ||
                    ImagePath(p.Id) != item.path || !IsApp(item.path)) return;
                if (force) p.Kill();
                else if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow();
            }
        } catch (InvalidOperationException) {} catch (ArgumentException) {}
    }

    static void WaitClosed(Func<string, bool> ask) {
        WindowProfiles.GuardLegacySwitch();
        var list = Scan();
        foreach (var item in list) Close(item, false);
        var timer = Stopwatch.StartNew();
        bool forced = false;
        int empty = 0;
        while (empty < 3) {
            list = Scan();
            empty = list.Count == 0 ? empty + 1 : 0;
            if (list.Count > 0 && timer.Elapsed.TotalSeconds >= 8) {
                if (forced) throw new IOException("Остались процессы. Закройте их вручную и повторите. Вход не изменён.");
                string names = String.Join("\n", list.Take(6).Select(i => i.label));
                if (list.Count > 6) names += "\nЕщё процессов: " + (list.Count - 6);
                if (!ask("Приложения ещё работают.\n\n" + names +
                         "\n\nЗавершить оставшиеся процессы Codex и ChatGPT принудительно? Несохранённые данные могут быть потеряны.\n\n«Нет» отменит смену входа."))
                    throw new OperationCanceledException("Смена отменена. Вход не изменён.");
                WindowProfiles.GuardLegacySwitch();
                foreach (var item in list) Close(item, true);
                forced = true;
                timer.Restart();
            }
            Thread.Sleep(320);
        }
        if (Scan().Count != 0) throw new IOException("Приложение снова открылось. Вход не изменён.");
    }

    internal static void Change(Slots slots, int old, int n, bool saved, Action<string> status, Func<string, bool> ask) {
        WindowProfiles.GuardLegacySwitch();
        status("Проверяем вход и установку Codex…");
        if (n == 0) {
            slots.CheckRecovery();
        } else {
            slots.Check(n);
            if (slots.Current() != old || slots.Exists(n) != saved)
                throw new IOException("Список аккаунтов изменился. Повторите выбор.");
        }
        string id = AppId();
        status("Ждём закрытия Codex и ChatGPT…");
        WaitClosed(ask);
        if (n == 0) {
            status("Восстанавливаем вход…");
            slots.Recover();
        } else {
            status("Меняем вход…");
            slots.Switch(old, n, saved);
        }
        status("Запускаем Codex…");
        try {
            using (Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                                 @"shell:AppsFolder\" + id)) {}
        } catch { throw new IOException("Вход выбран. Запустите Codex через меню «Пуск»."); }
    }

    public static bool ConfirmClose(IWin32Window owner, string message) {
        return MessageBox.Show(owner, message, "Codex Menu", MessageBoxButtons.YesNo,
                               MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    internal static int Receive(Slots slots, string pipe, string menu, out int old, out bool saved) {
        using (var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.None,
                                             System.Security.Principal.TokenImpersonationLevel.Identification)) {
            client.Connect(4000);
            int pid;
            if (!GetNamedPipeServerProcessId(client.SafePipeHandle, out pid) ||
                !String.Equals(ImagePath(pid), menu, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Запустите смену через меню Codex.");
            using (var reader = new BinaryReader(client)) {
                old = reader.ReadInt32();
                int n = reader.ReadInt32();
                saved = reader.ReadBoolean();
                if (n < 1 || n > Slots.Count || old != slots.Current() || n == old || saved != slots.Exists(n))
                    throw new IOException("Список аккаунтов изменился. Повторите выбор.");
                if (!String.Equals(reader.ReadString(), Path.GetFullPath(Slots.Root()), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Для проекта задан другой CODEX_HOME. Вход не изменён.");
                slots.Check(n);
                client.WriteByte(1);
                client.Flush();
                return n;
            }
        }
    }

    public static void Apply() {
        int old;
        bool saved;
        var slots = new Slots(Slots.Root());
        string menu = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Menu.exe");
        int n = Receive(slots, Slots.PipeName(), menu, out old, out saved);
        Change(slots, old, n, saved, s => {}, message => ConfirmClose(null, message));
    }
}
