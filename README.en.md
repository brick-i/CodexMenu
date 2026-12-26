[Русский](README.md) | **English**

# Codex Menu

Switch between up to four Codex accounts on Windows. Select an account card in the app or enter its number in your project terminal. Once you confirm, Codex Menu switches the local sign-in and restarts Codex.

**[Download Codex Menu 2.1 for Windows](https://github.com/brick-i/CodexMenu/releases/download/v2.1.0/CodexMenu-2.1.zip)** · [SHA-256](https://github.com/brick-i/CodexMenu/releases/download/v2.1.0/CodexMenu-2.1.zip.sha256) · [All releases](https://github.com/brick-i/CodexMenu/releases)

![Codex Menu showing four sample account cards in the Russian interface](docs/accounts.png)

## Getting started

You need Windows, Codex from the Microsoft Store, .NET Framework 4.8, and file-based credential storage in Codex. You can run Codex Menu without administrator privileges. Version 2.1 has a Russian interface, so this guide includes the original button labels.

**Save your work before switching.** Codex Menu asks Codex and ChatGPT to close. If either app is still running after eight seconds, Codex Menu asks for permission to force it to quit. Declining cancels the switch.

1. Extract the entire ZIP and run `Setup.exe`. If the older CodexCards switcher is running, quit it from the system tray first.
2. If you haven't signed in to Codex yet, sign in as usual. On first setup, the first card represents your current account.
3. To add an account, select an empty card and confirm the switch. When Codex restarts, sign in to the other account.
4. To switch back, select a saved card or press a key from <kbd>1</kbd> to <kbd>4</kbd>. Check the active account in Codex after it restarts.

## ChatGPT names and avatars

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

If `CODEX_HOME` is unset, it defaults to `%USERPROFILE%\.codex`. All slots share local history and project folders. Switching Codex accounts does not transfer cloud conversations or change a separate ChatGPT sign-in.

Codex Menu downloads photos over HTTPS without cookies or an authorization header. See [AvatarCache.cs](source/AvatarCache.cs) for the list of allowed hosts.

If a switch is interrupted, open `Setup.exe` and click **Восстановить** (Recover). Codex Menu checks the journal and file locations. If it cannot determine the state of your sign-ins, keep a secure local backup of the files and leave the journal intact. See the [detailed guide in Russian](README.txt) for more information.

## Build and test

Open PowerShell in the repository root and run both commands.

```powershell
.\source\build.cmd
.\source\test.cmd --preview
```

The build produces `Setup.exe` and `Menu.exe` in the repository root. Tests use fictional profiles and a simulated image server. The `--preview` option also runs interface checks and saves screenshots of the test windows in `source\obj`.

Codex Menu is an unofficial utility with no affiliation with OpenAI.
