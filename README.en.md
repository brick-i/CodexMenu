[Русский](README.md) | **English**

# Codex Menu 1.1

Use multiple Codex accounts side by side in separate ChatGPT windows on Windows. Choose an account and confirm a launch directly in **Аккаунты** (Accounts). You can also copy selected chats from the active profile. Each profile keeps its own sign-in, settings and history.

**[Download Codex Menu 1.1 for Windows](https://github.com/brick-i/CodexMenu/releases/download/v1.1/CodexMenu-1.1.zip)** · [SHA-256](https://github.com/brick-i/CodexMenu/releases/download/v1.1/CodexMenu-1.1.zip.sha256) · [All releases](https://github.com/brick-i/CodexMenu/releases)

![Accounts in dark mode](docs/corner.png) ![Accounts in light mode](docs/corner-light.png)

## Open a second account

You need Windows, ChatGPT with Codex from the Microsoft Store (the `OpenAI.Codex` package), Windows PowerShell and .NET Framework 4.8. No administrator privileges are required. Saved sign-ins require file-based Codex credential storage. The interface is in Russian.

1. Quit any earlier version of Codex Menu from the system tray. Extract the entire ZIP into a new folder and run **`CodexMenu.exe`**. Open the main ChatGPT window.
2. Click **Аккаунты** (Accounts) in the lower right. A check marks the current account. Select another name.
3. An open account brings its window to the front. Otherwise, check the name and click **Открыть** (Open). **Отмена** (Cancel) returns to the same row.
4. For a fresh sign-in choose **Добавить аккаунт** (Add account), then **Перейти ко входу** (Continue to sign-in). Finish in ChatGPT and check which account your browser is using.

![Inline launch confirmation with fictional profiles](docs/picker.png)

The first window stays open. The number of simultaneous profiles depends on your computer’s resources. Each page shows up to four accounts. Use the arrows, mouse wheel, <kbd>Page Up</kbd> or <kbd>Page Down</kbd>.

Parallel launch depends on Microsoft Store app behavior. Codex Menu starts the installed client in its package context. Each extra profile has its own `CODEX_HOME`, local database and application data directory. All processes run under the same Windows user and can access the same project files. Use separate working copies for concurrent edits to the same project.

## Copy selected chats

1. In the **source window**, choose **Аккаунты → Копировать чаты** (Accounts → Copy chats), or press <kbd>Ctrl</kbd> + <kbd>T</kbd> in the menu. Choose the destination. If you have only one profile, add another and sign in first.
2. Search by chat title or project folder. Check the conversations you want. Selections stay checked when you search or change pages.
3. Click **Далее** (Next). Check the recipient and chat titles. Use the arrows to review more than two titles. Choose **Скопировать** (Copy) or **Открыть и скопировать** (Open and copy). Use **Назад** (Back) to revise your selection.
4. Look for **Копия · …** (Copy) in the destination profile. Reopen the list if it has not refreshed. A running profile keeps its existing window.

![Selecting individual chats](docs/chats.png) ![Reviewing the recipient and selection](docs/review.png)

For a closed account, you can also click its name and choose **Выбрать чаты** (Choose chats) before launching it. **Открыть** (Open) alone keeps the histories separate.

**Review sensitive text before copying.** The recipient gets the text of your messages and Codex replies, including any personal details in that text. Attachments, images, tool output, settings and project files stay in the source profile. Copies and originals evolve independently. Repeating the operation creates additional copies. Check the destination before retrying an interrupted operation.

This feature covers local, unarchived Codex chats visible to the active account. It excludes cloud conversations on the ChatGPT website. Codex Menu uses the [local Codex app server](https://developers.openai.com/codex/app-server/) to create a fresh thread in the destination profile. It checks the new session file for an empty history, appends the selected text and verifies that the copy can be read. Compatibility depends on the Codex version and local history format.

## Controls

- Click **Аккаунты** again or use the close icon to dismiss the list. <kbd>Esc</kbd> goes back one step or closes the menu. <kbd>F5</kbd> refreshes profiles. <kbd>Ctrl</kbd> + <kbd>N</kbd> offers a fresh sign-in. In the chat list, <kbd>Ctrl</kbd> + <kbd>F</kbd> focuses search and <kbd>Space</kbd> selects a row.
- Narrow windows show a compact two-person icon. The button hides when you switch to another application. If you cannot see it, maximize ChatGPT and check that Codex Menu is running.
- Use the three-dot menu or right-click the button to open settings, move the button to the left, or quit Codex Menu. Quitting the utility leaves ChatGPT running. The utility does not enable automatic startup.
- From the tray you can still use **Новое окно…** (New window) when the main window is closed. The tray and the shortcut `CodexMenu.exe --new-window` retain the standalone picker outside ChatGPT.

## Upgrading from 1.0 and using saved sign-ins

The first time you open a saved slot in a separate window, the menu explains the file move. After confirmation, Codex Menu moves only the selected inactive sign-in from `DesktopLogins\slot-N.json` to `DesktopLogins\profiles\slot-N\home\auth.json`. The main `auth.json` stays in place. Version 1.1 reads the current file in the profile on future launches. An expired session may require you to sign in again.

The three-dot menu includes **Смена входа с перезапуском…** (Switch with restart). Its four slots share the main profile’s local history. Use <kbd>1</kbd> to <kbd>4</kbd> to select a slot. **Добавить аккаунт** (Add account) fills an empty slot. Profiles added through **Войти в другой аккаунт** are managed separately.

**Save your work before using Switch with restart.** Fully exit extra profiles, including any running in the system tray. Switching is blocked while they are running. After confirmation, Codex Menu asks the client to close. If processes remain after eight seconds, the utility asks for separate permission to force them to quit. Declining cancels the switch.

Quit the previous utility from the tray before updating. This 1.1 build has file version `1.1.0.1`. The [previous build](https://github.com/brick-i/CodexMenu/releases/tag/v1.1.0) is still available. Update installed project actions through `Setup.exe`.

## Appearance, names and photos

Colors, fonts and contrast follow the `[desktop]` settings in the active profile’s `config.toml`. Without saved preferences, the utility uses Windows appearance settings and a default palette. Segoe UI is the fallback font.

The menu shows names and photos when available in local ChatGPT sign-in data. These fields are for display only and cannot verify a session. Photos are downloaded over HTTPS from [allowed hosts](source/AvatarCache.cs) without cookies or authorization headers.

Use **Настроить аккаунты…** (Manage accounts) or `Setup.exe` to edit the four original cards. Click the pencil to update a label or photo. Clear **Имя и фото из ChatGPT** (Use name and photo from ChatGPT) for manual entry. For a one-time import via **Из браузера…** (From browser), check the active account and confirm. The utility reads the visible profile name and tries to capture the avatar area.

![Original card settings with fictional accounts](docs/accounts.png)

## If the logo stays on screen

If the main profile has `respect_system_proxy = true` under `[features]`, Codex Menu adds this setting when creating or reopening an extra profile that lacks it. An explicit `false` is preserved. Windows determines the proxy address. The utility leaves system network settings unchanged and ships without any server addresses for routing your traffic.

Check access to ChatGPT, [service status](https://status.openai.com/) and [OpenAI’s troubleshooting guide](https://help.openai.com/en/articles/7996703-troubleshooting-chatgpt-error-messages). Save your work and fully exit only the affected profile, including its tray process. Choose it again from **Аккаунты**. Keep your sign-in files intact. Closing the window may leave a tray process running.

## Launch from a project

1. Open `Setup.exe`, click **Настроить** (Configure) and select the project root.
2. Choose **Добавить действие** (Add action) or **Обновить меню** (Update menu). Setup updates `.codex\environments\environment.toml` and backs up the existing file in `%LOCALAPPDATA%\CodexMenu\Backups`.
3. Close Setup and reopen the project in your main Codex profile. **Сменить аккаунт** (Switch account) uses the restart workflow. To remove the action, select **Убрать действие** (Remove action).

The installed action also runs from PowerShell.

```powershell
& "$env:LOCALAPPDATA\CodexMenu\Menu.exe"
```

Enter the card number twice to confirm. A blank line cancels the switch. Review project file changes before committing to Git.

## Local data and recovery

**Keep sign-in files and profile directories private.** Never publish them, attach them to bug reports, or sync them to shared folders. Codex Menu does not add encryption to credential files.

| Data | Location |
| --- | --- |
| Main Codex sign-in | `%CODEX_HOME%\auth.json` |
| Saved sign-ins and switch journal | `%CODEX_HOME%\DesktopLogins` |
| Separate profiles for saved slots | `%CODEX_HOME%\DesktopLogins\profiles\slot-N` |
| Additional independent profiles | `%USERPROFILE%\.codex-menu\windows\window-N` |
| Original cards and cached photos | `%LOCALAPPDATA%\CodexLocalCards` |
| Button position | `%LOCALAPPDATA%\CodexMenu\corner-side.txt` |

Here `CODEX_HOME` refers to the main profile and defaults to `%USERPROFILE%\.codex`. Each separate profile has `home` and `user-data` directories. Deleting the extracted application leaves profile data in place.

If a switch with restart is interrupted, run `Setup.exe` and click **Восстановить** (Recover). If files conflict, keep a secure local backup and leave the journal intact. See the [detailed Russian guide](README.txt).

## Build and test

Run both commands from the repository root in PowerShell.

```powershell
.\source\build.cmd
.\source\test.cmd --preview
```

The build produces `CodexMenu.exe`, `Setup.exe` and `Menu.exe`. The first two share one executable and select a mode by filename. Tests use fictional profiles. The `--preview` option checks the UI and saves test renders in `source\obj`. For a local copy test with disposable profiles, set `$env:CODEXMENU_TEST_CLI = (Get-Command codex.exe).Source` for the Microsoft Store CLI and run `.\source\test.cmd --history --preview`.

Codex Menu is an unofficial utility with no affiliation with OpenAI.
