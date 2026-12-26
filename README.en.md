[Русский](README.md) | **English**

# Codex Menu

The **Аккаунты** (Accounts) button appears in the lower-right corner of the active ChatGPT window on Windows. Click it to choose from up to four local Codex sign-ins or add another one. The list opens above the button and follows your Codex theme.

**[Download Codex Menu 1.0 for Windows](https://github.com/brick-i/CodexMenu/releases/download/v1.0.0/CodexMenu-1.0.zip)** · [SHA-256](https://github.com/brick-i/CodexMenu/releases/download/v1.0.0/CodexMenu-1.0.zip.sha256) · [All releases](https://github.com/brick-i/CodexMenu/releases)

![Dark theme with a peach accent and three sample accounts](docs/corner.png) ![Light theme with a purple accent and the same accounts](docs/corner-light.png)

## Getting started

You need Windows, ChatGPT with Codex from the Microsoft Store (the OpenAI.Codex package), .NET Framework 4.8, and file-based credential storage in Codex. You can run Codex Menu without administrator privileges. The interface is in Russian. This guide includes the button labels and their translations.

**Save your work before switching.** Codex Menu asks Codex and ChatGPT to close. If either app is still running after eight seconds, Codex Menu asks for permission to force it to quit. Declining cancels the switch.

1. Quit any earlier version of Codex Menu or CodexCards from the system tray. Extract the new ZIP to a separate folder and run **`CodexMenu.exe`**. Your existing cards carry over.
2. Open the main ChatGPT window and sign in to Codex if needed. Click **Аккаунты** (Accounts) at the bottom right. A check mark identifies the current account.
3. Select **Добавить аккаунт** (Add account), then **Добавить** (Add). Sign in to the new account when Codex restarts. One empty slot appears until all four slots are in use.
4. To switch, select a name and click **Сменить** (Switch). Verify the active account in Codex after it restarts. **Отмена** (Cancel) returns to the list.

## How the button works

Codex Menu runs in the background and draws a button over the active window. It uses the Windows package identity and window bounds. It leaves ChatGPT files unchanged. The button hides when you switch to another application. Narrow windows show a compact two-person icon. Windows notifies the button when you return to ChatGPT. Closing the list leaves the button in place.

- Right-click the button or the system tray icon to move it to the left, open settings, or quit Codex Menu.
- With the list open, press <kbd>1</kbd> through <kbd>4</kbd> to select a slot, <kbd>F5</kbd> to refresh profiles, or <kbd>Esc</kbd> to cancel a selection or close the list.
- If the button is missing, maximize the main ChatGPT window. Run `CodexMenu.exe` again after signing back into Windows. The utility does not enable automatic startup.
- To use just the cards or the project action, run `Setup.exe`. It works independently of the background button.

## Appearance

Choose a theme in the Codex appearance settings. The button and list follow light, dark, or system mode, background, text and accent colors, UI font, and high contrast. Changes apply automatically once Codex saves your preferences. If the card editor is open, reopen it to refresh its style.

Codex Menu reads appearance preferences from the `[desktop]` section of `%CODEX_HOME%\config.toml` and leaves the file unchanged. If preferences are missing, the button uses the Windows color mode and default palette. Segoe UI is the fallback for unavailable fonts.

## ChatGPT names and avatars

![Settings for four sample account cards](docs/accounts.png)

Codex Menu fills in each card's name and photo when those fields are available in the local ChatGPT sign-in data. Press <kbd>F5</kbd> to reload the data and refresh photos. If you changed your profile on the website, you may need to sign in to Codex again to see the changes.

- **Edit a card.** Click the pencil to set a custom label. To choose a name and photo manually, clear **Имя и фото из ChatGPT** (Use name and photo from ChatGPT).
- **Fill in missing details.** Click **Из браузера…** (From browser) and confirm the import. Keep your ChatGPT profile tab active. Codex Menu tries to read the visible name and capture only the avatar area. Check which account is open in the browser before clicking **Сохранить** (Save).

## Launch from a project

1. In `Setup.exe`, click **Настроить** (Configure) and select the project's root folder.
2. Click **Добавить действие** (Add action). If the action already exists, choose **Обновить меню** (Update menu).
3. Close the setup window and reopen the project in Codex. Select **Сменить аккаунт** (Switch account) from the actions menu.

Once installed, you can also launch the menu from PowerShell.

```powershell
& "$env:LOCALAPPDATA\CodexMenu\Menu.exe"
```

Enter the card number and press <kbd>Enter</kbd>. Enter the same number again to confirm. A blank line cancels the switch.

Setup updates `.codex\environments\environment.toml` in the project folder. If the file already exists, Setup saves a copy in `%LOCALAPPDATA%\CodexMenu\Backups`. Review the changes before committing them to Git. To remove the command, select the project in Setup and click **Убрать действие** (Remove action).

## Local data and recovery

**Keep `auth.json` and the `DesktopLogins` folder private.** They contain sign-in credentials. Codex Menu moves these files without adding encryption. Never attach them to a bug report.

| Data | Location |
| --- | --- |
| Active sign-in | `%CODEX_HOME%\auth.json` |
| Saved sign-ins and switch journal | `%CODEX_HOME%\DesktopLogins` |
| Labels, custom photos, and cached avatars | `%LOCALAPPDATA%\CodexLocalCards` |
| Button position preference | `%LOCALAPPDATA%\CodexMenu\corner-side.txt` |

If `CODEX_HOME` is unset, it defaults to `%USERPROFILE%\.codex`. All slots share local history and project folders. Switching Codex accounts does not transfer cloud conversations or change a separate ChatGPT sign-in.

Codex Menu downloads photos over HTTPS without cookies or an authorization header. See [AvatarCache.cs](source/AvatarCache.cs) for the list of allowed hosts.

If a switch is interrupted, open `Setup.exe` and click **Восстановить** (Recover). Codex Menu checks the journal and file locations. If it cannot determine the state of your sign-ins, keep a secure local backup of the files and leave the journal intact. See the [detailed guide in Russian](README.txt) for more information.

## Build and test

Open PowerShell in the repository root and run both commands.

```powershell
.\source\build.cmd
.\source\test.cmd --preview
```

The build produces `CodexMenu.exe`, `Setup.exe`, and `Menu.exe` in the repository root. The first two share one binary and choose their mode by file name. Keep the original file names. Tests use fictional profiles and a simulated image server. The `--preview` option also runs interface checks and saves screenshots of the test windows in `source\obj`.

Codex Menu is an unofficial utility with no affiliation with OpenAI.
