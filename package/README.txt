HALLOW UNINSTALL 1.2.1 - removes apps completely, leftovers included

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
- HISTORY: everything removed, with one-click "Restore registry backup".

SAFE BY DESIGN
- Files and folders go to the Recycle Bin. Registry keys are saved to a .reg backup first. Services and drivers are set to
  Disabled first, then deleted. A restore point is offered (Windows makes at most one a day).
- Never anything inside Windows, another installed app's folder, Common Files, or a shared vendor folder.
- Games' anti-cheat drivers (EasyAntiCheat, BattlEye, Vanguard, ACE, Denuvo ...) are never offered while a game or game
  launcher that uses them is installed. If their game is gone they appear only under "Advanced", never ticked.
- The app runs as you. A small helper asks for admin once per removal - only when you press Remove - and does only the list
  you ticked.

PRIVACY
Everything stays on this PC. Other Hallow apps only see counts (apps, orphans, history entries) - never an app name, path or key.

UNINSTALL
Windows Settings > Apps > Hallow Uninstall > Uninstall. You choose whether to keep its history and registry backups.

Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0) - see FontAwesome-LICENSE.txt.
