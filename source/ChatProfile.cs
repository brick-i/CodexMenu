using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

// Display data only. It never authenticates the user, chooses a slot or authorizes a request.
internal sealed class ChatProfile {
    const int MaxFile = 256 * 1024;
    public readonly string Name;
    public readonly Uri Picture;
    public readonly string Note;

    ChatProfile(string name, Uri picture, string note) {
        Name = name;
        Picture = picture;
        Note = note;
    }

    [DataContract]
    sealed class SignIn {
        [DataMember(Name = "tokens")] public Identity Tokens { get; set; }
        [DataMember(Name = "auth_mode")] public string Mode { get; set; }
    }

    [DataContract]
    sealed class Identity {
        [DataMember(Name = "id_token")] public string Id { get; set; }
    }

    [DataContract]
    class Fields {
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "picture")] public string Picture { get; set; }
    }

    [DataContract]
    sealed class Claims : Fields {
        [DataMember(Name = "iss")] public string Issuer { get; set; }
        [DataMember(Name = "https://api.openai.com/profile")] public Fields Profile { get; set; }
    }

    static T ReadJson<T>(Stream stream) where T : class {
        var limits = new XmlDictionaryReaderQuotas {
            MaxDepth = 24, MaxStringContentLength = 100000, MaxArrayLength = 4096,
            MaxBytesPerRead = 4096, MaxNameTableCharCount = 65536
        };
        using (var reader = JsonReaderWriterFactory.CreateJsonReader(stream, limits))
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(reader);
    }

    static Claims DisplayClaims(string id) {
        if (String.IsNullOrEmpty(id) || id.Length > 98304) return null;
        int a = id.IndexOf('.'), b = id.LastIndexOf('.');
        if (a <= 0 || b <= a + 1 || b == id.Length - 1 || id.IndexOf('.', a + 1) != b) return null;
        string payload = id.Substring(a + 1, b - a - 1).Replace('-', '+').Replace('_', '/');
        if (payload.Length % 4 == 1) return null;
        byte[] bytes = Convert.FromBase64String(payload.PadRight((payload.Length + 3) / 4 * 4, '='));
        try {
            using (var input = new MemoryStream(bytes, false)) return ReadJson<Claims>(input);
        } finally { Array.Clear(bytes, 0, bytes.Length); }
    }

    public static ChatProfile Read(Slots slots, int number) {
        try {
            if (slots == null || slots.Pending) return null;
            Files.CheckFolders(slots.dir);
            int current = slots.Current();
            string path = current == number ? slots.live : slots.FileFor(number);
            string identity = Slots.Identity(path);
            if (identity == "-") return null;
            SignIn signin;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                if (file.Length == 0 || file.Length > MaxFile) return Unavailable();
                signin = ReadJson<SignIn>(file);
            }
            if (signin == null || signin.Tokens == null ||
                (!String.IsNullOrEmpty(signin.Mode) && !String.Equals(signin.Mode, "chatgpt", StringComparison.OrdinalIgnoreCase)))
                return Unavailable();
            var fields = DisplayClaims(signin.Tokens.Id);
            if (fields == null || (fields.Issuer != "https://auth.openai.com" && fields.Issuer != "https://auth.openai.com/" &&
                fields.Issuer != "https://auth0.openai.com/" && fields.Issuer != "https://auth0.openai.com")) return Unavailable();
            if (slots.Pending || slots.Current() != current || identity != Slots.Identity(path)) return null;

            string rawName = fields.Name, rawPicture = fields.Picture;
            if (fields.Profile != null) {
                if (String.IsNullOrWhiteSpace(rawName)) rawName = fields.Profile.Name;
                if (String.IsNullOrWhiteSpace(rawPicture)) rawPicture = fields.Profile.Picture;
            }
            string name = Profile.Clean(rawName ?? "", 96);
            if (name.Length == 0) name = null;
            var url = AvatarCache.Allowed(rawPicture);
            if (url == null && name == null) return Unavailable();
            return new ChatProfile(name, url, url == null ? "Доступного фото нет." : null);
        } catch (Exception) {
            // JSON parser errors can contain fragments of a sign-in file. Never show or log them.
            return Unavailable();
        }
    }

    static ChatProfile Unavailable() {
        return new ChatProfile(null, null, "В локальном входе нет доступных имени и фото.");
    }
}
