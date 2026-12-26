using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;
using System.Globalization;

internal sealed class Profile {
    public readonly int Number;
    public string LocalName, Label, Warning;
    public bool Automatic = true;
    public ChatProfile Chat { get; private set; }
    public AvatarCache Avatar { get; private set; }
    public string Name { get { return Automatic && Chat != null && Chat.Name != null ? Chat.Name : LocalName; } }
    public string DisplayLabel {
        get {
            return Automatic && Chat != null && (Chat.Name != null || Chat.Picture != null) && Label == "Локальный " + Number
                ? "ChatGPT  ·  Слот " + Number : Label;
        }
    }
    readonly string folder;
    internal string DirectoryPath { get { return folder; } }
    string TextFile { get { return Path.Combine(folder, (Number - 1) + ".txt"); } }
    string PhotoFile { get { return Path.ChangeExtension(TextFile, ".png"); } }
    public static string Folder {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexLocalCards"); }
    }
    public static string Clean(string value, int limit) {
        var result = new StringBuilder();
        var it = StringInfo.GetTextElementEnumerator(value.Trim());
        while (it.MoveNext()) {
            string item = it.GetTextElement();
            var kind = CharUnicodeInfo.GetUnicodeCategory(item, 0);
            if (kind == UnicodeCategory.Control || kind == UnicodeCategory.Format ||
                kind == UnicodeCategory.LineSeparator || kind == UnicodeCategory.ParagraphSeparator ||
                kind == UnicodeCategory.Surrogate) continue;
            if (result.Length + item.Length > limit) break;
            result.Append(item);
        }
        return result.ToString().Trim();
    }

    public Profile(int n, string path) {
        Number = n;
        folder = path;
        LocalName = "Аккаунт " + n;
        Label = "Локальный " + n;
        try {
            if (!Files.Present(folder, true) || !Files.Present(TextFile, false)) return;
            using (var reader = new StringReader(Files.ReadSmall(TextFile, 4096))) {
                string name = Clean(reader.ReadLine() ?? "", 35);
                string label = Clean(reader.ReadLine() ?? "", 75);
                Automatic = reader.ReadLine() != "auto=0";
                if (name.Length > 0) LocalName = name;
                if (label.Length > 0) Label = label;
            }
        } catch (Exception ex) { Warning = ex.Message; }
    }

    public static Profile Load(int n, string path, Slots slots) {
        var card = new Profile(n, path);
        if (card.Automatic) card.LoadChat(slots);
        return card;
    }

    public void LoadChat(Slots slots) {
        Chat = ChatProfile.Read(slots, Number);
        Avatar = Chat == null || Chat.Picture == null ? null : new AvatarCache(folder, Number, Chat.Picture);
    }

    public Bitmap Photo() {
        if (Automatic && Avatar != null) {
            Bitmap remote = Avatar.Cached();
            if (remote != null) return remote;
        }
        return ManualPhoto();
    }

    public Bitmap ManualPhoto() {
        try {
            if (Files.Present(folder, true) && Files.Present(PhotoFile, false)) return Crop(PhotoFile);
        } catch (Exception) { Warning = "Не удалось открыть фото. Выберите другое изображение."; }
        return null;
    }

    public static Bitmap Crop(string path) {
        if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new IOException("Размер фото превышает 16 МБ.");
        using (var image = Image.FromFile(path)) {
            if ((long)image.Width * image.Height > 50000000)
                throw new IOException("Разрешение фото превышает 50 Мп.");
            if (Array.IndexOf(image.PropertyIdList, 0x112) >= 0) {
                int orientation = image.GetPropertyItem(0x112).Value[0];
                if (orientation == 6) image.RotateFlip(RotateFlipType.Rotate90FlipNone);
                if (orientation == 3) image.RotateFlip(RotateFlipType.Rotate180FlipNone);
                if (orientation == 8) image.RotateFlip(RotateFlipType.Rotate270FlipNone);
            }
            int side = Math.Min(image.Width, image.Height);
            var result = new Bitmap(160, 160);
            using (var g = Graphics.FromImage(result)) {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(image, new Rectangle(0, 0, 160, 160),
                    new Rectangle((image.Width - side) / 2, (image.Height - side) / 2, side, side), GraphicsUnit.Pixel);
            }
            return result;
        }
    }

    public void Save(string name, string label, bool changed, Bitmap photo) {
        name = Clean(name, 35);
        label = Clean(label, 75);
        if (name.Length == 0) throw new IOException("Укажите имя аккаунта.");
        if (label.Length == 0) label = "Локальный " + Number;
        Files.Present(folder, true);
        Directory.CreateDirectory(folder);
        bool hasText = Files.Present(TextFile, false);
        byte[] previous = hasText ? File.ReadAllBytes(TextFile) : null;
        if (changed) Files.Present(PhotoFile, false);
        Files.WriteText(TextFile, name + "\r\n" + label + "\r\nauto=" + (Automatic ? "1" : "0") + "\r\n", true);
        try {
            if (changed) {
                if (photo == null) File.Delete(PhotoFile);
                else using (var stream = new MemoryStream()) {
                    photo.Save(stream, ImageFormat.Png);
                    Files.Write(PhotoFile, stream.ToArray(), true);
                }
            }
        } catch {
            if (hasText) Files.Write(TextFile, previous, true);
            else File.Delete(TextFile);
            throw;
        }
    }
}
