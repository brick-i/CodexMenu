using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal static class ChatTests {
    public const string Sample = "https://cdn.oaistatic.com/demo/avatar.png";
    // Deliberately invalid sign-in material: display metadata only, for isolated tests.
    public static string Example(string fields, string issuer = "https://auth.openai.com") {
        var bytes = Encoding.UTF8.GetBytes("{\"iss\":\"" + issuer + "\"," + fields + "}");
        string part = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return "{\"auth_mode\":\"chatgpt\",\"tokens\":{\"id_token\":\"demo." + part + ".invalid\"}}";
    }

    internal sealed class Images : HttpMessageHandler {
        public int Count;
        public string Type = "image/png";
        public byte[] Bytes;
        public HttpStatusCode Code = HttpStatusCode.OK;
        public bool Clean = true, Offline;
        public Images(Color ink) {
            using (var image = new Bitmap(220, 180))
            using (var g = Graphics.FromImage(image))
            using (var output = new MemoryStream()) {
                g.Clear(ink);
                using (var brush = new SolidBrush(Color.FromArgb(95, 255, 255, 255))) {
                    g.FillEllipse(brush, 58, 18, 74, 74);
                    g.FillEllipse(brush, 32, 99, 155, 140);
                }
                image.Save(output, ImageFormat.Png);
                Bytes = output.ToArray();
            }
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token) {
            Count++;
            Clean &= message.Method == HttpMethod.Get && message.RequestUri.AbsoluteUri == Sample &&
                     message.Headers.Authorization == null && !message.Headers.Contains("Cookie") &&
                     message.Headers.Referrer == null && message.Content == null;
            if (Offline) throw new HttpRequestException("offline");
            var result = new HttpResponseMessage(Code) { Content = new ByteArrayContent(Bytes) };
            result.Content.Headers.ContentType = new MediaTypeHeaderValue(Type);
            if (Code == HttpStatusCode.Redirect) result.Headers.Location = new Uri("https://example.invalid/");
            return Task.FromResult(result);
        }
    }

    public static void Run(string root, Action<bool, string> expect) {
        ProfilePageTests(expect);
        string cards = Path.Combine(root, "карточки");
        var slots = new Slots(Path.Combine(root, "локальный вход"));
        Directory.CreateDirectory(slots.dir);
        Directory.CreateDirectory(cards);
        string emptyStamp = slots.ProfileStamp();
        string a = Example("\"name\":\"Ирина А.\",\"picture\":\"" + Sample + "\"");
        string b = Example("\"https://api.openai.com/profile\":{\"name\":\"Алексей\",\"picture\":\"https://lh3.googleusercontent.com/a/test\"}");
        File.WriteAllText(slots.live, a);
        expect(slots.ProfileStamp() != emptyStamp, "new login triggers reload");
        string onlyActive = slots.ProfileStamp();
        File.WriteAllText(slots.FileFor(2), b);
        expect(slots.ProfileStamp() != onlyActive, "saved account triggers reload");
        File.WriteAllText(slots.FileFor(3), Example("\"name\":\"Сергей\",\"picture\":\"http://127.0.0.1/x\""));
        File.WriteAllText(Path.Combine(cards, "0.txt"), "Старая подпись\r\nМой проект\r\n");
        var one = Profile.Load(1, cards, slots);
        string beforeRead = slots.ProfileStamp();
        var two = Profile.Load(2, cards, slots);
        expect(slots.ProfileStamp() == beforeRead, "reading profile does not trigger a reload");
        expect(one.Automatic && one.Name == "Ирина А." && one.LocalName == "Старая подпись", "current ChatGPT display name");
        expect(one.DisplayLabel == "Мой проект", "manual subtitle retained");
        expect(one.Chat.Picture.AbsoluteUri == Sample && one.Avatar != null, "current ChatGPT photo");
        expect(two.Name == "Алексей" && two.Chat.Picture.Host == "lh3.googleusercontent.com", "saved nested fields");
        var three = Profile.Load(3, cards, slots);
        expect(three.Name == "Сергей" && three.Avatar == null, "name without usable photo");
        var empty = Profile.Load(4, cards, slots);
        expect(empty.Chat == null && empty.Name == "Аккаунт 4", "unused slot");
        File.WriteAllText(slots.FileFor(4), Example("\"picture\":\"" + Sample + "\""));
        var onlyPhoto = Profile.Load(4, cards, slots);
        expect(onlyPhoto.Avatar != null && onlyPhoto.Name == "Аккаунт 4", "photo without name");
        expect(File.ReadAllText(slots.live) == a && File.ReadAllText(slots.FileFor(2)) == b, "login files left unchanged");
        slots.Switch(1, 2, true);
        expect(Profile.Load(1, cards, slots).Name == "Ирина А.", "profile follows saved login");
        expect(Profile.Load(2, cards, slots).Name == "Алексей", "profile follows live login");
        slots.Switch(2, 1, true);
        File.WriteAllText(slots.pending, "demo");
        expect(Profile.Load(1, cards, slots).Chat == null, "pending switch disables import");
        File.Delete(slots.pending);

        foreach (var bad in new[] {
            null, "", "http://cdn.oaistatic.com/x.png", "https://cdn.oaistatic.com.test.invalid/x.png",
            "https://127.0.0.1/avatar", "https://[::1]/avatar", "https://internal.invalid/1",
            "https://cdn.oaistatic.com@127.0.0.1/avatar", "https://x@cdn.oaistatic.com/avatar",
            "https://lh3.googleusercontent.com:8080/a", "file:///C:/demo", "javascript:void(0)",
            "https://cdn.oaistatic.com/test?access_token=test", "https://cdn.oaistatic.com/test?%69d_token=test",
            "https://cdn.oaistatic.com/a#ignored", "https://example.invalid/?url=https://cdn.oaistatic.com",
            "https://secure.gravatar.com/other/test"
        }) expect(AvatarCache.Allowed(bad) == null, "reject unsupported image URL");
        foreach (var good in new[] {Sample, "https://lh3.googleusercontent.com/a/test", "https://files.oaiusercontent.com/test.png",
                                    "https://secure.gravatar.com/avatar/demo", "https://cdn.openai.com/avatar.png"})
            expect(AvatarCache.Allowed(good) != null, "allowed public image URL");

        var handler = new Images(Color.Teal);
        using (var client = new HttpClient(handler)) {
            var cache = one.Avatar;
            expect(cache.Cached() == null, "empty cache");
            expect(Task.Run(() => cache.Update(false, CancellationToken.None, client)).Result, "download on background thread");
            expect(handler.Count == 1 && handler.Clean, "anonymous image request");
            using (var cached = one.Photo()) expect(cached != null && cached.Width == 160 && cached.Height == 160, "160px thumbnail");
            expect(cache.Update(false, CancellationToken.None, client).Result && handler.Count == 1, "cache skips second request");
            expect(cache.Update(true, CancellationToken.None, client).Result && handler.Count == 2, "F5 forces refresh");
            string thumbnail = Directory.GetFiles(Path.Combine(cards, "ChatGPT"), "*.png").Single();
            File.SetLastWriteTimeUtc(thumbnail, DateTime.UtcNow.AddHours(-25));
            expect(cache.Update(false, CancellationToken.None, client).Result && handler.Count == 3, "expired thumbnail refreshed");
            File.WriteAllText(thumbnail, "broken");
            expect(cache.Update(false, CancellationToken.None, client).Result && handler.Count == 4, "replace invalid cache");
            using (var jpg = new MemoryStream())
            using (var image = new Bitmap(72, 136)) {
                image.Save(jpg, ImageFormat.Jpeg);
                using (var normalized = AvatarCache.Decode(jpg.ToArray()))
                    expect(normalized.Width == 160 && normalized.Height == 160, "normalize portrait JPEG");
            }
            using (var other = onlyPhoto.Photo()) expect(other == null, "do not share cached photos between slots");
            var different = new AvatarCache(cards, 1, new Uri(Sample + "?changed=1"));
            using (var stale = different.Cached()) expect(stale == null, "no stale photo after account change");
            handler.Offline = true;
            expect(!cache.Update(true, CancellationToken.None, client).Result, "offline fallback");
            handler.Offline = false;
            using (var cached = one.Photo()) expect(cached != null, "preserve valid cached image after offline error");
            handler.Code = HttpStatusCode.Redirect;
            int sent = handler.Count;
            expect(!cache.Update(true, CancellationToken.None, client).Result && handler.Count == sent + 1, "redirect refused");
            handler.Code = HttpStatusCode.OK;
            handler.Type = "text/html";
            expect(!cache.Update(true, CancellationToken.None, client).Result, "reject HTML");
            handler.Type = "image/png";
            handler.Bytes = new byte[3 * 1024 * 1024 + 1];
            expect(!cache.Update(true, CancellationToken.None, client).Result, "reject oversized photo");
            handler.Bytes = Encoding.UTF8.GetBytes("this is not an image");
            expect(!cache.Update(true, CancellationToken.None, client).Result, "reject wrong magic");
            sent = handler.Count;
            expect(!cache.Update(true, new CancellationToken(true), client).Result && handler.Count == sent, "cancel before HTTP");
            using (var cached = one.Photo()) expect(cached != null, "preserve good avatar after bad responses");
        }
        var outputs = Directory.GetFiles(cards, "*", SearchOption.AllDirectories);
        expect(outputs.Length == 2 && outputs.Count(s => s.EndsWith(".png")) == 1, "only thumbnail and local text stored");
        expect(outputs.All(f => !Encoding.UTF8.GetString(File.ReadAllBytes(f)).Contains(Sample)), "no URL saved");
        one.Automatic = false;
        using (var photo = new Bitmap(160,160)) one.Save("Личное имя", "Старый ID", true, photo);
        var manual = Profile.Load(1, cards, slots);
        expect(!manual.Automatic && manual.Name == "Личное имя" && manual.Chat == null, "manual opt-out");
        using (var img = manual.Photo()) expect(img != null && img.GetPixel(10,10).A == 0, "manual photo retained");
        manual.Automatic = true;
        manual.Save(manual.LocalName, manual.Label, false, null);
        var again = Profile.Load(1, cards, slots);
        expect(again.Name == "Ирина А." && again.Label == "Старый ID", "opt-in restores automatic profile");
        using (var img = again.Photo()) expect(img != null && img.GetPixel(10,10).A == 255, "automatic photo preferred");
        foreach (var bad in new[] {"null", "invalid private text", "{\"tokens\":{\"id_token\":\"not-a-token\"}}",
            Example("\"name\":\"Bad\"", "https://other.invalid"), Example("\"email\":\"hidden@example.invalid\""),
            a.Replace("chatgpt", "apikey"), new string('x', 262145)}) {
            File.WriteAllText(slots.live, bad);
            var fallback = Profile.Load(1, cards, slots);
            expect(fallback.Name == "Личное имя" && fallback.Avatar == null && fallback.Warning == null,
                   "no leaking invalid or unrelated fields");
        }
        File.WriteAllText(slots.live, Example("\"name\":\"Ва\\u001b\\u202eня\""));
        expect(Profile.Load(1, cards, slots).Name == "Ваня", "control characters stripped from ChatGPT name");
    }

    static void ProfilePageTests(Action<bool, string> expect) {
        expect(ProfilePage.IsOwnProfile("https://chatgpt.com/profile"), "own profile");
        expect(ProfilePage.IsOwnProfile("https://chatgpt.com/profile/"), "own profile with trailing slash");
        foreach (var other in new[] { null, "http://chatgpt.com/profile", "https://chatgpt.com/c/123",
            "https://chatgpt.com/u/person", "https://chatgpt.com/profile?next=1", "https://chatgpt.com:8443/profile",
            "https://chatgpt.com.test.invalid/profile", "https://test@chatgpt.com/profile", "file:///profile" })
            expect(!ProfilePage.IsOwnProfile(other), "reject non-profile tab");
        var view = new Rectangle(70, 120, 940, 680);
        var avatar = new Rectangle(422, 190, 96, 96);
        var items = new List<ProfilePage.Item> {
            new ProfilePage.Item(new Rectangle(118, 550, 32, 32), "Profile picture", true, false, false),
            new ProfilePage.Item(new Rectangle(122, 490, 180, 90), "Site", true, false, false),
            new ProfilePage.Item(avatar, "Фото профиля", true, false, false),
            new ProfilePage.Item(new Rectangle(390, 299, 160, 25), "Виктор Иванов", false, true, false),
            new ProfilePage.Item(new Rectangle(415, 332, 110, 18), "@example", false, false, false)
        };
        var selected = ProfilePage.Pick(view, items, 1);
        expect(selected != null && selected.Area == avatar && selected.Name == "Виктор Иванов", "name below avatar");
        items[2].Text = "";
        expect(ProfilePage.Pick(view, items, 1).Area == avatar, "unlabeled avatar with name and username");
        items[3].Bounds = new Rectangle(550, 205, 200, 30);
        items[4].Bounds = new Rectangle(550, 245, 120, 21);
        expect(ProfilePage.Pick(view, items, 1.5).Name == "Виктор Иванов", "name beside avatar at 150%");
        items.Add(new ProfilePage.Item(new Rectangle(420, 190, 96, 96), "Another", true, false, false));
        expect(ProfilePage.Pick(view, items, 1) == null, "reject ambiguous images");
        items.RemoveAt(5);
        items.RemoveAt(4);
        expect(ProfilePage.Pick(view, items, 1) == null, "no guessing on an arbitrary image");
        items[2].Text = "Profile photo";
        items[3].Text = "person@example.invalid";
        expect(ProfilePage.Pick(view, items, 1) == null, "email is not a profile name");
        items[3].Text = "Елена";
        items[2].Bounds = new Rectangle(420, 105, 96, 96);
        expect(ProfilePage.Pick(view, items, 1) == null, "reject clipped avatar");
    }
}
