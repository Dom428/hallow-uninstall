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
            // ---- v1.3 folder sizes: a desktop app that doesn't say its size (Hallow walks its folder - but not through the junction in it)
            var tess = PF + @"\Tessellate CAD";
            w.AddApp("HKLM", "Tessellate CAD", "Tessellate CAD", "Tessellate Software", "9.1", tess, "\"" + tess + "\\uninstall.exe\"", 0, Today.AddDays(-75).ToString("yyyyMMdd"));
            w.AddFile(tess + @"\tessellate.exe", 380000000); w.AddFile(tess + @"\uninstall.exe", 800000); w.AddFile(tess + @"\kernels\solver.dll", 1900000000);
            w.AddFile(tess + @"\Library\linked-parts.db", 50000000000); w.Junctions.Add(tess + @"\Library");   // a junction to another drive: never followed
            // ---- v1.3 Store app details: a manifest with an "ms-resource:" name, the publisher's display name, a logo stored with
            // qualifiers, and the app's own data folder (big: a video editor's proxies)
            var lum = new PackageInfo { Name = "LumafilmLabs.LumafilmEditor", FullName = "LumafilmLabs.LumafilmEditor_3.4.2.0_x64__4n8kq0v2r9x7e", FamilyName = "LumafilmLabs.LumafilmEditor_4n8kq0v2r9x7e",
                Publisher = "CN=7D1E8F42-31A6-4C0B-9E5D-AB12CD34EF56", Version = "3.4.2.0", InstallLocation = PF + @"\WindowsApps\LumafilmLabs.LumafilmEditor_3.4.2.0_x64__4n8kq0v2r9x7e", SignatureKind = "Store" };
            w.Packages.Add(lum);
            w.Texts[lum.InstallLocation + @"\AppxManifest.xml"] = Manifest(lum.Name, "ms-resource:AppName", "Lumafilm Labs", @"Assets\Square44x44Logo.png");
            w.Resources["@{" + lum.FullName + "? ms-resource://" + lum.Name + "/resources/AppName}"] = "Lumafilm Video Editor";
            w.AddFile(lum.InstallLocation + @"\Lumafilm.exe", 240000000);
            foreach (var q in new[] { "scale-100", "scale-200", "targetsize-48_altform-unplated", "targetsize-48_contrast-black", "targetsize-256" }) w.AddFile(lum.InstallLocation + @"\Assets\Square44x44Logo." + q + ".png", 4000);
            w.AddFile(LA + @"\Packages\" + lum.FamilyName + @"\LocalCache\proxies.bin", 1600000000); w.AddFile(LA + @"\Packages\" + lum.FamilyName + @"\Settings\settings.dat", 20000);
            var calcP = w.Packages[0];
            w.Texts[calcP.InstallLocation + @"\AppxManifest.xml"] = Manifest(calcP.Name, "ms-resource:AppStoreName", "Microsoft Corporation", @"Assets\CalculatorAppList.png");
            w.Resources["@{" + calcP.FullName + "? ms-resource://" + calcP.Name + "/resources/AppStoreName}"] = "Windows Calculator";
            w.AddFile(calcP.InstallLocation + @"\CalculatorApp.exe", 30000000); w.AddFile(calcP.InstallLocation + @"\Assets\CalculatorAppList.targetsize-48_altform-unplated.png", 3000);
            w.AddFile(LA + @"\Packages\" + calcP.FamilyName + @"\Settings\settings.dat", 12000);

            // ---- v1.3 drivers in System32\drivers (shown only): whose maker has no app here, and the ones that must NOT be shown
            var drv = @"C:\Windows\System32\drivers\";
            Action<string, string, string, int, string, string> sys = (name, display, file, start, signer, company) =>
            {
                w.AddFile(drv + file, 60000);
                w.Services.Add(new ServiceInfo { Name = name, DisplayName = display, ImagePath = @"\SystemRoot\System32\drivers\" + file, Type = 1, Start = start });
                if (signer != null) w.Signers[drv + file] = signer;
                if (company != null) w.Companies[drv + file] = company;
            };
            sys("nimbusflt", "Nimbus VPN Network Filter", "nimbusflt.sys", 1, "Nimbus Networks Ltd.", "Nimbus Networks Ltd.");                         // shown: Nimbus VPN is gone
            sys("corvidhid", "Corvid Macro Keys", "corvidhid.sys", 3, "Microsoft Windows Hardware Compatibility Publisher", "Corvid Peripherals");     // shown: Microsoft signed it for its maker
            sys("BEDaisy", "BEDaisy", "BEDaisy.sys", 3, "BattlEye Innovations e.K.", "BattlEye Innovations e.K.");                                      // shown, labelled anti-cheat
            sys("glimmervcam", "Glimmer Virtual Camera", "glimmervcam.sys", 3, "Glimmer Labs Ltd", "Glimmer Labs Ltd");                                // its maker's app is installed
            sys("rtkaudio", "Realtek Audio", "rtkaudio.sys", 3, "Realtek Semiconductor Corp.", "Realtek Semiconductor Corp.");                          // a device uses it
            sys("oldprn", "Old Printer Port", "oldprn.sys", 3, null, null);                                                                             // unsigned / catalog-signed: can't tell
            sys("winfltx", "Windows Filter", "winfltx.sys", 0, "Microsoft Windows", "Microsoft Corporation");                                         // Windows' own
            w.Signers[drv + "disk.sys"] = "Microsoft Windows";
            w.SetValue(@"HKLM\SYSTEM\CurrentControlSet\Services\rtkaudio\Enum", "Count", RegValue.D(1));

            // every service also has its key (what the backup before deleting it exports)
            foreach (var s in w.Services)
            {
                var sk = @"HKLM\SYSTEM\CurrentControlSet\Services\" + s.Name;
                w.SetValue(sk, "ImagePath", RegValue.X(s.ImagePath)); w.SetValue(sk, "Type", RegValue.D(s.Type)); w.SetValue(sk, "Start", RegValue.D(s.Start));
                if (s.DisplayName != null) w.SetValue(sk, "DisplayName", RegValue.S(s.DisplayName));
            }
            return w;
        }

        // v1.3: a package manifest as Store apps have them (only the parts Hallow reads)
        public static string Manifest(string name, string display, string publisher, string logo)
        {
            return "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Package xmlns=\"http://schemas.microsoft.com/appx/manifest/foundation/windows10\" xmlns:uap=\"http://schemas.microsoft.com/appx/manifest/uap/windows10\">" +
                "<Identity Name=\"" + name + "\" Publisher=\"CN=X\" Version=\"1.0.0.0\" />" +
                "<Properties><DisplayName>" + display + "</DisplayName><PublisherDisplayName>" + publisher + "</PublisherDisplayName><Logo>Assets\\StoreLogo.png</Logo></Properties>" +
                "<Applications><Application Id=\"App\" Executable=\"App.exe\"><uap:VisualElements DisplayName=\"" + display + "\" Square44x44Logo=\"" + logo + "\" Square150x150Logo=\"Assets\\Tile.png\" Description=\"x\" BackgroundColor=\"transparent\" /></Application></Applications></Package>";
        }
        // --snap: the made-up Store apps' logos, drawn (there are no real image files in the made-up PC)
        public static System.Windows.Media.ImageSource Logo(string path)
        {
            if (path == null) return null;
            System.Windows.Media.Color bg, fg = System.Windows.Media.Colors.White;
            if (path.IndexOf("Lumafilm", StringComparison.OrdinalIgnoreCase) >= 0) bg = System.Windows.Media.Color.FromRgb(0xE8, 0x5D, 0x3A);
            else if (path.IndexOf("Calculator", StringComparison.OrdinalIgnoreCase) >= 0) bg = System.Windows.Media.Color.FromRgb(0x3A, 0x6F, 0xD8);
            else return null;
            var g = new System.Windows.Media.DrawingGroup();
            g.Children.Add(new System.Windows.Media.GeometryDrawing(new System.Windows.Media.SolidColorBrush(bg), null, new System.Windows.Media.RectangleGeometry(new System.Windows.Rect(0, 0, 48, 48), 10, 10)));
            var mark = path.IndexOf("Lumafilm", StringComparison.OrdinalIgnoreCase) >= 0
                ? System.Windows.Media.Geometry.Parse("M18,14 L36,24 L18,34 Z")                                         // a play mark
                : System.Windows.Media.Geometry.Parse("M14,12 H34 V20 H14 Z M14,24 H21 V30 H14 Z M27,24 H34 V30 H27 Z M14,33 H21 V38 H14 Z M27,33 H34 V38 H27 Z");   // keys
            g.Children.Add(new System.Windows.Media.GeometryDrawing(new System.Windows.Media.SolidColorBrush(fg), null, mark));
            var img = new System.Windows.Media.DrawingImage(g); img.Freeze(); return img;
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
                add(Op.Recycle, "Folder", "Glimmer Photo (Start menu)", SM + @"\Glimmer Photo", true, null);
            }
            // v1.4: when each went to the Recycle Bin, and what was offered but kept (not ticked)
            foreach (var i in e.Items.Where(x => x.Op == Op.Recycle && x.Ok)) i.When = when.ToUniversalTime().ToString("o");
            if (app == "Orphans")
            {
                e.Kept.Add(new HistoryItem { Op = "kept", Kind = "Folder", Display = "Nimbus Old Tools", Target = PF86 + @"\Nimbus Old Tools", Why = "not ticked (high confidence) - an empty folder with no installed app", Ok = true });
                e.Kept.Add(new HistoryItem { Op = "kept", Kind = "Service", Display = "Nimbus VPN Service", Target = "OldVpnSvc", Why = "not ticked (medium confidence) - its file is missing - and it starts with Windows", Ok = true });
                e.AntiCheatProtected = 1;
            }
            else
            {
                e.Kept.Add(new HistoryItem { Op = "kept", Kind = "Folder", Display = "Glimmer Photo", Target = @"C:\Users\you\Documents\Glimmer Photo", Why = "not ticked (medium confidence) - named after the app - in Documents, so it may hold your own files (saves, projects)", Ok = true });
                e.Kept.Add(new HistoryItem { Op = "kept", Kind = "Registry key", Display = "GlimmerPhotoShared", Target = @"HKLM\SOFTWARE\GlimmerPhotoShared", Why = "not ticked (medium confidence) - its name starts like the app's", Ok = true });
            }
            return e;
        }

        // v1.4 --snap / tests: the sample entry's files really in the (fake) Recycle Bin, sent there at the entry's time - so Restore
        // files finds them (and one that has something at its place again: it stays)
        public static void Binned(FakeWorld w, HistoryEntry e)
        {
            var fs = new FakeFs(w);
            foreach (var i in e.Items.Where(x => x.Op == Op.Recycle && x.Ok))
            {
                if (fs.DirExists(i.Target) || fs.FileExists(i.Target)) fs.Recycle(new[] { i.Target }); else w.AddToBin(i.Target, DateTime.UtcNow, true);
                w.Bin[w.Bin.Count - 1].Deleted = DateTime.Parse(i.When, null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime().AddSeconds(1).ToString("o");
            }
        }

        // ---- v1.4 the startup manager: what starts at sign-in on the made-up PC (its own apps, one switched off, one whose file is gone,
        // a shortcut in each Startup folder, tasks at sign-in) and what's protected (Windows Security, anti-cheat, security software,
        // Windows' own task). Kept out of Build() so the older tests' orphan counts stay as they are.
        public static void AddStartup(FakeWorld w)
        {
            var run = StartupList.RunCU; var lm = StartupList.RunLM; var lm32 = StartupList.RunLM32;
            var discord = LA + @"\Discord\Update.exe"; w.Signers[discord] = "Discord Inc."; w.Companies[discord] = "Discord Inc.";
            w.SetValue(run, "Discord", RegValue.S("\"" + discord + "\" --processStart Discord.exe"));
            var spot = AD + @"\Spotify\Spotify.exe"; w.Signers[spot] = "Spotify AB"; w.Companies[spot] = "Spotify Ltd";
            w.SetValue(run, "Spotify", RegValue.S("\"" + spot + "\" --autostart --minimized"));
            w.SetValue(StartupList.ApprovedRunCU, "Spotify", RegValue.B(StartupList.Value(false, Today.AddDays(-12).ToUniversalTime())));   // switched off in Task Manager
            var od = LA + @"\Microsoft\OneDrive\OneDrive.exe"; w.AddFile(od, 4000000); w.Signers[od] = "Microsoft Corporation"; w.Companies[od] = "Microsoft Corporation";
            w.SetValue(run, "OneDrive", RegValue.S("\"" + od + "\" /background"));
            var steam = PF86 + @"\Steam\steam.exe"; w.Signers[steam] = "Valve Corp."; w.Companies[steam] = "Valve Corporation";
            w.SetValue(lm32, "Steam", RegValue.S("\"" + steam + "\" -silent"));
            var sec = @"C:\Windows\System32\SecurityHealthSystray.exe"; w.AddFile(sec, 90000); w.Signers[sec] = "Microsoft Windows"; w.Companies[sec] = "Microsoft Corporation";
            w.SetValue(lm, "SecurityHealth", RegValue.X(@"%windir%\System32\SecurityHealthSystray.exe"));
            var rtk = @"C:\Windows\System32\RtkAudUService64.exe"; w.AddFile(rtk, 900000); w.Signers[rtk] = "Realtek Semiconductor Corp.";
            w.SetValue(lm, "RtkAudUService", RegValue.S("\"" + rtk + "\" -background"));
            var mb = PF + @"\Malwarebytes\Anti-Malware\mbamtray.exe"; w.AddFile(mb, 3000000); w.Signers[mb] = "Malwarebytes Inc"; w.Companies[mb] = "Malwarebytes";
            w.SetValue(lm, "Malwarebytes Tray", RegValue.S("\"" + mb + "\""));
            var fc = PF + @"\FACEIT AC\faceitclient.exe"; w.AddFile(fc, 3000000); w.Signers[fc] = "FACEIT Limited";
            w.SetValue(lm, "FACEIT", RegValue.S("\"" + fc + "\" -autostart"));
            var obs = PF + @"\obs-studio\bin\64bit\obs64.exe"; w.Signers[obs] = "OBS Project"; w.Companies[obs] = "OBS Project";
            w.SetValue(lm, "OBS Replay Buffer", RegValue.S("\"" + obs + "\" --startreplaybuffer --minimize-to-tray"));
            // the Startup folders
            var userSf = USM + @"\Startup"; var allSf = SM + @"\Startup";
            var notes = LP + @"\Hallow Notes\HallowNotes.exe"; w.Signers[notes] = "Hallow"; w.Companies[notes] = "Hallow";
            w.AddShortcut(userSf + @"\Hallow Notes.lnk", notes);
            w.AddShortcut(userSf + @"\Old sync tool.lnk", @"C:\Program Files\OldSync\oldsync.exe");
            w.AddFile(userSf + @"\desktop.ini", 200);
            var logi = PF + @"\LogiOptionsPlus\logioptionsplus_agent.exe"; w.AddFile(logi, 9000000); w.Signers[logi] = "Logitech Inc"; w.Companies[logi] = "Logitech";
            w.AddShortcut(allSf + @"\Logi Options+.lnk", logi);
            // tasks that start at sign-in
            var glimTask = w.Tasks.FirstOrDefault(t => t.Path == @"\Glimmer Photo Update"); if (glimTask != null) glimTask.AtLogon = true;
            w.Signers[PF + @"\Glimmer Labs\Glimmer Photo\GlimmerUpdate.exe"] = "Glimmer Labs Ltd"; w.Companies[PF + @"\Glimmer Labs\Glimmer Photo\GlimmerUpdate.exe"] = "Glimmer Labs Ltd";
            w.Tasks.Add(new TaskInfo { Path = @"\Riot Vanguard\vgtray", Command = PF + @"\Riot Vanguard\vgtray.exe", Enabled = true, AtLogon = true });
            w.AddFile(PF + @"\Riot Vanguard\vgtray.exe", 4000000);
            w.AddFile(@"C:\Windows\System32\wpcmon.exe", 300000); w.Signers[@"C:\Windows\System32\wpcmon.exe"] = "Microsoft Windows"; w.Companies[@"C:\Windows\System32\wpcmon.exe"] = "Microsoft Corporation";
            w.Tasks.Add(new TaskInfo { Path = @"\Microsoft\Windows\Shell\FamilySafetyMonitor", Command = @"%windir%\System32\wpcmon.exe", Enabled = true, AtLogon = true });
            w.Tasks.Add(new TaskInfo { Path = @"\Blender Asset Sync", Command = PF + @"\Blender Foundation\Blender 4.2\blender.exe", Arguments = "--background --python sync.py", Enabled = false, AtLogon = true });
        }

        // ---- v1.5: right-click menu handlers (dead and alive), browser profiles with extensions an app left, catalog-signed drivers and
        // the devices drivers were for. Kept out of Build() (as AddStartup) so the older tests' counts stay as they are.
        public const string GlimmerClipperHost = "com.glimmerlabs.clipper";
        // a Chrome-style extension id (32 letters a-p) for a made-up name
        public static string ExtId(string name)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(name)); var sb = new StringBuilder();
                for (int i = 0; i < 16; i++) { sb.Append((char)('a' + (h[i] >> 4))); sb.Append((char)('a' + (h[i] & 15))); }
                return sb.ToString();
            }
        }
        static string Q(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        public static void AddShellAndBrowsers(FakeWorld w)
        {
            // ---- shell extensions
            Action<string, string, string, string, string, RegValue> handler = (root, type, name, clsid, friendly, dll) =>
            {
                var hk = root + "\\" + type + @"\shellex\ContextMenuHandlers\" + name;
                if (clsid == name) w.AddKey(hk); else w.SetValue(hk, "", RegValue.S(clsid));
                if (dll == null) return;
                var view = root.IndexOf("WOW6432Node", StringComparison.OrdinalIgnoreCase) >= 0 ? @"HKLM\SOFTWARE\WOW6432Node\Classes\CLSID\" : root.StartsWith("HKCU") ? @"HKCU\Software\Classes\CLSID\" : @"HKLM\SOFTWARE\Classes\CLSID\";
                if (friendly != null) w.SetValue(view + clsid, "", RegValue.S(friendly));
                w.SetValue(view + clsid + @"\InprocServer32", "", dll); w.SetValue(view + clsid + @"\InprocServer32", "ThreadingModel", RegValue.S("Apartment"));
            };
            const string LM = @"HKLM\SOFTWARE\Classes", CU = @"HKCU\Software\Classes", W32 = @"HKLM\SOFTWARE\WOW6432Node\Classes";
            handler(LM, "*", "NimbusZip", "{A1B2C3D4-0000-4000-8000-00000000A001}", "NimbusZip Shell Extension", RegValue.S(PF + @"\NimbusZip\nzshell64.dll"));             // its DLL is gone
            handler(LM, @"Directory\Background", "LumenPanel", "{A1B2C3D4-0000-4000-8000-00000000A002}", "Lumen Display Panel", RegValue.X(@"%ProgramFiles%\Lumen Display\lumenctx.dll"));   // gone (expand string)
            handler(W32, "*", "OldPdfTool", "{A1B2C3D4-0000-4000-8000-00000000A003}", "Old PDF Tool", RegValue.S(PF86 + @"\OldPdf\pdfshell.dll"));                          // gone (32-bit apps)
            handler(CU, "Directory", "{A1B2C3D4-0000-4000-8000-00000000A004}", "{A1B2C3D4-0000-4000-8000-00000000A004}", null, null);                                      // nothing registered for it
            handler(LM, "*", "7-Zip", "{23170F69-40C1-278A-1000-000100020000}", "7-Zip Shell Extension", RegValue.S(PF + @"\7-Zip\7-zip.dll")); w.AddFile(PF + @"\7-Zip\7-zip.dll", 90000);   // works
            handler(LM, "*", "Sharing", "{f81e9010-6ea4-11ce-a7ff-00aa003ca9f6}", null, RegValue.X(@"%SystemRoot%\system32\ntshrui.dll"));                                     // Windows' own (never)
            handler(LM, "*", "ANotepad++64", "{B298D29A-A6ED-11DE-BA8C-A68E55D89593}", "ShellHandler for Notepad++ (64 bit)", RegValue.S(PF + @"\Notepad++\NppShell.dll"));   // missing, its app still installed
            var gdir = PF + @"\Glimmer Labs\Glimmer Photo";
            handler(LM, "*", "GlimmerEdit", "{A1B2C3D4-0000-4000-8000-00000000A005}", "Edit with Glimmer Photo", RegValue.S(gdir + @"\GlimmerShell.dll")); w.AddFile(gdir + @"\GlimmerShell.dll", 400000);   // a Glimmer leftover

            // ---- browsers
            Func<string, string, int, string, string> chromeExt = (id, name, loc, ver) => Q(id) + ":{\"location\":" + loc + ",\"path\":" + Q(id + "\\" + ver + "_0") + (name == null ? "" : ",\"manifest\":{\"name\":" + Q(name) + ",\"version\":" + Q(ver) + ",\"default_locale\":\"en\"}") + "}";
            Action<string, string> text = (path, body) => { w.AddFile(path, body.Length); w.Texts[path] = body; };
            var cud = LA + @"\Google\Chrome\User Data"; w.AddDir(cud);
            text(cud + @"\Local State", "{\"profile\":{\"info_cache\":{\"Default\":{\"name\":\"Personal\"},\"Profile 1\":{\"name\":\"Work\"}}}}");
            string nimbus = ExtId("Nimbus VPN Proxy"), blue = ExtId("BlueStacks Web Helper"), clip = ExtId("Glimmer Photo Clipper"), calm = ExtId("Calm Blocker"), pdf = ExtId("Chrome PDF Viewer"), sync = ExtId("PhotoSync Bridge");
            text(cud + @"\Default\Preferences", "{\"extensions\":{\"settings\":{" + string.Join(",", new[] { chromeExt(calm, "Calm Blocker", 1, "1.62.0"), chromeExt(pdf, "Chrome PDF Viewer", 5, "1"), chromeExt(clip, "__MSG_appName__", 1, "2.1.0") }) + "}},\"browser\":{\"has_seen_welcome_page\":true}}");
            text(cud + @"\Default\Secure Preferences", "{\"extensions\":{\"settings\":{" + string.Join(",", new[] { chromeExt(nimbus, "Nimbus VPN Proxy", 3, "4.0.2"), chromeExt(blue, "BlueStacks Web Helper", 3, "1.3"), chromeExt(sync, null, 1, "0.9.4") }) + "}}}");
            text(cud + @"\Default\Extensions\" + clip + @"\2.1.0_0\_locales\en\messages.json", "{\"appName\":{\"message\":\"Glimmer Photo Clipper\",\"description\":\"name\"}}");
            text(cud + @"\Default\Extensions\" + sync + @"\0.9.4_0\manifest.json", "{\"name\":\"PhotoSync Bridge\",\"version\":\"0.9.4\",\"manifest_version\":3}");
            text(cud + @"\Profile 1\Preferences", "{\"extensions\":{\"settings\":{" + chromeExt(calm, "Calm Blocker", 1, "1.62.0") + "}}}");
            w.SetValue(@"HKLM\SOFTWARE\WOW6432Node\Google\Chrome\Extensions\" + blue, "path", RegValue.S(PF + @"\BlueStacks_nxt\ext\helper.crx")); w.SetValue(@"HKLM\SOFTWARE\WOW6432Node\Google\Chrome\Extensions\" + blue, "version", RegValue.S("1.3"));
            w.AddFile(PF + @"\BlueStacks_nxt\ext\helper.crx", 300000);
            // native helpers: Glimmer's (in its folder - works while it's installed), PhotoSync's (its program is gone)
            w.SetValue(@"HKCU\Software\Google\Chrome\NativeMessagingHosts\" + GlimmerClipperHost, "", RegValue.S(gdir + @"\clipper-host.json"));
            text(gdir + @"\clipper-host.json", "{\"name\":\"" + GlimmerClipperHost + "\",\"description\":\"Glimmer clipper\",\"path\":\"clipper-host.exe\",\"type\":\"stdio\",\"allowed_origins\":[\"chrome-extension://" + clip + "/\"]}");
            w.AddFile(gdir + @"\clipper-host.exe", 800000);
            w.SetValue(@"HKCU\Software\Google\Chrome\NativeMessagingHosts\com.photosync.bridge", "", RegValue.S(LA + @"\PhotoSync\host.json"));
            text(LA + @"\PhotoSync\host.json", "{\"name\":\"com.photosync.bridge\",\"path\":" + Q(LA + @"\PhotoSync\bridge.exe") + ",\"type\":\"stdio\",\"allowed_origins\":[\"chrome-extension://" + sync + "/\"]}");
            w.SetValue(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe", "", RegValue.S(PF + @"\Google\Chrome\Application\chrome.exe")); w.AddFile(PF + @"\Google\Chrome\Application\chrome.exe", 3000000);
            // Edge: a coupon add-on an app put there from a file that's gone
            var eud = LA + @"\Microsoft\Edge\User Data"; w.AddDir(eud);
            var coupon = ExtId("ShopSmart Coupons");
            text(eud + @"\Default\Preferences", "{\"extensions\":{\"settings\":{" + chromeExt(coupon, "ShopSmart Coupons", 3, "7.1") + "}}}");
            w.SetValue(@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Edge\Extensions\" + coupon, "path", RegValue.S(PF86 + @"\ShopSmart\coupons.crx"));
            w.AddFile(PF86 + @"\Microsoft\Edge\Application\msedge.exe", 3000000);
            // Firefox: an add-on an app registered (its registry value is gone), and the user's own
            var fp = AD + @"\Mozilla\Firefox\Profiles\k3v9x2qa.default-release";
            text(fp + @"\extensions.json", "{\"schemaVersion\":36,\"addons\":[" +
                "{\"id\":\"nimbus@nimbusvpn.example\",\"type\":\"extension\",\"location\":\"winreg-app-global\",\"version\":\"3.2\",\"active\":true,\"defaultLocale\":{\"name\":\"Nimbus VPN for Firefox\"}}," +
                "{\"id\":\"calm@blocker.example\",\"type\":\"extension\",\"location\":\"app-profile\",\"version\":\"1.62.0\",\"active\":true,\"defaultLocale\":{\"name\":\"Calm Blocker\"}}," +
                "{\"id\":\"formautofill@mozilla.org\",\"type\":\"extension\",\"location\":\"app-builtin\",\"version\":\"1.0\",\"active\":true,\"defaultLocale\":{\"name\":\"Form Autofill\"}}," +
                "{\"id\":\"default-theme@mozilla.org\",\"type\":\"theme\",\"location\":\"app-builtin\",\"version\":\"1.4\"}]}");
        }
        public static void AddDrivers15(FakeWorld w)
        {
            var drv = @"C:\Windows\System32\drivers\";
            Action<string, string, string, string> sys = (name, display, catSigner, company) =>
            {
                w.AddFile(drv + name + ".sys", 50000);
                w.Services.Add(new ServiceInfo { Name = name, DisplayName = display, ImagePath = @"\SystemRoot\System32\drivers\" + name + ".sys", Type = 1, Start = 3 });
                if (catSigner != null) w.CatalogSigners[drv + name + ".sys"] = catSigner;
                if (company != null) w.Companies[drv + name + ".sys"] = company;
                var sk = @"HKLM\SYSTEM\CurrentControlSet\Services\" + name; w.SetValue(sk, "ImagePath", RegValue.X(@"\SystemRoot\System32\drivers\" + name + ".sys")); w.SetValue(sk, "Type", RegValue.D(1)); w.SetValue(sk, "Start", RegValue.D(3));
            };
            sys("pulsefx", "Pulse Studio Audio Effects", "Pulse Acoustics Inc.", null);                                  // catalog-signed by its maker (no app): shown
            sys("aurorargb", "Aurora RGB Controller", "Microsoft Windows Hardware Compatibility Publisher", null);       // catalog-signed by Microsoft for its maker (the package's provider): shown
            sys("kbdinbox", "Keyboard Class Helper", "Microsoft Windows", "Microsoft Corporation");                     // Windows' own (catalog): never shown
            // the devices they were for (Plug and Play: seen before, not connected now) and the driver packages' Class keys
            const string E = @"HKLM\SYSTEM\CurrentControlSet\Enum\", CK = @"HKLM\SYSTEM\CurrentControlSet\Control\Class\";
            var pk = E + @"USB\VID_1A2B&PID_0042\5&2c1f0a&0&3";
            w.SetValue(pk, "Service", RegValue.S("pulsefx")); w.SetValue(pk, "DeviceDesc", RegValue.S("@oem57.inf,%pulse.desc%;Pulse Studio USB Headset")); w.SetValue(pk, "Class", RegValue.S("MEDIA"));
            w.SetValue(pk, "Driver", RegValue.S(@"{4d36e96c-e325-11ce-bfc1-08002be10318}\0007"));
            w.SetValue(CK + @"{4d36e96c-e325-11ce-bfc1-08002be10318}\0007", "ProviderName", RegValue.S("Pulse Acoustics")); w.SetValue(CK + @"{4d36e96c-e325-11ce-bfc1-08002be10318}\0007", "InfPath", RegValue.S("oem57.inf"));
            var ak = E + @"ROOT\AURORA_RGB\0000";
            w.SetValue(ak, "Service", RegValue.S("aurorargb")); w.SetValue(ak, "Class", RegValue.S("System")); w.SetValue(ak, "Driver", RegValue.S(@"{4d36e97d-e325-11ce-bfc1-08002be10318}\0042"));
            w.SetValue(CK + @"{4d36e97d-e325-11ce-bfc1-08002be10318}\0042", "ProviderName", RegValue.S("Aurora Lighting")); w.SetValue(CK + @"{4d36e97d-e325-11ce-bfc1-08002be10318}\0042", "DriverDesc", RegValue.S("Aurora RGB Lighting Controller"));
            w.SetValue(CK + @"{4d36e97d-e325-11ce-bfc1-08002be10318}\0042", "InfPath", RegValue.S("oem63.inf"));
            var ck = E + @"HID\VID_2F1E&PID_0090&MI_01\7&1b2c3d4&0&0000";
            w.SetValue(ck, "Service", RegValue.S("corvidhid")); w.SetValue(ck, "FriendlyName", RegValue.S("Corvid K90 Macro Keypad")); w.SetValue(ck, "Class", RegValue.S("Keyboard"));
            // a driver with no device: the INF that copies it says what it's for
            var inf = "; Nimbus VPN network filter\r\n[Version]\r\nSignature = \"$WINDOWS NT$\"\r\nClass = NetService\r\nProvider = %Nimbus%\r\nDriverVer = 05/02/2025,3.4.0.0\r\n\r\n" +
                "[Manufacturer]\r\n%Nimbus% = Nimbus, NTamd64\r\n\r\n[Nimbus.NTamd64]\r\n%NimbusFlt.Desc% = Install, nimbus_flt ; the filter\r\n\r\n[SourceDisksFiles]\r\nnimbusflt.sys = 1\r\n\r\n" +
                "[Strings]\r\nNimbus = \"Nimbus Networks\"\r\nNimbusFlt.Desc = \"Nimbus VPN Network Filter (NDIS)\"\r\n";
            w.AddFile(@"C:\Windows\INF\oem12.inf", inf.Length); w.Texts[@"C:\Windows\INF\oem12.inf"] = inf;
            w.AddFile(@"C:\Windows\INF\oem3.inf", 100); w.Texts[@"C:\Windows\INF\oem3.inf"] = "[Version]\r\nClass=Printer\r\n[SourceDisksFiles]\r\nprinter.dll=1\r\n";
        }
    }
}
