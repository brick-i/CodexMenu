using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string, object>;

// Private stdio connection to the CLI packaged with the foreground app.
// No listener, shell, prompt submission, global configuration change or token exchange.
internal sealed class ChatServer : IDisposable {
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    readonly Process process;
    readonly CancellationToken token;
    readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024, RecursionLimit = 96 };
    int sequence;

    internal static string InstalledCli(int pid) {
        string host = Worker.ImagePath(pid);
        if (!Worker.IsApp(host)) throw new IOException("Откройте меню в окне Codex.");
        string cli = Path.Combine(Path.GetDirectoryName(host), "resources", "codex.exe");
        if (!Worker.IsApp(cli) || !Files.Present(cli, false))
            throw new IOException("Не найден локальный компонент Codex для чтения чатов.");
        return cli;
    }

    internal ChatServer(string cli, string home, CancellationToken cancellation) {
        token = cancellation;
        token.ThrowIfCancellationRequested();
        Files.CheckFolders(home);
        if (!Directory.Exists(home)) throw new IOException("Сначала откройте нужный профиль.");
        var start = new ProcessStartInfo(cli, "app-server --stdio -c analytics.enabled=false " +
            "-c check_for_update_on_startup=false -c features.memories=false -c features.hooks=false " +
            "-c features.plugins=false -c features.shell_snapshot=false") {
            WorkingDirectory = Path.GetDirectoryName(cli), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Utf8
        };
        foreach (string key in new[] { "CODEX_THREAD_ID", "CODEX_SESSION_ID", "CODEX_INTERNAL_ORIGINATOR_OVERRIDE",
                 "CODEX_APP_TOOLS_PIPE_PATH", "CODEX_MCP_PARENT_PID", "CODEX_MCP_PARENT_BINDING", "CODEX_TOOL_CALL_ID",
                 "CODEX_ELECTRON_USER_DATA_PATH", "CODEX_API_KEY",
                 "OPENAI_API_KEY", "OPENAI_ACCESS_TOKEN", "CODEXMENU_EXE", "CODEXMENU_ARGS" })
            start.EnvironmentVariables.Remove(key);
        start.EnvironmentVariables["CODEX_HOME"] = home;
        start.EnvironmentVariables["CODEX_SQLITE_HOME"] = home;
        start.EnvironmentVariables["RUST_LOG"] = "off";
        process = Process.Start(start);
        if (process == null) throw new IOException("Не удалось запустить локальный компонент Codex.");
        try {
            process.BeginErrorReadLine();
            Call("initialize", new { clientInfo = new { name = "codexmenu_local", title = "Codex Menu", version = "1.1.0.1" },
                                      capabilities = new { experimentalApi = true } });
            Send(new { method = "initialized", @params = new {} });
        } catch { Dispose(); throw; }
    }

    void Send(object message) {
        token.ThrowIfCancellationRequested();
        byte[] line = Utf8.GetBytes(json.Serialize(message) + "\n");
        var stream = process.StandardInput.BaseStream;
        stream.Write(line, 0, line.Length);
        stream.Flush();
    }

    internal Json Call(string method, object parameters) {
        int id = ++sequence;
        Send(new { id = id, method = method, @params = parameters });
        var timer = Stopwatch.StartNew();
        while (true) {
            var result = process.StandardOutput.ReadLineAsync();
            int remaining = 45000 - (int)timer.ElapsedMilliseconds;
            if (remaining <= 0 || !result.Wait(remaining, token))
                throw new IOException("Codex долго не отвечает. Проверьте список чатов перед повтором.");
            string line = result.GetAwaiter().GetResult();
            if (line == null) throw new IOException("Codex закрыл соединение. Обновите список чатов.");
            if (line.Length == 0) continue;
            var response = json.DeserializeObject(line) as Json;
            if (response == null) throw Protocol();
            if (response.ContainsKey("method")) {
                if (response.ContainsKey("id"))
                    Send(new { id = response["id"], error = new { code = -32601, message = "Request not supported" } });
                continue;
            }
            if (!response.ContainsKey("id") || !Object.Equals(response["id"], id)) continue;
            if (response.ContainsKey("error"))
                throw new IOException("Codex не выполнил " + method + ". Проверьте версию приложения и доступ к чату.");
            return ObjectAt(response, "result");
        }
    }

    internal IEnumerable<Json> Pages(string method, Json args) {
        var seen = new HashSet<string>();
        while (true) {
            var page = Call(method, args);
            foreach (var item in ArrayAt(page, "data")) yield return item;
            string cursor = Str(page, "nextCursor");
            if (String.IsNullOrEmpty(cursor)) yield break;
            if (!seen.Add(cursor)) throw Protocol();
            args["cursor"] = cursor;
        }
    }

    internal static IOException Protocol() { return new IOException("Формат локальной истории Codex изменился. Копирование остановлено."); }
    internal static string Str(Json data, string key) {
        object value;
        return data.TryGetValue(key, out value) ? value as string : null;
    }
    internal static Json ObjectAt(Json data, string key) {
        object value;
        if (!data.TryGetValue(key, out value) || !(value is Json)) throw Protocol();
        return (Json)value;
    }
    internal static IEnumerable<Json> ArrayAt(Json data, string key) {
        object value;
        if (!data.TryGetValue(key, out value) || !(value is object[])) throw Protocol();
        foreach (object part in (object[])value) {
            if (!(part is Json)) throw Protocol();
            yield return (Json)part;
        }
    }
    public void Dispose() {
        try {
            try { process.StandardInput.Close(); } catch (IOException) {}
            if (!process.WaitForExit(token.IsCancellationRequested ? 500 : 4000)) {
                process.Kill();
                process.WaitForExit(2000);
            }
        } catch (InvalidOperationException) {}
          catch (System.ComponentModel.Win32Exception) {}
        finally { process.Dispose(); }
    }
}
