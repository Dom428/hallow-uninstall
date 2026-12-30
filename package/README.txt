HALLOW UNINSTALL 1.8 - removes apps completely, leftovers included

WHAT'S NEW IN 1.8
- A NEW LOOK: neutral black or clean white, rounder corners, the pages as icons in a slim bar on the left (hover for the name).
  Rescan, More and Settings are at the bottom of the bar. Nothing else changed.

WHAT'S NEW IN 1.7
- PHONE APPS IN HISTORY: what was removed or turned off on a phone is listed - which phone, which app, when. PUT BACK turns a
  turned-off app on again. A removed app can only be put back while the phone still has it (another profile there uses it), and it
  comes back empty; otherwise Android deleted it, and the entry says so. Only on the same phone: connect it with its USB cable.
- WATCH AN INSTALL also notes new settings keys in the registry (names only) and offers them when you uninstall the app. Never
  ticked for you just because they're new.
- DELETED SERVICES COME BACK WITHOUT A RESTART with "Restore registry backup". They're made again, not started. Drivers and some
  others still need the restart - the question before it says which, and why.
- A registry backup that was changed since Hallow made it isn't put back any more.

NEW IN 1.6
- PHONE (new tab): clean up an Android phone over USB. See what's on it, when each app was last opened and who installed it;
  bloatware is marked. Apps you installed can be REMOVED; built-in apps are only TURNED OFF (and on again) - never uninstalled,
  because that just resets them, and some then install junk again. Your home screen, keyboard, phone, messages and other default
  apps, device admins, parts the phone needs and Hallow apps are never offered. Nothing is ticked for you, the confirmation lists
  every app, and Hallow reports anything new that appears on the phone afterwards. It needs adb, Google's own free tool: if it
  isn't on this PC, the page says where to get it (Hallow doesn't download it).
  Removing an app deletes its data on the phone. It doesn't cancel accounts or subscriptions.
- WATCH AN INSTALL ("..." menu): Hallow notes what's there before and after an installer, and offers what's left of it when you
  uninstall the app. What only "appeared at the same time" is never ticked for you.
- Switches, tabs and option buttons work for screen readers and other accessibility tools.

NEW IN 1.5
- RIGHT-CLICK MENU LEFTOVERS: shell extensions (right-click menu handlers and the like) whose DLL is gone are found in Orphans
  and after an uninstall. Removing one makes a .reg backup first (restorable from History), and Hallow checks again that its DLL
  is still gone right before it deletes it. Windows' own are never touched.
- BROWSER EXTENSIONS LEFT BEHIND (shown only): extensions in Chrome, Edge, Brave and Firefox that a removed app put there, or
  whose helper program is gone. "Open in <browser>" takes you to the browser's own extensions page to remove it. Hallow never
  changes your browsers' files.
- DRIVERS: catalog-signed drivers are now judged by who signed their Windows catalog, and each driver says which device it was for.

NEW IN 1.4
- STARTUP APPS (new tab): everything that starts when you sign in - registry Run entries (yours and all users', 64- and 32-bit),
  the Startup folders and tasks that start at log on - with what each starts, who made it and whether its signature checks out.
  SWITCH THEM ON OR OFF, NEVER DELETED: off works exactly like Task Manager's Disable, so Task Manager and Settings show the same.
  Entries for all users ask for admin once for all your changes. Anti-cheat, security software and Windows' own entries are
  shown as PROTECTED and can't be switched off.
- REMOVAL REPORT (History > "Removal report..."): a text of what was removed, what couldn't be, and what was kept and why - to
  share when you ask for help. Your user name and the PC's name are left out; your user folder is written %USERPROFILE%.
  Copy it or save it as a .txt.
- RESTORE FILES (History): puts an entry's files and folders back from the Recycle Bin, to where they were - only what Hallow
  Uninstall sent there for that entry (same path, same time), never over something that's there now. It asks first.

NEW IN 1.3.1
- Fixed: closing the window could make the app crash and leave a crash report instead of quitting.

NEW IN 1.3
- SIZES FOR EVERY APP: apps that don't tell Windows their size get their folder measured in the background (low priority, never
  through a junction, remembered until the app changes), so "Big" and "Biggest first" now cover everything.
- STORE APPS show their real name, publisher and logo, and their size includes their own data folder.
- BULK UNINSTALL: ONE ADMIN PROMPT for all machine-wide uninstallers in a batch (the leftover removal asks once more). The review
  shows which apps share it. Skip and Cancel the rest still work between apps.
- ORPHANS: drivers in Windows' driver folder whose maker has no app here - SHOWN ONLY, with a plain explanation. Hallow never
  removes them; anti-cheat drivers are labelled "leave it alone".

NEW IN 1.2.1
- Update prompts show the full version number (e.g. v1.4.1).

NEW IN 1.2: BULK UNINSTALL. Tick several apps and press "Uninstall N apps". Review them first (sizes, which uninstall quietly,
which ask for admin, which are running), then their uninstallers run one after another - quietly where the app allows it - with
progress for each. Skip an app or cancel the rest between apps. Nothing starts while a full-screen game is running. At the end:
ONE leftover review for all of them (only the sure ones ticked, anti-cheat never) and one admin prompt to remove them. Every app
gets its own History entry, and anything that failed is explained (needs admin, uninstaller failed, in use, restart needed).
Also: "Skip to leftovers" for apps whose uninstaller is missing or broken, Export the app list (CSV), a "Silent uninstall"
filter, and keyboard (arrows, Space ticks, Delete uninstalls).

NEW IN 1.1: a cleaner, calmer look matching Hallow Hub (text tabs, a slim status bar, quieter lists and buttons).
Remove and Uninstall stay clearly red.

HOW TO INSTALL
1. Right-click the zip > Properties > tick "Unblock" > OK
2. Right-click the zip > Extract All
3. Double-click INSTALL.bat (no admin needed)

WHAT IT DOES
- INSTALLED: every app Windows knows (desktop apps from all three Uninstall lists, and Store apps) with icon, publisher, version,
  size, install date and when you last used it (where Windows recorded it). Search, sort, and filter: Big, Recent, Unused,
  Desktop / Store, or one publisher.
- UNINSTALL: runs the app's own uninstaller (or Windows Installer for MSI, or Windows' Store-app removal) and waits for it. Tick
  "Silent" to use its quiet uninstall, if it has one. Then it looks for LEFTOVERS - folders, registry keys, services, drivers,
  scheduled tasks, startup entries and shortcuts - and shows them with tick boxes. Only the sure ones are ticked.
- ORPHANS: things Windows forgot - folders in Program Files / ProgramData that no installed app owns, drivers and services that
  still load from them (like an emulator's kernel driver left after the emulator was removed), tasks and startup entries that
  point at missing files. Each with how sure Hallow is, and why. Nothing is ticked for you.
- STARTUP APPS: what starts when you sign in - switch it on or off like Task Manager (never deleted; protected ones can't be).
- HISTORY: everything removed, with one-click "Restore registry backup", "Restore files" from the Recycle Bin, and a removal
  report to share. Apps on a phone have "Put back" where Android allows it.


SAFE BY DESIGN
- Files and folders go to the Recycle Bin. Registry keys are saved to a .reg backup first. Services and drivers are set to
  Disabled first, then deleted. A restore point is offered (Windows makes at most one a day).
- Never anything inside Windows, another installed app's folder, Common Files, or a shared vendor folder.
- Games' anti-cheat drivers (EasyAntiCheat, BattlEye, Vanguard, ACE, Denuvo ...) are never offered while a game or game
  launcher that uses them is installed. If their game is gone they appear only under "Advanced", never ticked.
- The app runs as you. A small helper asks for admin once per removal - only when you press Remove - and does only the list
  you ticked. In a bulk uninstall it also asks once for the machine-wide apps' own uninstallers, and runs only those.

PRIVACY
Everything stays on this PC. Other Hallow apps only see counts (apps, orphans, history entries) - never an app name, path or key.

UNINSTALL
Windows Settings > Apps > Hallow Uninstall > Uninstall. You choose whether to keep its history and registry backups.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.
