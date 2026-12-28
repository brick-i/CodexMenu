using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// The picker uses the same top-level popup, focus policy and host anchor as the
// account list. Its query and checked IDs survive theme changes, paging and Back.
internal sealed partial class CornerPopup {
    internal const int ChatWidth = 400, ChatHeight = 352;
    internal Func<ChatRoute, CancellationToken, List<ChatEntry>> ReadChats = ChatTransfer.List;
    internal Action<ChatRoute, ChatEntry[]> CopyChats;
    internal bool PickingChats { get { return route != null; } }
    internal bool ReviewingChats { get { return review; } }
    bool choosingRecipient, review;
    ChatEntry[] reviewed;
    int pairIndex;
    ChatRoute route;
    ChatSelection chats;
    CornerWindows.Row recipient;
    string loadError;
    CancellationTokenSource request;
    TextBox search;
    Font searchFont;
    CornerButton previousChat, nextChat, proceed;
    readonly CornerButton[] chatRows = new CornerButton[ChatSelection.PageSize];
    bool OfferChats {
        get { return launch != null && launch.Row != null && launch.Row.SignedIn && windows != null && windows.CanCopy; }
    }

    void StartRecipients() {
        if (windows == null || !windows.CanCopy || Confirming || choosingRecipient) return;
        choosingRecipient = true;
        Rebuild();
    }
    void EndRecipients() {
        choosingRecipient = false;
        Rebuild("copy");
    }
    void ReleaseSearch() {
        search = null;
        if (searchFont != null) { searchFont.Dispose(); searchFont = null; }
        previousChat = nextChat = proceed = null;
        Array.Clear(chatRows, 0, chatRows.Length);
    }
    void ForgetChats() {
        ReleaseSearch();
        if (request != null) { request.Cancel(); request.Dispose(); request = null; }
        route = null;
        recipient = null;
        chats = null;
        review = false;
        reviewed = null;
        loadError = null;
    }
    void ChooseChats(CornerWindows.Row row) {
        if (row == null || row.Current || !row.SignedIn || route != null) return;
        try {
            recipient = row;
            route = new ChatRoute(windows, row);
        } catch (Exception ex) { Forget(); problem = ex.Message; Rebuild(); return; }
        request = new CancellationTokenSource();
        var token = request.Token;
        var current = route;
        Rebuild();
        var read = ReadChats;
        Task.Run(() => {
            List<ChatEntry> entries = null;
            string error = null;
            try { entries = read(current, token); }
            catch (Exception ex) {
                error = ex is System.IO.IOException ? ex.Message : "Не удалось получить чаты из Codex. Повторите попытку.";
            }
            if (token.IsCancellationRequested) return;
            try {
                BeginInvoke((Action)(() => {
                    if (token.IsCancellationRequested || IsDisposed || route != current) return;
                    if (error == null) chats = new ChatSelection(entries);
                    else loadError = error;
                    Rebuild("search");
                }));
            } catch (InvalidOperationException) { /* closed while the read was finishing */ }
        });
    }

    void LeaveChats() {
        if (review) {
            review = false;
            reviewed = null;
            Rebuild("review");
            return;
        }
        object target = choosingRecipient ? (object)recipient : "pick";
        ForgetChats();
        Rebuild(target);
    }
    void RetryChats() {
        var row = recipient;
        ForgetChats();
        ChooseChats(row);
    }

    static string NumberOfChats(int n) {
        int d = n % 10, two = n % 100;
        string word = two >= 11 && two <= 14 ? "чатов" : d == 1 ? "чат" : d >= 2 && d <= 4 ? "чата" : "чатов";
        return n + " " + word;
    }
    const string CopyNote = "Скопируется текст сообщений и ответов Codex без вложений и вывода команд. Оригиналы останутся у вас.";
    void Review() {
        if (chats == null || chats.Count == 0 || review) return;
        review = true;
        reviewed = chats.Chosen();
        pairIndex = 0;
        confirmation.Restart();
        Rebuild("back");
    }
    void SendChats() {
        if (!review || chats == null || chats.Count == 0 ||
            confirmation.ElapsedMilliseconds < SystemInformation.DoubleClickTime) return;
        var chosen = reviewed;
        var target = route;
        Dismiss();
        CopyChats(target, chosen);
    }

    void BuildChats() {
        bool listing = chats != null && chats.Total > 0 && !review;
        if (listing) {
            searchFont = CodexTheme.Current.FontAt(Math.Max(13, CodexTheme.Current.Size) * dpi / 96f, false);
            search = new TextBox { BorderStyle = BorderStyle.None, BackColor = CodexTheme.Current.Background,
                ForeColor = CodexTheme.Legible(CodexTheme.Current.Ink, CodexTheme.Current.Background, 4.5),
                Font = searchFont, TabIndex = 0, Text = chats.Query, Tag = "search",
                AccessibleName = "Поиск по названию или проекту", MaxLength = 180 };
            search.Bounds = new Rectangle(Frame.Px(52), Frame.Px(65) - search.PreferredHeight / 2,
                                          Frame.Px(321), search.PreferredHeight);
            Controls.Add(search);
            // The native cue banner uses the system's grey even on a custom dark background.
            var cue = new Label { Text = search.AccessibleName, Font = searchFont,
                BackColor = search.BackColor, ForeColor = CodexTheme.Legible(CodexTheme.Current.Secondary, search.BackColor,
                    CodexTheme.Current.HighContrast ? 7 : 4.5),
                Bounds = new Rectangle(2, 0, search.ClientSize.Width - 2, search.ClientSize.Height),
                AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
                Cursor = Cursors.IBeam, Visible = search.TextLength == 0, AccessibleRole = AccessibleRole.None };
            cue.Click += (s, e) => { if (search != null) search.Focus(); };
            search.Controls.Add(cue);
            search.SelectionStart = search.TextLength;
            search.TextChanged += (s, e) => {
                if (search == null || chats == null || s != search) return;
                cue.Visible = search.TextLength == 0;
                chats.Filter(search.Text);
                UpdateSelection();
            };
            search.Enter += (s, e) => Invalidate();
            search.Leave += (s, e) => Invalidate();
            for (int i = 0; i < chatRows.Length; ++i) {
                int n = i;
                chatRows[i] = Button(Area(8, 89 + 49 * i, 384, 48), "Чат", () => {
                    chats.Toggle(n);
                    UpdateSelection();
                }, (p, h, f) => {
                    var entry = chats.At(n);
                    if (entry != null) p.ChatItem(entry, chats.Checked(entry), h, f);
                });
                chatRows[i].AccessibleRole = AccessibleRole.CheckButton;
                chatRows[i].Tag = "chat" + i;
            }
            previousChat = Button(Area(13, 301, 36, 36), "Предыдущие чаты", () => MoveChats(-1),
                                (p, h, f) => p.PageButton(false, chats.Page > 0, h, f));
            nextChat = Button(Area(117, 301, 36, 36), "Следующие чаты", () => MoveChats(1),
                                (p, h, f) => p.PageButton(true, chats.Page + 1 < chats.Pages, h, f));
            previousChat.Tag = "prevchats";
            nextChat.Tag = "nextchats";
        }
        string back = review ? "Назад" : "Отмена";
        var cancel = Button(Area(listing ? 160 : 14, 299, listing ? 92 : 112, 40), back, LeaveChats,
                            (p, h, f) => p.Action(back, false, h, f));
        cancel.Tag = "back";
        if (review) {
            string ok = route.Opens ? "Открыть и скопировать" : "Скопировать";
            var action = Button(Area(136, 299, 250, 40), ok, SendChats, (p, h, f) => p.Action(ok, true, h, f));
            action.Tag = "submit";
            if (reviewed.Length > 2) {
                previousChat = Button(Area(258, 124, 36, 36), "Предыдущие выбранные чаты", () => MoveChats(-1),
                                      (p, h, f) => p.PageButton(false, pairIndex > 0, h, f));
                nextChat = Button(Area(350, 124, 36, 36), "Следующие выбранные чаты", () => MoveChats(1),
                                  (p, h, f) => p.PageButton(true, pairIndex + 2 < reviewed.Length, h, f));
                previousChat.Tag = "prevreview";
                nextChat.Tag = "nextreview";
            }
            proceed = action;
            UpdateReview();
        } else if (listing) {
            proceed = Button(Area(260, 299, 126, 40), "Далее", Review,
                (p, h, f) => p.Action(proceed.AccessibleName, chats.Count != 0, h, f));
            proceed.Tag = "review";
            UpdateSelection();
        } else if (loadError != null || chats != null) {
            Button(Area(184, 299, 202, 40), "Обновить список", RetryChats,
                   (p, h, f) => p.Action("Обновить список", true, h, f));
        }
    }

    void UpdateReview() {
        string titles = reviewed[pairIndex].Title;
        if (pairIndex + 1 < reviewed.Length) titles += ". " + reviewed[pairIndex + 1].Title;
        if (reviewed.Length > 2) {
            previousChat.Enabled = pairIndex > 0;
            nextChat.Enabled = pairIndex + 2 < reviewed.Length;
        }
        proceed.AccessibleDescription = AccessibleDescription = NumberOfChats(reviewed.Length) + ". " + route.Name +
            ". " + titles + ". " + CopyNote +
            (route.FirstUse ? " Файл входа переместится в отдельную папку в DesktopLogins." : "");
        Invalidate(true);
    }

    void UpdateSelection() {
        for (int i = 0; i < chatRows.Length; ++i) {
            var entry = chats.At(i);
            var button = chatRows[i];
            button.Visible = entry != null;
            if (entry == null) continue;
            button.AccessibleName = entry.Title + ", " + entry.Detail;
            button.AccessibleDescription = chats.Checked(entry) ? "Выбран" : "Не выбран";
            button.MarkChecked(chats.Checked(entry));
            button.Invalidate();
        }
        previousChat.Visible = nextChat.Visible = chats.Pages > 1;
        previousChat.Enabled = chats.Page > 0;
        nextChat.Enabled = chats.Page + 1 < chats.Pages;
        proceed.Enabled = chats.Count > 0;
        proceed.AccessibleName = chats.Count == 0 ? "Далее" : "Далее (" + chats.Count + ")";
        AccessibleDescription = route.Name + ". Выбрано " + NumberOfChats(chats.Count);
        Invalidate(true);
    }

    void MoveChats(int direction) {
        if (review) {
            int next = pairIndex + 2 * direction;
            if (next >= 0 && next < reviewed.Length) { pairIndex = next; UpdateReview(); }
            return;
        }
        if (chats == null || chats.Total == 0) return;
        chats.Move(direction);
        UpdateSelection();
    }
    void PaintChats(CornerPaint p) {
        if (review) {
            string first = reviewed[pairIndex].Title;
            string second = reviewed.Length > pairIndex + 1 ? reviewed[pairIndex + 1].Title : "";
            string page = reviewed.Length <= 2 ? "" : (pairIndex / 2 + 1) + "/" + ((reviewed.Length + 1) / 2);
            p.ReviewCopy(recipient, NumberOfChats(reviewed.Length), CopyNote, route.FirstUse, first, second, page);
            return;
        }
        string status = loadError ?? (chats == null ? "Загружаем список чатов…" :
            chats.Total == 0 ? "У текущего аккаунта пока нет доступных локальных чатов Codex." :
            chats.Pages == 0 ? "Ничего не найдено. Измените запрос." : "");
        string counter = chats == null || chats.Total == 0 ? null : chats.Pages < 2 ? "" :
            (chats.Page + 1) + "/" + chats.Pages;
        p.ChatList(recipient, status, counter, search != null && search.Focused);
    }
    bool ChatKey(Keys key) {
        if (key == Keys.Escape) { LeaveChats(); return true; }
        if (key == Keys.PageUp || key == Keys.PageDown) { MoveChats(key == Keys.PageDown ? 1 : -1); return true; }
        if (key == Keys.Up || key == Keys.Down) {
            SelectNextControl(ActiveControl, key == Keys.Down, true, false, true);
            return true;
        }
        if (key == (Keys.Control | Keys.F) && search != null) { search.Focus(); search.SelectAll(); return true; }
        if (key == Keys.Enter) {
            if (ActiveControl is CornerButton) ((CornerButton)ActiveControl).PerformClick();
            else if (search != null && chats.At(0) != null) ActiveControl = chatRows[0];
            return true;
        }
        return false;
    }
}
