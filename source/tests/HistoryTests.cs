using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

internal static class HistoryTests {
    static string Demo(string home, string question, string answer, bool multiple = false) {
        string id = Guid.NewGuid().ToString("D");
        DateTime now = DateTime.UtcNow;
        string folder = Path.Combine(home, "sessions", now.ToString("yyyy"), now.ToString("MM"), now.ToString("dd"));
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "rollout-" + now.ToString("yyyy-MM-dd'T'HH-mm-ss") + "-" + id + ".jsonl");
        string stamp = now.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");
        var lines = new StringBuilder();
        var json = new JavaScriptSerializer();
        Action<string, object> add = (kind, data) =>
            lines.AppendLine(json.Serialize(new { timestamp = stamp, type = kind, payload = data }));
        add("session_meta", new { id = id, timestamp = stamp, cwd = Path.GetDirectoryName(home), originator = "codex_desktop",
            cli_version = "0.180.0", source = "vscode", model_provider = "openai", history_mode = "legacy" });
        Action<string, string> pair = (ask, reply) => {
            string turn = Guid.NewGuid().ToString("D");
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            add("event_msg", new { type = "task_started", turn_id = turn, root_turn_id = turn, started_at = ts / 1000, collaboration_mode_kind = "default" });
            add("response_item", new { type = "message", role = "user", content = new[] { new {type = "input_text", text = ask} } });
            add("event_msg", new { type = "user_message", message = ask, images = new string[0], local_images = new string[0], text_elements = new string[0] });
            add("event_msg", new { type = "agent_message", phase = "commentary", message = "DEMO_PRIVATE_TOOL_STEP" });
            add("response_item", new { type = "message", role = "developer", content = new[] { new {type = "input_text", text = "DEMO_NON_CHAT_DATA"} } });
            add("response_item", new { type = "message", role = "assistant", phase = "final_answer",
                content = new[] { new {type = "output_text", text = reply} } });
            add("event_msg", new { type = "agent_message", phase = "final_answer", message = reply });
            add("event_msg", new { type = "task_complete", turn_id = turn, root_turn_id = turn, last_agent_message = reply,
                started_at = ts / 1000, completed_at = ts / 1000, duration_ms = 1 });
        };
        pair(question, answer);
        if (multiple) pair("Второй вопрос", "Второй ответ\n\n00042");
        File.WriteAllText(file, lines.ToString(), new UTF8Encoding(false));
        return file;
    }
    internal static void Run(string root, Action<bool, string> expect) {
        string cli = Environment.GetEnvironmentVariable("CODEXMENU_TEST_CLI");
        if (String.IsNullOrEmpty(cli) || !Worker.IsApp(cli) || !File.Exists(cli))
            throw new Exception("Set CODEXMENU_TEST_CLI to the packaged Codex CLI.");
        foreach (string key in new[] { "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY" })
            Environment.SetEnvironmentVariable(key, "http://127.0.0.1:1");
        string from = Path.Combine(root, "alpha");
        var profiles = new WindowProfiles(Path.Combine(root, "wh"), from);
        Directory.CreateDirectory(from);
        var receiver = profiles.New();
        string to = receiver.Home;
        File.WriteAllText(Path.Combine(from, "auth.json"), "{}");
        File.WriteAllText(Path.Combine(to, "auth.json"), "{}");
        string one = Demo(from, "Учебный проект", "Две строки\nс кавычками «тест».");
        string two = Demo(from, "UNSELECTED_CHAT", "UNSELECTED_ANSWER");
        Demo(from, "Второй выбранный", "Ответ второго чата", true);
        string other = Demo(to, "Неприкосновенный чат", "Проверка");
        string before = File.ReadAllText(one), excluded = File.ReadAllText(two), kept = File.ReadAllText(other);
        ChatEntry chosen;
        int n;
        byte[] text;
        using (var source = new ChatServer(cli, from, CancellationToken.None)) {
            var chats = ChatHistory.List(source);
            expect(chats.Count == 3, "three synthetic chats indexed by Codex");
            chosen = chats.Single(c => c.Title == "Учебный проект");
            text = ChatHistory.Read(source, chosen, out n);
            expect(n == 2 && !Encoding.UTF8.GetString(text).Contains("DEMO_"), "only visible conversation text");
        }
        int opened = 0, progress = 0;
        ChatRoute route;
        using (var state = new CornerWindows(profiles, 100, root, p => 200, () => new System.Collections.Generic.List<int> { 100, 200 })) {
            route = new ChatRoute(state, state.Rows.Single(r => !r.Current));
            expect(route.Sender.Primary && route.Recipient.Id == receiver.Id && !route.Opens, "route to running extra profile");
        }
        // Keep the recipient's original server open for the entire transfer.
        using (var running = new ChatServer(cli, to, CancellationToken.None)) {
            expect(ChatHistory.List(running).Count == 1, "recipient already has an indexed conversation");
            ChatTransfer.Copy(profiles, cli, route, new[] { chosen }, count => progress = count, () => opened++);
            expect(progress == 1 && opened == 0, "running recipient gets one copy and no additional launch");
            var live = ChatHistory.List(running).Single(c => c.Title == "Копия · Учебный проект");
            string visible = Encoding.UTF8.GetString(ChatHistory.Read(running, live, out n));
            expect(n == 2 && visible.Contains("с кавычками «тест»."), "live recipient sees the transcript without restarting");
            var index = running.Call("thread/list", new { currentAccountOnly = true, useStateDbOnly = true, archived = false });
            expect(ChatServer.ArrayAt(index, "data").Any(item => ChatServer.Str(item, "id") == live.Id),
                   "copy is visible to an existing server with the default interactive index filter");
        }
        using (var target = new ChatServer(cli, to, CancellationToken.None)) {
            var chats = ChatHistory.List(target);
            expect(chats.Count == 2 && chats.All(c => !c.Title.Contains("UNSELECTED")), "selected chat only");
            var copy = chats.Single(c => c.Title == "Копия · Учебный проект");
            expect(copy.Id != chosen.Id, "independent thread id");
            string body = Encoding.UTF8.GetString(ChatHistory.Read(target, copy, out n));
            expect(n == 2 && body.Contains("Учебный проект") && body.Contains("с кавычками «тест».") &&
                   !body.Contains("UNSELECTED") && !body.Contains("DEMO_"), "copy survives local server restart");
            var resumed = target.Call("thread/resume", new { threadId = copy.Id, excludeTurns = true });
            expect(ChatServer.Str(ChatServer.ObjectAt(resumed, "thread"), "id") == copy.Id, "copy can be resumed without a prompt");
        }
        expect(File.ReadAllText(one) == before && File.ReadAllText(two) == excluded &&
               File.ReadAllText(other) == kept, "original and unrelated files unchanged");
        bool blocked = false;
        try { ChatHistory.AppendEmpty(to, one, chosen.Id, text, DateTime.MinValue); }
        catch (IOException) { blocked = true; }
        expect(blocked && File.ReadAllText(one) == before, "no writes outside target sessions");
        blocked = false;
        try { ChatHistory.AppendEmpty(from, one, chosen.Id, text, DateTime.UtcNow.AddSeconds(-120)); }
        catch (IOException) { blocked = true; }
        expect(blocked && File.ReadAllText(one) == before, "non-empty rollout rejected");
        using (var state = new CornerWindows(profiles, 200, root, p => 200, () => new System.Collections.Generic.List<int> { 100, 200 })) {
            var reverse = new ChatRoute(state, state.Rows.Single(r => !r.Current));
            expect(reverse.Sender.Id == 2 && reverse.Recipient.Primary, "reverse transfer uses foreground source");
            reverse.Validate(profiles, false);
        }
        var third = profiles.New();
        File.WriteAllText(Path.Combine(third.Home, "auth.json"), "{}");
        using (var state = new CornerWindows(profiles, 100, root, p => 0, () => new System.Collections.Generic.List<int> { 100 })) {
            route = new ChatRoute(state, state.Rows.Single(r => r.Window.Id == third.Id));
            expect(route.Opens, "closed target requires launch");
        }
        ChatEntry[] batch;
        using (var source = new ChatServer(cli, from, CancellationToken.None))
            batch = ChatHistory.List(source).Where(e => !e.Title.Contains("UNSELECTED")).ToArray();
        ChatTransfer.Copy(profiles, cli, route, batch, count => progress = count, () => opened++);
        expect(opened == 1 && progress == 2, "two copies, single confirmed launch for closed profile");
        using (var dest = new ChatServer(cli, third.Home, CancellationToken.None)) {
            var list = ChatHistory.List(dest);
            expect(list.Count == 2 && list.All(c => c.Title.StartsWith("Копия · ") && !c.Title.Contains("UNSELECTED")),
                   "two selected threads visible in third profile");
            var multiple = list.Single(c => c.Title == "Копия · Второй выбранный");
            string body = Encoding.UTF8.GetString(ChatHistory.Read(dest, multiple, out n));
            expect(n == 4 && body.Contains("Ответ второго чата") && body.Contains("Второй вопрос") &&
                   body.IndexOf("Ответ второго чата", StringComparison.Ordinal) < body.IndexOf("Второй вопрос", StringComparison.Ordinal) &&
                   body.Contains("00042") && !body.Contains("DEMO_"), "both turns survive across page boundaries in order");
        }
        File.WriteAllText(Path.Combine(third.Home, "auth.json"), "{ }");
        blocked = false;
        try { route.Validate(profiles, false); } catch (IOException) { blocked = true; }
        expect(blocked, "stale receiver fails closed");
        var saved = new Slots(from);
        Directory.CreateDirectory(saved.dir);
        File.WriteAllText(saved.FlatFile(2), "{}");
        using (var state = new CornerWindows(profiles, 100, root, p => 0, () => new System.Collections.Generic.List<int> { 100 })) {
            route = new ChatRoute(state, state.Rows.Single(r => r.Window.Id == -2));
            expect(route.FirstUse && route.Opens && File.Exists(saved.FlatFile(2)) && !Directory.Exists(route.Recipient.Home),
                   "selecting a first-use slot makes no changes");
        }
        bool moved = false;
        progress = 0;
        ChatTransfer.Copy(profiles, cli, route, new[] { chosen }, count => progress = count, () => {
            var profile = route.Ticket.Prepare(profiles);
            SavedLaunch.Start(profiles, profile, route.Ticket.Stamp, () => moved = true);
        });
        expect(moved && progress == 1 && !File.Exists(saved.FlatFile(2)) && File.ReadAllText(saved.live) == "{}",
               "first-use transfer uses a confirmed separate home and preserves primary");
        using (var recipient = new ChatServer(cli, route.Recipient.Home, CancellationToken.None))
            expect(ChatHistory.List(recipient).Single().Title == "Копия · Учебный проект",
                   "the selected chat is available on first use of a saved slot");
        expect(File.ReadAllText(one) == before && File.ReadAllText(two) == excluded && File.ReadAllText(other) == kept,
               "all originals stay byte-identical across transfers");
    }
}
