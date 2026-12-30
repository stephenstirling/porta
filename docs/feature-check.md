# Feature check

This checks Porta against ten Start menu features, as of main after pull request #83 (folders and groups). It's a
report only: nothing was changed to write it.

Sizes are rough: **small** is about one sitting, **medium** a few, and **large** needs design work before building.

| # | Feature | State | Size |
|---|---------|-------|------|
| 1 | Import the Windows Start menu's pins on first start | Missing | Medium |
| 2 | App right-click: Run as administrator, Open file location, Uninstall, Pin to taskbar, App settings | Partly | Medium |
| 3 | Pin files, folders and websites; "Pin to Porta" in Explorer; drag from All apps or search into Pinned | Missing | Large |
| 4 | Profile photo menu: Lock, Sign out, Switch user, Account settings | Missing | Small |
| 5 | All apps: clickable letter headings, Recently added, Most used | Partly | Small to medium |
| 6 | Search filters; Ctrl+Shift+Enter (administrator); Ctrl+Enter (open location) | Partly | Small to medium |
| 7 | Several monitors; taskbar at the top or side | Partly | Medium |
| 8 | Win key combinations still working | Exists, one gap | Small |
| 9 | High contrast, Windows text size, screen reader labels | Partly | Medium |
| 10 | Following dark and light mode automatically | Partly | Small |

## Details

**1. Import Windows' pins: missing.**
- Porta starts with its own starter set of common apps.
- Windows 11 keeps its Start pins in an undocumented file. Its documented `Export-StartLayout` command writes them out as a list, which Porta could read on first start and match against its app list.

**2. App right-click: partly.**
- **Exists:** Pin to / Unpin from Start, Run as administrator, Hide from / Show in All apps. Pins also have the new folder items.
- **Missing:** Open, Open file location, Pin to taskbar, App settings (Store apps), and Uninstall. Uninstall would open Windows' own page.

**3. Pinning files, folders and websites: missing.**
- Pins can only be installed apps. Explorer's right-click has "Search with Porta" but no "Pin to Porta".
- You can't drag from All apps or search into Pinned.
- Needs a new kind of pin, with its own icon, open action and saving, so it's the biggest item.

**4. Profile photo menu: missing.**
- The photo doesn't respond to clicks.
- Lock already exists (power menu and an optional button), so Sign out, Switch user and Account settings are the new parts.

**5. All apps: partly.**
- **Exists:** letter headings that open a letter grid to jump from.
- **Missing:** "Recently added" and "Most used". Porta records which apps are used, but only to rank search results.

**6. Search shortcuts and filters: partly.**
- **Exists:** Ctrl+Shift+Enter runs a `>` command as administrator.
- **Missing:** the same for apps, Ctrl+Enter (open location), and filters (apps, files, settings, web).

**7. Monitors and taskbar position: partly.**
- **Exists:** Porta opens on the screen the pointer is on, with icons made for that screen's scale.
- **Missing:** a taskbar at the top or side. Porta always opens centered at the bottom of the screen's free area. It stays clear of the taskbar, but isn't next to the Start button.

**8. Win key combinations: exist, one gap.**
- A Win press with any other key in between is left to Windows, and only a lone tap opens Porta.
- **Gap:** after Win+L, Windows locks before Porta sees the Win key come back up. The first lone tap after unlocking may then be ignored.

**9. Accessibility: partly.**
- **High contrast:** the glass turns solid.
- **Text size:** Windows' text size enlarges the text, but the fixed-size grid and rows aren't checked at large sizes.
- **Screen readers:** buttons, folders and groups have names. Some icon-only parts and search rows may not.

**10. Dark and light mode: partly.**
- The tray icon and the glass react when Windows changes mode.
- Porta doesn't itself tell the menu to switch when Windows' app mode changes, so some parts might only change after a restart.

## Suggested order

1. **Win key gap (8):** small, and the Win key is Porta's core.
2. **Profile photo menu (4):** small.
3. **App right-click (2):** medium.
4. **Search shortcuts (6):** the shortcuts are small. Filters can come later.
5. **Recently added and Most used (5):** small to medium.
6. **Dark and light (10):** small.
7. **Import Windows' pins (1):** medium. Only matters for new users.
8. **Taskbar at the top or side (7):** medium.
9. **Accessibility pass (9):** medium.
10. **Pinning files, folders and websites (3):** large. Design it first.
