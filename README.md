# Porta

A modern Start menu for Windows 11. WinUI 3, .NET 10.
© 2026 Stephen Stirling

Porta is free. If it saves you time, you can support it at [buymeacoffee.com/stephenstirling](https://buymeacoffee.com/stephenstirling) ☕

## Download

Get the latest **Porta-&lt;version&gt;-win-x64.zip** from the [Releases page](https://github.com/stephenstirling/porta/releases/latest). Windows 11, 64-bit. Nothing else needs installing.

1. Download the zip and unzip it (right-click > Extract All).
2. Open the folder and run **Porta.exe**.
3. If Windows shows "Windows protected your PC", click **More info**, then **Run anyway**.

**About that warning.** Porta is free and signed with a certificate I made myself, not a paid one, so Microsoft SmartScreen
doesn't know it yet and **will still warn** you, even though the file is signed. The signature proves the download wasn't
changed after I built it; it does not make Windows trust it. **Don't install my certificate or mark it as trusted**; you
don't need to, and nothing in Porta asks you to.

**Check your download** (optional):

- **Checksum.** In PowerShell, in the folder you downloaded to, run
  `Get-FileHash .\Porta-<version>-win-x64.zip -Algorithm SHA256` and compare it with the matching line in
  **SHA256SUMS.txt** from the same release page.
- **Built by this repository.** With the [GitHub CLI](https://cli.github.com/), run
  `gh attestation verify .\Porta-<version>-win-x64.zip -R stephenstirling/porta`.
- **Signature.** Right-click `Porta.exe` > Properties > Digital Signatures > Details > View Certificate > Details > Thumbprint.
  The certificate is named **Porta** (Stephen Stirling) and its thumbprint is:

  `D341E7E329C364E1F5C20FD39D1A6536FE31DD10`

  Windows will say the certificate isn't trusted. That's expected. The public certificate (**Porta-signing.cer**) is on
  each release, only so you can compare it.

**Uninstall.** Porta has no installer. To remove it: end **Porta.exe** in Task Manager (or right-click the tray icon > **Exit Porta**); the normal Start menu comes straight
back. If you used **Start as early as possible**, switch it off first (or run `Porta.exe --uninstall-cleanup`); otherwise Windows removes its
scheduled task by itself within 30 days. Then delete the folder (and `%LocalAppData%\Porta` if you also want your settings gone).

## For Integra

[Integra](https://github.com/stephenstirling/integra) (my suite manager) can install, open, update and remove Porta from
GitHub Releases. Porta supports that with three things:

**`integra-app.json`** describes the app: its id and repo, which release file to download (`assetPattern`), the checksum
file, the thumbprint of the certificate that signs it, the exe, the minimum Windows version (11), where it installs
(`%LocalAppData%\Programs\Porta`), where its data lives (`%LocalAppData%\Porta`), how to stop it, and how to uninstall
(stop it, remove the install folder, keep the data). The copy in the repository has no version, so it never goes stale. Every
release attaches its own copy with `version`, `tag` and `asset` added, and its checksum is in `SHA256SUMS.txt`.
Integra keeps each version in its own folder (`%LocalAppData%\Integra\Apps\porta\<version>`) and closes Porta with
`--quit` before an update, without starting it again. So the sign-in entry never points at the wrong copy for long: when
Porta starts at sign-in from an Integra folder and Integra's `installed.json` names another Porta.exe as the current one
(after an update or a rollback), it starts that one and exits, and the current one re-points the entry.
The release workflow stops, and publishes nothing, unless that file matches the build: same repo, one zip matching
`assetPattern`, `signerThumbprint` equal to the certificate that signed the release, `Porta.exe` inside the zip, and
the exe's file-properties version equal to the tag.

**Command-line switches** (everything else starts Porta as usual):

| Command | What it does | Exit code |
|---|---|---|
| `Porta.exe --version` | Prints `Porta 0.1.0`, the version in the exe's file properties | 0 |
| `Porta.exe --status` | Prints the version and `Status: running` or `Status: not running` | 0 running, 1 not running |
| `Porta.exe --quit` | Closes a running Porta (the same as the tray's **Exit Porta**) and waits up to 10 seconds for it to go | 0 closed, or it wasn't running; 1 still running |

The text goes to the caller's output pipe, or to the terminal that started Porta. Porta is a windowed program, so a terminal
may print the prompt first; add `| more` to make it wait. `--quit` and `--status` need a Porta of this version or newer
already running: the first release (0.1.0) can't be closed this way, so close that one from the tray.

**Safe to update in place.** The install folder holds only program files. Settings, caches, the account picture and your
own `battlenet-games.json` live in `%LocalAppData%\Porta`, which an update or uninstall leaves alone. The Win-key hook is
removed when Porta exits (tray **Exit Porta**, `--quit`, or the process ending), so the normal Start menu always comes back.

## Opening Porta

- **Win key.** Tap it to open Porta, tap again to close it.
- **Start button.** A left click on the Start button on the taskbar (the main one, or one on another monitor's taskbar) opens
  Porta instead of the Windows Start menu; click again to close it. Switch it off with **Open Porta from the Start button**
  in Porta's settings (the sliders button at the bottom of the menu). When it is off, Porta doesn't watch the mouse at
  all and Windows opens its own Start menu on a click. It needs no admin rights.
- **Tray icon.** Click it to open or close Porta.

**Porta's settings** open in a window of their own from the sliders button at the bottom of the menu: six sections and a
search box (Ctrl+F; Esc clears it, and closes the window when it's empty). Each change is saved and applied at once. The
window's size and position are kept in `settings.json` (`SettingsWindow`).

**Starting with Windows** (`StartAtSignIn`, "Start Porta when I sign in" switch in Porta's settings, saved and included
in settings backups). A new copy asks once in the menu ("Start Porta when you sign in? Yes / No"); settings from an older
Porta are switched on, with a one-time notice. When on, Porta adds a value named `Porta` to
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (your account only, no admin rights) that starts it with
`--startup`: no window, just the Win key and the tray icon, and a second copy started that way simply exits. Windows starts
these entries a few seconds after the desktop appears. Every time Porta starts it points the entry at the Porta.exe that is
running, so an update that moves Porta to a new folder is picked up; a development build (`bin\Debug` or `bin\Release`)
never takes over an entry that points at an installed Porta that still exists. Turning the switch off removes the entry.
If you turn Porta off in **Settings > Apps > Startup**, Porta respects that: Porta's settings say "Windows has Porta's startup
turned off" with a button to that Settings page, and Porta never turns it back on itself.

**Start as early as possible** (`StartEarly`, off by default). Windows starts the `Run` entries one after another, so with many
startup apps Porta can wait a minute or more. This switch adds a Task Scheduler task (`Porta sign-in start <your user id>`)
that starts Porta the moment you sign in: your account only, no administrator rights, no delay, normal priority. The `Run`
entry stays as a backup, and the second start simply exits. The task follows "Start Porta when I sign in" and Windows' own
Startup switch: with either off, Porta closes at once if the task starts it, and removes the task the next time it runs.
Only the installed Porta creates, changes or removes the task. Each start points it at the current version and renews it for
30 days; when Porta is gone, nothing renews it and Windows deletes it. `Porta.exe --uninstall-cleanup` removes the task and
the `Run` entry at once, and the search link and File Explorer entries below; Integra runs it when you uninstall Porta.

Both the Win key and the Start button work through a Windows "hook" that only exists while Porta runs. **If Porta exits or
crashes (even if you end it in Task Manager), Windows removes the hook by itself and the normal Start menu is back.**
Ctrl+Esc isn't taken over: it still opens the Windows Start menu.

**If Porta closes unexpectedly** (a crash), it starts itself again within a few seconds, at most three times in ten minutes, always as the version Integra has installed, and
writes why to `porta.log`. A second, small `Porta.exe` in Task Manager waits for that. It never does this after **Exit Porta**,
`Porta.exe --quit`, or when you end Porta in Task Manager: then Porta stays closed and the normal Windows Start menu is back. To start
Porta again: open Integra and click **Open** on Porta, or run `Porta.exe` from its folder (`%LocalAppData%\Integra\Apps\porta\<version>`).
It also starts again by itself at your next sign-in. (Windows' own Start search doesn't find Porta: it has no Start menu shortcut.)

Not covered: a taskbar drawn by another program (for example DisplayFusion's own taskbar), and taps with a finger or pen,
which Windows may handle before Porta sees them.

## File Explorer integration

When **Search with Porta in File Explorer** is on (in Porta's settings, under Opening), right-click a file or folder and choose
**Search with Porta**. Porta shows that item, with **Open** (or **Run**), **Show in folder** and **Copy path**. The command is registered
for the current Windows account only and does not require administrator rights. Turn the switch off to remove both entries.

Windows 11 may place this standard shell command under **Show more options**. It uses the existing
`stirling-porta://search` activation, so it opens the current Porta instance when one is already running. The item's path
stays on this PC: neither the path nor the name in it goes to an online search.

Both this command and the search link below always open the installed Porta. Integra runs `Porta.exe --register` after installing,
updating or going back a version, which points them at that version without starting Porta; the installed Porta also does so at
each start. An older version Integra keeps, or a test build, leaves them alone (versions before 0.6.2 still take them when started).

## Search integration

Porta registers the per-user `stirling-porta://search?q=...` URI. Other Stirling apps can open this
URI to bring up Porta with a pre-filled query. Porta routes that query through its regular search pipeline, preserving
the user's existing settings for app, game, Windows tool, recent-file, archive, Wikipedia and web results.

### Search inside archives

Porta can search file names and internal paths in Arca's local SQLite catalog. Turn on **Search inside archives** in the
Porta's settings, then index one or more folders with Arca:

```powershell
New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\Arca" | Out-Null
& "C:\Path\To\Arca\Arca.exe" --index-archives "$env:LOCALAPPDATA\Arca\catalog.db" "D:\Archives"
```

Run the Arca command again after archives change. Porta reads the catalog read-only, shows matching entries under
**Inside archives**, and opens the containing archive when a result is selected. Search is local; Porta does not parse
archives, extract files, or send archive names or queries over the network. See [the setup guide](docs/arca-archive-search.md).

## Build and run from source

You need Visual Studio 2026 with the **Windows application development** workload,
or the .NET 10 SDK on its own.

- **Visual Studio:** open `src/Porta/Porta.csproj`, set the platform to **x64**, and press F5.
- **Command line:** `cd src/Porta` then `dotnet run`

Porta starts in the background. Tap the **Win key** (or click the door icon in the system tray) to open it.
The tray menu also has a **Buy me a coffee** link. To quit, right-click the tray icon and choose **Exit Porta**; the normal Windows Start menu comes straight back.

Settings are saved to `%LocalAppData%\Porta\settings.json`. Porta keeps a copy of the last good ones beside it, in
`settings.last-good.json`, and goes back to that if the file is damaged (the damaged one stays as `settings.json.damaged`). If
another program keeps the file in use, Porta says so, and you can try again or start without your settings this time. Then Porta
runs on its standard settings and saves none, so your own settings and pins stay as they are.

The app icon is the Keyhole (`Assets/Porta.ico`, with the source in `Assets/Porta.svg`). The tray uses a single-color version that switches between white and black to match the taskbar.

## What milestone 1 does

- Win key opens Porta instead of the Windows Start menu. Win+E, Win+R and other shortcuts still work.
- Frosted Acrylic menu, centered above the taskbar on whichever screen your pointer is on, in light or dark to match Windows.
- Pinned apps (drag to reorder; right-click to pin, unpin, or run as administrator). A starter set is pinned on first run.
- All apps, grouped A–Z, with real icons for both desktop and Store apps.
- Search that forgives: initials ("vsc"), letters in order ("phts"), words in any order ("code visual"), letters without
  their accents ("pokemon" finds Pokémon) and one typo all match. Apps you open often from Porta rank higher (counted in
  `%LOCALAPPDATA%\Porta\usage.json`, on this PC only). Arrow keys and Enter work.
- **Recent files**: right-click an item (or press Shift+F10) to open it, show it in its folder, copy its path, remove it from the list, or hide
  its folder. "Clear…" empties the list. This only hides items in Porta, here and in search: your files and Windows' own
  recent list stay as they are, and an item comes back when you open it again. What is hidden is kept in
  `%LOCALAPPDATA%\Porta\recent-hidden.json` on this PC only, and isn't part of settings backups.
- **Recent apps** (`ShowRecentApps`, on by default, Settings > Menu > "Show recent apps"): a row of the apps you opened last that aren't
  pinned or hidden from All apps. Right-click one to pin it or to remove it from the row until you open it again. Porta uses its own
  record (`usage.json`), and, only while "track app launches" is on in Windows' privacy settings, also reads when Windows saw each app
  opened from the taskbar, the desktop or File Explorer. It never changes that record or that setting. Removed apps are kept in
  `%LOCALAPPDATA%\Porta\recent-apps-hidden.json`. All of it stays on this PC, and isn't part of settings backups.
- **Ready at once:** the names and icons of your pinned and recent apps are also kept in `%LOCALAPPDATA%\Porta\pins-cache.json`, on this PC
  only, so they show right after a start, before Windows has listed the installed apps.
- Folder shortcuts, Windows Settings, Run, Lock, and a power menu (Sleep, Sign out, Restart, Shut down).
- **Recent pictures** (Settings > Menu > "Recent files as"): pictures and videos show as a grid above the list, up to two rows. Three or more
  from one folder, each opened within five minutes of the one before, share a tile that opens the folder. Windows makes the small
  pictures on this PC; nothing is sent anywhere. "List only" keeps everything in one list, and "Small icons, no previews" reads no
  file for a preview.
- **Update and restart / Update and shut down** (`ShowUpdateOptions`, on by default, "Show update options in the power
  menu" switch in Porta's settings, saved and included in settings backups): while Windows has updates waiting, the
  power button gets a small orange dot and the power menu offers "Update and restart" and "Update and shut down", with
  plain Restart and Shut down still below them to skip the updates. Typing "update", "restart" or "shutdown" in search
  shows them too (below any app that matches). Both ask "Update and restart now?" first, install the updates as part of
  restarting or shutting down, and never force apps closed. Porta checks when the menu or the power menu opens, at most
  once a minute, using what Windows itself reads (Windows Update's own state; no admin rights, nothing goes online).
  With the switch off the menu looks as it did before.
- Only one copy ever runs; starting Porta again just opens the menu.
- Games in search from **Steam, Epic Games, Battle.net, GOG and the Xbox app**, read from each launcher's own files
  on this PC (GOG games from the registry entries GOG's installers write, so games installed without GOG Galaxy count
  too). Typing "red dead" or "rdr2" finds Red Dead Redemption 2 with a Play button that starts it through
  its launcher. Store results with cover pictures for games you don't have appear too, from Steam and GOG when their
  launcher is installed (online; `SearchSteamStore` and `SearchGogStore` in settings turn them off), plus quick links
  to search the Steam, Epic Games, GOG, Battle.net and Microsoft stores. Epic and the Microsoft Store have no public
  search service, so they stay links.
- **Recent files and folders in search** (off until you switch on "Search recent files and folders"): type part of a file
  or folder name and up to 4 matches show below apps and games, with the file's icon, its folder as the subtitle, **Open**
  and **Show in folder**. It covers your recent files and folders, the folders pinned in Explorer's Quick access, and
  Documents, Downloads, Pictures, Videos, Music and Desktop. "Exclude folders…" hides any folder you list, with everything in it.
- **Battle.net games in search:** World of Warcraft, the Diablo games, Overwatch 2, Hearthstone, Heroes of the Storm,
  StarCraft and Warcraft III come from an editable list, `Assets\battlenet-games.json` (to change it, copy it to
  `%LocalAppData%\Porta\battlenet-games.json`, edit that copy and restart Porta; the copy wins and survives updates; no
  rebuild). Installed ones show "Battle.net · Installed" and **Play** (through the Battle.net client); the rest show
  "Battle.net · Not installed" and **View**, which opens the game's page on blizzard.com. Without the client only View rows
  show. Short names work: `wow`, `d4`, `ow2`, `hs`, `sc2`, `wc3`. Turn it off with the "Search Battle.net games" switch.
- **Quick answers:** type a sum, a percentage or a conversion and the answer is the top row; Enter copies it.
  `2+2*3`, `15% of 240`, `72 f in c`, `5 km to mi`, `1 gb in mb`, and (with its own switch) `5 usd in eur`.
  A **Search the web** row is always last and opens your browser on Google (or DuckDuckGo or Bing, your choice).
- **Wikipedia in search:** up to 3 articles with a thumbnail and short description, from the Wikipedia in your
  Windows language (English if that has no match). Open goes to the article in your browser. Turn it off with
  the "Search Wikipedia" switch in Porta's settings.
- Your account picture **breaks out of the top edge** of the side panel; a glass opacity slider (in Porta's settings, under
  Appearance) sets how frosted the menu is.
- **Run commands from search:** type `>` then a command, like `> ping 1.1.1.1` or `> notepad notes.txt`.
  Enter runs it; Ctrl+Shift+Enter runs it as administrator.
- **Open files and folders by path:** type or paste a path, with or without quotes: `C:\...`, `\\server\share`,
  `%APPDATA%\...`, `~\...` or a `shell:` name such as `shell:startup`. Enter opens it (a program or script says **Run**),
  Ctrl+Enter shows it in its folder and Ctrl+Shift+C copies the path. A folder lists what is inside, and Tab completes
  names. If the path doesn't exist, Porta offers the nearest folder that does. Network places are contacted only when you
  press Enter. A path is never sent online; to search the web for one, put `?` in front.
- **Shorthand names:** "rdp" finds Remote Desktop, "cmd" Command Prompt, "regedit" Registry Editor, and so on
  (`SearchService.Synonyms`).
- **Hide apps from All apps** (right-click). Hidden apps still show in search, where right-click shows them again.
- **Back up and restore settings** to a `.portabackup` file from the tray menu: pins, folders, profiles,
  hidden apps and preferences. A restore keeps your previous settings as `settings.before-restore.json`.
- Your **Windows account picture and name** (your Microsoft account picture, as on the lock screen) at the
  top of the side panel. A new picture shows up the next time the menu opens.

## Privacy

Porta has no telemetry. **File and folder paths you type or paste are never sent to an online search**, also not while you
are typing them, and Porta doesn't write them to its log. Text with a path in it, such as an error message, isn't sent either.
The one exception is a path you put `?` in front of: choosing the row that appears then opens a web search for it.

These search features go online, and only while they're switched on:

- **Wikipedia** (`SearchWikipedia`, on by default): what you type in search (3 or more characters) is sent to
  Wikipedia (`<language>.wikipedia.org`) to find articles.
- **Wikipedia pictures** (`WikipediaPictures`, on by default, "Wikipedia pictures" switch under "Search Wikipedia", saved and
  included in settings backups; does nothing while Search Wikipedia is off): the same request also asks Wikipedia for
  each article's small picture, and Porta downloads the ones for the articles on screen from
  `upload.wikimedia.org` (nothing else is ever fetched), with the same `Porta/<version>` User-Agent. They are kept
  in memory and in `%LOCALAPPDATA%\Porta\WikiPictures` (about 20 MB at most). The pictures can include non-free covers
  (album, film and game covers, logos); they are shown only as small thumbnails next to the article link. For an
  article that comes back without a picture, Porta makes one more small request to that article's summary to look for
  its lead picture (at most the 3 rows on screen, never for disambiguation pages). **Battle.net rows can fetch their
  picture from Wikipedia too:** a Battle.net game that has no program icon of its own (it isn't installed) shows the lead
  picture of its Wikipedia article (the English article title is `wikipediaTitle` in `Assets\battlenet-games.json`), asked for
  in one small request to `en.wikipedia.org` for the Battle.net rows on screen (the titles of those games are all that is
  sent), with the same `upload.wikimedia.org`-only rules and the same cache. This happens only while "Search Battle.net games",
  "Wikipedia pictures" and "Search Wikipedia" are all on. These lead pictures are often logos or box art, shown only as small
  thumbnails. Nothing is downloaded from blizzard.com or battle.net, and Porta contains no Blizzard logo. Switching the
  pictures off stops all picture requests, deletes that folder, and the rows go back to letter tiles.
- **Steam store results** (`SearchSteamStore`, on by default, only when Steam is installed): what you type
  (3 or more characters) is sent to the Steam store to find games you don't own.

- **Online currency rates** (`OnlineCurrencyRates`, **off** by default, "Online currency rates" switch in Porta's
  settings, saved and included in settings backups; does nothing while "Quick answers" is off): only when you type a
  currency conversion such as `5 usd in eur`, Porta asks the free Frankfurter service (`api.frankfurter.dev`, European
  Central Bank reference rates, no account or key) for the day's rates, with the `Porta/<version>` User-Agent. The request
  contains no part of what you typed. The rates are kept in memory for 12 hours, forgotten when the switch is turned
  off, and a failed request is not retried for a minute. With the switch off, a currency query just shows a hint row.

- **Colored icons** (`ColoredIcons`, **on** by default; "Colored icons" switch in Porta's settings, saved and included in
  settings backups, turned back on by Reset appearance): Porta's own colored drawings in the right panel. Their colors are
  fitted to the glass so they stay visible on every tint. Off, or in Windows' high contrast mode, the plain icons are used.

- **Accent color** (`AccentColor`; "Accent color" in Porta's settings, included in settings backups): Porta blue (the default) or
  Windows' accent color, for the search outline, selection, switches and links. Porta makes it lighter or darker where it would be
  hard to read. Windows' high contrast mode keeps its own colors.

- **Weather** (`ShowWeather`, **on** by default, also for settings from earlier versions; "Show weather" switch in the
  Porta's settings, saved and included in settings backups): the weather row under
  Windows Update asks the free Open-Meteo service (`api.open-meteo.com`, no account or key) for the weather, at most
  every 30 minutes, with the `Porta/<version>` User-Agent. One request brings everything the row and its card show: the
  weather now, the coming hours and days, wind, humidity, cloud cover, sunrise and sunset.
  **Only rough coordinates or the ZIP code are sent to Open-Meteo, and nothing else.**
  The place comes from Windows' location service; Windows may ask once for permission,
  the first time the menu opens (never at startup). The coordinates are rounded to about 1 km before they leave the PC,
  and the town name is looked up on the PC in a built-in list of towns from [GeoNames](https://www.geonames.org/)
  (CC BY 4.0). When location is off or refused, the ZIP code or city typed under "Show weather" is sent to Open-Meteo's
  geocoding (`geocoding-api.open-meteo.com`) to find the town, and its rounded coordinates are then used the same way;
  with neither, the row says "Set your location" and sends nothing.
  The location is never guessed from your internet connection. Clicking the row opens the card and sends nothing;
  **Full forecast** on the card opens a weather search for the town in your chosen search engine. The forecast is kept only in memory.
  For places in the US and its territories, the weather **now** (temperature, sky and "feels like") is the latest reading of the
  nearest station of the US National Weather Service (`api.weather.gov`, official, free, no account), read together with the
  forecast. It is sent the same rounded coordinates once, and then asked for the stations of that map square and their latest
  readings, which also shows the rough area, with the `Porta/<version>` User-Agent and nothing else. Stations more than 25 miles
  away, readings over 90 minutes old and incomplete ones are skipped; then, and everywhere else, Open-Meteo's estimate is shown. The
  card says which one it is, and from when. The **Weather warnings** switch doesn't turn these readings off; **Show weather** does.
  To turn it off, open Porta's settings (the sliders button at the bottom of the right panel) and switch off
  **Show weather**: Porta then never asks for the location and sends nothing.

- **Weather warnings** (`WeatherWarnings`, **on** by default, also for settings from earlier versions; "Weather warnings (US)"
  switch under "Show weather", saved and included in settings backups): for places in the
  US and its territories, Porta asks the US National Weather Service (`api.weather.gov`, official, free, no account) for active
  warnings, watches and advisories when the menu opens, at most every 30 minutes. Only if a check fails does Porta try again by
  itself: up to three times, after about 10 seconds, 1 minute and 5 minutes, and never without an internet connection. **It is sent the same rounded
  coordinates (about 1 km) and the `Porta/<version>` User-Agent, and nothing else**; like any website, it sees your internet address.
  For a place anywhere else it is never contacted. **Details** on the card opens the National Weather Service's page for the
  place in your browser. If a check fails, the card says so straight away, and the row once checks have kept failing for over an hour while the PC was
  awake and online. Because Porta only looks when the menu opens,
  **don't rely on it for urgent warnings**. With this switch, or **Show weather**, off, Porta doesn't ask for warnings.

Everything else, including your apps, games and files, stays on your PC. `>` commands are never sent anywhere.

**Epic library** (`SearchEpicLibrary`, on by default, "Epic library" switch in Porta's settings):
Porta reads only the Epic Games Launcher's local catalog cache
(`C:\ProgramData\Epic\EpicGamesLauncher\Data\Catalog\catcache.bin`), read-only, to show Epic games in search
labeled "Epic". It never goes online for this, never writes to the file, and never reads Epic login, token or
account files. The cache can include games you don't own; Open hands the game to the Epic launcher.

**Epic cover images** (`EpicCoverImages`, on by default, "Epic cover images" switch next to the Epic library one,
saved and included in settings backups): the Epic cache lists a web link to each game's cover picture. When an Epic
result is on screen, Porta downloads that one picture (a small 368 px wide copy) from Epic's image server (`cdn1.epicgames.com`), which sees
your IP address and a `Porta/<version>` User-Agent, nothing else. Only results being shown are fetched, never the
whole library. Pictures are kept in `%LOCALAPPDATA%\Porta\EpicCovers` (at most 40 MB, deleted after 30 days) and a
failed download is ignored. With the switch off nothing is downloaded and the tile shows the game's icon or a
letter. The small Epic badge is the icon of your installed Epic Games Launcher, read from your PC when Porta runs;
Porta contains no Epic logo, and without the launcher only the text label shows.

**Recent files and folders** (`SearchRecentFiles`, **off** by default, "Search recent files and folders" switch in the
Porta's settings, saved and included in settings backups): when switched on, Porta looks at the shortcuts in your
Windows Recent folder (`%AppData%\Microsoft\Windows\Recent`), the folders you pinned in Explorer's Quick access, and
the standard folders, and matches what you type against **file and folder names only**. It never opens or reads a file's
contents (only the small Recent shortcut files, to find where they point), never writes anything, and nothing is sent anywhere.
The list is kept in memory and rebuilt in the background shortly after the Recent folder changes; turning the switch off
stops watching and forgets it. Entries whose file or folder no longer exists are skipped, and so are network shares
(`\\server\share`) and mapped drives that don't answer within a second, so search never waits on a sleeping NAS. Row icons
are the file type's icon from Windows; for a program, Windows reads the icon stored in the program file, and no other part of any file is read. **Exclude folders…** (under the switch,
saved in `ExcludedFolders` and included in backups) lists folders to hide, together with everything inside them, from this search and from the Recent list.

**Battle.net games** (`SearchBattleNetGames`, on by default, "Search Battle.net games" switch in Porta's
settings, saved and included in settings backups): the games come from the list in `Assets\battlenet-games.json` and which
ones are installed comes from the Battle.net client's own files on this PC (the same local detection as before). Nothing
goes online to show the games themselves. An installed game shows its own program icon; the others show a letter tile, or the
lead picture of the game's Wikipedia article when "Wikipedia pictures" is on (see the Wikipedia pictures entry above;
nothing is ever downloaded from blizzard.com or battle.net). Each row also has a small badge that is the icon of your installed Battle.net client (read from your PC when Porta runs; Porta
contains no Blizzard logo, and without the client only the text shows). Only when you click a **View** row does your
browser open that game's page on blizzard.com; **Play** starts the game with a `battlenet://<code>` link handled by the
Battle.net client. The list only accepts store pages on blizzard.com or battle.net.

**Quick answers** (`ShowQuickAnswers`, on by default, "Quick answers" switch in Porta's settings, saved and
included in settings backups): math (`+ - * / ^`, brackets, percentages) and unit conversions (length, weight,
temperature, volume, speed, data size) are worked out on your PC and never sent anywhere. Only text that is clearly a
calculation gets an answer, so "portal 2", "3d", "1-800" or a date show nothing. KB, MB, GB and TB are decimal
(1 GB = 1000 MB); KiB, MiB and GiB are binary; volumes are US measures.

**Search the web** (`SearchTheWeb`, on by default, "Search the web" switch, and `WebSearchEngine`: Google by default,
or DuckDuckGo or Bing, chosen in the same place; a saved choice is always kept): the last row of search results, for
2 or more characters. Porta sends nothing itself. Only when you click the row (or press Enter with nothing else to
open) does your default browser open the search page of the engine, and **that engine (Google unless you picked
another) then receives the words you typed**, under that company's own privacy policy. Until you click, nothing is sent.

## Roadmap

| Milestone | Contents |
|---|---|
| 1 ✅ | Core menu, Win key, search, pinned, all apps, recent, power |
| 2 | Start button replacement (overlay), Porta Settings window, accent color, start with Windows |
| 3 | Folders in Pinned, Profiles |
| 4 | Smart search: math, unit conversion, Everything file search, Windows settings pages |
| 5 | Open animation, compact mode, MSIX packaging for the Store |
| 1.1 | Pinned tabs (your profiles as tabs, switching by time of day) and a classic single-column style; designs on the canvas |

## Code map

| Path | Job |
|---|---|
| `Program.cs` | Entry point; keeps Porta to a single running copy |
| `App.xaml.cs` | Starts everything: settings, keyboard hook, tray icon, app list |
| `MenuWindow.xaml(.cs)` | The menu itself; `MenuWindow.Settings.cs` applies a changed setting |
| `SettingsWindow.xaml(.cs)` | Porta's settings, drawn from `Models/SettingsList.cs` |
| `Interop/KeyboardHook.cs` | Catches a lone Win key press and stops Windows' Start from opening |
| `Interop/Native.cs` | Win32 calls (input, windows, monitors, power) |
| `Services/AppCatalog.cs` | Reads every installed app from `shell:AppsFolder` |
| `Services/ShellIcons.cs`, `IconLoader.cs` | Real Windows icons, loaded in the background |
| `Services/SearchService.cs` | Search ranking |
| `Services/SettingsStore.cs` | Saving, pinning, profiles |
| `Services/Games/` | Installed games from Steam, Epic, Battle.net and Xbox; Steam store search |
| `Services/AccountPicture.cs` | Windows / Microsoft account picture and name |
| `Services/CommandRunner.cs` | Runs `>` commands typed in search |
| `Models/` | Data types |

## Things to check on a real PC

- **When something online doesn't show** (Epic covers, Wikipedia rows, Steam store results) or a click on the Start
  button doesn't open Porta, look in `%LocalAppData%\Porta\porta.log`. It says which Porta version started and from
  where, whether the Start button was found on each taskbar, and why a lookup or a picture failed. It stays on this PC,
  never holds what you typed, and is capped at 1 MB.
- **Battle.net:** games are found from their uninstall entries and launched with
  `Battle.net.exe --exec="launch <product code>"`. Product codes differ per game; if one doesn't start, note the
  code shown in the uninstall entry and adjust `BattleNetLibrary`.
- **Xbox app games:** found through each drive's `.GamingRoot` file and `XboxGames\<game>\Content\MicrosoftGame.config`.
  Check a Game Pass game shows with the Xbox label.
- **Account name:** for a Microsoft account, the full name needs the `userAccountInformation` capability in the
  MSIX manifest (added when Porta moves to MSIX). Until then Porta shows the Windows sign-in name.

## Known limits in milestone 1

- Clicking the Windows Start **button** still opens the Windows menu; the overlay that replaces it arrives in milestone 2.
- x64 only for now; ARM64 is a one-line change once we package for the Store.

## License

MIT. See [LICENSE](LICENSE).
