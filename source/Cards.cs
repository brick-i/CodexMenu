using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class AccountRow : ActionButton {
    public Profile Card;
    public bool Current;
    Bitmap photo;
    string status;
    Color badgeInk, badgeFill;
    public Color Fill { get { return Current ? Ui.Selected : Ui.Tile; } }

    public void Set(Profile card, bool current, bool saved, bool valid) {
        Card = card;
        Current = current;
        ReloadPhoto();
        status = !valid ? "Нет данных" : current ? (saved ? "Выбран" : "Нужен вход") : saved ? "Сохранён" : "Пусто";
        badgeInk = current ? (saved ? Ui.Mint : Ui.Gold) : saved ? Ui.Hex(0xBFD5F6) : Ui.Sub;
        badgeFill = current ? (saved ? Ui.Hex(0x254A3F) : Ui.Hex(0x473D2A)) : saved ? Ui.Hex(0x2A394B) : Ui.Hex(0x2D3136);
        AccessibleName = card.Number + ". " + card.Name + ", " + card.DisplayLabel + ". " + status;
        Invalidate();
    }

    public void ReloadPhoto() {
        if (photo != null) photo.Dispose();
        photo = Card.Photo();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) {
        var g = e.Graphics;
        g.Clear(Ui.Bg);
        if (Card == null) return;
        Color border = Current ? Ui.Hex(0x3D806E) : Ui.Edge;
        if (Enabled && Hovered) border = Current ? Ui.Mint : Ui.Hex(0x666E79);
        if (HasFocus || Pressed) border = Ui.Mint;
        Ui.Box(g, ClientRectangle, 14, Fill, border);
        Ui.Avatar(g, Ui.R(15, 14, 44, 44), Card, photo, Card.Name);
        Ui.Text(g, Card.Name, Ui.R(73, 11, 232, 26), Ui.Ink, 16, true, false);
        Ui.Text(g, Card.DisplayLabel, Ui.R(73, 37, 232, 22), Ui.Sub, 13, false, false);
        int width = status.Length > 8 ? 100 : status.Length > 6 ? 88 : 72;
        var badge = Ui.R(419 - width, 23, width, 26);
        Ui.Box(g, badge, 12, badgeFill, badgeFill);
        Ui.Text(g, status, badge, badgeInk, 12.5f, true, true);
        using (var pen = new Pen(Current ? Ui.Hex(0x36554C) : Ui.Edge))
            g.DrawLine(pen, Ui.S(433), Ui.S(23), Ui.S(433), Ui.S(49));
    }

    protected override void Dispose(bool disposing) {
        if (disposing && photo != null) { photo.Dispose(); photo = null; }
        base.Dispose(disposing);
    }
}

internal sealed class CardEditor : ScreenForm {
    readonly Profile profile;
    readonly Slots slots;
    readonly TextBox name, label;
    readonly CheckBox automatic;
    readonly Label summary;
    readonly ActionButton choose, remove, save, browser;
    readonly CancellationTokenSource stop = new CancellationTokenSource();
    Bitmap photo, fromChat;
    bool changed, updating, importing;
    string manualName;

    public CardEditor(Profile card, Slots source = null) : base("Карточка аккаунта", 448, 530) {
        profile = card;
        slots = source;
        photo = card.ManualPhoto();
        manualName = card.LocalName;
        LabelAt("Карточка " + card.Number, 24, 19, 390, 36, 23, true, Ui.Ink);
        automatic = new CheckBox { Text = "Имя и фото из ChatGPT", Checked = card.Automatic,
            Bounds = Ui.R(26, 59, 230, 28), ForeColor = Ui.Mint, Cursor = Cursors.Hand };
        Controls.Add(automatic);
        browser = ButtonAt("Из браузера…", 272, 54, 152, 36, Kind.Normal, Import);
        Tips.SetToolTip(browser, "Открыть свой профиль ChatGPT и получить недостающие данные");
        summary = LabelAt("", 24, 94, 400, 45, 13, false, Ui.Sub);
        choose = ButtonAt("Выбрать фото…", 116, 159, 156, 39, Kind.Normal, Choose);
        remove = ButtonAt("Убрать фото", 282, 159, 142, 39, Kind.Quiet, () => ReplacePhoto(null));
        LabelAt("Имя", 24, 230, 384, 22, 14, true, Ui.Ink);
        name = Field(manualName, "Имя", 24, 256, 400, 35);
        LabelAt("Подпись или ID", 24, 315, 380, 22, 14, true, Ui.Ink);
        label = Field(card.Label, "Подпись или ID", 24, 341, 400, 75);
        LabelAt("Подпись хранится на этом устройстве. Не вводите пароли и ключи.", 24, 393, 400, 47, 13, false, Ui.Sub);
        var cancel = ButtonAt("Отмена", 24, 463, 134, 43, Kind.Normal, () => DialogResult = DialogResult.Cancel);
        save = ButtonAt("Сохранить", 170, 463, 254, 43, Kind.Main, Save);
        name.TextChanged += (s, e) => {
            if (!name.ReadOnly) manualName = name.Text;
            save.Enabled = !importing && !String.IsNullOrWhiteSpace(name.Text);
            Invalidate();
        };
        automatic.CheckedChanged += (s, e) => {
            if (automatic.Checked && profile.Chat == null) profile.LoadChat(slots);
            Display();
            Fetch();
        };
        AcceptButton = save;
        CancelButton = cancel;
        Shown += (s, e) => {
            if (!name.ReadOnly) { name.Focus(); name.SelectAll(); }
            Fetch();
        };
        Display();
    }

    void Display() {
        bool enabled = automatic.Checked;
        var chat = profile.Chat;
        if (fromChat != null) { fromChat.Dispose(); fromChat = null; }
        if (enabled && profile.Avatar != null) fromChat = profile.Avatar.Cached();
        name.ReadOnly = enabled && chat != null && chat.Name != null;
        name.ForeColor = name.ReadOnly ? Ui.Mint : Ui.Ink;
        name.Text = name.ReadOnly ? chat.Name : manualName;
        choose.Enabled = !importing && fromChat == null;
        remove.Enabled = !importing && fromChat == null && (photo != null || profile.Warning != null);
        browser.Enabled = !importing && (!name.ReadOnly || fromChat == null);
        string info;
        if (importing) info = "Оставьте страницу своего профиля открытой. Для отмены закройте редактор.";
        else if (!enabled) info = "Используются ваше имя и фото. Можно снова включить автозаполнение.";
        else if (chat == null) info = "После входа через ChatGPT меню подставит доступные данные. Пока можно заполнить карточку вручную.";
        else if (name.ReadOnly && fromChat != null) info = "Имя и фото из ChatGPT. Снимите флажок, чтобы вернуть ручные настройки.";
        else if (fromChat != null) info = "Фото из ChatGPT. Имя можно указать вручную.";
        else if (profile.Avatar != null && updating) info = "Загружаем фото профиля…";
        else if (profile.Avatar != null && profile.Avatar.Problem != null) info = profile.Avatar.Problem;
        else if (name.ReadOnly) info = "Имя из ChatGPT. Для фото нажмите «Из браузера…» или выберите файл.";
        else info = chat.Note ?? "Можно заполнить карточку вручную.";
        summary.Text = info;
        Tips.SetToolTip(summary, info);
        Invalidate();
    }

    async void Fetch() {
        if (!automatic.Checked || profile.Avatar == null || updating) return;
        updating = true;
        Display();
        var token = stop.Token;
        await Task.Run(() => profile.Avatar.Update(false, token));
        if (token.IsCancellationRequested || IsDisposed) return;
        updating = false;
        Display();
    }

    protected override void PaintSurface(Graphics g) {
        if (name != null) Ui.Avatar(g, Ui.R(26, 144, 70, 70), profile, fromChat ?? photo, name.Text);
    }

    async void Import() {
        if (importing) return;
        string notice = "Открыть свой профиль ChatGPT в браузере для карточки " + profile.Number + "?\n\n" +
            "Оставьте вкладку chatgpt.com/profile активной. В течение 20 секунд программа попробует прочитать " +
            "видимое имя и сделать снимок только области аватара. Не переключайте вкладки.\n\n" +
            "В браузере может быть другой аккаунт. Проверьте результат перед сохранением. " +
            "Импорт заполнит недостающие поля, заменив их ручные значения.";
        if (MessageBox.Show(this, notice, "Импорт из ChatGPT", MessageBoxButtons.OKCancel,
                            MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        importing = true;
        automatic.Enabled = save.Enabled = name.Enabled = label.Enabled = false;
        Display();
        using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token)) {
            limit.CancelAfter(20000);
            try {
                using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ProfilePage.Address) {
                    UseShellExecute = true
                })) {}
                using (var read = await ProfilePage.ReadVisible(Ui.S(100) / 100.0, limit.Token)) {
                    if (IsDisposed || limit.IsCancellationRequested || read == null) return;
                    bool gotName = !name.ReadOnly && !String.IsNullOrEmpty(read.Name);
                    bool gotPhoto = fromChat == null;
                    importing = false;
                    if (name.ReadOnly && read.Name != null && !String.Equals(name.Text, read.Name, StringComparison.OrdinalIgnoreCase)) {
                        string mismatch = "В браузере открыта карточка «" + read.Name + "». В Codex выбрано имя «" +
                            name.Text + "». Убедитесь, что это один аккаунт. Взять фото из браузера?";
                        if (MessageBox.Show(this, mismatch, "Имена различаются", MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) {
                            Display();
                            return;
                        }
                    }
                    if (gotName) manualName = Profile.Clean(read.Name, 35);
                    if (gotPhoto) ReplacePhoto(new Bitmap(read.Image));
                    Display();
                    summary.Text = gotName || gotPhoto
                        ? "Проверьте имя и фото. Нажмите «Сохранить», если это нужный профиль."
                        : "Имя не распознано. Введите его вручную.";
                }
            } catch (OperationCanceledException) {}
            catch (Exception) {
                if (!IsDisposed && !stop.IsCancellationRequested)
                    Error(new InvalidOperationException("Не удалось открыть профиль. Проверьте браузер по умолчанию."));
            } finally {
                if (!IsDisposed && !stop.IsCancellationRequested) {
                    if (importing) {
                        importing = false;
                        Display();
                        summary.Text = "Не удалось получить профиль. Проверьте вход в ChatGPT и видимость аватара в Edge или Chrome.";
                    }
                    automatic.Enabled = name.Enabled = label.Enabled = true;
                    save.Enabled = !String.IsNullOrWhiteSpace(name.Text);
                    Tips.SetToolTip(summary, summary.Text);
                    Activate();
                }
            }
        }
    }

    void Choose() {
        using (var picker = new OpenFileDialog { Filter = "Изображения|*.png;*.jpg;*.jpeg;*.bmp", RestoreDirectory = true }) {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try { ReplacePhoto(Profile.Crop(picker.FileName)); }
            catch (Exception ex) { Error(ex); }
        }
    }

    void ReplacePhoto(Bitmap next) {
        if (photo != null) photo.Dispose();
        photo = next;
        changed = true;
        remove.Enabled = photo != null;
        Invalidate();
    }

    void Save() {
        try {
            var local = new Profile(profile.Number, profile.DirectoryPath);
            local.Automatic = automatic.Checked;
            local.Save(String.IsNullOrWhiteSpace(manualName) && name.ReadOnly ? profile.LocalName : manualName, label.Text, changed, photo);
            DialogResult = DialogResult.OK;
        } catch (Exception ex) { Error(ex); }
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            if (!IsDisposed) { stop.Cancel(); stop.Dispose(); }
            if (photo != null) { photo.Dispose(); photo = null; }
            if (fromChat != null) { fromChat.Dispose(); fromChat = null; }
        }
        base.Dispose(disposing);
    }
}
