# Hallow Uninstall - roadmap

## 1.4 (this version)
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

## 1.5 - next
- Re-create deleted services from their .reg backup without a restart (SCM `CreateService` from the backed-up values).
- ~~Startup manager~~, ~~Restore files from the Recycle Bin~~, ~~removal report~~ - done in 1.4.


## Later / ideas
- Install tracing (snapshot before / after an installer) for exact leftovers - opt-in, as it needs to watch the whole disk and registry.
- Browser extensions and shell extensions (context-menu handlers) left behind.
- ~~A Hallow Hub card~~ - done (Hub has an Uninstall card).
- Ask Hallow Shield whether an orphan driver is known-bad (if Shield grows a driver list).
- Drivers in `System32\drivers`: also judge catalog-signed ones (the catalog's signer), and say which device a driver was for.

## Not planned
- Permanent delete without the Recycle Bin.
- Touching `HKCR` / `Classes`, Windows components, or anything under `\Microsoft\` tasks.
- Removing anti-cheat automatically.
- Removing drivers from `System32\drivers` (they stay shown only).
