[Русский](README.md) | **English**

# Codex Menu 1.1

Use multiple Codex accounts at the same time in separate ChatGPT windows on Windows. The **Аккаунты** (Accounts) button appears at the bottom right of the active window. The menu shows available ChatGPT names and photos, marks the current account and follows each profile’s theme.

**[Download Codex Menu 1.1 for Windows](https://github.com/brick-i/CodexMenu/releases/download/v1.1.0/CodexMenu-1.1.zip)** · [SHA-256](https://github.com/brick-i/CodexMenu/releases/download/v1.1.0/CodexMenu-1.1.zip.sha256) · [All releases](https://github.com/brick-i/CodexMenu/releases)

![Accounts in dark mode](docs/corner.png) ![Accounts in light mode](docs/corner-light.png)

## Open a second account

You need Windows, ChatGPT with Codex from the Microsoft Store (the `OpenAI.Codex` package), Windows PowerShell and .NET Framework 4.8. No administrator privileges are required. Saved sign-ins require file-based Codex credential storage. The interface is in Russian.

1. Quit any earlier version of Codex Menu from the system tray. Extract the entire ZIP into a new folder and run **`CodexMenu.exe`**. Open the main ChatGPT window.
2. Click **Аккаунты** (Accounts), then **Новое окно** (New window). The **Выберите аккаунт** (Choose an account) dialog opens.
3. Choose a saved account and click **Открыть** (Open). Clicking a name directly in the menu preselects it in the dialog.
4. To add a new sign-in, choose **Войти в другой аккаунт** (Sign in with another account), then **Перейти ко входу** (Continue to sign-in). Finish signing in through ChatGPT. Check which account your browser is using.

![Choosing a saved account with fictional sample data](docs/picker.png)

The first window stays open. For an account that is already running, choose **Перейти** (Go to account). Repeat these steps for more accounts. Codex Menu imposes no fixed limit on concurrent profiles. The practical limit depends on your computer. Each page shows up to four entries. Use the arrows, the mouse wheel in the menu, or <kbd>Page Up</kbd> and <kbd>Page Down</kbd>.

Parallel launch depends on Microsoft Store app behavior. Codex Menu starts the installed client in its package context. Each extra profile has its own `CODEX_HOME`, local database and application data directory. All processes run under the same Windows user and can access the same project files. Use separate working copies for concurrent edits to the same project.

## Controls

- Click **Аккаунты** again, click the close icon, or press <kbd>Esc</kbd> to dismiss the list. <kbd>F5</kbd> refreshes profile data. <kbd>Ctrl</kbd> + <kbd>N</kbd> opens the account picker from the list.
- Narrow windows show a compact two-person icon. The button hides when you switch to another application. If you cannot see it, maximize ChatGPT and check that Codex Menu is running.
- Use the three-dot menu or right-click the button to open settings, move the button to the left, or quit Codex Menu. Quitting the utility leaves ChatGPT running. The utility does not enable automatic startup.
- Choose **Новое окно** from the tray even when the main window is closed. You can also create a shortcut to `CodexMenu.exe --new-window`.

## Upgrading from 1.0 and using saved sign-ins

The first time you open a saved slot in a separate window, the dialog explains the file move. After confirmation, Codex Menu moves only the selected inactive sign-in from `DesktopLogins\slot-N.json` to `DesktopLogins\profiles\slot-N\home\auth.json`. The main `auth.json` stays in place. Version 1.1 reads the current file in the profile on future launches. An expired session may require you to sign in again.

The three-dot menu includes **Смена входа с перезапуском…** (Switch with restart). Its four slots share the main profile’s local history. Use <kbd>1</kbd> to <kbd>4</kbd> to select a slot. **Добавить аккаунт** (Add account) fills an empty slot. Profiles added through **Войти в другой аккаунт** are managed separately.

**Save your work before using Switch with restart.** Fully exit extra profiles, including any running in the system tray. Switching is blocked while they are running. After confirmation, Codex Menu asks the client to close. If processes remain after eight seconds, the utility asks for separate permission to force them to quit. Declining cancels the switch.

Avoid running older versions alongside 1.1. If you have installed a project action, update it using `Setup.exe`. Earlier builds cannot locate relocated sign-ins or protect concurrent windows.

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

The build produces `CodexMenu.exe`, `Setup.exe` and `Menu.exe`. The first two share one binary and choose their mode by file name. Tests use fictional profiles and a local image server. The `--preview` flag adds UI checks and saves test window screenshots in `source\obj`.

Codex Menu is an unofficial utility with no affiliation with OpenAI.
