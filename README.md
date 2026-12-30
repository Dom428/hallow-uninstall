# Hallow Uninstall

Removes apps completely, leftovers included - and finds what Windows forgot. Part of the Hallow family (Windows 11, .NET Framework 4.8,
nothing to install).

Why it exists: on one of our PCs BlueStacks had vanished from Windows' Apps list, yet its folder (`C:\Program Files\BlueStacks_nxt`) and
its kernel driver service (`BlueStacksDrv_nxt`) stayed behind and loaded at every boot - a suspect in blue screens. Finding and removing
that by hand meant regedit and `sc delete`. Hallow Uninstall makes it a tick box, safely.

## What's new in 1.8

- **A new look**: neutral black or clean white, rounder corners, and the pages as icons in a slim bar on the left (hover for the name
  and the count). Rescan, More and Settings are at its bottom; Uninstalling and Bulk show there only while they run. Nothing else changed.

## What's new in 1.7

- **What was done on a phone is in History**: which phone, each app by name and package, removed or turned off, and when - written down
  while it runs, so a pulled cable or a closed app leaves a record too (that one says "Not sure"). **Put back** where Android allows it:
  - An app that was **turned off** is turned on again, with its data.
  - An app that was **removed** can only come back while the phone still has it, because another profile there (Secure Folder, work) uses
    it too - and it comes back empty. Usually Android deleted it: then there's no button, and the entry says so and where to install it.
  - Put back works on **the same phone only**: its serial number (kept as a fingerprint, never as itself) and model must match. A phone
    that was connected over Wi-Fi can't be told apart later, so its entries have no Put back.
- **Watch an install also notes new settings keys** under `Software` (yours, all users', 32-bit): the names of the top two levels, never
  a value, without what Windows, drivers and shared parts keep there. Shown when you press Finish, and offered with that app's leftovers
  later - with a `.reg` backup, and **never ticked just because they're new**.
- **A deleted service comes back without a restart**: Restore registry backup makes it again from its backup, with the same settings.
  **It isn't started.** Only a plain service whose program is still there and whose backup is unchanged since Hallow wrote it. Drivers,
  anti-cheat, services inside Windows' `svchost`, ones that sign in with a password and backups from before 1.7 return after a restart,
  as before. The confirmation says which is which, and why.
- A registry backup that was changed since Hallow made it isn't put back any more (backups made from 1.7 on).

## What's new in 1.6

- **Phone** (a new tab): clean up an **Android phone over USB**. It lists the apps on the phone with a readable name (well-known apps;
  others show their package name), **when each was last opened**, who installed it, and marks *Bloatware* (a small list of carrier, maker
  and app-installer packages, by exact name - and apps those installers put there), *Long unopened*, *Turned off* and *Built in*. Search,
  filters, sort. Nothing is ticked for you.
  - **Apps you installed can be removed. Built-in apps can only be turned off** (`pm disable-user`), and **Turn on** undoes it.
    Uninstalling a built-in app only rolls it back to its factory version - and a factory-fresh carrier app manager starts installing
    junk again. Only built-in apps on Hallow's list of ones a phone runs fine without are offered; the rest are shown, locked.
  - **Never offered**: your home screen, keyboard, phone, messages and other default apps, device admins, accessibility apps that are
    on, parts the phone needs, and Hallow apps. If the phone doesn't say which those are, the page is look-only. Apps for money, saved
    logins, sign-in codes or work say what to check first.
  - The confirmation lists every app by name; then one at a time, checking on the phone after each, with a **report**. The phone's list
    of apps is compared with the one from before, and **anything new that appeared is shown with who installed it** ("Check again" a few
    minutes later: some installers take their time).
  - "Not opened since <date>" means just that: the phone's own record starts there. Hallow never says "never used".
  - It uses **adb**, Google's own tool, from a copy already on this PC (chosen in Settings, the PATH, or Android Studio's SDK folders).
    Hallow doesn't include or download it - without one, the page explains where to get it. Nothing touches adb until you press "Look
    for a phone", and if another program is using a different version of adb, Hallow doesn't start its own (that would cut it off).
- **Watch an install** (the "..." menu, only when you ask): Hallow notes what's there, you run the installer, press Finish, and what
  appeared is remembered for that app - folders in Program Files, ProgramData and AppData, services, tasks, startup entries, Start menu
  shortcuts. When you uninstall the app, whatever is still there is offered with its leftovers, through the same safety checks, the
  Recycle Bin and `.reg` backups. **"It appeared at the same time" isn't proof**, so anything found only this way is never ticked and
  says so. Only two lists are read; nothing runs in between, and nothing is changed. The notes stay on this PC (Settings > Forget them).
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

## What's new in 1.5

- **Right-click menu leftovers** (Orphans, and each app's leftovers): shell extensions - right-click menu handlers, drag-and-drop
  handlers, Properties pages and copy hooks registered for files, folders, folder backgrounds, drives and the desktop (HKCU, HKLM and
  the 32-bit `WOW6432Node` classes) - **whose DLL is gone**. A dead handler is High; its COM class (`CLSID\{...}`) is offered as well,
  Medium (never ticked for you); a handler whose class isn't registered at all is Low; one whose DLL is missing while its app is still
  installed is Medium ("repairing the app may be better"). After an uninstall, handlers whose DLL is in the app's folder are leftovers.
  Removing one works like every key: a **.reg backup first**, then deleted, restorable from History. The removal step (in the helper
  too) **checks again** that the DLL is still gone - or going to the Recycle Bin in the same removal - and never touches a handler whose
  DLL is in Windows. Only those exact keys are ever allowed (one handler key, or one `CLSID\{guid}` key); every other part of `Classes`
  stays off limits.
- **Browser extensions left behind** (shown only): extensions in Chrome, Edge, Brave and Firefox profiles that an app put there through
  the browsers' "external extension" registry keys and that app's entry or file is gone (or in an orphan folder), and extensions whose
  **native helper program** is gone. After an uninstall: the ones that app installed or whose helper was in its folder. Each says
  which browser and profile, and **Open in Chrome / Edge / Brave / Firefox** opens the browser's own extensions page (at that extension;
  Firefox: Add-ons) to remove it there. **Hallow only reads the profiles - it never edits a browser's files.**
- **Drivers in Windows' driver folder**: drivers with no signature of their own are now judged by the **Windows catalog that vouches
  for them** (the catalog's verified signer; signed by Microsoft for a maker = the maker the file or its driver package names), and
  each says **which device it was for** ("For: Pulse Studio USB Headset (MEDIA, oem57.inf)") - from Plug and Play (devices connected
  now or before), else the INF in `Windows\INF` that copies it. Still shown only; anti-cheat and Windows' own never offered.
- status.json: `orphanShellExtensions`, `browserExtensionsInfo` (counts only).

## What's new in 1.4

- **Startup apps** (a new tab): everything that starts when you sign in - Run values in the registry (yours in HKCU, and all users'
  in HKLM, 64-bit and 32-bit), the Startup folders (yours and all users') and scheduled tasks with an "at log on" trigger. Each row
  shows what it starts (the command, the file), who made it, and whether the file's signature checks out ("signed by X (verified)" /
  "no verified signature" / "its file is missing"). **Switch them on or off - never deleted.** Off works exactly like Task Manager's
  Disable: the entry's value under `Explorer\StartupApproved` (`Run`, `Run32`, `StartupFolder`, in HKCU or HKLM) is set to "off"
  (`03` + the time) or "on" (`02`), so **Task Manager and Settings > Startup show the same**. Tasks are switched with Task Scheduler's
  own Enabled. Move switches, then **Apply changes**: yours change as you; all-users entries and tasks go through the elevated helper
  together - **one admin prompt** for the batch. The helper re-reads every entry itself and refuses anything that isn't a startup
  entry or is protected.
- **Protected startup entries** are listed (under "Protected", closed by default) but **never switchable**: anti-cheat (the same list
  as the rest of the app - FACEIT, Vanguard, EasyAntiCheat ...), security software (Windows Security, antivirus / anti-malware) and
  Windows' own (a `\Microsoft\` task, a file in the Windows folder or signed "Microsoft Windows"). Each says why.
- **Removal report**: History > "Removal report..." (also in the "..." menu) - a plain text of what was removed, what couldn't be (and
  why), **what was offered but kept, and why** (not ticked, with its confidence and reasons), anti-cheat that wasn't offered, restore
  points and problems. To share when you ask for help: your user folder is written `%USERPROFILE%`, and your **user name and the PC's
  name are left out** everywhere. Read it in the window, then Copy or Save as a .txt.
- **Restore files from History**: each entry's "Restore files" puts its files and folders back from the Recycle Bin, to where they
  were. Only the bin items **this app sent there for that entry** - matched by the original path **and** the time it was deleted
  (recorded with every removal from 1.4; for older entries, the entry's own time) - never an older copy of the same folder, and never
  over something that's at that place now (that one stays in the bin). It asks first and lists every item. Program Files / ProgramData
  items go through the helper (one admin prompt). It uses the shell's `IFileOperation` on the bin's own items, as Hallow Files does.
- History also lists what was kept (Show details) and which items were put back. `status.json` gains `startupEntries` and `startupOff`
  (counts); the pipe takes `open startup`.

## What's new in 1.3.1

- **Fixed: a crash on quit.** Closing the window called Quit while WPF was still closing it, and Quit closed the window again ("Cannot ... Close ... while a Window is closing"). Quit now runs right after the close; a test closes the window the way the X does.

## What's new in 1.3

- **Folder sizes for every app**: apps that don't tell Windows their size (no `EstimatedSize`) have their install folder measured in the
  background - one at a time, at Windows' background priority (low CPU and disk), stopped by a rescan, an uninstall or closing the app,
  and **never through a junction or other reparse point** (not even when the folder itself is one). Another installed app living inside
  the folder (a launcher's games) isn't counted twice. Sizes are cached in `%LOCALAPPDATA%\HallowUninstall\sizes.json` and measured
  again when the app's version or install date changes, its folder moves, or after a month. So **Big (500 MB+)** and **Biggest first**
  now cover everything; the size's tooltip says whether Windows or Hallow measured it, and the status bar shows the walk while it runs.
- **Store app details**: the display name and publisher from the package manifest (`ms-resource:` names resolved by Windows - no more
  certificate IDs as publishers), the app's own logo, and the size of the package **plus its own data folder**
  (`%LOCALAPPDATA%\Packages\<family>`, shown as "its data").
- **Bulk: one admin prompt for the uninstallers too**: a batch's machine-wide apps run through the elevated helper together, so Windows
  asks **once** for all of their uninstallers (the leftover removal afterwards asks once more, as before). The review lists which apps
  share that prompt, each on its own row. The helper is given only each app's Uninstall key and the name you reviewed - never a command
  line or a path; it reads each entry from HKLM itself, refuses HKCU entries (anything you can write never runs as admin), refuses an
  entry that changed since the review, and runs each app's own uninstaller exactly as before. Skip, Cancel the rest and Stop waiting
  still work (between apps, never during one); no admin prompt appears while a full-screen game runs. Per-user and Store apps still
  run as you, first. Setting: "Bulk uninstall: one admin prompt for all machine-wide apps" (on).
- **Orphans: drivers in Windows' driver folder - shown only**: kernel drivers in `System32\drivers` whose embedded signature Windows
  verifies, made by someone with no app installed here (for a driver Microsoft signed on a maker's behalf, the maker its file names),
  that no device is using right now. Each says who made it and whether it loads at every start, with a plain explanation. **Never
  offered for removal** (no tick boxes; the removal step refuses Windows' files anyway); anti-cheat drivers are labelled **Anti-cheat**
  with "leave it alone". Unsigned or catalog-signed files aren't listed - Hallow only says what it can show.
- New settings (both on): one admin prompt for bulk uninstalls; measure the folders of apps that don't say their size. `status.json`
  gains `systemDriversInfo` (a count).

## What's new in 1.2.1

- Update prompts show the full version number (e.g. v1.4.1).

## What's new in 1.2

- **Bulk uninstall**: tick several apps on Installed (or Space on the row the arrow keys are on) and press **Uninstall N apps**. A review
  lists them with sizes, which uninstall quietly and which open their own window, which will bring up Windows' admin prompt, and which
  are running right now. Their uninstallers then run one after another - quietly where the app has a quiet uninstall (MSI `/qb`,
  `QuietUninstallString`, Store apps), its own window otherwise - with live progress per app. **Skip** an app or **Cancel the rest** at
  any time; both take effect between apps, never in the middle of one. No uninstaller starts while a full-screen game (or anything
  full-screen) runs: the batch pauses and goes on when the game closes.
- **One leftover review** at the end for every app that uninstalled, grouped by app, with the same rules as one app: only high-confidence
  leftovers ticked, anti-cheat only under Advanced and never ticked, nothing of an app that's still installed. Removing them is one plan,
  so Windows asks for admin **once for the whole batch**.
- **Results, explained**: a summary per app - uninstalled, restart needed, needs admin (the prompt was cancelled), its uninstaller failed
  (with the exit code), in use (close X), cancelled in its own window, or still listed - and a **History entry per app**, holding the
  leftovers removed for it (its registry backup restores on its own).
- **Skip to leftovers** (forced uninstall) for an app whose uninstaller is missing or broken: straight to its leftovers, nothing ticked.
  Apps with no uninstaller at all show **Leftovers** instead of a greyed-out Uninstall.
- **Export the app list** (More > Export the app list (CSV)...): the list as filtered now - names, publishers, versions, sizes, dates,
  kind, silent uninstall yes / no. Never a path.
- A **Silent uninstall** filter, and keyboard: arrows move along the list, Space ticks, Delete uninstalls (the ticked apps, or that row).
- New setting: "Bulk uninstall: use each app's quiet uninstall where it has one" (on). `status.json` gains `bulkQueue` (a count).

## What's new in 1.1

- A cleaner, calmer look matching Hallow Hub: text tabs on top (Installed, Orphans, History) with Rescan, a "..." More menu and
  Settings on the right, a slim status bar, app rows without frames whose Uninstall shows on hover, quiet filter pills, and
  confirmation dialogs in the app's own light / dark look - Remove and Uninstall stay clearly red. Nothing else changed.

## Features

**Installed** - every app Windows knows:
- desktop apps from all three Uninstall lists (HKLM 64-bit, HKLM 32-bit = `WOW6432Node`, HKCU), hidden the way Windows hides them
  (no name, `SystemComponent`, `ParentKeyName`, updates / KB entries), MSI products recognised (`WindowsInstaller` or `MsiExec /X{code}`);
- Store / MSIX apps (read with `Get-AppxPackage`; frameworks and resource packages left out, Windows' own packages listed as "part of
  Windows" and never removable) - with their name, publisher and logo from the package manifest, and their own data folder (1.3);
- icon (the app's `DisplayIcon`), publisher, version, size (`EstimatedSize`, else its folder measured in the background - 1.3), install
  date, **last used** (from UserAssist, Explorer's own launch counter - read only; launches of updaters / uninstallers don't count);
- search (name or publisher, Ctrl+F), sort (name, biggest, newest install, least used, publisher), filters (Big 500 MB+, Recent 30 days,
  Unused 90 days, Desktop / Store apps, Silent uninstall, one publisher); tick boxes for a bulk uninstall; export as CSV.

**Uninstall** - one app, start to finish:
1. runs its own `UninstallString` (its `QuietUninstallString` only when you tick **Silent**), MSI through `msiexec /x {code}` (`/qb
   /norestart` when silent), Store apps through `Remove-AppxPackage` (Windows' PackageManager) for your account;
2. waits for it - including the copies NSIS / Inno uninstallers start from `%TEMP%` and exit early from - with **Stop waiting** if it's
   done but Hallow still waits;
3. checks Windows no longer lists it (if it does: "It's still installed" - you can still look, nothing is ticked);
4. scans for **leftovers** and shows them grouped, with tick boxes, confidence and the reason. Only high-confidence ones are ticked.

**Orphans** - what Windows forgot, each with a confidence and a reason:
- folders in Program Files, Program Files (x86), `%LOCALAPPDATA%\Programs` and ProgramData that no installed app owns ("its folder has no
  installed app", "an empty folder with no installed app"); a vendor folder with an installed app inside is looked into instead
  (`Vendor\OldProduct`);
- **kernel drivers and services** whose file is in such a folder ("its folder has no installed app - and it still loads at every start"),
  or whose file is missing ("its file is missing");
- scheduled tasks and Run / RunOnce entries (HKCU, HKLM, HKLM 32-bit) pointing into an orphan folder or at a missing file;
- nothing is ticked for you here; **Tick all high-confidence** does it in one click;
- **Drivers in Windows' driver folder** (1.3, shown only - never removable): `System32\drivers\*.sys` with a verified signature from a
  maker that has no app here and no device using it, each with who made it; anti-cheat ones labelled as such.

**History and undo** - every removal is listed with what was removed (and what couldn't be): **Restore registry backup** puts back the
keys and startup entries in one click (`reg import` of Hallow's own backups; plain services are made again at once, drivers come back after a restart - 1.7), and
**Restore files** (1.4) puts the files and folders back from the Recycle Bin - only the items this removal sent there. **Removal
report...** (1.4) makes a text to share when you ask for help (what was removed, what was kept and why; no user or PC name). Apps on a phone (1.7) are listed too, with **Put back** where it can work.

**Startup apps** (1.4) - Run values (HKCU, HKLM 64 / 32-bit), the Startup folders (yours, all users') and tasks that start at log on,
with what each starts, its publisher and signature; switch them on or off the way Task Manager does (never deleted). Anti-cheat,
security software and Windows' own entries are shown as protected and can't be switched.

## How leftovers are found

After the uninstaller ran, Hallow compares what's left against the app as it was (its `InstallLocation`, the folders of its
`DisplayIcon` / uninstaller, its name and publisher) and against **everything still installed**:

| What | Where | Confidence |
|---|---|---|
| its install folder / the folder its uninstaller or icon was in | anywhere (not Windows, not a shared root) | High |
| a folder named exactly after the app (`Glimmer Photo` for "Glimmer Photo 4", versions and "(x64)" ignored) | Program Files (x86), `AppData\Local\Programs`, ProgramData, AppData Roaming / Local / LocalLow | High |
| `Publisher\App` folders | same places | High |
| a folder named after it in **Documents** (may hold your saves / projects) | Documents | Medium |
| a folder whose name only starts like the app's | same places | Medium |
| the publisher's folder itself, when it holds nothing else and no other app of that publisher is installed | same places | Medium |
| `Software\App`, `Software\Publisher\App` keys | HKCU, HKLM, HKLM 32-bit | High (exact) / Medium (starts like) |
| Windows' Uninstall entry, when its uninstaller left it | | High |
| services / kernel drivers, scheduled tasks, Run / RunOnce entries, shortcuts (Start menu, Desktop) pointing into its folders | | High |
| the same, only named after it, whose file is missing | | Medium |

A Start menu folder named after the app whose shortcuts all point into it is offered as one item.

**Never offered** (and refused again by the step that removes):
- anything inside Windows (System32, drivers, WinSxS ...), a drive, a profile, or the shared roots themselves (Program Files, ProgramData,
  AppData, `Start Menu\Programs`, Desktop, Documents, Temp);
- `Common Files`, `WindowsApps`, Microsoft folders, and **shared vendor folders** (`Microsoft`, `Intel`, `NVIDIA`, `AMD`, `Google`,
  `Mozilla`, `Steam`, `Epic Games` ...) - those never as a folder; inside them only the app's exact `InstallLocation`;
- another installed app's folder, a folder that contains one, and any folder or key whose name fits another installed app;
- `Software\Microsoft`, `Classes`, `Policies`, `WOW6432Node` itself and other shared keys; only Run / RunOnce values;
- services and drivers whose file is in Windows and exists; tasks under `\Microsoft\`;
- Hallow Uninstall's own data.

**Games and anti-cheat.** Anti-cheat drivers and services (EasyAntiCheat, BattlEye, Riot Vanguard, ACE, Denuvo Anti-Cheat, EA
AntiCheat, FACEIT, PunkBuster, nProtect GameGuard, XIGNCODE3, mhyprot, ESEA, Ricochet, EQU8) are recognised by service name and folder.
While their game is installed - or, for the shared ones, any game launcher (Steam, Epic, EA app, Ubisoft Connect, Battle.net, GOG
Galaxy, Riot Client ...) or a game folder carrying them - they are **not offered at all** (the Orphans page says how many are
protected). When their game seems gone they appear **only under "Advanced: anti-cheat drivers"**, which you have to open, never ticked,
labelled "Anti-cheat".

## Safety

This app deletes things, so:

- **Files and folders go to the Recycle Bin** (the shell's `IFileOperation` with "recycle" and "warn before destroying"). There is no
  permanent-delete step anywhere. If the Recycle Bin refuses, the item stays and History says so.
- **Registry keys and startup values are exported to a .reg backup** (`%LOCALAPPDATA%\HallowUninstall\backups\<removal>\`) before
  they're deleted; the step that deletes refuses if the backup didn't happen.
- **Services and drivers**: their key is backed up, then **all are set to Disabled, then deleted** (Service Control Manager:
  `ChangeServiceConfig` / `DeleteService`, like `sc config start= disabled` then `sc delete`). A driver that's loaded is gone after the
  next restart. The step refuses if the service's ImagePath changed since the scan.
- **Scheduled tasks**: their XML is saved next to the backups, then deleted.
- **A restore point is offered** before each removal (ticked by default, Settings can change that). It needs admin, so it runs in the
  helper; if Windows refuses (System Protection off, or one already made in the last 24 hours) the removal still runs and History says
  no restore point was made.
- **One admin prompt per removal batch, only when you press Remove.** The app runs as you (`asInvoker` manifest). Steps that need
  admin (HKLM, services, drivers, tasks, Program Files / ProgramData) are written to an explicit list in
  `%LOCALAPPDATA%\HallowUninstall\plans`, and `HallowUninstall.exe --helper <list> <sha256>` is started with Windows' admin prompt. The
  helper refuses a list outside that folder or whose hash doesn't match, runs only the admin steps on it, re-checks every one against
  the same safety rules (it may refuse; it never adds anything), writes a result file and exits. HKCU keys and your own folders are then
  removed by the app itself, as you.
- **Bulk uninstalls (1.3): one admin prompt for the machine-wide uninstallers.** `HallowUninstall.exe --helper-batch <list> <sha256>`
  follows the same rules (Hallow's plans folder, hash checked) and its list holds only Uninstall keys, the names you reviewed and quiet
  yes / no. It reads each HKLM Uninstall entry itself (HKCU entries are refused), refuses one that changed since the review, runs that
  app's own uninstaller and nothing else, reports progress in a file next to the list, and reads Skip / Cancel / Stop waiting from
  another - which only ever make it do less.
- **Folder sizes** are measured read-only, never through a junction / reparse point, at background priority.
- Restoring a backup only accepts Hallow's own backups whose keys are ones Hallow is allowed to remove.

## Family

- Pipe `HallowFamily.Uninstall.<user>` (this user only, never the network) and `HallowUninstall.exe --cmd <line>`:
  `ping`, `status`, `open [installed|orphans|startup|phone|history|settings]`, `menu`, `invoke <id>` (installed / orphans / startup / phone / history / rescan /
  settings), `quit` (refused with `error busy removing` while an uninstall or removal runs).
- `status.json` in `%APPDATA%\HallowUninstall`: counts and states only - `installedApps`, `storeApps`, `orphans`, `orphanFolders`,
  `orphanDriversServices`, `orphanTasksStartup`, `antiCheatAdvanced`, `antiCheatProtected`, `historyEntries`, `scanning`, `busy`, `bulkQueue`
  (1.2: apps still to uninstall in a running batch), `systemDriversInfo` (1.3: drivers in `System32\drivers` shown only),
  `startupEntries` / `startupOff` (1.4: startup entries, and how many are switched off), `look`,
  `lastCrash`. Never an app name, path or key.
- `theme.json` light / dark + the Hallow accent (own accent: mint `#8FD3C8`); crash reports in `%APPDATA%\HallowUninstall\crashes` with
  paths and registry keys scrubbed; updates from GitHub releases of `Dom428/hallow-uninstall` (asks first, checks SHA-256).
- Per-monitor DPI v2 manifest; icons from the siblings' `Icons.g.cs` (`tools\gen-icons.ps1`); app icon `tools\make-icon.ps1`.

**What Hallow Hub needs** (not done here): add `"Uninstall"` to `Family.Newer` and `Family.Windowed` (no tray; it starts with its
window), the FamilyPage icon `broom` (or `trash-can`), the description "Removes apps completely, leftovers included", the status
fields `running b, installedApps n, orphans n, orphanDriversServices n, historyEntries n, busy b`, and `Uninstall` in `WithSettings`
(its pipe takes `open settings`).

**What Hallow Setup needs**: a `HallowApp { Name = "Uninstall", Icon = "broom", Desc = "Removes apps completely, leftovers included -
finds drivers, services and folders Windows forgot" }`, `NoTray` true (windowed). Its uninstall should ask `--cmd quit` first and, on
`error busy removing`, tell the user to wait rather than kill it. Exe: `%LOCALAPPDATA%\Programs\Hallow Uninstall\HallowUninstall.exe`.
Its own uninstaller asks whether to keep history and backups (`%LOCALAPPDATA%\HallowUninstall`).

## Honest limits (vs Revo Uninstaller / Bulk Crap Uninstaller)

- **Watching an install is before / after, not tracing.** Revo's "traced" mode logs what an installer writes. Hallow compares two lists
  (1.6, when you ask for it): top-level folders, services, tasks, startup entries, shortcuts and (1.7) the top two levels of
  settings keys under `Software` - not values, deeper keys or files inside folders that were there already. Otherwise it looks afterwards, by names, paths and references. Leftovers named nothing like the app (random GUID keys, COM registrations under `Classes`, file associations,
  shared DLLs) are not found - deliberately: `Classes` is never touched, except (1.5) a dead shell extension's own handler key and COM
  class key, after a .reg backup and only while its DLL is still gone.
- **Bulk uninstall runs each app's own uninstaller.** The machine-wide ones share one admin prompt (1.3), and the leftover removal is one
  more - two in all for a batch, never one per app. Per-user and Store apps run as you. Uninstallers without a quiet mode still need you
  to click through them (their windows open from the elevated helper). Forced uninstall ("Skip to leftovers") never ticks anything, as
  Windows still lists the app.
- **Measured sizes** are what's in the app's folder (and a Store app's data folder) - not its settings elsewhere, and nothing behind a
  junction; an app with no known folder stays "-".
- **Phones (1.6)**: Android over USB only, one phone at a time, the phone's main user only (a copy in Secure Folder or a work profile
  stays). "Last opened" is the phone's own count. A removed app can rarely be put back (1.7: only while another profile on
  the phone still uses it) and never its data: install it again from its store. A phone update can turn a turned-off app on again.
- **Services made again (1.7)** get their settings back, not custom permissions somebody set on the service itself: Windows gives it the
  usual ones, at least until the next restart.
- **No deep file search** of the whole disk; only the usual places (Program Files x2, `AppData\Local\Programs`, ProgramData, AppData
  Roaming / Local / LocalLow, Documents, Start menu, Desktop).
- **Store apps**: removed for your account only (not provisioned for new users); their install dates aren't shown; a name or publisher
  the manifest gives only as a resource Windows can't resolve stays as before (the package name / certificate ID).
- **Drivers in `System32\drivers`** are shown only when their own signature or (1.5) their Windows catalog can be verified offline; unsigned ones
  aren't judged, and a driver kept for a device that's unplugged right now can look unused (1.5 names the device where Windows
  remembers it). Hallow never removes them.
- **Shell extensions** (1.5): only handlers for the common types (files, folders, folder backgrounds, drives, the desktop) are checked,
  not per-file-type ones, icon overlays or the new Windows 11 menu's packaged handlers. A handler whose DLL is on a drive that isn't
  there now isn't judged.
- **Browser extensions** (1.5) are shown only - removing one is up to the browser. Only extensions an app put there through the
  registry, or with a native helper, can be tied to an app; ones installed from a web store by an app's installer look like your own.
  Chromium browsers other than Chrome, Edge and Brave aren't read.
- **"Last used"** is only what UserAssist recorded (apps started from Start / Explorer / shortcuts); apps started by launchers or services
  show "-". "Unused" is an estimate.
- **Orphan folders in ProgramData** are often data or licences of apps installed under a different name: they're Medium and never ticked.
  Matching is conservative: a folder named like an installed app's name or publisher is never called an orphan, so some real orphans
  are missed rather than the other way round.
- **Anti-cheat**: a game installed without an Uninstall entry and without a known launcher can make its anti-cheat look "gone" - that's
  why such drivers are only under Advanced and never ticked.
- **Restore points**: Windows makes at most one per 24 hours by default and needs System Protection on.
- Running drivers can't be unloaded; they're gone after a restart.
- **Startup apps** (1.4): on / off only - Hallow never deletes a startup entry here (remove the app, or use Orphans for entries whose
  file is gone). HKCU has a single Run key (Windows has no separate 32-bit one for you). Other autostart places (services, Winlogon,
  shell extensions, `RunOnce`, Active Setup) aren't listed. A task counts only if it has an "at log on" trigger. Protected entries
  can't be switched off here at all - use the app's own settings if you really mean to.
- **Restore files** (1.4) needs the items still in the Recycle Bin (emptied = gone), and puts nothing back over a file or folder
  that's there now. Older History entries (before 1.4) didn't record when each item was deleted, so they match by the entry's time.



## Build and test

```powershell
.\build.ps1 -Tests        # HallowUninstall.exe + tests\UninstallTests.exe (Windows' own csc, C# 5)
tests\UninstallTests.exe  # 754 checks on a FAKE world in %TEMP% - nothing on this PC is read or changed
.\HallowUninstall.exe --snap snaps   # every page, dark and light, 1200 and 860 px (the minimum), plus the confirmation dialogs, from a made-up PC (Demo.cs)
.\HallowUninstall.exe --probe [folder] # read-only counts from this PC (developer check)
```

Test mode: `HALLOW_UNINSTALL_TESTDIR=<folder>` - data, backups, plans and a `fake-world.json` live there; the real layers refuse to exist,
and the helper is started without an admin prompt. Everything outside lives behind small interfaces (`Layers.cs`: registry, file system,
services, tasks, packages, processes, the Recycle Bin) so the logic is tested on fakes (`Fakes.cs`).


Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0).
