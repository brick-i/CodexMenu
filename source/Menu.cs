using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Principal;

public static class Menu {
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);
    [DllImport("kernel32.dll")] static extern bool GetConsoleMode(IntPtr h, out uint mode);
    [DllImport("kernel32.dll")] static extern bool SetConsoleMode(IntPtr h, uint mode);
    [DllImport("kernel32.dll")] static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out int pid);
    static bool ansi;
    static string Tint(string text, string rgb) {
        return ansi ? "\x1b[38;2;" + rgb + "m" + text + "\x1b[0m" : text;
    }
    static string Tone(Color c, bool bg) {
        return "\x1b[" + (bg ? 48 : 38) + ";2;" + c.R + ";" + c.G + ";" + c.B + "m";
    }
    static void Card(Profile profile, bool current, bool exists) {
        string state = current ? (exists ? "выбран" : "нужен вход") : exists ? "сохранён" : "пусто";
        string line = profile.Name + "   " + Tint(state, current ? "100;220;182" : "160;171;190");
        string sub = Tint(profile.DisplayLabel, "160;171;190");
        string prefix = "  " + Tint("[" + profile.Number + "]", "100;220;182") + "  ";
        if (ansi) using (var photo = profile.Photo()) {
            if (photo != null) using (var tiny = new Bitmap(photo, 8, 8)) {
                for (int row = 0; row < 4; row++) {
                    var s = new StringBuilder(row == 1 ? prefix : "       ");
                    for (int x = 0; x < 8; x++)
                        s.Append(Tone(tiny.GetPixel(x, row * 2), false) + Tone(tiny.GetPixel(x, row * 2 + 1), true) + "▀");
                    Console.WriteLine(s.ToString() + "\x1b[0m  " + (row == 1 ? line : row == 2 ? sub : ""));
                }
                return;
            }
        }
        Console.WriteLine(prefix + line);
        Console.WriteLine("       " + sub + "\n");
    }

    internal static void Send(int old, int n, bool saved, string worker, string pipe, Action launch) {
        var security = new PipeSecurity();
        using (var id = WindowsIdentity.GetCurrent())
            security.AddAccessRule(new PipeAccessRule(id.User, PipeAccessRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
        security.SetAccessRuleProtection(true, false);
        using (var server = new NamedPipeServerStream(pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                                                       PipeOptions.Asynchronous, 4096, 4096, security)) {
            var wait = server.BeginWaitForConnection(null, null);
            launch();
            if (!wait.AsyncWaitHandle.WaitOne(12000)) throw new IOException("Windows не запустила модуль смены. Вход не изменён.");
            server.EndWaitForConnection(wait);
            int pid;
            if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out pid))
                throw new IOException("Не удалось проверить модуль смены.");
            using (var process = Process.GetProcessById(pid)) {
                if (!String.Equals(process.MainModule.FileName, worker, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Подключён неизвестный модуль. Вход не изменён.");
            }
            using (var writer = new BinaryWriter(server, Encoding.UTF8, true)) {
                writer.Write(old);
                writer.Write(n);
                writer.Write(saved);
                writer.Write(Path.GetFullPath(Slots.Root()));
                writer.Flush();
            }
            var ack = new byte[1];
            var read = server.BeginRead(ack, 0, 1, null, null);
            if (!read.AsyncWaitHandle.WaitOne(4500) || server.EndRead(read) != 1 || ack[0] != 1)
                throw new IOException("Модуль не подтвердил приём команды.");
        }
    }

    public static int Main() {
        var h = GetStdHandle(-11);
        uint mode = 0;
        var originalEncoding = Console.OutputEncoding;
        try {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (Console.IsInputRedirected || Console.IsOutputRedirected)
                throw new IOException("Откройте меню в интерактивном терминале.");
            ansi = Environment.GetEnvironmentVariable("NO_COLOR") == null && GetConsoleMode(h, out mode) && SetConsoleMode(h, mode | 4);
            string worker = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Apply.exe");
            if (!Files.Present(worker, false))
                throw new IOException("Запустите Setup.exe. Для терминального меню добавьте действие в проект.");
            Mutex busy;
            if (Mutex.TryOpenExisting(@"Local\CodexLocalSwitcher_01", out busy)) {
                busy.Dispose();
                throw new IOException("Закройте окно Setup.exe или предыдущий переключатель и повторите.");
            }
            var slots = new Slots(Slots.Root());
            if (slots.Pending) throw new IOException("Завершите восстановление в Setup.exe.");
            int old = slots.Current();
            var profiles = new Profile[Slots.Count + 1];
            Console.WriteLine("\n  " + Tint("Codex Menu", "100;220;182") + "    Смена аккаунта\n");
            using (var budget = new CancellationTokenSource(1800)) {
                var photos = new List<Task<bool>>();
                for (int i = 1; i <= Slots.Count; i++) {
                    var profile = profiles[i] = Profile.Load(i, Profile.Folder, slots);
                    if (ansi && profile.Avatar != null) photos.Add(profile.Avatar.Update(false, budget.Token));
                }
                if (photos.Count > 0) Task.WhenAll(photos).Wait(1800);
                budget.Cancel();
            }
            for (int i = 1; i <= Slots.Count; i++) Card(profiles[i], i == old, slots.Exists(i));
            int target;
            for (;;) {
                Console.Write("  Номер 1–4   ·   Enter — отмена  > ");
                string input = Console.ReadLine();
                if (String.IsNullOrWhiteSpace(input)) return 0;
                if (Int32.TryParse(input, out target) && target >= 1 && target <= Slots.Count) break;
                Console.WriteLine("  Введите номер от 1 до 4.");
            }
            if (target == old) { Console.WriteLine("  Этот аккаунт уже выбран."); return 0; }
            slots.Check(target);
            bool saved = slots.Exists(target);
            Console.WriteLine("\n  " + profiles[old].Name + "   /   Выбран аккаунт " + target + " «" + profiles[target].Name + "»");
            if (!saved) Console.WriteLine("  Это пустой слот. После перезапуска войдите в Codex.");
            Console.WriteLine("  Сохраните работу. Codex и ChatGPT закроются. Задачи могут прерваться.");
            Console.WriteLine("  Для принудительного завершения потребуется отдельное согласие.");
            Console.Write("  Повторите " + target + " для подтверждения   ·   Enter — отмена  > ");
            if (Console.ReadLine() != target.ToString()) { Console.WriteLine("  Отменено."); return 0; }
            Send(old, target, saved, worker, Slots.PipeName(), () => {
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                using (Process.Start(explorer, "\"" + worker + "\"")) {}
            });
            Console.WriteLine("  Запрос отправлен. Дождитесь перезапуска.");
            return 0;
        } catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
        finally {
            if (ansi) SetConsoleMode(h, mode);
            Console.OutputEncoding = originalEncoding;
        }
    }
}
