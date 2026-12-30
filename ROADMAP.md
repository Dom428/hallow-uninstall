# Hallow Uninstall - roadmap

## 1.8 (this version)
- **A new look** (Graphite): neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left (`Rail.cs`,
  hover for the name); Uninstalling and Bulk only while they run. No change in what it does.

## 1.7
- **Phone in History**: an entry per run (which phone, app, package, removed / turned off, when), written after every step. Put back: `pm
  enable`, or `cmd package install-existing` while the phone still has the app; only on the same phone (serial fingerprint + model); an
  honest note where Android deleted it.
- **Watch an install: settings keys** under `Software` (HKCU, HKLM, WOW6432Node): top two levels, names only, noise left out; offered with
  the leftovers, never ticked when that's the only sign.
- **Deleted services made again without a restart** (SCM `CreateService`) from their .reg backup, never started: strict check of the backup
  (its hash, only that service, its program still there); drivers, anti-cheat, svchost services and password accounts as before.

## 1.6
- **Phone** (new tab): an Android phone over USB through an adb.exe already on the PC (never bundled, downloaded or killed): apps with last
  opened / installed by / bloatware / built in; remove user apps, turn built-in extras off and on (never `pm uninstall` on a built-in
  app); default apps, device admins, parts the phone needs and Hallow apps locked; lists compared before and after; report.
- **Watch an install** (opt-in): two lists, before and after an installer; the difference is offered with that app's leftovers, never
  ticked when that's the only sign.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

## 1.5
- **Right-click menu leftovers**: shell extension handlers (context menu, drag-and-drop, Properties pages, copy hooks) for files, folders,
  folder backgrounds, drives and the desktop whose DLL is gone (Orphans), or whose DLL is in an uninstalled app's folder (leftovers), and
  their COM classes. .reg backup first; the removal step checks again that the DLL is still gone (or going to the bin in the same
  removal); only one handler key or one `CLSID\{guid}` key is ever allowed; Windows' own never.
- **Browser extensions left behind** (shown only): Chrome / Edge / Brave / Firefox profiles read (never written); extensions an app put
  there through the external-extension registry keys whose app is gone, or whose native helper is gone; "Open in <browser>" goes to the
  browser's own extensions page.
- **Drivers**: catalog-signed ones judged by their catalog's verified signer (Microsoft for a maker: the file's or the driver package's
  maker); the device each was for, from Plug and Play data or its INF.

## 1.4
- **Startup manager** (Startup tab): Run values (HKCU, HKLM 64 / 32-bit), the Startup folders (user, all users) and tasks that start at
  log on, with what each starts, its publisher and verified signer. Enable / disable only - never deleted: the `Explorer\StartupApproved`
  values Task Manager writes (so Task Manager and Settings agree), tasks through the Task Scheduler's Enabled; all-users entries and tasks
  through the helper (one admin prompt per Apply), which re-reads and re-checks each. Anti-cheat, security software and Windows' own
  entries shown as protected, never switchable.
- **Removal report** (text, History > "Removal report..."): removed / couldn't remove / kept and why / protected, from History - user folder
  as `%USERPROFILE%`, no user name, no machine name; Copy or Save as. History now records what was offered but kept.
- **Restore from History: files back from the Recycle Bin** (IFileOperation on the bin's own items, as Hallow Files does) - only the items
  this app sent there (original path + deletion time, recorded per item from 1.4), never over something there now; asks first; admin
  paths through the helper.

## 1.3
- **Folder sizes** for apps without `EstimatedSize`: background walk (Windows' background priority, cancellable, never through a
  junction / reparse point, another app inside left out), cached in `sizes.json` (measured again on a new version / install date / folder,
  or after a month), so "Big" and "Biggest first" cover everything.
- **Store app details**: display name and publisher from the package manifest (ms-resource names resolved), logo, and the size of the
  package plus the app's own data folder.
- **Bulk: one admin prompt** for the batch's machine-wide uninstallers through the elevated helper (`--helper-batch`): it reads each HKLM
  Uninstall entry itself (HKCU refused, changed entries refused), reports progress back, takes Skip / Cancel / Stop waiting; the review
  shows which apps share the prompt.
- **Orphans: drivers in `System32\drivers`** whose verified signer (or, when Microsoft signed it for them, the maker) has no installed
  app and no device uses them - **shown only**, with a plain explanation; anti-cheat ones labelled; never offered for removal.

## 1.2
- **Bulk uninstall**: tick several apps, review them (sizes, quiet or its own window, admin, running now), run their uninstallers one
  after another with live progress, Skip / Cancel the rest between apps, never while a full-screen game runs; one combined leftover
  review at the end (same confidence rules; one admin prompt for the batch's leftovers); results explained; a History entry per app.
- **Forced uninstall**: "Skip to leftovers" for apps whose uninstaller is missing or broken (nothing ticked).
- **Export the app list** (CSV, no paths); a **Silent uninstall** filter.
- Keyboard on Installed: arrows move, Space ticks, Delete = Uninstall (finding lists: Tab + Space on their tick boxes, as before).

## 1.1
- A cleaner, calmer look matching Hallow Hub: text tabs, a "..." More menu, a slim status bar, frameless rows with hover actions,
  quiet filter pills, themed confirmation dialogs (destructive buttons stay red).

## 1.0
- Installed apps (HKLM 64 / 32, HKCU, Store) with icon, size, install date, last used; search, sort, filters.
- Uninstall with the app's own uninstaller (Silent = its quiet uninstall), MSI via msiexec, Store via Remove-AppxPackage; waits for it.
- Leftover scan with confidence and reasons; only high-confidence ticked; never Windows, shared folders or other apps.
- Orphans: folders, kernel drivers / services, tasks, startup entries Windows forgot (the BlueStacks case).
- Removal safety: Recycle Bin, .reg backups first, services disabled then deleted, restore point offered, one admin prompt per batch
  through a helper that only runs its explicit list.
- History with one-click registry restore; anti-cheat protection (Advanced only, never ticked).
- Family: pipe, status.json (counts only), theme, crash reports, updater, --snap.

## 1.8 - next
- Shell extensions: per-file-type handlers (`.ext` / ProgIDs), icon overlay handlers, and Windows 11's packaged context-menu handlers.
- ~~Startup manager~~, ~~Restore files from the Recycle Bin~~, ~~removal report~~ - done in 1.4; ~~browser and shell extensions~~,
  ~~catalog-signed drivers and their devices~~ - done in 1.5.


## Later / ideas
- ~~Install tracing~~ - done in 1.6 as before / after lists (top-level folders, services, tasks, startup, shortcuts), ~~settings keys
  under `Software`~~ - done in 1.7.
- Phone: ~~a removed app's entry in History~~ - done in 1.7; phones over Wi-Fi debugging.
- ~~A Hallow Hub card~~ - done (Hub has an Uninstall card).
- Ask Hallow Shield whether an orphan driver is known-bad (if Shield grows a driver list).

## Not planned
- Permanent delete without the Recycle Bin.
- Touching `HKCR` / `Classes` (beyond a dead shell extension's own handler and class keys, 1.5), Windows components, or anything under `\Microsoft\` tasks.
- Editing browser profiles (extensions are removed in the browser itself).
- Removing anti-cheat automatically.
- Removing drivers from `System32\drivers` (they stay shown only).
