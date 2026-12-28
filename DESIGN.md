# Codex Menu for Windows

## Account menu

The corner button follows the active Codex window. Keep its handle and position stable while the panel opens, closes or changes size. A second press closes the panel. Use a single icon in narrow windows and the text «Аккаунты» where there is room.

Show the current profile with a check mark, its name and a text label. Use an arrow for a running window and a window outline for a profile that must start. A new launch needs an explicit confirmation in the same panel. Keep restart actions in the overflow menu. The separate picker serves the tray and the standalone launch command.

## Chat selection

The foreground profile sends the copies. Confirm the recipient with an avatar and name before copying. Start with no chats checked. Preserve selection through filtering, paging, theme changes and Back. Show the selected count even when the current search has no matches. Let people review every selected title and any first-use sign-in move. A second click on a row must never submit a transfer.

## Native layout

- Use the profile's font and colours from `CodexTheme`. Derive contrast from the actual surface. Pair colour with text and shape for selection and warnings.
- At 96 DPI, the account panel is 324 pixels wide and the chat panel is 400 pixels wide. Scale the geometry on the monitor hosting the app. Keep four rows per page and a consistent footer.
- Use one accent action per confirmation. Leave focus on a safe control when a confirmation opens. Keep keyboard navigation and accessible names in sync with what is displayed.
- Truncate long names visually and retain their full display labels for assistive technology. Use initials if the photo is unavailable.

## Reproducing the examples

Run `source\test.cmd --preview` on Windows. The WinForms tests render off-screen controls with fictional profiles and chats in `source\obj`. Only these fixtures are used for the README.

| Preview | Published file |
| --- | --- |
| `windows.png` | `docs/corner.png` |
| `windows-light.png` | `docs/corner-light.png` |
| `windows-confirm.png` | `docs/picker.png` |
| `chats.png` | `docs/chats.png` |
| `chats-review.png` | `docs/review.png` |
| `accounts.png` | `docs/accounts.png` |
