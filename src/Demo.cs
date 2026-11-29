// Hallow Uninstall - a made-up PC for --snap (and a base for the tests): apps in all three Uninstall keys, an MSI, Store apps,
// launch times, a BlueStacks-like leftover (its folder + a kernel driver that loads at every start, no app), a service whose file is
// gone, a stale task and startup entry, anti-cheat drivers (one whose game is gone, one protected), and "Glimmer Photo" whose
// uninstaller leaves things behind. All strings - nothing on this PC is read or touched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace HallowUninstall
{
    public static class Demo
    {
        public static readonly DateTime Today = new DateTime(2026, 11, 28, 14, 30, 0);
        public const string GlimmerKey = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\GlimmerPhoto";
        // v1.2: the apps the bulk-uninstall snaps (and tests) tick: two quiet ones, a failing one, an MSI that needs a restart, Glimmer
        public static readonly string[] BulkIds = {
            @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Spotify", @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\VLC media player",
            @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\EpicGamesLauncher", @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{23170F69-40C1-2702-2408-000001000000}", GlimmerKey };
        public const string EpicExe = @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe";
        static string PF = @"C:\Program Files", PF86 = @"C:\Program Files (x86)", LP = @"C:\Users\you\AppData\Local\Programs", PD = @"C:\ProgramData",
            AD = @"C:\Users\you\AppData\Roaming", LA = @"C:\Users\you\AppData\Local", SM = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs", USM = @"C:\Users\you\AppData\Roaming\Microsoft\Windows\Start Menu\Programs";

        public static void Ran(FakeWorld w, string exePath, DateTime when)
        {
            var key = Inventory.UserAssist + @"\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";
            var b = new byte[72]; BitConverter.GetBytes(when.ToFileTimeUtc()).CopyTo(b, 60); BitConverter.GetBytes(3).CopyTo(b, 4);
            w.SetValue(key, Inventory.Rot13(exePath), RegValue.B(b));
        }
        static void App(FakeWorld w, string hive, string id, string name, string pub, string ver, string dir, string exe, long mb, int daysAgo, int usedDaysAgo)
        {
            var un = dir == null ? "\"" + PF + "\\" + id + "\\uninstall.exe\"" : "\"" + dir + "\\unins000.exe\"";
            w.AddApp(hive, id, name, pub, ver, dir, un, mb * 1024, Today.AddDays(-daysAgo).ToString("yyyyMMdd"));
            if (dir != null) { w.AddDir(dir); w.AddFile(dir + "\\" + exe, mb * 1024 * 1024); w.AddFile(dir + "\\unins000.exe", 900000); w.SetValue(Key(hive, id), "DisplayIcon", RegValue.S(dir + "\\" + exe)); }
            if (usedDaysAgo >= 0 && dir != null) Ran(w, dir + "\\" + exe, Today.AddDays(-usedDaysAgo));
        }
        static string Key(string hive, string id) { return (hive == "HKCU" ? @"HKCU\Software" : hive == "HKLM32" ? @"HKLM\SOFTWARE\WOW6432Node" : @"HKLM\SOFTWARE") + @"\Microsoft\Windows\CurrentVersion\Uninstall\" + id; }

        public static FakeWorld Build()
        {
            var w = new FakeWorld();
            foreach (var d in new[] { @"C:\Windows\System32\drivers", PF + @"\Common Files", PF + @"\WindowsApps", PF86 + @"\Common Files", PD + @"\Microsoft", LA + @"\Microsoft", AD + @"\Microsoft", SM, USM, @"C:\Users\you\Desktop", @"C:\Users\you\Documents", @"C:\Users\Public\Desktop", LA + @"\Temp" }) w.AddDir(d);
            w.AddFile(@"C:\Windows\System32\drivers\disk.sys", 100000);
            w.Services.Add(new ServiceInfo { Name = "disk", DisplayName = "Disk Driver", ImagePath = @"System32\drivers\disk.sys", Type = 1, Start = 0 });
            App(w, "HKLM", "Steam", "Steam", "Valve Corporation", "2.10.91.91", PF86 + @"\Steam", "steam.exe", 620, 400, 0);
            App(w, "HKLM", "{6F1C2A55-1C3B-4B5E-9D61-3A4F0E2B7C10}", "Riot Client", "Riot Games, Inc", "105.0", @"C:\Riot Games\Riot Client", "RiotClientServices.exe", 1400, 200, 2);
            App(w, "HKLM", "Mozilla Firefox", "Mozilla Firefox (x64 en-GB)", "Mozilla", "133.0.3", PF + @"\Mozilla Firefox", "firefox.exe", 240, 90, 0);
            App(w, "HKLM", "7-Zip", "7-Zip 24.08 (x64)", "Igor Pavlov", "24.08", PF + @"\7-Zip", "7zFM.exe", 6, 700, 40);
            App(w, "HKLM", "OBS Studio", "OBS Studio", "OBS Project", "31.0.0", PF + @"\obs-studio", @"bin\64bit\obs64.exe", 520, 60, 3);
            App(w, "HKLM", "GlimmerPhoto", "Glimmer Photo 4", "Glimmer Labs Ltd", "4.2.1", PF + @"\Glimmer Labs\Glimmer Photo", "Glimmer.exe", 890, 300, 160);
            App(w, "HKLM32", "Discord", "Discord", "Discord Inc.", "1.0.9172", LA + @"\Discord", "Update.exe", 380, 500, 1);
            App(w, "HKLM32", "Notepad++", "Notepad++ (64-bit x64)", "Notepad++ Team", "8.7.1", PF + @"\Notepad++", "notepad++.exe", 14, 330, 5);
            App(w, "HKLM32", "VLC media player", "VLC media player", "VideoLAN", "3.0.21", PF + @"\VideoLAN\VLC", "vlc.exe", 160, 800, 230);
            App(w, "HKLM32", "EpicGamesLauncher", "Epic Games Launcher", "Epic Games, Inc.", "1.3.128", PF86 + @"\Epic Games\Launcher", @"Portal\Binaries\Win64\EpicGamesLauncher.exe", 1100, 640, 120);
            App(w, "HKCU", "Spotify", "Spotify", "Spotify AB", "1.2.50", AD + @"\Spotify", "Spotify.exe", 410, 20, 0);
            App(w, "HKCU", "Hallow Notes", "Hallow Notes", "Hallow", "1.2", LP + @"\Hallow Notes", "HallowNotes.exe", 1, 10, 0);
            App(w, "HKCU", "Code", "Microsoft Visual Studio Code (User)", "Microsoft Corporation", "1.95.3", LP + @"\Microsoft VS Code", "Code.exe", 390, 150, 0);
            App(w, "HKLM", "Steam App 1245620", "ELDEN RING", "FromSoftware Inc.", null, PF86 + @"\Steam\steamapps\common\ELDEN RING", @"Game\eldenring.exe", 49000, 380, 95);
            App(w, "HKLM", "Blender", "blender", "Blender Foundation", "4.2.3", PF + @"\Blender Foundation\Blender 4.2", "blender.exe", 1200, 25, 26);
            // an MSI
            var msi = w.AddApp("HKLM", "{23170F69-40C1-2702-2408-000001000000}", "PowerToys (Preview) x64", "Microsoft Corporation", "0.86.0", PF + @"\PowerToys", "MsiExec.exe /X{23170F69-40C1-2702-2408-000001000000}", 760 * 1024, Today.AddDays(-45).ToString("yyyyMMdd"));
            w.SetValue(msi, "WindowsInstaller", RegValue.D(1)); w.AddDir(PF + @"\PowerToys"); w.AddFile(PF + @"\PowerToys\PowerToys.exe", 5000000);
            // odd entries Windows hides: an update, a system component, no name
            w.SetValue(Key("HKLM", "KB5034441"), "DisplayName", RegValue.S("Security Update for Windows (KB5034441)")); w.SetValue(Key("HKLM", "KB5034441"), "ParentKeyName", RegValue.S("OperatingSystem"));
            w.SetValue(Key("HKLM", "Connection Manager"), "SystemComponent", RegValue.D(1)); w.SetValue(Key("HKLM", "Connection Manager"), "DisplayName", RegValue.S("Connection Manager"));
            w.AddKey(Key("HKLM32", "NoNameLeftover"));
            // Store apps
            w.Packages.Add(new PackageInfo { Name = "Microsoft.WindowsCalculator", FullName = "Microsoft.WindowsCalculator_11.2410.0.0_x64__8wekyb3d8bbwe", FamilyName = "Microsoft.WindowsCalculator_8wekyb3d8bbwe", Publisher = "CN=Microsoft Corporation, O=Microsoft Corporation", Version = "11.2410.0.0", InstallLocation = PF + @"\WindowsApps\Microsoft.WindowsCalculator_11.2410.0.0_x64__8wekyb3d8bbwe", SignatureKind = "Store" });
            w.Packages.Add(new PackageInfo { Name = "SpotifyAB.SpotifyMusic", FullName = "SpotifyAB.SpotifyMusic_1.250.0_x64__zpdnekdrzrea0", FamilyName = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0", Publisher = "CN=453637B3-4E12-4CDF-B0D3-2A3C863BF6EF", Version = "1.250.0", InstallLocation = PF + @"\WindowsApps\SpotifyAB.SpotifyMusic_1.250.0_x64__zpdnekdrzrea0", SignatureKind = "Store", DisplayName = "Spotify Music" });
            w.Packages.Add(new PackageInfo { Name = "Microsoft.WindowsStore", FullName = "Microsoft.WindowsStore_22410.1401.5.0_x64__8wekyb3d8bbwe", Publisher = "CN=Microsoft Corporation", Version = "22410.1401.5.0", SignatureKind = "System", NonRemovable = true });
            w.Packages.Add(new PackageInfo { Name = "Microsoft.VCLibs.140.00", FullName = "Microsoft.VCLibs.140.00_14.0.33519.0_x64__8wekyb3d8bbwe", IsFramework = true, SignatureKind = "Store" });
            var calc = w.Packages[0]; var b = new byte[72]; BitConverter.GetBytes(Today.AddDays(-3).ToFileTimeUtc()).CopyTo(b, 60);
            w.SetValue(Inventory.UserAssist + @"\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count", Inventory.Rot13(calc.FamilyName + "!App"), RegValue.B(b));

            // ---- the BlueStacks-like case: its app entry is gone, its folder and kernel driver stayed (loads at every start)
            w.AddDir(PF + @"\BlueStacks_nxt"); w.AddFile(PF + @"\BlueStacks_nxt\HD-Player.exe", 9000000); w.AddFile(PF + @"\BlueStacks_nxt\BstkDrv_nxt.sys", 380000);
            w.AddFile(PF + @"\BlueStacks_nxt\Engine\Bstk.dll", 120000000);
            w.Services.Add(new ServiceInfo { Name = "BlueStacksDrv_nxt", DisplayName = "BlueStacks Hypervisor", ImagePath = @"\??\" + PF + @"\BlueStacks_nxt\BstkDrv_nxt.sys", Type = 1, Start = 2 });
            w.Services.Add(new ServiceInfo { Name = "BlueStacksServices", DisplayName = "BlueStacks Services", ImagePath = "\"" + PF + @"\BlueStacks_nxt\BlueStacksServices.exe" + "\" -service", Type = 16, Start = 3 });
            w.SetValue(Safety.RunKeys[0], "BlueStacks Tray", RegValue.S("\"" + PF + @"\BlueStacks_nxt\HD-Tray.exe" + "\" --start"));
            w.AddDir(PD + @"\BlueStacks_nxt"); w.AddFile(PD + @"\BlueStacks_nxt\Engine\Android\data.vhdx", 4000000000);
            // a service whose file is gone, an old updater task, a startup entry at a removed exe
            w.Services.Add(new ServiceInfo { Name = "OldVpnSvc", DisplayName = "Nimbus VPN Service", ImagePath = "\"" + PF86 + @"\Nimbus VPN\nimbussvc.exe" + "\"", Type = 16, Start = 2 });
            w.Tasks.Add(new TaskInfo { Path = @"\NimbusVPN Updater", Command = PF86 + @"\Nimbus VPN\update.exe", Arguments = "/check", Enabled = true });
            w.Tasks.Add(new TaskInfo { Path = @"\Microsoft\Windows\Defrag\ScheduledDefrag", Command = @"%windir%\system32\defrag.exe", Arguments = "-c", Enabled = true });
            w.SetValue(Safety.RunKeys[2], "PhotoSyncHelper", RegValue.S(@"C:\Program Files\PhotoSync\helper.exe /tray"));
            // an empty leftover folder, and a vendor folder whose old product has no app (the vendor has another app installed)
            w.AddDir(PF86 + @"\Nimbus Old Tools");
            w.AddDir(PF + @"\VideoLAN\VLC old plugins"); w.AddFile(PF + @"\VideoLAN\VLC old plugins\libdead.dll", 300000);
            // anti-cheat: EasyAntiCheat folder whose game is gone -> Advanced (Steam is installed though: protected) ... and Vanguard (Riot is installed: protected)
            w.AddDir(PF86 + @"\EasyAntiCheat"); w.AddFile(PF86 + @"\EasyAntiCheat\EasyAntiCheat.sys", 300000);
            w.Services.Add(new ServiceInfo { Name = "EasyAntiCheat", DisplayName = "EasyAntiCheat", ImagePath = "\"" + PF86 + @"\EasyAntiCheat\EasyAntiCheat.exe" + "\"", Type = 16, Start = 3 });
            w.AddDir(PF + @"\Riot Vanguard"); w.AddFile(PF + @"\Riot Vanguard\vgk.sys", 300000);
            w.Services.Add(new ServiceInfo { Name = "vgk", DisplayName = "vgk", ImagePath = @"\??\" + PF + @"\Riot Vanguard\vgk.sys", Type = 1, Start = 1 });
            // mhyprot whose game is gone (no HoYoverse app) -> Advanced
            w.Services.Add(new ServiceInfo { Name = "mhyprot3", DisplayName = "mhyprot3", ImagePath = @"\??\C:\Users\you\AppData\Local\Temp\mhyprot3.Sys", Type = 1, Start = 3 });

            // ---- Glimmer Photo: what its uninstaller leaves (folder of its own, settings, a service, a task, a shortcut ...)
            var gdir = PF + @"\Glimmer Labs\Glimmer Photo";
            w.AddFile(gdir + @"\plugins\filters.dll", 40000000); w.AddFile(gdir + @"\GlimmerUpdate.exe", 2000000);
            w.AddDir(AD + @"\Glimmer Photo"); w.AddFile(AD + @"\Glimmer Photo\settings.json", 4000);
            w.AddDir(LA + @"\Glimmer Labs\Glimmer Photo\Cache"); w.AddFile(LA + @"\Glimmer Labs\Glimmer Photo\Cache\thumbs.db", 300000000);
            w.AddDir(PD + @"\Glimmer Photo"); w.AddFile(PD + @"\Glimmer Photo\license.dat", 1000);
            w.AddDir(@"C:\Users\you\Documents\Glimmer Photo"); w.AddFile(@"C:\Users\you\Documents\Glimmer Photo\Holiday edit.glp", 80000000);
            w.SetValue(@"HKCU\Software\Glimmer Labs\Glimmer Photo", "LastFolder", RegValue.S(@"C:\Users\you\Pictures"));
            w.SetValue(@"HKCU\Software\Glimmer Labs\Glimmer Photo\Recent", "1", RegValue.S("Holiday edit.glp"));
            w.SetValue(@"HKLM\SOFTWARE\Glimmer Labs\Glimmer Photo", "InstallPath", RegValue.S(gdir));
            w.SetValue(@"HKLM\SOFTWARE\GlimmerPhotoShared", "Version", RegValue.S("4"));
            w.Services.Add(new ServiceInfo { Name = "GlimmerUpdateSvc", DisplayName = "Glimmer Update Service", ImagePath = "\"" + gdir + "\\GlimmerUpdate.exe\" /svc", Type = 16, Start = 2 });
            w.Tasks.Add(new TaskInfo { Path = @"\Glimmer Photo Update", Command = gdir + @"\GlimmerUpdate.exe", Arguments = "/task", Enabled = true });
            w.SetValue(Safety.RunKeys[0], "Glimmer Tray", RegValue.S("\"" + gdir + "\\Glimmer.exe\" --tray"));
            w.AddShortcut(SM + @"\Glimmer Photo\Glimmer Photo 4.lnk", gdir + @"\Glimmer.exe");
            w.AddShortcut(SM + @"\Glimmer Photo\Uninstall Glimmer Photo.lnk", gdir + @"\unins000.exe");
            w.AddShortcut(@"C:\Users\Public\Desktop\Glimmer Photo 4.lnk", gdir + @"\Glimmer.exe");
            // shared things that must never be offered: Common Files of the vendor, a Microsoft folder, another app's folder
            w.AddDir(PF + @"\Common Files\Glimmer Labs"); w.AddFile(PF + @"\Common Files\Glimmer Labs\shared.dll", 1000);
            w.AddDir(LA + @"\Microsoft\Glimmer Photo");
            // its uninstaller: takes its Uninstall key and the main exe, leaves the rest
            w.Effects[gdir + @"\unins000.exe"] = new FakeEffect { Keys = { GlimmerKey }, Files = { gdir + @"\Glimmer.exe", gdir + @"\unins000.exe" } };

            // ---- v1.2 bulk uninstall: VLC and Spotify uninstall quietly and leave settings; PowerToys (MSI) needs a restart to finish;
            // the Epic Games Launcher's uninstaller fails (exit 1603)
            var vlc = PF + @"\VideoLAN\VLC"; var vlcKey = Key("HKLM32", "VLC media player");
            w.SetValue(vlcKey, "QuietUninstallString", RegValue.S("\"" + vlc + "\\unins000.exe\" /S"));
            w.AddDir(AD + @"\vlc"); w.AddFile(AD + @"\vlc\vlcrc", 120000);
            w.Effects[vlc + @"\unins000.exe"] = new FakeEffect { Keys = { vlcKey }, Files = { vlc + @"\vlc.exe", vlc + @"\unins000.exe" } };
            var spot = AD + @"\Spotify"; var spotKey = Key("HKCU", "Spotify");
            w.SetValue(spotKey, "QuietUninstallString", RegValue.S("\"" + spot + "\\unins000.exe\" /S"));
            w.AddDir(LA + @"\Spotify\Storage"); w.AddFile(LA + @"\Spotify\Storage\cache.bnk", 310000000);
            w.Effects[spot + @"\unins000.exe"] = new FakeEffect { Keys = { spotKey }, Files = { spot + @"\Spotify.exe", spot + @"\unins000.exe" } };
            w.Effects[PF86 + @"\Epic Games\Launcher\unins000.exe"] = new FakeEffect { ExitCode = 1603 };
            foreach (var args in new[] { " /qb /norestart", "" })
                w.Effects[@"C:\Windows\System32\msiexec.exe /x {23170F69-40C1-2702-2408-000001000000}" + args] = new FakeEffect { Keys = { msi }, Dirs = { PF + @"\PowerToys" }, ExitCode = 3010 };
            // every service also has its key (what the backup before deleting it exports)
            foreach (var s in w.Services)
            {
                var sk = @"HKLM\SYSTEM\CurrentControlSet\Services\" + s.Name;
                w.SetValue(sk, "ImagePath", RegValue.X(s.ImagePath)); w.SetValue(sk, "Type", RegValue.D(s.Type)); w.SetValue(sk, "Start", RegValue.D(s.Start));
                if (s.DisplayName != null) w.SetValue(sk, "DisplayName", RegValue.S(s.DisplayName));
            }
            return w;
        }

        // a finished removal for the History snaps (made up; nothing ran)
        public static HistoryEntry SampleHistory(string id, string app, DateTime when, bool restored, bool open)
        {
            var e = new HistoryEntry { Id = id, App = app, Time = when.ToString("s"), RestorePoint = true, Restored = restored, BackupDir = @"C:\Users\you\AppData\Local\HallowUninstall\backups\" + id };
            Action<string, string, string, string, bool, string> add = (op, kind, disp, tgt, ok, err) => e.Items.Add(new HistoryItem { Op = op, Kind = kind, Display = disp, Target = tgt, Ok = ok, Error = err, Backup = op.StartsWith("export") ? e.BackupDir + "\\001.reg" : null });
            add(Op.RestorePoint, null, "Restore point", "Hallow Uninstall: " + app, true, null);
            if (app == "Orphans")
            {
                add(Op.ExportKey, "Kernel driver", "BlueStacks Hypervisor", @"HKLM\SYSTEM\CurrentControlSet\Services\BlueStacksDrv_nxt", true, null);
                add(Op.DisableService, "Kernel driver", "BlueStacks Hypervisor", "BlueStacksDrv_nxt", true, null);
                add(Op.DeleteService, "Kernel driver", "BlueStacks Hypervisor", "BlueStacksDrv_nxt", true, null);
                add(Op.ExportValue, "Startup entry", "BlueStacks Tray", Safety.RunKeys[0] + " | BlueStacks Tray", true, null);
                add(Op.DeleteValue, "Startup entry", "BlueStacks Tray", Safety.RunKeys[0] + " | BlueStacks Tray", true, null);
                add(Op.Recycle, "Folder", "BlueStacks_nxt", @"C:\Program Files\BlueStacks_nxt", true, null);
                add(Op.Recycle, "Folder", "BlueStacks_nxt", @"C:\ProgramData\BlueStacks_nxt", false, "it's still there (in use?)");
            }
            else
            {
                add(Op.ExportKey, "Registry key", "Glimmer Photo", @"HKCU\Software\Glimmer Labs\Glimmer Photo", true, null);
                add(Op.DeleteKey, "Registry key", "Glimmer Photo", @"HKCU\Software\Glimmer Labs\Glimmer Photo", true, null);
                add(Op.Recycle, "Folder", "Glimmer Photo", @"C:\Program Files\Glimmer Labs\Glimmer Photo", true, null);
                add(Op.Recycle, "Folder", "Glimmer Photo", @"C:\Users\you\AppData\Roaming\Glimmer Photo", true, null);
            }
            return e;
        }
    }
}
