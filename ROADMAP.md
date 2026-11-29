# Hallow Uninstall - roadmap

## 1.2 (this version)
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

## 1.3 - next
- **Store app details**: logo, display name and publisher from the package manifest; size of the app's own data folder.
- **Folder sizes** for apps without `EstimatedSize` (background walk, cached), so "Big" covers everything.
- **Orphans: drivers in `System32\drivers`** whose `.sys` is there but signed by a vendor with no installed app (needs signature reading).
- Bulk: run the batch's machine-wide uninstallers through the elevated helper, so the whole batch is one admin prompt (needs the helper
  to read each Uninstall entry itself and report progress back).

## 1.4
- **Startup manager** view (Run keys, Startup folders, tasks that start at logon) with enable / disable - disable only, never delete.
- **Restore from History**: also put files back from the Recycle Bin (IFileOperation on the bin's items, as Hallow Files does).
- Re-create deleted services from their .reg backup without a restart (SCM `CreateService` from the backed-up values).
- Export a removal report (text) to share when asking for help.

## Later / ideas
- Install tracing (snapshot before / after an installer) for exact leftovers - opt-in, as it needs to watch the whole disk and registry.
- Browser extensions and shell extensions (context-menu handlers) left behind.
- A Hallow Hub card: orphan drivers count with "Open Orphans".
- Ask Hallow Shield whether an orphan driver is known-bad (if Shield grows a driver list).

## Not planned
- Permanent delete without the Recycle Bin.
- Touching `HKCR` / `Classes`, Windows components, or anything under `\Microsoft\` tasks.
- Removing anti-cheat automatically.
