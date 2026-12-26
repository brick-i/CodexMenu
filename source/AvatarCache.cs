using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal sealed class AvatarCache {
    const int Limit = 3 * 1024 * 1024;
    static readonly HttpClient Client = MakeClient();
    readonly string folder, file, prefix;
    readonly Uri url;
    public string Problem { get; private set; }

    static HttpClient MakeClient() {
        var handler = new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
            PreAuthenticate = false, AutomaticDecompression = DecompressionMethods.None
        };
        return new HttpClient(handler) {
            Timeout = TimeSpan.FromSeconds(6), MaxResponseContentBufferSize = Limit
        };
    }

    static bool MediaDomain(string host, string suffix) {
        return host == suffix || host.EndsWith("." + suffix, StringComparison.Ordinal);
    }

    // Only public image hosts. Do not follow redirects or send account credentials.
    internal static Uri Allowed(string value) {
        Uri uri;
        if (String.IsNullOrWhiteSpace(value) || value.Length > 8192 || value.IndexOf('\\') >= 0 ||
            !Uri.TryCreate(value, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
            !uri.IsDefaultPort || !uri.IsWellFormedOriginalString() || uri.HostNameType != UriHostNameType.Dns ||
            uri.UserInfo.Length != 0 || uri.Fragment.Length != 0) return null;
        string host = uri.IdnHost.ToLowerInvariant();
        string query = Uri.UnescapeDataString(uri.Query).ToLowerInvariant();
        if (query.Contains("access_token=") || query.Contains("id_token=") ||
            query.Contains("refresh_token=") || query.Contains("authorization=")) return null;
        if (MediaDomain(host, "oaiusercontent.com") || MediaDomain(host, "oaistatic.com") ||
            host == "cdn.openai.com" || host == "images.openai.com" || host == "cdn.auth0.com" ||
            host == "avatars.githubusercontent.com" || host == "lh3.googleusercontent.com" ||
            host == "lh4.googleusercontent.com" || host == "lh5.googleusercontent.com" ||
            host == "lh6.googleusercontent.com") return uri;
        if ((host == "gravatar.com" || host == "secure.gravatar.com" || host == "www.gravatar.com" ||
             host == "s.gravatar.com") && uri.AbsolutePath.StartsWith("/avatar/", StringComparison.Ordinal)) return uri;
        return null;
    }

    internal AvatarCache(string cards, int slot, Uri picture) {
        if (picture == null || Allowed(picture.OriginalString) == null) throw new ArgumentException("Неверный адрес фото.");
        folder = Path.Combine(cards, "ChatGPT");
        prefix = "slot-" + slot + "-";
        url = picture;
        // A changed URL must never load the previous user's picture, even when offline.
        using (var hash = SHA256.Create()) {
            var key = hash.ComputeHash(Encoding.UTF8.GetBytes(url.AbsoluteUri));
            file = Path.Combine(folder, prefix + BitConverter.ToString(key, 0, 16).Replace("-", "") + ".png");
        }
    }

    public Bitmap Cached() {
        try {
            Files.CheckFolders(folder);
            if (Files.Present(file, false)) return Profile.Crop(file);
        } catch (Exception) { Problem = "Не удалось открыть сохранённое фото."; }
        return null;
    }

    static bool Signature(byte[] bytes) {
        if (bytes.Length < 12 || bytes.Length > Limit) return false;
        return (bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff) ||
               (bytes[0] == 137 && bytes[1] == 80 && bytes[2] == 78 && bytes[3] == 71) ||
               (bytes[0] == 71 && bytes[1] == 73 && bytes[2] == 70 && bytes[3] == 56) ||
               (Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF" && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP");
    }

    internal static Bitmap Decode(byte[] bytes) {
        if (!Signature(bytes)) throw new InvalidDataException("Неизвестный формат фото.");
        using (var stream = new MemoryStream(bytes, false)) {
            var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation |
                System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile,
                System.Windows.Media.Imaging.BitmapCacheOption.None);
            var first = decoder.Frames[0];
            if (first.PixelWidth < 2 || first.PixelHeight < 2 ||
                (long)first.PixelWidth * first.PixelHeight > 16000000 || first.PixelWidth > 8192 || first.PixelHeight > 8192)
                throw new InvalidDataException("Неверное разрешение фото.");
            int side = Math.Min(first.PixelWidth, first.PixelHeight);
            var cropped = new System.Windows.Media.Imaging.CroppedBitmap(first,
                new System.Windows.Int32Rect((first.PixelWidth - side) / 2, (first.PixelHeight - side) / 2, side, side));
            var scaled = new System.Windows.Media.Imaging.TransformedBitmap(cropped,
                new System.Windows.Media.ScaleTransform(160.0 / side, 160.0 / side));
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(scaled));
            using (var output = new MemoryStream()) {
                encoder.Save(output);
                output.Position = 0;
                using (var decoded = Image.FromStream(output)) return new Bitmap(decoded, 160, 160);
            }
        }
    }

    public Task<bool> Update(bool force, CancellationToken token) { return Update(force, token, Client); }

    internal async Task<bool> Update(bool force, CancellationToken token, HttpClient http) {
        try {
            token.ThrowIfCancellationRequested();
            Files.CheckFolders(folder);
            if (!force && Files.Present(file, false) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddHours(-24)) {
                using (var existing = Cached()) if (existing != null) return true;
            }
            byte[] bytes;
            using (var request = new HttpRequestMessage(HttpMethod.Get, url)) {
                request.Headers.Accept.ParseAdd("image/png, image/jpeg, image/gif, image/webp;q=0.8");
                using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, token).ConfigureAwait(false)) {
                    var type = response.Content == null ? null : response.Content.Headers.ContentType;
                    if (response.StatusCode != HttpStatusCode.OK || type == null ||
                        !type.MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ||
                        response.Content.Headers.ContentLength > Limit) throw new InvalidDataException();
                    bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                }
            }
            token.ThrowIfCancellationRequested();
            using (var photo = Decode(bytes))
            using (var output = new MemoryStream()) {
                photo.Save(output, ImageFormat.Png);
                token.ThrowIfCancellationRequested();
                Files.CheckFolders(folder);
                Directory.CreateDirectory(folder);
                Files.Write(file, output.ToArray(), true);
            }
            Problem = null;
            RemoveOld();
            return true;
        } catch (Exception) {
            if (!token.IsCancellationRequested) Problem = "Не удалось обновить фото. Повторите через F5.";
            return false;
        }
    }

    void RemoveOld() {
        try {
            foreach (string other in Directory.GetFiles(folder, prefix + "*.png")) {
                if (String.Equals(other, file, StringComparison.OrdinalIgnoreCase)) continue;
                string name = Path.GetFileNameWithoutExtension(other);
                if (name.Length != prefix.Length + 32 || !name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                bool ours = true;
                for (int i = prefix.Length; i < name.Length; i++) if (!Uri.IsHexDigit(name[i])) ours = false;
                if (ours && Files.Present(other, false)) File.Delete(other);
            }
        } catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
}
