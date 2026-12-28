using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string, object>;

internal sealed class ChatEntry {
    internal readonly string Id, Title, Folder, Detail;
    internal ChatEntry(string id, string title, string dir, long updated) {
        Guid guid;
        if (!Guid.TryParseExact(id, "D", out guid)) throw ChatServer.Protocol();
        Id = guid.ToString("D");
        Title = Profile.Clean((title ?? "").Replace('\n', ' '), 160);
        if (Title.Length == 0) Title = "Чат без названия";
        Folder = LocalPath(dir);
        string project = Folder == null ? "" : Path.GetFileName(Folder.TrimEnd('\\'));
        string date = updated > 0 && updated < 253402300799L ?
            DateTimeOffset.FromUnixTimeSeconds(updated).LocalDateTime.ToString("dd.MM.yyyy") : "";
        Detail = project.Length > 0 && date.Length > 0 ? project + "  ·  " + date : project + date;
    }
    internal static string LocalPath(string value) {
        if (String.IsNullOrEmpty(value)) return null;
        if (value.StartsWith(@"\\?\", StringComparison.Ordinal)) value = value.Substring(4);
        if (value.Length < 3 || !Char.IsLetter(value[0]) || value[1] != ':' || value[2] != '\\') return null;
        try { return Path.GetFullPath(value); }
        catch (ArgumentException) { return null; }
        catch (NotSupportedException) { return null; }
        catch (PathTooLongException) { return null; }
    }
}

// Read only the desktop-visible roles. Never join profile databases, copy raw session
// files, forward tools/instructions, or run a conversation turn to create a copy.
internal static class ChatHistory {
    internal static List<ChatEntry> List(ChatServer source) {
        var result = new List<ChatEntry>();
        var seen = new HashSet<string>();
        var args = new Json { { "currentAccountOnly", true }, { "archived", false }, { "limit", 50 },
            { "sourceKinds", new[] { "vscode", "appServer", "cli" } }, { "sortKey", "updated_at" } };
        foreach (var item in source.Pages("thread/list", args)) {
            string id = ChatServer.Str(item, "id");
            if (String.IsNullOrEmpty(id) || !seen.Add(id) || !String.IsNullOrEmpty(ChatServer.Str(item, "attachedToThreadId"))) continue;
            object updated;
            string name = ChatServer.Str(item, "name");
            if (String.IsNullOrWhiteSpace(name)) name = ChatServer.Str(item, "preview");
            result.Add(new ChatEntry(id, name, ChatServer.Str(item, "cwd"),
                item.TryGetValue("updatedAt", out updated) ? Convert.ToInt64(updated) : 0));
        }
        return result;
    }

    sealed class Transcript {
        readonly StringBuilder result = new StringBuilder();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
        string turn;
        internal int Messages;
        void Line(string type, object payload) {
            var stamp = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            result.Append(json.Serialize(new { timestamp = stamp, type = type, payload = payload })).Append('\n');
            if (result.Length > 24 * 1024 * 1024) throw new IOException("Слишком большой объём текста в одном чате.");
        }
        void End(string answer) {
            if (turn == null) return;
            Line("event_msg", new { type = "task_complete", turn_id = turn, last_agent_message = answer });
            turn = null;
        }
        internal void Take(Json item) {
            string kind = ChatServer.Str(item, "type");
            if (kind == "userMessage") {
                string message = String.Join("\n", ChatServer.ArrayAt(item, "content")
                    .Where(part => ChatServer.Str(part, "type") == "text")
                    .Select(part => ChatServer.Str(part, "text")).Where(t => !String.IsNullOrWhiteSpace(t)));
                if (String.IsNullOrWhiteSpace(message)) return;
                End(null);
                turn = Guid.NewGuid().ToString("D");
                Line("event_msg", new { type = "task_started", turn_id = turn, collaboration_mode_kind = "default" });
                Line("response_item", new { type = "message", role = "user",
                    content = new[] { new { type = "input_text", text = message } } });
                Line("event_msg", new { type = "user_message", message = message, images = new string[0],
                    local_images = new string[0], text_elements = new string[0] });
                Messages++;
            } else if (kind == "agentMessage" && ChatServer.Str(item, "phase") != "commentary") {
                string text = ChatServer.Str(item, "text");
                if (String.IsNullOrWhiteSpace(text)) return;
                if (turn == null) {
                    turn = Guid.NewGuid().ToString("D");
                    Line("event_msg", new { type = "task_started", turn_id = turn, collaboration_mode_kind = "default" });
                }
                Line("response_item", new { type = "message", role = "assistant", phase = "final_answer",
                    content = new[] { new { type = "output_text", text = text } } });
                Line("event_msg", new { type = "agent_message", phase = "final_answer", message = text });
                Messages++;
                End(text);
            }
        }
        internal byte[] Finish() {
            End(null);
            if (Messages == 0) throw new IOException("В выбранном чате нет доступных текстовых сообщений.");
            return new UTF8Encoding(false, true).GetBytes(result.ToString());
        }
    }

    static IEnumerable<Json> Items(ChatServer server, string id) {
        var args = new Json { { "threadId", id }, { "limit", 1 }, { "sortDirection", "asc" },
                             { "itemsView", "full" }, { "deferImages", true } };
        foreach (var turn in server.Pages("thread/turns/list", args)) {
            if (ChatServer.Str(turn, "itemsView") != "full") throw ChatServer.Protocol();
            foreach (var item in ChatServer.ArrayAt(turn, "items")) yield return item;
        }
    }

    internal static byte[] Read(ChatServer source, ChatEntry entry, out int messages) {
        var transcript = new Transcript();
        foreach (Json item in Items(source, entry.Id)) transcript.Take(item);
        messages = transcript.Messages;
        return transcript.Finish();
    }

    // Only a new, empty Codex-created session may receive the transcript. The CLI
    // supplies the destination identity and metadata. No source account IDs are used.
    internal static void AppendEmpty(string home, string path, string id, byte[] text, DateTime earliest) {
        Guid guid;
        string folder = Path.GetFullPath(Path.Combine(home, "sessions")) + "\\";
        string full = ChatEntry.LocalPath(path);
        if (!Guid.TryParseExact(id, "D", out guid) || full == null ||
            !full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(full).StartsWith("rollout-", StringComparison.Ordinal) ||
            !full.EndsWith("-" + id + ".jsonl", StringComparison.OrdinalIgnoreCase)) throw ChatServer.Protocol();
        Files.CheckFolders(Path.GetDirectoryName(full));
        if (Slots.Identity(full) == "-" || File.GetCreationTimeUtc(full) < earliest.AddSeconds(-2)) throw ChatServer.Protocol();
        using (var stream = new FileStream(full, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            long length = stream.Length;
            if (length <= 0 || length > 2 * 1024 * 1024) throw ChatServer.Protocol();
            string line;
            using (var input = new StreamReader(stream, new UTF8Encoding(false, true), false, 4096, true)) {
                line = input.ReadLine();
                if (String.IsNullOrEmpty(line) || input.ReadLine() != null) throw ChatServer.Protocol();
            }
            var meta = new JavaScriptSerializer().DeserializeObject(line) as Json;
            if (meta == null || ChatServer.Str(meta, "type") != "session_meta") throw ChatServer.Protocol();
            var data = ChatServer.ObjectAt(meta, "payload");
            if (ChatServer.Str(data, "id") != id || ChatServer.Str(data, "history_mode") != "legacy" ||
                ChatServer.Str(data, "originator") != "codexmenu_local") throw ChatServer.Protocol();
            stream.Position = length - 1;
            if (stream.ReadByte() != 10) throw ChatServer.Protocol();
            try { stream.Write(text, 0, text.Length); stream.Flush(true); }
            catch { stream.SetLength(length); stream.Flush(true); throw; }
        }
    }

    internal static void Write(string cli, string home, ChatEntry entry, byte[] text, int messages,
                               Action verifyIdentity, CancellationToken token) {
        token.ThrowIfCancellationRequested();
        verifyIdentity();
        string id, path;
        string title = Profile.Clean("Копия · " + entry.Title, 120);
        var started = DateTime.UtcNow;
        using (var server = new ChatServer(cli, home, token)) {
            string cwd = entry.Folder != null && Directory.Exists(entry.Folder) ? entry.Folder :
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var result = server.Call("thread/start", new { cwd = cwd, historyMode = "legacy",
                approvalPolicy = "on-request", sandbox = "read-only", ephemeral = false });
            var thread = ChatServer.ObjectAt(result, "thread");
            id = ChatServer.Str(thread, "id");
            path = ChatServer.Str(thread, "path");
            if (String.IsNullOrEmpty(id) || id == entry.Id || ChatServer.Str(thread, "historyMode") != "legacy")
                throw ChatServer.Protocol();
            server.Call("thread/name/set", new { threadId = id, name = title });
            server.Call("thread/unsubscribe", new { threadId = id });
        }
        verifyIdentity();
        token.ThrowIfCancellationRequested();
        AppendEmpty(home, path, id, text, started);
        // Opening just this new thread refreshes the sidebar index. A read alone
        // can return the transcript while leaving the indexed preview empty.
        using (var server = new ChatServer(cli, home, CancellationToken.None)) {
            verifyIdentity();
            var resumed = server.Call("thread/resume", new { threadId = id, excludeTurns = true });
            if (ChatServer.Str(ChatServer.ObjectAt(resumed, "thread"), "id") != id) throw ChatServer.Protocol();
            var index = server.Call("thread/list", new { currentAccountOnly = true, archived = false,
                useStateDbOnly = true, includedThreadIds = new[] { id } });
            bool listed = ChatServer.ArrayAt(index, "data").Any(item => ChatServer.Str(item, "id") == id);
            int found = Items(server, id).Count(i => ChatServer.Str(i, "type") == "userMessage" ||
                                                     ChatServer.Str(i, "type") == "agentMessage");
            server.Call("thread/unsubscribe", new { threadId = id });
            if (!listed || found != messages)
                throw new IOException("Не удалось подтвердить копию. Сначала проверьте список чатов получателя.");
        }
    }
}
