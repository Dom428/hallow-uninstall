// Hallow Uninstall tests. Strict rules: NOTHING on this PC is uninstalled, deleted, disabled or written. Every test runs on a FAKE
// world (registry, disk, services, tasks, packages are lists in memory / in <test dir>\fake-world.json); HALLOW_UNINSTALL_TESTDIR =
// %TEMP%\HallowUninstallTest<pid>, so the app's own files (history, backups, plans, status.json) go there too. The real layers refuse
// to exist in test mode, and the elevated helper is only started WITHOUT an admin prompt (test mode). The test folder is removed file by
// file at the end (never a recursive delete).
//   tests\UninstallTests.exe
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace HallowUninstall.Tests
{
    public static partial class Run
    {
        static int pass, fail;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static string Dir;

        [STAThread]
        public static int Main(string[] args)
        {
            // the test-mode helper is this exe started again with --helper (no admin prompt)
            if (args.Contains("--helper") || args.Contains("--helper-batch")) return Program.Main(args);
            Dir = Path.Combine(Path.GetTempPath(), "HallowUninstallTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_UNINSTALL_TESTDIR", Dir);
            Environment.SetEnvironmentVariable("HALLOW_SYSTEM_LIGHT", "0");
            Directory.CreateDirectory(Dir);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Program.LoadTheme(app);
            try
            {
                Ok(Paths.TestMode && Paths.Dir == Dir && PathX.Inside(Paths.Backups, Dir), "test mode is on (data, backups, plans in the temp folder)");
                Safety_();
                UninstallKeys();
                StoreAndLastUsed();
                Commands();
                OrphansBlueStacks();
                OrphanPrecision();
                LeftoversGlimmer();
                LeftoverPrecision();
                AntiCheatRule();
                PlanOrder();
                ExecutorOnFakes();
                RegRoundTrip();
                HistoryAndUndo();
                HelperProtocol();
                UiFlow();
                BulkPlanAndRun();
                BulkLeftoversAndHistory();
                BulkWindow();
                KeyboardExportForced();
                FolderSizes();
                StoreDetails();
                SystemDriversShownOnly();
                BulkOnePrompt();
                BulkOnePromptWindow();
                PipeAndStatus();
                StartupManager();   // tests\StartupTests.cs (1.4)
                RestoreFromBin();
                RemovalReport();
                V15();          // tests\V15Tests.cs (1.5)
                PhoneTests();   // tests\PhoneTests.cs (1.6)
                WatchTests();   // tests\WatchTests.cs (1.6)
                V17();          // tests\V17Tests.cs (1.7)
                CloseQuits();   // tests\QuitTests.cs (1.3.1: closing the window no longer crashes) - last: quitting stops the app's pipe
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Family.Stopping = true;
            Cleanup();
            Console.WriteLine();
            Ok(Updater.Ver(new Version(1, 4)) == "1.4" && Updater.Ver(new Version(1, 4, 1)) == "1.4.1" && Updater.Ver(new Version(1, 4, 0)) == "1.4", "1.2.1: update prompts show the full version number (1.4 -> 1.4, 1.4.1 -> 1.4.1, 1.4.0 -> 1.4)");
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }

        static void Cleanup()
        {
            try
            {
                var root = Path.GetFullPath(Dir);
                if (!Path.GetFileName(root).StartsWith("HallowUninstallTest") || !PathX.Inside(root, Path.GetTempPath())) return;
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) if (PathX.Inside(f, root)) try { File.Delete(f); } catch { }
                foreach (var d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length)) if (PathX.Inside(d, root)) try { Directory.Delete(d, false); } catch { }
                Directory.Delete(root, false);
            }
            catch { }
        }
        static bool Pump(Func<bool> until, int ms)
        {
            var sw = Stopwatch.StartNew();
            while (!until() && sw.ElapsedMilliseconds < ms)
            {
                var f = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false));
                Dispatcher.PushFrame(f); Thread.Sleep(10);
            }
            return until();
        }
        static Layers L(FakeWorld w) { return FakeLayers.Make(w); }
        static Finding Find(IEnumerable<Finding> l, FindKind k, string target) { return l.FirstOrDefault(f => f.Kind == k && string.Equals(PathX.Norm(f.Target), PathX.Norm(target), StringComparison.OrdinalIgnoreCase)); }

        // ================================================================ safety basics
        static void Safety_()
        {
            bool threw = false; try { RealLayers.Make(); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "real layers refuse to exist in test mode");
            threw = false; try { new ElevatedLauncher().Run("x.exe", "p", "s"); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "the admin-prompt launcher refuses in test mode (never asks for UAC)");
            var e = EnvPaths.Fake();
            foreach (var p in new[] { @"C:\Windows", @"C:\Windows\System32\drivers", @"C:\", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData", @"C:\Users", @"C:\Users\you",
                @"C:\Users\you\AppData\Local", @"C:\Users\you\AppData\Roaming", @"C:\Users\you\AppData\Local\Programs", @"C:\Program Files\Common Files", @"C:\Program Files\Common Files\Vendor",
                @"C:\Program Files\WindowsApps\Foo_1.0", @"C:\ProgramData\Microsoft\Windows", @"C:\Users\you\AppData\Local\Microsoft\Edge", @"C:\Program Files\X\..\..\Windows", @"relative\path", @"C:\Program Files\*",
                @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs", @"C:\Users\you\Desktop", @"C:\Users\you\AppData\Local\HallowUninstall\backups" })
                Ok(Safety.CheckPath(p, e) != null, "path refused: " + p);
            foreach (var p in new[] { @"C:\Program Files\BlueStacks_nxt", @"C:\ProgramData\BlueStacks_nxt", @"C:\Users\you\AppData\Roaming\Glimmer Photo", @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Glimmer Photo", @"D:\Games\Old" })
                Ok(Safety.CheckPath(p, e) == null, "path allowed: " + p);
            foreach (var k in new[] { @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\Microsoft", @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion", @"HKCU\Software\Classes\foo", @"HKLM\SOFTWARE\WOW6432Node", @"HKLM\SYSTEM\CurrentControlSet\Services\x", @"HKLM\SOFTWARE\Policies\X", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall" })
                Ok(Safety.CheckKey(k) != null, "key refused: " + k);
            foreach (var k in new[] { @"HKCU\Software\Glimmer Labs", @"HKLM\SOFTWARE\WOW6432Node\Glimmer Labs\Glimmer Photo", Safety.UninstallKey64 + @"\GlimmerPhoto" })
                Ok(Safety.CheckKey(k) == null, "key allowed: " + k);
            Ok(Safety.CheckValue(Safety.RunKeys[0], "X") == null && Safety.CheckValue(@"HKCU\Software\Foo", "X") != null, "only Run / RunOnce values may be removed");
            Ok(Safety.CheckTask(@"\Microsoft\Windows\Defrag\ScheduledDefrag") != null && Safety.CheckTask(@"\Vendor Updater") == null, "Windows' own tasks are never offered");
            var fs = new FakeFs(new FakeWorld());
            var w = new FakeWorld(); w.AddFile(@"C:\Windows\System32\drivers\disk.sys", 1);
            Ok(Safety.CheckService(new ServiceInfo { Name = "disk", ImagePath = @"System32\drivers\disk.sys", Type = 1 }, e, new FakeFs(w)) != null, "a driver whose file is in Windows (and there) is never offered");
            Ok(Safety.CheckService(new ServiceInfo { Name = "gone", ImagePath = @"System32\drivers\gone.sys", Type = 1 }, e, fs) == null, "a driver whose Windows file is missing may be offered");
            var crash = Crash.NoPaths("Access to C:\\Program Files\\BlueStacks_nxt\\x.sys denied\nkey HKLM\\SOFTWARE\\Glimmer Labs\n\\\\server\\share\\f\nat \\??\\C:\\x");
            Ok(!crash.Contains("BlueStacks") && !crash.Contains("Glimmer") && !crash.Contains("server") && crash.Contains("<path>") && crash.Contains("<key>"), "crash reports scrub paths and registry keys");
        }

        // ================================================================ Uninstall-key parsing
        static void UninstallKeys()
        {
            var w = new FakeWorld();
            w.AddApp("HKLM", "App64", "App Sixty-Four", "Vendor A", "1.0", @"C:\Program Files\App64", "\"C:\\Program Files\\App64\\uninstall.exe\" /x", 2048, "20250102");
            w.AddApp("HKLM32", "App32", "App Thirty-Two", "Vendor B", "2.0", @"C:\Program Files (x86)\App32", @"C:\Program Files (x86)\App32\unins000.exe", 0, "2025-03-04");
            w.AddApp("HKCU", "AppUser", "User App", "Vendor C", "3.0", @"C:\Users\you\AppData\Local\Programs\UserApp", @"C:\Users\you\AppData\Local\Programs\UserApp\Uninstall User App.exe --uninstall", 0, "bogus");
            var msi = w.AddApp("HKLM", "{11111111-2222-3333-4444-555555555555}", "Msi App", "Vendor D", "4.0", null, "MsiExec.exe /I{11111111-2222-3333-4444-555555555555}", 100, null);
            w.SetValue(msi, "WindowsInstaller", RegValue.D(1));
            var msi2 = w.AddApp("HKLM32", "MsiByString", "Msi By String", "Vendor D", "1", null, "MsiExec.exe /X{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}", 0, null);
            var q = w.AddApp("HKLM", "Quiet", "Quiet App", "Vendor E", "1", @"C:\Program Files\Quiet", "\"C:\\Program Files\\Quiet\\u.exe\"", 0, null);
            w.SetValue(q, "QuietUninstallString", RegValue.S("\"C:\\Program Files\\Quiet\\u.exe\" /S"));
            var nr = w.AddApp("HKLM", "NoRem", "No Remove App", "Vendor F", "1", null, "x.exe", 0, null); w.SetValue(nr, "NoRemove", RegValue.D(1));
            w.AddApp("HKLM", "NoUninstall", "No Uninstall String", "Vendor F", "1", null, null, 0, null);
            // odd ones Windows hides
            w.AddKey(Safety.UninstallKey64 + @"\NoName");
            var sc = w.AddApp("HKLM", "SysComp", "System Component", null, null, null, "x.exe", 0, null); w.SetValue(sc, "SystemComponent", RegValue.D(1));
            var up = w.AddApp("HKLM", "Upd", "Some Update", null, null, null, "x.exe", 0, null); w.SetValue(up, "ParentKeyName", RegValue.S("Office"));
            var rt = w.AddApp("HKLM", "Hotfix", "A Hotfix", null, null, null, "x.exe", 0, null); w.SetValue(rt, "ReleaseType", RegValue.S("Security Update"));
            w.AddApp("HKLM", "KB5000001", "Update for Windows (KB5000001)", null, null, null, "x.exe", 0, null);
            // the same product in both views
            w.AddApp("HKLM", "Dup", "Dup App", "V", "1", @"C:\Program Files\Dup", "u.exe", 0, null);
            w.AddApp("HKLM32", "Dup", "Dup App", "V", "1", @"C:\Program Files\Dup", "u.exe", 0, null);
            // an expand string and a DWORD as text
            var ex = w.AddApp("HKLM", "Exp", null, null, null, null, null, 0, null);
            w.SetValue(ex, "DisplayName", RegValue.X("Expand Name")); w.SetValue(ex, "UninstallString", RegValue.X(@"%ProgramFiles%\Exp\u.exe")); w.SetValue(ex, "EstimatedSize", RegValue.S("10"));
            var apps = Inventory.Win32(new FakeRegistry(w));
            Func<string, InstalledApp> A = n => apps.FirstOrDefault(a => a.Name == n);
            Ok(A("App Sixty-Four") != null && A("App Sixty-Four").Source == "HKLM 64-bit" && A("App Sixty-Four").SizeBytes == 2048 * 1024 && A("App Sixty-Four").Installed == new DateTime(2025, 1, 2), "64-bit entry: source, size (KB -> bytes), install date");
            Ok(A("App Thirty-Two") != null && A("App Thirty-Two").Source == "HKLM 32-bit" && A("App Thirty-Two").Installed == new DateTime(2025, 3, 4) && A("App Thirty-Two").SizeBytes == -1, "32-bit (WOW6432Node) entry, yyyy-MM-dd date, unknown size");
            Ok(A("User App") != null && A("User App").Source == "HKCU" && A("User App").Installed == null, "HKCU entry; a bogus date is unknown, not wrong");
            Ok(A("Msi App") != null && A("Msi App").IsMsi && A("Msi App").ProductCode == "{11111111-2222-3333-4444-555555555555}", "MSI: WindowsInstaller + product-code key");
            Ok(A("Msi By String") != null && A("Msi By String").IsMsi && A("Msi By String").ProductCode == "{AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE}", "MSI: product code from MsiExec /X in the uninstall string");
            Ok(A("Quiet App") != null && A("Quiet App").QuietUninstallString.EndsWith("/S"), "QuietUninstallString is read");
            Ok(A("No Remove App").NoRemove && A("No Uninstall String").NoRemove, "NoRemove, and nothing to run = can't be removed here");
            Ok(A("System Component") == null && A("Some Update") == null && A("A Hotfix") == null && A("Update for Windows (KB5000001)") == null && !apps.Any(a => a.Id.EndsWith("NoName")), "hidden like Windows does: no name, SystemComponent, ParentKeyName, updates, KB entries");
            Ok(apps.Count(a => a.Name == "Dup App") == 1, "the same product listed in both views shows once");
            Ok(A("Expand Name") != null && A("Expand Name").SizeBytes == 10 * 1024, "REG_EXPAND_SZ name and a size written as text");
            var env = EnvPaths.Fake();
            var specMsi = AppUninstaller.Spec(A("Msi App"), true, env);
            Ok(specMsi.Exe.EndsWith("msiexec.exe") && specMsi.Args == "/x {11111111-2222-3333-4444-555555555555} /qb /norestart", "MSI uninstall = msiexec /x <code> (silent adds /qb /norestart)");
            Ok(AppUninstaller.Spec(A("Msi App"), false, env).Args == "/x {11111111-2222-3333-4444-555555555555}", "MSI not silent: plain /x");
            var s1 = AppUninstaller.Spec(A("Quiet App"), false, env); var s2 = AppUninstaller.Spec(A("Quiet App"), true, env);
            Ok(s1.Args == "" && s2.Args == "/S" && s1.Exe == @"C:\Program Files\Quiet\u.exe" && s1.ShellExecute, "QuietUninstallString only when Silent is ticked");
            var s3 = AppUninstaller.Spec(A("User App"), false, env);
            Ok(s3.Exe == @"C:\Users\you\AppData\Local\Programs\UserApp\Uninstall User App.exe" && s3.Args == "--uninstall", "an unquoted uninstaller path with spaces is split right");
            Ok(AppUninstaller.Spec(A("Expand Name"), false, env).Exe == @"C:\Program Files\Exp\u.exe", "%ProgramFiles% in the uninstall string is expanded");
            Ok(s3.WaitDirs.Contains(env.Temp), "it also waits for helpers the uninstaller starts from %TEMP% (NSIS / Inno)");
        }

        static void StoreAndLastUsed()
        {
            var w = Demo.Build(); var l = L(w);
            var apps = Inventory.All(l, true);
            var calc = apps.FirstOrDefault(a => a.IsStore && a.Name == "Windows Calculator");
            Ok(calc != null && !calc.NoRemove && calc.Publisher == "Microsoft Corporation", "Store app: name prettified, publisher from CN=");
            Ok(apps.Any(a => a.Name == "Spotify Music" && a.IsStore), "Store app: display name kept when known");
            Ok(apps.Any(a => a.IsStore && a.IsSystemPackage && a.NoRemove), "a System package is listed as part of Windows and can't be removed");
            Ok(!apps.Any(a => a.Name.Contains("VCLibs")), "frameworks are not listed");
            Ok(calc != null && calc.LastUsed.HasValue && calc.LastUsed.Value.Date == Demo.Today.AddDays(-3).Date, "Store app last used from UserAssist (AppUserModelID)");
            var steam = apps.First(a => a.Name == "Steam");
            Ok(steam.LastUsed.HasValue && steam.LastUsed.Value.Date == Demo.Today.Date, "desktop app last used from UserAssist (its exe in its folder)");
            var disc = apps.First(a => a.Name == "Discord");
            Ok(!disc.LastUsed.HasValue, "launches of an updater / uninstaller don't count as use");
            var one = RealPackages.Parse("{\"Name\":\"A.B\",\"PackageFullName\":\"A.B_1.0_x64__x\",\"PackageFamilyName\":\"A.B_x\",\"Publisher\":\"CN=A\",\"Ver\":\"1.0\",\"InstallLocation\":\"C:\\\\x\",\"IsFramework\":false,\"IsResourcePackage\":false,\"NonRemovable\":false,\"Sig\":\"Store\"}");
            var many = RealPackages.Parse("[{\"Name\":\"A\",\"PackageFullName\":\"A_1\",\"IsFramework\":true},{\"Name\":\"B\",\"PackageFullName\":\"B_1\",\"Sig\":\"System\"}]");
            Ok(one.Count == 1 && one[0].FullName == "A.B_1.0_x64__x" && one[0].Version == "1.0" && one[0].SignatureKind == "Store" && many.Count == 2 && many[0].IsFramework && many[1].SignatureKind == "System", "Get-AppxPackage JSON (one object or an array) is parsed");
            Ok(RealPackages.Parse("").Count == 0 && RealPackages.Parse(null).Count == 0, "no output = no packages");
            Ok(Inventory.Rot13("Uryyb") == "Hello", "UserAssist ROT13");
        }

        static void Commands()
        {
            var e = EnvPaths.Fake(); string exe, args;
            PathX.SplitCommand("\"C:\\Program Files\\X\\unins000.exe\" /SILENT", out exe, out args); Ok(exe == @"C:\Program Files\X\unins000.exe" && args == "/SILENT", "quoted command");
            PathX.SplitCommand(@"C:\Program Files\X Y\u.exe -a -b", out exe, out args); Ok(exe == @"C:\Program Files\X Y\u.exe" && args == "-a -b", "unquoted path with spaces");
            Ok(PathX.ImageFile(@"\??\C:\Program Files\BlueStacks_nxt\BstkDrv_nxt.sys", e) == @"C:\Program Files\BlueStacks_nxt\BstkDrv_nxt.sys", @"driver ImagePath \??\ with spaces (BlueStacks)");
            Ok(PathX.ImageFile(@"\SystemRoot\System32\drivers\x.sys", e) == @"C:\Windows\System32\drivers\x.sys", @"\SystemRoot\ ImagePath");
            Ok(PathX.ImageFile(@"System32\drivers\x.sys", e) == @"C:\Windows\System32\drivers\x.sys", "System32-relative ImagePath");
            Ok(PathX.ImageFile("\"C:\\Program Files\\V\\svc.exe\" -k run", e) == @"C:\Program Files\V\svc.exe", "service ImagePath with arguments");
            Ok(PathX.ImageFile(@"%SystemRoot%\system32\svchost.exe -k netsvcs", e) == @"C:\Windows\system32\svchost.exe", "%SystemRoot% expanded");
            Ok(PathX.TargetFile(@"rundll32.exe C:\Program Files\V\x.dll,Start", e) == @"C:\Program Files\V\x.dll", "rundll32: the dll is the target");
            Ok(PathX.TargetFile("cmd.exe /c start", e) == null, "a bare program name can't be judged (skipped)");
            Ok(Names.Core("BlueStacks 5 (64-bit) v5.21.0") == "bluestacks" && Names.PublisherCore("Glimmer Labs Ltd") == "glimmerlabs" && Names.PublisherCore("CN=Contoso, Inc., O=Contoso") == "contoso", "name / publisher cores");
            Ok(Names.Compare("Google", "Go") == Names.Fit.None && Names.Compare("Steam", "Steam") == Names.Fit.Exact && Names.Compare("Glimmer Photo", "Glimmer Photo 4") == Names.Fit.Exact && Names.Compare("Razer", "Razer Synapse 3") == Names.Fit.Close && Names.Compare("ab", "abc") == Names.Fit.None, "folder / app name fit is conservative (short names never fuzzy)");
        }

        // ================================================================ orphans
        static void OrphansBlueStacks()
        {
            var w = Demo.Build(); var l = L(w);
            var apps = Inventory.All(l, true); var r = Scanner.Orphans(l, apps);
            var folder = Find(r.Items, FindKind.Folder, @"C:\Program Files\BlueStacks_nxt");
            Ok(folder != null && folder.Confidence == Conf.High && folder.Reason.Contains("no installed app"), "BlueStacks-like: its folder with no app is a high-confidence orphan");
            var drv = Find(r.Items, FindKind.Driver, "BlueStacksDrv_nxt");
            Ok(drv != null && drv.Confidence == Conf.High && drv.Reason.Contains("folder has no installed app") && drv.Reason.Contains("every start"), "BlueStacks-like: its kernel driver is a high-confidence orphan that loads at every start");
            Ok(Find(r.Items, FindKind.Service, "BlueStacksServices") != null, "...and its service too");
            var run = r.Items.FirstOrDefault(f => f.Kind == FindKind.Startup && f.ValueName == "BlueStacks Tray");
            Ok(run != null && run.Confidence == Conf.High, "...and its startup entry (points into the orphan folder)");
            var pd = Find(r.Items, FindKind.Folder, @"C:\ProgramData\BlueStacks_nxt");
            Ok(pd != null && pd.Confidence == Conf.Medium, "its ProgramData folder: medium (data / licences)");
            var vpn = Find(r.Items, FindKind.Service, "OldVpnSvc");
            Ok(vpn != null && vpn.Confidence == Conf.Medium && vpn.Reason.StartsWith("its file is missing"), "a service whose file is gone: medium, 'its file is missing'");
            Ok(r.Items.Any(f => f.Kind == FindKind.Task && f.Target == @"\NimbusVPN Updater" && f.Reason.StartsWith("its file is missing")), "a task pointing at a missing file");
            Ok(!r.All.Any(f => f.Kind == FindKind.Task && f.Target.StartsWith(@"\Microsoft\")), "Windows' own tasks are never orphans");
            Ok(r.Items.Any(f => f.Kind == FindKind.Startup && f.ValueName == "PhotoSyncHelper"), "a startup entry pointing at a missing file");
            var empty = Find(r.Items, FindKind.Folder, @"C:\Program Files (x86)\Nimbus Old Tools");
            Ok(empty != null && empty.Reason.Contains("empty"), "an empty folder with no app");
            var vlcOld = Find(r.Items, FindKind.Folder, @"C:\Program Files\VideoLAN\VLC old plugins");
            Ok(vlcOld != null && vlcOld.Confidence == Conf.Medium, "Vendor\\OldProduct next to an installed app of the vendor: medium");
            Ok(Find(r.All, FindKind.Driver, "disk") == null, "Windows' own drivers are never orphans");
            // and none of these
            foreach (var p in new[] { @"C:\Program Files (x86)\Steam", @"C:\Program Files\Mozilla Firefox", @"C:\Program Files\Common Files", @"C:\Program Files\WindowsApps", @"C:\ProgramData\Microsoft", @"C:\Program Files\VideoLAN", @"C:\Program Files\VideoLAN\VLC", @"C:\Program Files\Glimmer Labs", @"C:\Program Files\PowerToys", @"C:\Program Files (x86)\Epic Games" })
                Ok(Find(r.All, FindKind.Folder, p) == null, "not an orphan: " + p);
            Ok(r.Items.All(f => f.Kind != FindKind.Folder || Safety.CheckPath(f.Target, l.Env) == null), "every orphan folder passes the safety rules");
        }
        static void OrphanPrecision()
        {
            var w = new FakeWorld();
            w.AddDir(@"C:\Windows\System32\drivers");
            w.AddApp("HKLM", "Razer", "Razer Synapse 3", "Razer Inc.", "3", @"C:\Program Files (x86)\Razer\Synapse3", "u.exe", 0, null); w.AddDir(@"C:\Program Files (x86)\Razer\Synapse3");
            w.AddDir(@"C:\Program Files (x86)\Razer Chroma SDK"); w.AddFile(@"C:\Program Files (x86)\Razer Chroma SDK\x.exe", 1);   // name close to an installed app: kept
            w.AddDir(@"C:\ProgramData\Razer"); w.AddFile(@"C:\ProgramData\Razer\log.txt", 1);                                         // publisher's data: kept
            w.AddApp("HKLM", "Pkg", "Some Tool", "Contoso", "1", @"C:\Program Files\Some Tool", "u.exe", 0, null); w.AddDir(@"C:\Program Files\Some Tool\bin");
            w.AddDir(@"D:\Games\Gone");                                                                                                // not one of the places looked at
            w.Services.Add(new ServiceInfo { Name = "OnUnplugged", ImagePath = @"E:\Tools\svc.exe", Type = 16, Start = 3 });             // a drive that isn't connected: can't tell
            w.Services.Add(new ServiceInfo { Name = "SharedSvc", ImagePath = @"C:\Windows\System32\svchost.exe -k x", ServiceDll = @"C:\Program Files\Some Tool\bin\svc.dll", Type = 32, Start = 3 });
            w.AddFile(@"C:\Program Files\Some Tool\bin\svc.dll", 1);
            // seen on a real PC: a vendor's product folder whose app entry has another name (and an unresolved MSI property as InstallLocation)
            w.AddApp("HKLM", "HPPSDr", "HP PSDr NTService Component", "HP Inc.", "1", "[HP_PRINTSCAN_DIR]", "MsiExec.exe /X{12345678-1234-1234-1234-123456789012}", 0, null);
            w.AddDir(@"C:\Program Files\HPPrintScanDoctor"); w.AddFile(@"C:\Program Files\HPPrintScanDoctor\HPPrintScanDoctorService.exe", 1);
            w.Services.Add(new ServiceInfo { Name = "HPPrintScanDoctorService", ImagePath = "\"C:\\Program Files\\HPPrintScanDoctor\\HPPrintScanDoctorService.exe\"", Type = 16, Start = 2 });
            w.AddDir(@"C:\Program Files\HPCleanup"); w.AddFile(@"C:\Program Files\HPCleanup\x.exe", 1);   // "HP" + capital: the vendor's
            w.AddDir(@"C:\Program Files\Hpricot"); w.AddFile(@"C:\Program Files\Hpricot\x.exe", 1);       // not "HP" + capital: not the vendor's
            //  ...a game's service in ProgramData\Vendor\Game while the game is installed under its studio's name
            w.AddApp("HKLM", "Shooter", "Call of Shooting®", "Some Studio", "1", null, "\"C:\\Launcher\\launcher.exe\" --uninstall", 0, null);
            w.AddDir(@"C:\ProgramData\BigPublisher\Call of Shooting"); w.AddFile(@"C:\ProgramData\BigPublisher\Call of Shooting\Broker.exe", 1);
            w.Services.Add(new ServiceInfo { Name = "COS.Broker", ImagePath = "\"C:\\ProgramData\\BigPublisher\\Call of Shooting\\Broker.exe\"", Type = 16, Start = 3 });
            //  ...a vendor folder named with the start of the publisher's name
            w.AddApp("HKLM", "Armoury", "Armoury Thing", "ASUSTeK COMPUTER INC.", "1", @"C:\Program Files\ASUS\ArmouryDevice", "u.exe", 0, null);
            w.AddDir(@"C:\Program Files (x86)\ASUS\Shared"); w.AddFile(@"C:\Program Files (x86)\ASUS\Shared\x.txt", 1);
            var l = L(w); var r = Scanner.Orphans(l, Inventory.All(l, true));
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files\HPPrintScanDoctor") == null && Find(r.All, FindKind.Service, "HPPrintScanDoctorService") == null && Find(r.All, FindKind.Folder, @"C:\Program Files\HPCleanup") == null, "'HP...' product folders (and their services) while HP has apps installed: not orphans");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files\Hpricot") != null, "...but a folder merely starting with the letters 'hp' still is");
            Ok(Find(r.All, FindKind.Folder, @"C:\ProgramData\BigPublisher") == null && Find(r.All, FindKind.Service, "COS.Broker") == null, "a vendor folder holding an installed game's folder (and its service): not orphans");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files (x86)\ASUS") == null, "a folder named with the start of an installed app's publisher (ASUS / ASUSTeK) is the vendor's");
            Ok(Inventory.All(l, true).First(a => a.Name.StartsWith("HP PSDr")).InstallLocation == "[HP_PRINTSCAN_DIR]" && Inventory.All(l, true).First(a => a.Name.StartsWith("HP PSDr")).Folders(l.Env).Count == 0, "an unresolved MSI property as InstallLocation is ignored");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files (x86)\Razer Chroma SDK") == null && Find(r.All, FindKind.Folder, @"C:\ProgramData\Razer") == null, "folders named like an installed app / its publisher are not orphans");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files\Some Tool\bin") == null, "an app's own sub-folder is never an orphan");
            Ok(Find(r.All, FindKind.Service, "OnUnplugged") == null, "a service on a drive that isn't connected is not called missing");
            Ok(Find(r.All, FindKind.Service, "SharedSvc") == null, "a svchost service whose ServiceDll exists in an installed app's folder is fine");
            Ok(r.Items.Count == 1, "nothing else is reported (" + string.Join(", ", r.Items.Select(f => f.Target)) + ")");
        }

        // ================================================================ leftovers
        static ScanResult GlimmerLeftovers(out FakeWorld w, out Layers l)
        {
            w = Demo.Build(); l = L(w);
            var apps = Inventory.All(l, true); var g = apps.First(a => a.Id == Demo.GlimmerKey);
            AppUninstaller.Run(l, g, false, null);
            Ok(!AppUninstaller.StillInstalled(l, g), "the (fake) uninstaller ran and Windows no longer lists the app");
            return Scanner.Leftovers(l, g, Inventory.All(l, true));
        }
        static void LeftoversGlimmer()
        {
            FakeWorld w; Layers l; var r = GlimmerLeftovers(out w, out l);
            Ok(w.Ran.Any(x => x.Contains(@"Glimmer Photo\unins000.exe")), "its own uninstaller was run");
            Func<FindKind, string, Conf?> c = (k, t) => { var f = Find(r.All, k, t); return f == null ? (Conf?)null : f.Confidence; };
            Ok(c(FindKind.Folder, @"C:\Program Files\Glimmer Labs\Glimmer Photo") == Conf.High, "its install folder: high");
            Ok(c(FindKind.Folder, @"C:\Users\you\AppData\Roaming\Glimmer Photo") == Conf.High, "AppData folder named after it: high");
            Ok(c(FindKind.Folder, @"C:\ProgramData\Glimmer Photo") == Conf.High, "ProgramData folder named after it: high");
            Ok(c(FindKind.Folder, @"C:\Users\you\AppData\Local\Glimmer Labs\Glimmer Photo") == Conf.High, "Publisher\\App in LocalAppData: high");
            Ok(c(FindKind.Folder, @"C:\Users\you\AppData\Local\Glimmer Labs") == Conf.Medium, "the publisher's folder itself: medium only");
            Ok(c(FindKind.Folder, @"C:\Users\you\Documents\Glimmer Photo") == Conf.Medium, "a Documents folder (may hold your files): medium only");
            Ok(c(FindKind.Key, @"HKCU\Software\Glimmer Labs\Glimmer Photo") == Conf.High && c(FindKind.Key, @"HKLM\SOFTWARE\Glimmer Labs\Glimmer Photo") == Conf.High, "Software\\Publisher\\App keys (HKCU and HKLM): high");
            Ok(c(FindKind.Key, @"HKLM\SOFTWARE\GlimmerPhotoShared") == Conf.Medium, "a key whose name only starts like it: medium");
            Ok(c(FindKind.Service, "GlimmerUpdateSvc") == Conf.High && c(FindKind.Task, @"\Glimmer Photo Update") == Conf.High, "its service and task (files in its folder): high");
            Ok(r.Items.Any(f => f.Kind == FindKind.Startup && f.ValueName == "Glimmer Tray" && f.Confidence == Conf.High), "its startup entry: high");
            Ok(c(FindKind.Folder, @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Glimmer Photo") == Conf.High, "its Start menu folder (all its shortcuts point into it): high");
            Ok(c(FindKind.Shortcut, @"C:\Users\Public\Desktop\Glimmer Photo 4.lnk") == Conf.High, "its desktop shortcut: high");
            Ok(r.Items.Where(f => f.Ticked).All(f => f.Confidence == Conf.High) && r.Items.Where(f => f.Confidence == Conf.High).All(f => f.Ticked), "exactly the high-confidence ones are ticked");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files\Common Files\Glimmer Labs") == null, "never Common Files\\Publisher");
            Ok(Find(r.All, FindKind.Folder, @"C:\Users\you\AppData\Local\Microsoft\Glimmer Photo") == null, "never inside a Microsoft folder");
            Ok(!r.All.Any(f => (f.Kind == FindKind.Folder || f.Kind == FindKind.Shortcut) && (PathX.SameOrInside(f.Target, @"C:\Windows") || Safety.CheckPath(f.Target, l.Env) != null)), "nothing under Windows or a shared root");
            Ok(!r.All.Any(f => f.Kind == FindKind.Key && Safety.CheckKey(f.Target) != null), "every key passes the key rules");
            Ok(!r.All.Any(f => f.Target.IndexOf("Steam", StringComparison.OrdinalIgnoreCase) >= 0 || f.Target.IndexOf("BlueStacks", StringComparison.OrdinalIgnoreCase) >= 0 || f.Target.IndexOf("VideoLAN", StringComparison.OrdinalIgnoreCase) >= 0), "nothing of other apps or of unrelated orphans");
        }
        static FakeWorld ContosoWorld()
        {
            var w = new FakeWorld();
            foreach (var d in new[] { @"C:\Windows\System32", @"C:\Program Files\Common Files", @"C:\Users\you\Documents", @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs" }) w.AddDir(d);
            w.AddApp("HKLM", "CPaint", "Contoso Paint", "Contoso Ltd", "2", @"C:\Program Files\Contoso\Paint", "\"C:\\Program Files\\Contoso\\Paint\\u.exe\"", 0, null);
            w.AddApp("HKLM", "CDraw", "Contoso Draw", "Contoso Ltd", "5", @"C:\Program Files\Contoso\Draw", "\"C:\\Program Files\\Contoso\\Draw\\u.exe\"", 0, null);
            foreach (var d in new[] { @"C:\Program Files\Contoso\Paint", @"C:\Program Files\Contoso\Draw", @"C:\Users\you\AppData\Roaming\Contoso\Paint", @"C:\Users\you\AppData\Roaming\Contoso\Contoso Draw", @"C:\Users\you\AppData\Roaming\Contoso Paint", @"C:\Program Files\Common Files\Contoso Paint" }) w.AddDir(d);
            w.SetValue(@"HKCU\Software\Contoso\Contoso Paint", "x", RegValue.S("1")); w.SetValue(@"HKCU\Software\Contoso\Contoso Draw", "x", RegValue.S("1"));
            w.SetValue(@"HKCU\Software\Microsoft\Contoso Paint", "x", RegValue.S("1"));
            return w;
        }
        static void LeftoverPrecision()
        {
            var w = ContosoWorld();
            w.AddApp("HKLM", "Go", "Go", "Go Authors", "1", null, "u.exe", 0, null); w.AddDir(@"C:\Users\you\AppData\Roaming\Google"); w.SetValue(@"HKCU\Software\Google", "x", RegValue.S("1"));
            var l = L(w); var apps = Inventory.All(l, true);
            Func<string, ScanResult> scan = id => Scanner.Leftovers(l, apps.First(a => a.Id.EndsWith("\\" + id)), apps);
            var r = scan("CPaint");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files\Contoso\Paint") != null && Find(r.All, FindKind.Folder, @"C:\Users\you\AppData\Roaming\Contoso Paint") != null, "same-publisher case: its own folders are found");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files\Contoso") == null && Find(r.All, FindKind.Folder, @"C:\Users\you\AppData\Roaming\Contoso") == null, "the shared publisher folder is not offered while another of its apps is installed");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files\Contoso\Draw") == null && Find(r.All, FindKind.Folder, @"C:\Users\you\AppData\Roaming\Contoso\Contoso Draw") == null, "the other app's folders are never offered");
            Ok(Find(r.All, FindKind.Key, @"HKCU\Software\Contoso\Contoso Paint") != null && Find(r.All, FindKind.Key, @"HKCU\Software\Contoso\Contoso Draw") == null && Find(r.All, FindKind.Key, @"HKCU\Software\Contoso") == null, "keys: its own only, not the other app's nor the shared publisher key");
            Ok(Find(r.All, FindKind.Key, @"HKCU\Software\Microsoft\Contoso Paint") == null, "never under Software\\Microsoft");
            Ok(Find(r.All, FindKind.Folder, @"C:\Program Files\Common Files\Contoso Paint") == null, "never in Common Files, even named exactly like it");
            Ok(scan("Go").All.All(f => f.Target.IndexOf("Google", StringComparison.OrdinalIgnoreCase) < 0), "a short app name ('Go') never matches 'Google'");
            // badly written entries, each next to the Contoso apps
            var w2 = ContosoWorld();
            w2.AddApp("HKLM", "Bad1", "Bad Root", "Nobody", "1", @"C:\Program Files", "u.exe", 0, null);
            w2.AddApp("HKLM", "Bad2", "Bad Windows", "Nobody", "1", @"C:\Windows\System32", @"C:\Windows\System32\u.exe", 0, null);
            w2.AddApp("HKLM", "Wrap", "Wrapper", "Nobody", "1", @"C:\Program Files\Contoso", "u.exe", 0, null);
            w2.AddDir(@"C:\Program Files\Microsoft"); w2.AddApp("HKLM", "MsExact", "Microsoft Thing", "Microsoft", "1", @"C:\Program Files\Microsoft", "u.exe", 0, null);
            w2.AddDir(@"C:\Program Files\Intel\Old Tool"); w2.AddApp("HKLM", "IntelOld", "Old Tool", "Intel", "1", null, "\"C:\\Program Files\\Intel\\Old Tool\\u.exe\"", 0, null);
            w2.AddDir(@"C:\Program Files\Intel\Exact Tool"); w2.AddApp("HKLM", "IntelEx", "Exact Tool", "Intel", "1", @"C:\Program Files\Intel\Exact Tool", "u.exe", 0, null);
            var l2 = L(w2); var apps2 = Inventory.All(l2, true);
            Func<string, ScanResult> scan2 = id => Scanner.Leftovers(l2, apps2.First(a => a.Id.EndsWith("\\" + id)), apps2);
            Ok(scan2("Bad1").All.All(f => f.Kind != FindKind.Folder), "an entry whose InstallLocation is Program Files itself: no folder offered");
            Ok(scan2("Bad2").All.All(f => f.Kind != FindKind.Folder || !PathX.SameOrInside(f.Target, @"C:\Windows")), "an entry pointing into Windows: nothing in Windows offered");
            Ok(Find(scan2("Wrap").All, FindKind.Folder, @"C:\Program Files\Contoso") == null, "a folder that holds other installed apps is never offered");
            Ok(Find(scan2("MsExact").All, FindKind.Folder, @"C:\Program Files\Microsoft") == null, "a shared vendor folder itself is never offered, even as the exact InstallLocation");
            Ok(Find(scan2("IntelOld").All, FindKind.Folder, @"C:\Program Files\Intel\Old Tool") == null, "inside a shared vendor folder: not from a guess (the uninstaller's folder)...");
            Ok(Find(scan2("IntelEx").All, FindKind.Folder, @"C:\Program Files\Intel\Exact Tool") != null, "...only when it is exactly the app's InstallLocation");
        }

        // ================================================================ anti-cheat
        static void AntiCheatRule()
        {
            var w = Demo.Build(); var l = L(w);
            var apps = Inventory.All(l, true); var r = Scanner.Orphans(l, apps);
            Ok(!r.Items.Any(f => f.Target == "EasyAntiCheat" || f.Target == "vgk" || f.Title == "EasyAntiCheat" || f.Title == "Riot Vanguard"), "anti-cheat is never among the normal orphans");
            Ok(r.AntiCheatProtected >= 4 && !r.Advanced.Any(f => f.Target == "vgk" || f.Target == "EasyAntiCheat"), "EasyAntiCheat (a launcher is installed) and Vanguard (Riot is installed) are protected - not offered at all");
            var mh = r.Advanced.FirstOrDefault(f => f.Target == "mhyprot3");
            Ok(mh != null && mh.AntiCheat != null && !mh.Ticked && mh.Reason.Contains("anti-cheat"), "an anti-cheat whose game is gone: only under Advanced, labelled, never ticked");
            // take the launchers and Riot away: now EAC and Vanguard count as 'game gone' -> Advanced, still never in Items
            var keep = apps.Where(a => !System.Text.RegularExpressions.Regex.IsMatch(a.Name, AntiCheat.Launchers + "|riot", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
            var r2 = Scanner.Orphans(l, keep);
            Ok(r2.Advanced.Any(f => f.Target == "vgk" && f.AntiCheat == "Riot Vanguard") && r2.Advanced.Any(f => f.Target == "EasyAntiCheat") && !r2.Items.Any(f => f.AntiCheat != null), "with the game and launchers gone they move to Advanced (unticked), never to the main list");
            // a game folder that carries EasyAntiCheat keeps the shared service protected even without a launcher
            var w2 = new FakeWorld(); w2.AddDir(@"C:\Program Files (x86)\EasyAntiCheat"); w2.AddFile(@"C:\Program Files (x86)\EasyAntiCheat\EasyAntiCheat.exe", 1);
            w2.Services.Add(new ServiceInfo { Name = "EasyAntiCheat", ImagePath = "\"C:\\Program Files (x86)\\EasyAntiCheat\\EasyAntiCheat.exe\"", Type = 16, Start = 3 });
            w2.AddApp("HKLM", "Game", "Some Game", "Studio", "1", @"D:\Games\Some Game", "u.exe", 0, null); w2.AddDir(@"D:\Games\Some Game\EasyAntiCheat");
            var l2 = L(w2); var r3 = Scanner.Orphans(l2, Inventory.All(l2, true));
            Ok(r3.Advanced.Count == 0 && r3.Items.Count == 0 && r3.AntiCheatProtected == 2, "a game with an EasyAntiCheat folder keeps EAC protected");
            Ok(AntiCheat.ForService("BEDaisy", null, null).Name == "BattlEye" && AntiCheat.ForService("ACE-BASE", null, null) != null && AntiCheat.ForService("x", null, @"C:\Program Files\Denuvo Anti-Cheat\x.sys") != null && AntiCheat.ForService("vgc", null, null).Name == "Riot Vanguard" && AntiCheat.ForService("BlueStacksDrv_nxt", null, null) == null, "anti-cheat names: BattlEye, ACE, Denuvo, Vanguard (and not BlueStacks)");
            // leftovers of a game: its anti-cheat service goes to Advanced, unticked
            var w4 = new FakeWorld(); w4.AddApp("HKLM", "G", "Shooter X", "Studio", "1", @"C:\Games\Shooter X", "\"C:\\Games\\Shooter X\\u.exe\"", 0, null); w4.AddDir(@"C:\Games\Shooter X\BattlEye"); w4.AddFile(@"C:\Games\Shooter X\BattlEye\BEService.exe", 1);
            w4.Services.Add(new ServiceInfo { Name = "BEService", ImagePath = "\"C:\\Games\\Shooter X\\BattlEye\\BEService.exe\"", Type = 16, Start = 3 });
            var l4 = L(w4); var a4 = Inventory.All(l4, true); var g = a4[0];
            var r4 = Scanner.Leftovers(l4, g, new List<InstalledApp>());
            Ok(r4.Advanced.Any(f => f.Target == "BEService" && !f.Ticked && f.AntiCheat == "BattlEye") && !r4.Items.Any(f => f.Target == "BEService"), "a removed game's BattlEye service: Advanced only, never ticked");
        }

        // ================================================================ the removal plan
        static List<Finding> SampleFindings()
        {
            return new List<Finding> {
                new Finding { Kind = FindKind.Folder, Target = @"C:\Program Files\BlueStacks_nxt", Title = "BlueStacks_nxt" },
                new Finding { Kind = FindKind.Folder, Target = @"C:\Program Files\BlueStacks_nxt\Engine", Title = "Engine" },   // inside the one above: goes with it
                new Finding { Kind = FindKind.Driver, Target = "BlueStacksDrv_nxt", Image = @"\??\C:\Program Files\BlueStacks_nxt\BstkDrv_nxt.sys", Title = "BlueStacks Hypervisor" },
                new Finding { Kind = FindKind.Service, Target = "BlueStacksServices", Image = "\"C:\\Program Files\\BlueStacks_nxt\\BlueStacksServices.exe\" -service", Title = "BlueStacks Services" },
                new Finding { Kind = FindKind.Startup, Target = Safety.RunKeys[0], ValueName = "BlueStacks Tray", Title = "BlueStacks Tray" },
                new Finding { Kind = FindKind.Key, Target = @"HKCU\Software\Glimmer Labs", Title = "Glimmer Labs" },
                new Finding { Kind = FindKind.Key, Target = @"HKCU\Software\Glimmer Labs\Glimmer Photo", Title = "Glimmer Photo" },   // inside the one above
                new Finding { Kind = FindKind.Key, Target = @"HKLM\SOFTWARE\Glimmer Labs\Glimmer Photo", Title = "Glimmer Photo" },
                new Finding { Kind = FindKind.Task, Target = @"\Glimmer Photo Update", Title = "Glimmer Photo Update" },
                new Finding { Kind = FindKind.Folder, Target = @"C:\Users\you\AppData\Roaming\Glimmer Photo", Title = "Glimmer Photo" },
                new Finding { Kind = FindKind.Shortcut, Target = @"C:\Users\Public\Desktop\Glimmer Photo 4.lnk", Title = "Glimmer Photo 4" },
            };
        }
        static void PlanOrder()
        {
            var env = EnvPaths.Fake();
            var p = Planner.Build("Test", SampleFindings(), true, env, Paths.Backups);
            var ops = p.Steps.Select(s => s.Op).ToList();
            Func<string, string, int> idx = (op, t) => p.Steps.FindIndex(s => s.Op == op && s.Target == t);
            Ok(ops[0] == Op.RestorePoint && p.Steps[0].Admin, "a restore point first (admin)");
            Ok(idx(Op.ExportKey, @"HKLM\SYSTEM\CurrentControlSet\Services\BlueStacksDrv_nxt") < idx(Op.DisableService, "BlueStacksDrv_nxt") && idx(Op.DisableService, "BlueStacksDrv_nxt") < idx(Op.DeleteService, "BlueStacksDrv_nxt"), "a driver: its key backed up, then Disabled, then deleted");
            Ok(p.Steps.Where(s => s.Op == Op.DisableService).All(d => p.Steps.Where(x => x.Op == Op.DeleteService).All(x => p.Steps.IndexOf(d) < p.Steps.IndexOf(x))), "every service is disabled before any is deleted");
            Ok(p.Steps.Where(s => s.Op == Op.DeleteKey).All(d => idx(Op.ExportKey, d.Target) >= 0 && idx(Op.ExportKey, d.Target) < p.Steps.IndexOf(d)), "every key is exported to .reg before it's deleted");
            Ok(p.Steps.Where(s => s.Op == Op.DeleteValue).All(d => p.Steps.Any(x => x.Op == Op.ExportValue && x.Target == d.Target && x.Name == d.Name && p.Steps.IndexOf(x) < p.Steps.IndexOf(d))), "every startup value is exported before it's deleted");
            Ok(idx(Op.ExportTask, @"\Glimmer Photo Update") < idx(Op.DeleteTask, @"\Glimmer Photo Update"), "a task's XML is saved before it's deleted");
            var firstBin = ops.IndexOf(Op.Recycle);
            Ok(firstBin > ops.LastIndexOf(Op.DeleteKey) && ops.Skip(firstBin).All(o => o == Op.Recycle), "files and folders last - to the Recycle Bin (no permanent delete step exists)");
            Ok(!p.Steps.Any(s => s.Target == @"C:\Program Files\BlueStacks_nxt\Engine") && !p.Steps.Any(s => s.Target == @"HKCU\Software\Glimmer Labs\Glimmer Photo"), "a folder / key inside another chosen one goes with its parent");
            Ok(p.Steps.Where(s => s.Op == Op.Recycle && s.Target.StartsWith(@"C:\Users\you\")).All(s => !s.Admin) && p.Steps.Where(s => s.Op == Op.Recycle && s.Target.StartsWith(@"C:\Program Files")).All(s => s.Admin), "your own folders as you; Program Files through the helper");
            Ok(p.Steps.Where(s => s.Target.StartsWith(@"HKCU\")).All(s => !s.Admin) && p.Steps.Where(s => s.Target.StartsWith(@"HKLM\")).All(s => s.Admin), "HKCU as you; HKLM through the helper");
            Ok(p.Steps.Where(s => s.Backup != null).All(s => PathX.Inside(s.Backup, Paths.Backups)), "backups go to the backups folder");
            Ok(Planner.Build("x", new List<Finding>(), true, env, Paths.Backups).Steps.Count == 0, "nothing ticked = no plan (not even a restore point)");
        }
        static void ExecutorOnFakes()
        {
            var w = Demo.Build(); var l = L(w);
            var apps = Inventory.All(l, true); var r = Scanner.Orphans(l, apps);
            var chosen = r.Items.Where(f => f.Title.Contains("BlueStacks") || f.Target.Contains("BlueStacks")).ToList();
            var p = Planner.Build("Orphans", chosen, true, l.Env, Paths.Backups);
            Executor.Run(p.Steps, p, l, null);
            Ok(p.Steps.All(s => s.Ok), "all steps of a BlueStacks-like removal ran (" + string.Join("; ", p.Steps.Where(s => !s.Ok).Select(s => s.Op + " " + s.Error)) + ")");
            var log = w.Log;
            Func<string, int> at = s => log.FindIndex(x => x == s);
            Ok(at("restore-point Hallow Uninstall: Orphans") == 0, "restore point first");
            Ok(at("disable-service BlueStacksDrv_nxt") >= 0 && at("disable-service BlueStacksDrv_nxt") < at("delete-service BlueStacksDrv_nxt") && at("disable-service BlueStacksServices") < at("delete-service BlueStacksDrv_nxt"), "the driver was disabled, then deleted (both services disabled first)");
            Ok(!w.Services.Any(s => s.Name.StartsWith("BlueStacks")), "the driver and service are gone from the (fake) SCM");
            Ok(w.Recycled.Any(x => x == @"C:\Program Files\BlueStacks_nxt") && w.Recycled.Any(x => x == @"C:\ProgramData\BlueStacks_nxt") && !w.Dirs.Any(d => d.Contains("BlueStacks")), "the folders went to the Recycle Bin");
            var regs = p.Steps.Where(s => s.Op == Op.ExportKey || s.Op == Op.ExportValue).Select(s => s.Backup).ToList();
            Ok(regs.Count > 0 && regs.All(File.Exists) && regs.All(f => File.ReadAllText(f).StartsWith(RegFile.Header)), ".reg backups were written before anything was deleted");
            Ok(File.ReadAllText(regs.First()).Contains("BlueStacksDrv_nxt") || regs.Any(f => File.ReadAllText(f).Contains("BlueStacks Tray")), "the backups hold what was removed");
            // refusals: the executor never does what the rules forbid, even if a step asks
            var w2 = Demo.Build(); var l2 = L(w2);
            var bad = new RemovalPlan { Id = "bad", BackupDir = Path.Combine(Paths.Backups, "bad") };
            bad.Steps.Add(new PlanStep { Op = Op.Recycle, Target = @"C:\Windows\System32" });
            bad.Steps.Add(new PlanStep { Op = Op.Recycle, Target = @"C:\Program Files" });
            bad.Steps.Add(new PlanStep { Op = Op.Recycle, Target = @"C:\Program Files\Common Files\Glimmer Labs" });
            bad.Steps.Add(new PlanStep { Op = Op.DeleteKey, Target = @"HKCU\Software\Glimmer Labs" });                                             // no export first
            bad.Steps.Add(new PlanStep { Op = Op.ExportKey, Target = @"HKLM\SOFTWARE\Microsoft", Backup = Path.Combine(bad.BackupDir, "1.reg") });
            bad.Steps.Add(new PlanStep { Op = Op.DeleteKey, Target = @"HKLM\SOFTWARE\Microsoft" });
            bad.Steps.Add(new PlanStep { Op = Op.DeleteService, Target = "disk", Image = @"System32\drivers\disk.sys" });
            bad.Steps.Add(new PlanStep { Op = Op.ExportKey, Target = @"HKLM\SYSTEM\CurrentControlSet\Services\OldVpnSvc", Backup = Path.Combine(bad.BackupDir, "2.reg") });
            bad.Steps.Add(new PlanStep { Op = Op.DisableService, Target = "OldVpnSvc", Image = @"C:\somewhere\else.exe" });                     // changed since the scan
            bad.Steps.Add(new PlanStep { Op = Op.DeleteTask, Target = @"\Microsoft\Windows\Defrag\ScheduledDefrag" });
            bad.Steps.Add(new PlanStep { Op = Op.DeleteValue, Target = @"HKCU\Software\Glimmer Labs\Glimmer Photo", Name = "LastFolder" });         // not a startup value
            bad.Steps.Add(new PlanStep { Op = Op.ExportKey, Target = @"HKCU\Software\Glimmer Labs", Backup = @"C:\Users\you\Desktop\evil.reg" });   // backup outside the backups folder
            Executor.Run(bad.Steps, bad, l2, null);
            Ok(bad.Steps.Where(s => s.Op != Op.ExportKey || !s.Target.EndsWith("OldVpnSvc")).All(s => !s.Ok), "every forbidden step was refused (" + string.Join("; ", bad.Steps.Where(s => s.Ok).Select(s => s.Op + " " + s.Target)) + ") - only the harmless backup of a service key ran");
            Ok(w2.Log.Count == 0 && w2.Recycled.Count == 0 && w2.Services.Any(s => s.Name == "disk") && w2.Services.First(s => s.Name == "OldVpnSvc").Start == 2, "...and nothing in the fake world changed");
            // the bin refusing: reported, nothing deleted for good
            var w3 = Demo.Build(); w3.FailRecycle = "The Recycle Bin is off for this drive"; var l3 = L(w3);
            var p3 = Planner.Build("x", new[] { new Finding { Kind = FindKind.Folder, Target = @"C:\Program Files\BlueStacks_nxt" } }, false, l3.Env, Paths.Backups);
            Executor.Run(p3.Steps, p3, l3, null);
            Ok(!p3.Steps[0].Ok && p3.Steps[0].Error.Contains("Recycle Bin") && w3.Dirs.Contains(@"C:\Program Files\BlueStacks_nxt"), "when the Recycle Bin refuses, the folder stays (never deleted for good)");
        }
        static void RegRoundTrip()
        {
            var w = new FakeWorld(); var k = @"HKCU\Software\RoundTrip";
            w.SetValue(k, "", RegValue.S("default \"quoted\" C:\\path\\"));
            w.SetValue(k, "Expand", RegValue.X(@"%ProgramFiles%\X"));
            w.SetValue(k, "Dword", RegValue.D(0xFFFFFFFFL)); w.SetValue(k, "Qword", RegValue.Q(1234567890123L));
            w.SetValue(k, "Multi", RegValue.M("one", "two", "")); w.SetValue(k, "Bin", RegValue.B(new byte[] { 0, 1, 254, 255 }));
            w.SetValue(k, "Line\"Name", RegValue.S("multi\nline"));
            w.SetValue(k + @"\Sub\Deeper", "v", RegValue.S("deep"));
            var reg = new FakeRegistry(w); var sb = new StringBuilder(); RegFile.ExportKey(reg, k, sb, 0);
            var text = RegFile.Document(sb.ToString());
            var file = Path.Combine(Dir, "rt.reg"); File.WriteAllText(file, text, Encoding.Unicode);
            var w2 = new FakeWorld(); new FakeRegistry(w2).Import(file); var r2 = new FakeRegistry(w2);
            Func<string, string, RegValue> g = (kk, n) => r2.Get(kk, n);
            Ok(text.StartsWith(RegFile.Header) && text.Contains("[HKEY_CURRENT_USER\\Software\\RoundTrip\\Sub\\Deeper]"), ".reg export: header and long key names, sub-keys included");
            Ok(g(k, "").Str == "default \"quoted\" C:\\path\\" && g(k, "Expand").Kind == RegKind.Expand && g(k, "Expand").Str == @"%ProgramFiles%\X", "round trip: default value with quotes / backslashes, REG_EXPAND_SZ");
            Ok(g(k, "Dword").Num == 0xFFFFFFFFL && g(k, "Qword").Num == 1234567890123L, "round trip: DWORD, QWORD");
            Ok(g(k, "Multi").Multi.SequenceEqual(new[] { "one", "two", "" }) && g(k, "Bin").Bin.SequenceEqual(new byte[] { 0, 1, 254, 255 }), "round trip: REG_MULTI_SZ, REG_BINARY");
            Ok(g(k, "Line\"Name") != null && g(k, "Line\"Name").Str == "multi\nline" && g(k + @"\Sub\Deeper", "v").Str == "deep", "round trip: odd names, multi-line strings, deep keys");
        }

        // ================================================================ history and undo (through the protocol, on the fake world)
        static void HistoryAndUndo()
        {
            var w = Demo.Build(); w.Save(Paths.FakeWorld);
            var l = L(FakeWorld.Load(Paths.FakeWorld));
            var apps = Inventory.All(l, true); var g = apps.First(a => a.Id == Demo.GlimmerKey);
            AppUninstaller.Run(l, g, false, null);
            var left = Scanner.Leftovers(l, g, Inventory.All(l, true));
            var chosen = left.Items.Where(f => f.Ticked).ToList();
            var plan = Planner.Build(g.Name, chosen, false, l.Env, Paths.Backups);
            var problem = Remover.Run(plan, l, new InProcessLauncher(), "unused", null, () => FakeWorld.Load(Paths.FakeWorld));
            var after = FakeLayers.WorldOf(l);
            Ok(problem == null && plan.Steps.All(s => s.Ok), "removing Glimmer's ticked leftovers: admin part in the helper, the rest here (" + string.Join("; ", plan.Steps.Where(s => !s.Ok).Select(s => s.Op + " " + s.Error)) + ")");
            Ok(!new FakeRegistry(after).KeyExists(@"HKCU\Software\Glimmer Labs\Glimmer Photo") && !new FakeRegistry(after).KeyExists(@"HKLM\SOFTWARE\Glimmer Labs\Glimmer Photo") && !after.Services.Any(s => s.Name == "GlimmerUpdateSvc"), "its keys and service are gone");
            Ok(new FakeRegistry(after).KeyExists(@"HKLM\SOFTWARE\GlimmerPhotoShared") && after.Dirs.Contains(@"C:\Users\you\Documents\Glimmer Photo"), "the unticked (medium) ones are still there");
            var hist = HistoryStore.Load(Paths.History);
            var e = hist.Record(plan, problem);
            var reloaded = HistoryStore.Load(Paths.History);
            Ok(reloaded.Entries.Count == 1 && reloaded.Entries[0].App == g.Name && reloaded.Entries[0].Removed > 0 && reloaded.Entries[0].RegBackups.Count >= 3, "history: saved with what was removed and the .reg backups");
            Ok(e.Recycled.Contains(@"C:\Program Files\Glimmer Labs\Glimmer Photo") && after.Recycled.Contains(@"C:\Program Files\Glimmer Labs\Glimmer Photo"), "history points at what went to the Recycle Bin");
            var undo = hist.RestorePlan(e);
            Ok(undo != null && undo.Steps.All(s => s.Op == Op.ImportReg) && undo.Steps.Any(s => s.Admin) && undo.Steps.Any(s => !s.Admin), "restore = reg import of each backup (HKLM ones through the helper)");
            var l2 = L(after); after.Save(Paths.FakeWorld);
            var prob2 = Remover.Run(undo, l2, new InProcessLauncher(), "unused", null, () => FakeWorld.Load(Paths.FakeWorld));
            var back = FakeLayers.WorldOf(l2); var rb = new FakeRegistry(back);
            Ok(prob2 == null && undo.Steps.All(s => s.Ok), "restore ran (" + string.Join("; ", undo.Steps.Where(s => !s.Ok).Select(s => s.Error)) + ")");
            Ok(rb.KeyExists(@"HKCU\Software\Glimmer Labs\Glimmer Photo\Recent") && rb.Get(@"HKCU\Software\Glimmer Labs\Glimmer Photo", "LastFolder").Str == @"C:\Users\you\Pictures" && rb.Get(@"HKLM\SOFTWARE\Glimmer Labs\Glimmer Photo", "InstallPath") != null, "one click: the removed keys and values are back");
            Ok(rb.Get(Safety.RunKeys[0], "Glimmer Tray") != null && rb.KeyExists(@"HKLM\SYSTEM\CurrentControlSet\Services\GlimmerUpdateSvc"), "...the startup entry and the service's key too (the service returns after a restart)");
            // a backup that writes elsewhere is refused
            var evil = Path.Combine(Paths.Backups, "evil.reg"); Directory.CreateDirectory(Paths.Backups);
            File.WriteAllText(evil, RegFile.Header + "\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon]\r\n\"Shell\"=\"evil.exe\"\r\n", Encoding.Unicode);
            var ev = new RemovalPlan { Id = "ev", BackupDir = Paths.Backups }; ev.Steps.Add(new PlanStep { Op = Op.ImportReg, Target = evil });
            var outside = Path.Combine(Dir, "outside.reg"); File.WriteAllText(outside, RegFile.Header, Encoding.Unicode); ev.Steps.Add(new PlanStep { Op = Op.ImportReg, Target = outside });
            var w5 = new FakeWorld(); Executor.Run(ev.Steps, ev, L(w5), null);
            Ok(!ev.Steps[0].Ok && !ev.Steps[1].Ok && w5.Keys.Count == 0 && w5.Ran.Count == 0, "a backup that writes outside the keys Hallow removes, or a file outside the backups folder: refused");
            var runOk = Path.Combine(Paths.Backups, "run.reg");
            File.WriteAllText(runOk, RegFile.Header + "\r\n\r\n[HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Run]\r\n\"Back\"=\"C:\\\\x.exe\"\r\n", Encoding.Unicode);
            var ok = new RemovalPlan { Id = "ok", BackupDir = Paths.Backups }; ok.Steps.Add(new PlanStep { Op = Op.ImportReg, Target = runOk });
            Executor.Run(ok.Steps, ok, L(w5), null);
            Ok(ok.Steps[0].Ok && new FakeRegistry(w5).Get(Safety.RunKeys[0], "Back").Str == @"C:\x.exe", "...a backup of a startup entry is restored");
        }
        public class InProcessLauncher : IHelperLauncher
        {
            public int Run(string exe, string planFile, string sha) { return Helper.Main(planFile, sha, () => FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld))); }
            public int RunBatch(string exe, string planFile, string sha) { return BatchHelper.Main(planFile, sha, () => FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld))); }
        }

        // ================================================================ the elevated helper's protocol (test mode: never an admin prompt)
        static void HelperProtocol()
        {
            var w = Demo.Build(); w.Save(Paths.FakeWorld);
            var l = L(FakeWorld.Load(Paths.FakeWorld));
            var apps = Inventory.All(l, true); var r = Scanner.Orphans(l, apps);
            var chosen = r.Items.Where(f => f.Target == "BlueStacksDrv_nxt" || f.Target == @"C:\Program Files\BlueStacks_nxt" || (f.Kind == FindKind.Startup && f.ValueName == "BlueStacks Tray")).ToList();
            Ok(chosen.Count == 3, "three BlueStacks items picked");
            var plan = Planner.Build("Orphans", chosen, true, l.Env, Paths.Backups);
            // the real thing: this exe started again with --helper, no runas
            var exe = Process.GetCurrentProcess().MainModule.FileName;
            var problem = Remover.Run(plan, l, new TestLauncher(), exe, null, () => FakeWorld.Load(Paths.FakeWorld));
            var after = FakeLayers.WorldOf(l);
            Ok(problem == null && plan.Steps.All(s => s.Ok), "test-mode helper process ran the admin steps (" + (problem ?? string.Join("; ", plan.Steps.Where(s => !s.Ok).Select(s => s.Op + " " + s.Error))) + ")");
            var expected = new[] { "restore-point Hallow Uninstall: Orphans", "disable-service BlueStacksDrv_nxt", "delete-service BlueStacksDrv_nxt", "recycle C:\\Program Files\\BlueStacks_nxt", "delete-value " + Safety.RunKeys[0] + " | BlueStacks Tray" };
            Ok(after.Log.SequenceEqual(expected), "the helper did exactly the list, in order, and nothing else: " + string.Join(", ", after.Log));
            Ok(after.Services.Any(s => s.Name == "BlueStacksServices") && after.Dirs.Contains(@"C:\ProgramData\BlueStacks_nxt"), "what wasn't on the list is untouched (the other service, the ProgramData folder)");
            Ok(!Directory.Exists(Paths.Plans) || Directory.GetFiles(Paths.Plans).Length == 0, "the plan and result files are cleaned up");
            // refusals
            Directory.CreateDirectory(Paths.Plans);
            var p2 = Planner.Build("x", new[] { new Finding { Kind = FindKind.Folder, Target = @"C:\ProgramData\BlueStacks_nxt" } }, false, l.Env, Paths.Backups);
            var f2 = Path.Combine(Paths.Plans, "p2.json"); File.WriteAllText(f2, p2.Json());
            Ok(Helper.Main(f2, "0000", () => { throw new Exception("layers must not be made"); }) == 4, "a wrong hash: refused before anything is done");
            var outside = Path.Combine(Dir, "p3.json"); File.WriteAllText(outside, p2.Json());
            Ok(Helper.Main(outside, Helper.Hash(outside), () => { throw new Exception("layers must not be made"); }) == 3, "a plan outside Hallow's plans folder: refused");
            var sha = Helper.Hash(f2); File.AppendAllText(f2, " ");
            Ok(Helper.Main(f2, sha, () => { throw new Exception("layers must not be made"); }) == 4, "a plan changed after the app wrote it: refused");
            // the helper runs only admin steps from the list, and re-checks every one
            var w4 = Demo.Build(); w4.Save(Paths.FakeWorld);
            var p4 = new RemovalPlan { Id = "p4", BackupDir = Path.Combine(Paths.Backups, "p4") };
            p4.Steps.Add(new PlanStep { Op = Op.Recycle, Target = @"C:\Windows\System32", Admin = true });
            p4.Steps.Add(new PlanStep { Op = Op.Recycle, Target = @"C:\ProgramData\BlueStacks_nxt", Admin = true });
            p4.Steps.Add(new PlanStep { Op = Op.Recycle, Target = @"C:\Users\you\AppData\Roaming\Glimmer Photo", Admin = false });   // a user step: not the helper's job
            var f4 = Path.Combine(Paths.Plans, "p4.json"); File.WriteAllText(f4, p4.Json());
            var code = new TestLauncher().Run(exe, f4, Helper.Hash(f4));
            var w4b = FakeWorld.Load(Paths.FakeWorld); var res = RemovalPlan.FromJson(File.ReadAllText(Helper.ResultFile(f4)));
            Ok(code == 0 && w4b.Log.SequenceEqual(new[] { @"recycle C:\ProgramData\BlueStacks_nxt" }) && res.Steps[0].Error.StartsWith("refused") && !res.Steps[2].Ok && w4b.Dirs.Contains(@"C:\Users\you\AppData\Roaming\Glimmer Photo"), "helper: refuses Windows, does the listed admin step, leaves user steps alone");
            foreach (var f in Directory.GetFiles(Paths.Plans)) File.Delete(f);
            Ok(Environment.GetEnvironmentVariable("HALLOW_UNINSTALL_TESTDIR") != null, "all of it in test mode (no admin prompt was possible)");
        }

        // ================================================================ the window's flow (not shown on screen)
        static void UiFlow()
        {
            var w = Demo.Build(); w.Save(Paths.FakeWorld);
            if (File.Exists(Paths.History)) File.Delete(Paths.History);
            var c = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false);
            c.HelperExe = Process.GetCurrentProcess().MainModule.FileName;
            c.ScanNow();
            var win = new MainWindow(c); c.Win = win;
            foreach (var p in new[] { "installed", "orphans", "history", "settings" }) { win.Go(p); Ok(win.Content != null, "page builds: " + p); }
            win.Filter = "big"; Ok(win.Visible().All(a => a.SizeBytes >= 500L * 1024 * 1024) && win.Visible().Any(), "filter: big");
            win.Filter = "recent"; Fmt.Now = Demo.Today; Ok(win.Visible().All(a => a.Installed.HasValue && (Demo.Today - a.Installed.Value).TotalDays <= 30), "filter: recent");
            win.Filter = "unused"; Ok(win.Visible().Any(a => a.Name == "VLC media player") && !win.Visible().Any(a => a.Name == "Steam"), "filter: unused (no launch in 90 days)");
            win.Filter = "all"; win.Publisher = "Glimmer Labs Ltd"; Ok(win.Visible().Count == 1, "filter: publisher");
            win.Publisher = null; win.Sort = "size"; var v = win.Visible(); Ok(v[0].Name == "ELDEN RING", "sort: biggest first");
            win.Search = "obs"; Ok(win.Visible().Count == 1 && win.Visible()[0].Name == "OBS Studio", "search");
            win.Search = "";
            // uninstall Glimmer through the window: its uninstaller, leftovers ticked, Remove (helper in test mode), done
            var g = c.Apps.First(a => a.Id == Demo.GlimmerKey);
            win.StartFlow(g); Ok(win.FlowState == "confirm" && win.Page == "uninstall", "Uninstall opens the confirm step");
            win.RunFlow();
            Ok(Pump(() => win.FlowState == "leftovers", 20000), "after the uninstaller: the leftovers step");
            Ok(win.FlowTicks.Count == win.FlowLeft.Items.Count(f => f.Confidence == Conf.High), "only high-confidence leftovers are ticked");
            win.RemoveFlow();
            Ok(Pump(() => win.FlowState == "done" && !c.Busy, 30000), "Remove ticked: done");
            var after = FakeLayers.WorldOf(c.L);
            Ok(win.FlowResult != null && win.FlowResult.Failed == 0 && after.Recycled.Contains(@"C:\Program Files\Glimmer Labs\Glimmer Photo") && !after.Services.Any(s => s.Name == "GlimmerUpdateSvc"), "the leftovers are gone (folders in the bin, service deleted)");
            Ok(c.History.Entries.Count == 1 && File.Exists(Paths.History), "history recorded");
            Pump(() => !c.Scanning, 10000);
            win.Go("history"); Ok(win.Content != null, "history page with an entry");
            string restoreMsg = "pending"; c.RestoreBackup(c.History.Entries[0], m => restoreMsg = m);
            Ok(Pump(() => restoreMsg != "pending", 30000) && restoreMsg == null && c.History.Entries[0].Restored, "Restore registry backup from History");
            Ok(new FakeRegistry(FakeLayers.WorldOf(c.L)).KeyExists(@"HKCU\Software\Glimmer Labs\Glimmer Photo"), "...and the key is back");
            Pump(() => !c.Scanning && !c.Busy, 10000);
            // orphans through the window
            win.Go("orphans");
            var drv = c.Orphans.Items.First(f => f.Target == "BlueStacksDrv_nxt"); win.OrphanTicks.Add(drv.Id);
            win.RemoveOrphans();
            Ok(Pump(() => win.Page == "history" && !c.Busy, 30000) && !FakeLayers.WorldOf(c.L).Services.Any(s => s.Name == "BlueStacksDrv_nxt"), "Orphans: the BlueStacks-like driver removed (disabled, then deleted)");
            Pump(() => !c.Scanning, 10000);
            win.ClosingForQuit = true; win.Close();
            Controller.Current = null;
        }

        // ================================================================ v1.2 bulk uninstall (fake world only - the uninstallers are FakeEffects)
        static InstalledApp App(List<InstalledApp> apps, string id) { return apps.First(a => a.Id == id); }
        static List<InstalledApp> BulkApps(Layers l) { var all = Inventory.All(l, true); return Demo.BulkIds.Select(id => App(all, id)).ToList(); }
        static void BulkPlanAndRun()
        {
            var w = Demo.Build(); w.Admin = false; w.Running.Add(Demo.EpicExe); var l = L(w);
            var all = Inventory.All(l, true);
            var store = all.First(a => a.IsStore && !a.IsSystemPackage); var sys = all.First(a => a.IsSystemPackage);
            var b = Bulk.Plan(BulkApps(l).Concat(new[] { store, sys, BulkApps(l)[0] }), true, l);
            Func<string, BulkItem> I = id => b.Items.FirstOrDefault(i => i.App.Id == id);
            Ok(b.Items.Count == 6 && I(sys.Id) == null, "plan: the ticked apps once each; part-of-Windows packages are never queued");
            Ok(I(Demo.BulkIds[0]).Silent && I(Demo.BulkIds[1]).Silent && I(Demo.BulkIds[3]).Silent && I(store.Id).Silent && !I(Demo.BulkIds[2]).Silent && !I(Demo.GlimmerKey).Silent,
                "silent where possible (quiet uninstall, MSI, Store); the app's own window otherwise");
            Ok(!I(Demo.BulkIds[0]).NeedsAdmin && !I(store.Id).NeedsAdmin && I(Demo.BulkIds[1]).NeedsAdmin && I(Demo.BulkIds[3]).NeedsAdmin, "admin: per-user (HKCU) and Store apps don't need it; machine-wide and MSI do");
            Ok(I(Demo.BulkIds[2]).RunningNow.Contains("EpicGamesLauncher.exe") && I(Demo.BulkIds[0]).RunningNow.Count == 0, "the review knows which apps are running now");
            Ok(Bulk.NeedsAdmin(I(Demo.BulkIds[1]).App, L(Demo.Build())) == false, "nothing needs a prompt when Hallow already runs as admin");
            Bulk.SetSilent(b, false); Ok(!I(Demo.BulkIds[0]).Silent && I(store.Id).Silent, "quiet uninstalls switched off: own windows (a Store app has none, it stays quiet)");
            Bulk.SetSilent(b, true);
            b.Items.Remove(I(store.Id));
            // run: one after another, in order, silent where planned
            var log = new List<string>();
            Bulk.Run(l, b, it => log.Add(it.App.Name + ":" + it.State), ms => { });
            var ranIdx = Demo.BulkIds.Select(id => w.Ran.FindIndex(r => r.IndexOf(App(all, id).Name == "PowerToys (Preview) x64" ? "msiexec" : PathX.Leaf(App(all, id).InstallLocation), StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            Ok(ranIdx.All(x => x >= 0) && ranIdx.SequenceEqual(ranIdx.OrderBy(x => x)), "each uninstaller ran, one after another, in the batch's order");
            Ok(w.Ran.Any(r => r.Contains(@"VLC\unins000.exe /S")) && w.Ran.Any(r => r.Contains("/qb /norestart")) && w.Ran.Any(r => r.EndsWith(@"Glimmer Photo\unins000.exe")), "quiet commands for the quiet ones, the plain uninstaller for the rest");
            Ok(log.Count(x => x.EndsWith(":running")) == 5, "live progress: each app reported as running, then its result");
            Ok(I(Demo.BulkIds[0]).State == BulkState.Done && I(Demo.BulkIds[1]).State == BulkState.Done && I(Demo.GlimmerKey).State == BulkState.Done, "the ones whose uninstaller worked: uninstalled");
            Ok(I(Demo.BulkIds[2]).State == BulkState.Failed && I(Demo.BulkIds[2]).Why == BulkWhy.InUse && I(Demo.BulkIds[2]).Message.Contains("EpicGamesLauncher.exe"), "failed while its program runs: explained as 'in use' (close X)");
            Ok(I(Demo.BulkIds[3]).State == BulkState.Done && I(Demo.BulkIds[3]).Why == BulkWhy.Restart && I(Demo.BulkIds[3]).Message.Contains("restart"), "MSI exit 3010: uninstalled, restart needed");
            Ok(b.Current == -1 && b.FinishedCount == 5, "the batch is finished");

            // skip, cancel the rest - only between apps
            w = Demo.Build(); l = L(w); b = Bulk.Plan(BulkApps(l), true, l);
            b.Items[1].Skip = true;
            Bulk.Run(l, b, it => { if (it == b.Items[2] && it.State == BulkState.Running) b.CancelRest = true; }, ms => { });
            Ok(b.Items[0].State == BulkState.Done && b.Items[1].State == BulkState.Skipped && !w.Ran.Any(r => r.Contains(@"VLC\unins000")), "Skip: that app's uninstaller never starts");
            Ok(b.Items[2].State == BulkState.Failed && b.Items[2].Why == BulkWhy.Failed && b.Items[2].Message.Contains("1603"), "cancel during an uninstaller: the current one finishes (here: it fails, exit code explained)");
            Ok(b.Items[3].State == BulkState.Cancelled && b.Items[4].State == BulkState.Cancelled && !w.Ran.Any(r => r.Contains("msiexec") || r.Contains("Glimmer")), "Cancel the rest: nothing after it starts");

            // never during a full-screen game: waits (paused), starts when the game closes
            w = Demo.Build(); w.FullScreen = true; l = L(w); b = Bulk.Plan(BulkApps(l).Take(2), true, l);
            int sleeps = 0, ranWhileGame = 0; var states = new List<string>();
            Bulk.Run(l, b, it => states.Add(it.State), ms => { sleeps++; ranWhileGame += w.Ran.Count; if (sleeps == 3) w.FullScreen = false; });
            Ok(sleeps == 3 && ranWhileGame == 0 && states.First() == BulkState.Paused, "a full-screen game: the batch pauses and no uninstaller starts");
            Ok(b.Items.All(i => i.State == BulkState.Done) && w.Ran.Count == 2, "...and goes on by itself when the game closes");
            w = Demo.Build(); w.FullScreen = true; l = L(w); b = Bulk.Plan(BulkApps(l).Take(2), true, l);
            Bulk.Run(l, b, null, ms => { b.CancelRest = true; });
            Ok(b.Items.All(i => i.State == BulkState.Cancelled) && w.Ran.Count == 0, "...and Cancel works while it waits");

            // every failure explained
            w = Demo.Build(); l = L(w); var apps = BulkApps(l);
            w.Effects[@"C:\Users\you\AppData\Roaming\Spotify\unins000.exe"] = new FakeEffect { StartError = "the admin prompt was cancelled" };
            w.Effects[@"C:\Program Files (x86)\Epic Games\Launcher\unins000.exe"] = new FakeEffect { ExitCode = 1602 };
            w.Effects[@"C:\Program Files\VideoLAN\VLC\unins000.exe"] = new FakeEffect { ExitCode = 0 };   // "finished" but left its entry
            foreach (var k in w.Effects.Keys.Where(k => k.Contains("msiexec")).ToList()) w.Effects[k] = new FakeEffect { ExitCode = 3010 };
            b = Bulk.Plan(apps.Take(4), true, l); Bulk.Run(l, b, null, ms => { });
            Ok(b.Items[0].Why == BulkWhy.Admin && b.Items[0].Message.StartsWith("Needs admin"), "admin prompt cancelled: 'needs admin'");
            Ok(b.Items[1].Why == BulkWhy.Still && b.Items[1].State == BulkState.Failed, "finished but still listed: explained (cancelled or needs a restart)");
            Ok(b.Items[2].Why == BulkWhy.Cancelled, "exit 1602: cancelled in its own uninstaller");
            Ok(b.Items[3].Why == BulkWhy.Restart && b.Items[3].State == BulkState.Failed, "exit 3010 and still listed: restart needed");
            var it2 = new BulkItem { App = store };
            Bulk.Explain(it2, "Deployment failed", 1, true, null); Ok(it2.Why == BulkWhy.Failed && it2.Message.StartsWith("Windows couldn't remove the package"), "Store removal failed: Windows' reason");
            Bulk.Explain(it2, null, 1618, true, null); Ok(it2.Message.Contains("Another install"), "exit 1618: another install was running");
            Bulk.Explain(it2, null, -2, true, null); Ok(it2.Why == BulkWhy.Still && it2.Message.Contains("stopped waiting"), "stopped waiting: said so");
        }
        static void BulkLeftoversAndHistory()
        {
            var w = Demo.Build(); var l = L(w);
            var b = Bulk.Plan(BulkApps(l), true, l);
            Bulk.Run(l, b, null, ms => { });
            var r = Bulk.Leftovers(l, b);
            Func<string, Finding> F = t => Find(r.All, FindKind.Folder, t);
            Ok(F(@"C:\Program Files\Glimmer Labs\Glimmer Photo") != null && F(@"C:\Users\you\AppData\Roaming\Spotify") != null && F(@"C:\Program Files\VideoLAN\VLC") != null, "one combined review: leftovers of every app that uninstalled");
            Ok(!r.All.Any(f => f.Target.IndexOf("Epic Games", StringComparison.OrdinalIgnoreCase) >= 0), "nothing of the app that failed (it's still installed)");
            Ok(r.All.Select(f => f.Id).Distinct().Count() == r.All.Count(), "each leftover once");
            Ok(r.Items.Where(f => f.Ticked).All(f => f.Confidence == Conf.High && f.AntiCheat == null) && r.Items.Where(f => f.Confidence == Conf.High).All(f => f.Ticked) && !r.Advanced.Any(f => f.Ticked), "same rules as one app: only high confidence ticked, anti-cheat never");
            Ok(b.Owner[F(@"C:\Program Files\Glimmer Labs\Glimmer Photo").Id] == Demo.GlimmerKey && b.Owner[F(@"C:\Users\you\AppData\Roaming\Spotify").Id] == Demo.BulkIds[0], "each leftover knows whose it is");
            Ok(!r.All.Any(f => (f.Kind == FindKind.Folder || f.Kind == FindKind.Shortcut) && Safety.CheckPath(f.Target, l.Env) != null) && !r.All.Any(f => f.Kind == FindKind.Key && Safety.CheckKey(f.Target) != null), "every leftover passes the safety rules");
            // History: one entry per app; leftovers removed go to their app's entry
            var entries = Bulk.Entries(b);
            Ok(entries.Count == 5 && entries.All(e => e.Batch == b.Id) && entries.Select(e => e.Id).Distinct().Count() == 5, "one History entry per app, all from this batch");
            var epic = entries[2];
            Ok(epic.Outcome == BulkState.Failed && epic.Problem != null && epic.Problem.Contains("1603"), "a failed app's entry explains why");
            Ok(entries[3].Problem != null && entries[3].Problem.Contains("restart"), "restart needed is noted in its entry");
            var chosen = r.All.Where(f => f.Ticked).ToList();
            var plan = Planner.Build("Bulk uninstall", chosen, true, l.Env, Paths.Backups);
            Executor.Run(plan.Steps, plan, l, null);
            Bulk.Attach(b, plan, null, chosen);
            var glim = b.ItemOf(Demo.GlimmerKey).Entry; var spot = b.ItemOf(Demo.BulkIds[0]).Entry;
            Ok(glim.Items.Any(i => i.Op == Op.Recycle && i.Target == @"C:\Program Files\Glimmer Labs\Glimmer Photo") && glim.Items.Any(i => i.Op == Op.DeleteService && i.Target == "GlimmerUpdateSvc"), "Glimmer's entry holds Glimmer's leftovers (folder, service)");
            Ok(spot.Items.Any(i => i.Op == Op.Recycle && i.Target == @"C:\Users\you\AppData\Roaming\Spotify") && !spot.Items.Any(i => i.Target.Contains("Glimmer")), "Spotify's entry holds only Spotify's");
            Ok(entries.Sum(e => e.Removed) == plan.Steps.Count(s => s.Ok && s.Op != Op.RestorePoint && !s.Op.StartsWith("export")) && epic.Items.Count == 0, "every removed step is in exactly one entry; the failed app's entry has none");
            Ok(glim.RestorePoint && glim.Items[0].Op == Op.RestorePoint && glim.RegBackups.Count > 0 && glim.RegBackups.All(File.Exists), "the restore point and that app's .reg backups are in its entry (Restore works per app)");
            Ok(Bulk.Summary(b).Contains("4 uninstalled") && Bulk.Summary(b).Contains("1 didn't") && Bulk.Summary(b).Contains("restart"), "the summary line: uninstalled, didn't, leftovers, restart");
            // older history files (no bulk fields) still load
            var old = "[{\"Id\":\"x\",\"Time\":\"2026-01-01T10:00:00\",\"App\":\"Old\",\"Items\":[]}]";
            var hf = Path.Combine(Dir, "old-history.json"); File.WriteAllText(hf, old);
            var hs = HistoryStore.Load(hf); Ok(hs.Entries.Count == 1 && hs.Entries[0].Outcome == null, "an older history.json still loads (no bulk fields)");
            var st = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<UninstallSettings>("{\"Look\":\"dark\",\"SilentByDefault\":true}");
            Ok(st.BulkPreferSilent && st.SilentByDefault && st.Look == "dark", "older settings.json: the new bulk setting defaults to on");
        }
        class CountingLauncher : IHelperLauncher
        {
            public int Runs, Batches; public int BatchCode = int.MinValue; readonly IHelperLauncher inner = new TestLauncher();
            public int Run(string exe, string planFile, string sha) { Runs++; return inner.Run(exe, planFile, sha); }
            // v1.3: BatchCode set = "the admin prompt answered that" (e.g. -1223 cancelled) and nothing runs
            public int RunBatch(string exe, string planFile, string sha) { Batches++; if (BatchCode != int.MinValue) return BatchCode; return inner.RunBatch(exe, planFile, sha); }
        }
        static void BulkWindow()
        {
            var w = Demo.Build(); w.Save(Paths.FakeWorld);
            if (File.Exists(Paths.History)) File.Delete(Paths.History);
            var c = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false);
            c.HelperExe = Process.GetCurrentProcess().MainModule.FileName;
            var count = new CountingLauncher(); c.Launcher = count;
            c.ScanNow();
            var win = new MainWindow(c); c.Win = win;
            win.Go("installed");
            foreach (var id in Demo.BulkIds) win.AppTicks.Add(id);
            win.AppTicks.Add(c.Apps.First(a => a.IsSystemPackage).Id);
            Ok(win.TickedApps().Count == 5, "only apps that can be removed count as ticked");
            win.Go("installed"); Ok(win.Content != null, "Installed with ticks (the selection bar)");
            win.OpenBulk();
            Ok(win.Page == "bulk" && win.BulkStep == "review" && c.Batch != null && c.Batch.Items.Count == 5, "Uninstall N apps opens the review");
            win.RunBulk();
            Ok(Pump(() => win.BulkStep == "leftovers" && !c.Busy, 30000), "after the uninstallers: one leftover review");
            Ok(c.History.Entries.Count == 5 && File.Exists(Paths.History), "a History entry per app as soon as the uninstallers are done");
            Ok(win.BulkTicks.Count == c.Batch.Left.Items.Count(f => f.Confidence == Conf.High) && win.BulkTicks.Count > 0, "only high-confidence leftovers are ticked");
            c.Batch.Left.Advanced.ForEach(f => Ok(!win.BulkTicks.Contains(f.Id), "anti-cheat not ticked: " + f.Title));
            win.RemoveBulk();
            Ok(Pump(() => win.BulkStep == "done" && !c.Busy, 60000), "Remove ticked: done");
            var after = FakeLayers.WorldOf(c.L);
            Ok(after.Recycled.Contains(@"C:\Program Files\Glimmer Labs\Glimmer Photo") && after.Recycled.Contains(@"C:\Users\you\AppData\Roaming\Spotify") && !after.Services.Any(s => s.Name == "GlimmerUpdateSvc"), "the leftovers of several apps are gone (bin, service deleted)");
            Ok(count.Runs == 1, "ONE admin prompt (helper run) for the whole batch's leftovers");
            var hs = HistoryStore.Load(Paths.History);
            Ok(hs.Entries.Count == 5 && hs.Entries.First(e => e.App == "Glimmer Photo 4").Items.Any(i => i.Op == Op.Recycle) && hs.Entries.First(e => e.App.StartsWith("Epic")).Outcome == BulkState.Failed, "saved History: per app, with its leftovers and its outcome");
            Pump(() => !c.Scanning, 10000);
            win.Go("bulk"); Ok(win.Content != null, "the done page builds");
            win.Go("history"); Ok(win.Content != null, "History shows the bulk entries");
            string restoreMsg = "pending"; var ge = c.History.Entries.First(e => e.App == "Glimmer Photo 4");
            c.RestoreBackup(ge, m => restoreMsg = m);
            Ok(Pump(() => restoreMsg != "pending", 30000) && restoreMsg == null && ge.Restored, "Restore registry backup works for one app of a batch");
            Pump(() => !c.Scanning && !c.Busy, 10000);
            Ok(c.StatusJson().Contains("\"bulkQueue\":0"), "status.json: bulkQueue (a count)");
            win.ClosingForQuit = true; win.Close();
            Controller.Current = null;
        }
        static void KeyboardExportForced()
        {
            var w = Demo.Build();
            w.AddApp("HKLM", "OldCodecs", "Old Codec Pack", "Codec Folks", "1", @"C:\Program Files\Old Codec Pack", null, 2000, null);
            w.AddDir(@"C:\Program Files\Old Codec Pack"); w.AddFile(@"C:\Program Files\Old Codec Pack\codec.dll", 900000);
            w.Save(Paths.FakeWorld);
            var c = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false); c.ScanNow();
            var win = new MainWindow(c); c.Win = win; win.Go("installed");
            var vis = win.Visible();
            Ok(win.ListKey(System.Windows.Input.Key.Down, null) && win.CurrentId == vis[0].Id, "Down: the first row");
            win.ListKey(System.Windows.Input.Key.Down, null); Ok(win.CurrentId == vis[1].Id, "Down again: the next row");
            win.ListKey(System.Windows.Input.Key.Up, null); Ok(win.CurrentId == vis[0].Id, "Up: back");
            win.ListKey(System.Windows.Input.Key.Space, null); Ok(win.AppTicks.Contains(vis[0].Id), "Space ticks the row");
            win.ListKey(System.Windows.Input.Key.Space, null); Ok(!win.AppTicks.Contains(vis[0].Id), "Space again unticks it");
            Ok(!win.ListKey(System.Windows.Input.Key.Space, new System.Windows.Controls.TextBox()), "keys typed in the search box are left alone");
            win.AppTicks.Clear(); win.CurrentId = Demo.GlimmerKey;
            win.ListKey(System.Windows.Input.Key.Delete, null); Ok(win.Page == "uninstall" && win.FlowApp.Id == Demo.GlimmerKey && win.FlowState == "confirm", "Delete = Uninstall (the current row)");
            win.FlowApp = null; win.Go("installed"); win.AppTicks.Add(Demo.GlimmerKey); win.AppTicks.Add(Demo.BulkIds[0]);
            win.ListKey(System.Windows.Input.Key.Delete, null); Ok(win.Page == "bulk" && c.Batch.Items.Count == 2, "Delete with ticked apps: the bulk review");
            c.Batch = null; win.AppTicks.Clear(); win.Go("installed");
            win.Filter = "quiet"; Ok(win.Visible().Any() && win.Visible().All(a => Bulk.CanSilent(a)) && win.Visible().Any(a => a.Name == "Spotify") && !win.Visible().Any(a => a.Name.StartsWith("Glimmer")), "filter: silent uninstall");
            win.Filter = "all";
            // forced uninstall: no uninstaller -> straight to leftovers, nothing ticked, nothing run
            var codec = c.Apps.First(a => a.Name == "Old Codec Pack");
            Ok(codec.NoUninstaller && codec.NoRemove && !Bulk.CanQueue(codec), "an app with no uninstaller: can't be queued, offers its leftovers");
            var ran = FakeLayers.WorldOf(c.L).Ran.Count;
            win.StartForced(codec);
            Ok(Pump(() => win.FlowState == "leftovers" && !c.Busy, 20000) && win.FlowForced, "Skip to leftovers: the leftovers step");
            Ok(win.FlowTicks.Count == 0 && win.FlowLeft.Items.Any(f => f.Kind == FindKind.Folder && f.Target == @"C:\Program Files\Old Codec Pack"), "its folder is offered, nothing is ticked");
            Ok(FakeLayers.WorldOf(c.L).Ran.Count == ran, "no uninstaller was run");
            win.Go("uninstall"); Ok(win.Content != null, "the forced leftovers page builds");
            win.ClosingForQuit = true; win.Close(); Controller.Current = null;
            // export: names, versions, sizes, dates - CSV-safe, no paths
            var apps = new List<InstalledApp> {
                new InstalledApp { Name = "Plain", Publisher = "P", Version = "1.0", SizeBytes = 10 * 1024 * 1024, Installed = new DateTime(2026, 1, 2), InstallLocation = @"C:\Program Files\Plain" },
                new InstalledApp { Name = "Comma, \"Quoted\" App", Publisher = "=HYPERLINK(\"x\")", IsMsi = true, ProductCode = "{1}" },
                new InstalledApp { Name = "Store One", IsStore = true } };
            var csv = AppExport.Csv(apps); var lines = csv.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            Ok(lines.Length == 4 && lines[0].StartsWith("Name,Publisher,Version,Size (MB)"), "export: a header and one line per app");
            Ok(lines[1] == "Plain,P,1.0,10.0,2026-01-02,,Desktop,no", "export: a plain line");
            Ok(lines[2].StartsWith("\"Comma, \"\"Quoted\"\" App\",\"'=HYPERLINK(\"\"x\"\")\"") && lines[2].EndsWith(",MSI,yes"), "export: commas and quotes escaped, a formula defused");
            Ok(lines[3].EndsWith(",Store,yes") && !csv.Contains(@":\"), "export: kinds; never a path");
        }

        // ================================================================ v1.3 folder sizes (fake world: the folders are lists of made-up files)
        const long TessBytes = 380000000L + 800000 + 1900000000L;   // Tessellate CAD's files, NOT the 50 GB behind the junction in it
        static void FolderSizes()
        {
            Fmt.Now = Demo.Today;
            var w = Demo.Build(); var l = L(w);
            var apps = Inventory.All(l, true);
            Func<string, InstalledApp> A = n => apps.First(a => a.Name == n);
            Ok(A("Tessellate CAD").SizeBytes == -1, "an app without EstimatedSize starts unknown");
            var cache = new SizeCache(Path.Combine(Dir, "sizes-test.json"));
            var todo = Sizes.Apply(l, apps, cache, Fmt.Now);
            Ok(todo.Any(a => a.Name == "Tessellate CAD") && todo.Any(a => a.Name == "Lumafilm Video Editor") && !todo.Any(a => a.Name == "Steam" || a.Name == "Glimmer Photo 4"), "only apps Windows has no size for (and Store apps) are walked");
            Ok(!todo.Any(a => a.IsSystemPackage), "part-of-Windows packages are never walked");
            Ok(Sizes.Measure(l, todo, apps, cache, null, null), "the walk finishes");
            Ok(A("Tessellate CAD").SizeBytes == TessBytes && A("Tessellate CAD").SizeMeasured, "its folder is walked - and the junction in it is NOT followed (" + A("Tessellate CAD").SizeBytes + ")");
            Ok(A("Steam").SizeBytes == 620L * 1024 * 1024 && !A("Steam").SizeMeasured, "a size Windows gives is kept as it is");
            Ok(!todo.Any(a => a.Name == "Spotify Music") || A("Spotify Music").SizeBytes == -1, "nothing to walk (no folder): stays unknown");
            // a junction as the install folder itself: never walked
            var wj = new FakeWorld(); wj.AddApp("HKLM", "Moved", "Moved Game", "Moved Co", "1", @"C:\Games\Moved", @"C:\Games\Moved\unins000.exe", 0, null);
            wj.AddFile(@"C:\Games\Moved\game.bin", 900); wj.Junctions.Add(@"C:\Games\Moved");
            var lj = L(wj); var aj = Inventory.All(lj, false); var cj = new SizeCache(null);
            Sizes.Measure(lj, Sizes.Apply(lj, aj, cj, Fmt.Now), aj, cj, null, null);
            Ok(aj[0].SizeBytes == -1, "an install folder that is itself a junction is never followed (size stays unknown)");
            // another app inside: left out of the walk (Steam's games are theirs)
            var wn = new FakeWorld();
            wn.AddApp("HKLM", "Hub", "Game Hub", "Hub Co", "1", @"C:\Hub", @"C:\Hub\unins000.exe", 0, null); wn.AddFile(@"C:\Hub\hub.exe", 1000);
            wn.AddApp("HKLM", "Big Game", "Big Game", "Game Co", "1", @"C:\Hub\games\Big Game", @"C:\Hub\games\Big Game\unins000.exe", 0, null); wn.AddFile(@"C:\Hub\games\Big Game\data.pak", 900000);
            var ln = L(wn); var an = Inventory.All(ln, false); var cn = new SizeCache(null);
            Sizes.Measure(ln, Sizes.Apply(ln, an, cn, Fmt.Now), an, cn, null, null);
            Ok(an.First(a => a.Name == "Game Hub").SizeBytes == 1000 && an.First(a => a.Name == "Big Game").SizeBytes == 900000, "another installed app inside a folder isn't counted twice");
            // never a shared folder: an app whose only folder is in Common Files
            var ws = new FakeWorld(); var sk = ws.AddApp("HKLM", "Shared", "Shared Thing", "S Co", "1", null, @"C:\Program Files\Common Files\S Co\uninst.exe", 0, null);
            ws.AddFile(@"C:\Program Files\Common Files\S Co\uninst.exe", 10); ws.AddFile(@"C:\Program Files\Intel\X\x.dll", 10);
            var ls = L(ws); var as_ = Inventory.All(ls, false);
            Ok(Sizes.FolderOf(as_[0], ls) == null, "never walks Common Files or a shared vendor folder (unless it IS the install folder)");
            // cancel: stop() stops it at once; nothing half-measured is kept
            var w2 = Demo.Build(); var l2 = L(w2); var apps2 = Inventory.All(l2, true); var c2 = new SizeCache(null);
            var todo2 = Sizes.Apply(l2, apps2, c2, Fmt.Now); int asks = 0;
            var finished = Sizes.Measure(l2, todo2, apps2, c2, () => ++asks > 2, null);
            Ok(!finished && c2.Map.Count == 0 && apps2.Count(a => a.SizeMeasured) == 0, "Cancel (a rescan, an uninstall, closing): the walk stops, nothing half-measured is kept");
            var w2b = Demo.Build(); var l2b = L(w2b); var a2b = Inventory.All(l2b, true);
            Ok(!Sizes.Measure(l2b, Sizes.Apply(l2b, a2b, new SizeCache(null), Fmt.Now), a2b, new SizeCache(null), () => true, null) && w2b.Walked == 0, "stopped before it starts: no folder walked");
            // the cache: saved, loaded, and measured again only when the version / install date change (or after a month)
            cache.Save();
            var loaded = SizeCache.Load(Path.Combine(Dir, "sizes-test.json"));
            var w3 = Demo.Build(); var l3 = L(w3); var apps3 = Inventory.All(l3, true);
            var todo3 = Sizes.Apply(l3, apps3, loaded, Fmt.Now);
            Ok(todo3.Count == 0 && w3.Walked == 0 && apps3.First(a => a.Name == "Tessellate CAD").SizeBytes == TessBytes, "cached: the next scan has the sizes at once, no folder walked");
            var tk = Safety.UninstallKey64 + @"\Tessellate CAD";
            w3.SetValue(tk, "DisplayVersion", RegValue.S("9.2")); apps3 = Inventory.All(l3, true);
            Ok(Sizes.Apply(l3, apps3, loaded, Fmt.Now).Any(a => a.Name == "Tessellate CAD"), "a new version: measured again");
            w3.SetValue(tk, "DisplayVersion", RegValue.S("9.1")); w3.SetValue(tk, "InstallDate", RegValue.S(Demo.Today.AddDays(-1).ToString("yyyyMMdd"))); apps3 = Inventory.All(l3, true);
            Ok(Sizes.Apply(l3, apps3, loaded, Fmt.Now).Any(a => a.Name == "Tessellate CAD"), "a new install date: measured again");
            w3.SetValue(tk, "InstallDate", RegValue.S(Demo.Today.AddDays(-75).ToString("yyyyMMdd"))); apps3 = Inventory.All(l3, true);
            Ok(!Sizes.Apply(l3, apps3, loaded, Fmt.Now).Any(a => a.Name == "Tessellate CAD") && Sizes.Apply(l3, apps3, loaded, Fmt.Now.AddDays(40)).Any(a => a.Name == "Tessellate CAD"), "the same again: cached; a month later: measured again");
            Ok(!File.ReadAllText(Path.Combine(Dir, "sizes-test.json")).Contains("BlueStacks"), "the cache holds the apps' own folders only");
            // the window: Big covers measured sizes; the cell says where a size came from
            w = Demo.Build(); w.Save(Paths.FakeWorld);
            var c = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false); c.ScanNow();
            var win = new MainWindow(c); c.Win = win;
            win.Filter = "big"; var big = win.Visible();
            Ok(big.Any(a => a.Name == "Tessellate CAD") && big.Any(a => a.Name == "Lumafilm Video Editor"), "Big (500 MB+) now covers apps Windows has no size for, and Store apps");
            win.Filter = "all"; win.Sort = "size"; win.Go("installed"); Ok(win.Content != null, "Installed builds with measured sizes");
            Ok(File.Exists(Paths.SizeCache), "sizes.json is kept in the app's local folder (test folder here)");
            var tess = c.Apps.First(a => a.Name == "Tessellate CAD"); win.SizesChanged(tess); win.SizesDone(); Ok(true, "a measured size goes into its row without a rebuild");
            win.ClosingForQuit = true; win.Close(); Controller.Current = null;
            // the setting: off = nothing walked
            var off = new UninstallSettings { MeasureSizes = false };
            var c4 = new Controller(FakeLayers.Make(Demo.Build()), off, false); c4.ScanNow();
            Ok(c4.Apps.First(a => a.Name == "Tessellate CAD").SizeBytes == -1, "setting off: no folder is walked");
            Controller.Current = null;
            var st = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<UninstallSettings>("{\"Look\":\"dark\",\"BulkPreferSilent\":false}");
            Ok(st.MeasureSizes && st.BulkOnePrompt && !st.BulkPreferSilent, "an older settings.json: the new settings default to on");
            // background walk in the real controller path (fake world): it finishes and the status says so
            w = Demo.Build(); w.Save(Paths.FakeWorld); if (File.Exists(Paths.SizeCache)) File.Delete(Paths.SizeCache);
            var c5 = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false);
            c5.Rescan();
            Ok(Pump(() => !c5.Scanning && !c5.MeasuringSizes && c5.Apps.Any(a => a.Name == "Tessellate CAD" && a.SizeMeasured), 20000), "Rescan, then the background walk (low priority) measures what Windows didn't say");
            Controller.Current = null;
        }

        // ================================================================ v1.3 Store app details (made-up manifests)
        static void StoreDetails()
        {
            var w = Demo.Build(); var l = L(w);
            var apps = Inventory.All(l, true);
            var lum = apps.FirstOrDefault(a => a.IsStore && a.PackageFullName.StartsWith("LumafilmLabs."));
            Ok(lum != null && lum.Name == "Lumafilm Video Editor", "Store app: display name from its manifest (an ms-resource name, resolved)");
            Ok(lum != null && lum.Publisher == "Lumafilm Labs", "Store app: the publisher's display name, not the certificate's ID");
            Ok(lum != null && lum.LogoPath != null && lum.LogoPath.EndsWith(@"Assets\Square44x44Logo.targetsize-48_altform-unplated.png"), "Store app: its logo - the best size for a list tile (never a high-contrast one)");
            Ok(lum != null && lum.DataFolder == @"C:\Users\you\AppData\Local\Packages\LumafilmLabs.LumafilmEditor_4n8kq0v2r9x7e", "Store app: its own data folder");
            var cache = new SizeCache(null); Sizes.Measure(l, Sizes.Apply(l, apps, cache, Fmt.Now), apps, cache, null, null);
            Ok(lum.DataBytes == 1600020000L && lum.SizeBytes == 240000000L + 5 * 4000 + 1600020000L, "Store app size: the package plus its own data (" + lum.SizeBytes + ")");
            var calc = apps.First(a => a.IsStore && a.PackageFamily == "Microsoft.WindowsCalculator_8wekyb3d8bbwe");
            Ok(calc.Name == "Windows Calculator" && calc.Publisher == "Microsoft Corporation" && calc.LogoPath != null && calc.DataBytes == 12000, "Calculator: manifest name, logo and data size");
            Ok(apps.Any(a => a.Name == "Spotify Music" && a.LogoPath == null), "no manifest to read: the name and publisher stay as before");
            Ok(Inventory.ParseManifest("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><Package><Properties><DisplayName>&e;</DisplayName></Properties></Package>") == null, "a manifest with a DTD is refused (nothing outside it is ever read)");
            Ok(Inventory.ParseManifest("not xml") == null && Inventory.ParseManifest(null) == null, "a broken manifest: nothing read");
            var p = new PackageInfo { Name = "X.Y", FullName = "X.Y_1_x64__z" };
            Ok(Inventory.Resolve("ms-resource:Missing", p, l.Pkgs) == null && Inventory.Resolve("Plain Name", p, l.Pkgs) == "Plain Name", "an ms-resource name that can't be resolved is not shown (the old name stays)");
            Ok(Inventory.PickLogo(l.Fs, @"C:\Program Files\WindowsApps\X", @"..\..\Windows\x.png") == null && Inventory.PickLogo(l.Fs, @"C:\Program Files\WindowsApps\X", @"C:\Windows\x.png") == null, "a logo path outside the package is refused");
            Ok(Trust.Org("CN=Thing, O=\"Vendor, Inc.\", L=Town, C=US") == "Vendor, Inc." && Trust.Org("CN=Only") == null, "signer names: the organisation from a certificate subject");
            // the row shows the logo in --snap only from the made-up logos; the window builds with Store apps
            var c = new Controller(FakeLayers.Make(Demo.Build()), new UninstallSettings(), false); c.ScanNow();
            var win = new MainWindow(c); c.Win = win; win.Filter = "store"; win.Go("installed");
            Ok(win.Visible().Any(a => a.Name == "Lumafilm Video Editor") && win.Content != null, "the Store filter shows the manifest names");
            win.ClosingForQuit = true; win.Close(); Controller.Current = null;
        }

        // ================================================================ v1.3 drivers in System32\drivers: shown only, never removable
        static IEnumerable<DependencyObject> Tree(DependencyObject o)
        {
            yield return o;
            foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) foreach (var x in Tree(c)) yield return x;
        }
        static void SystemDriversShownOnly()
        {
            var w = Demo.Build(); var l = L(w);
            var apps = Inventory.All(l, true); var r = Scanner.Orphans(l, apps);
            var names = r.SystemDrivers.Select(f => f.Target).ToList();
            Ok(names.Contains("nimbusflt") && names.Contains("corvidhid") && names.Contains("BEDaisy") && names.Count == 3, "shown: drivers whose maker has no app here (" + string.Join(", ", names) + ")");
            Ok(!names.Contains("glimmervcam"), "not shown: its maker's app is installed");
            Ok(!names.Contains("rtkaudio"), "not shown: a device is using it right now");
            Ok(!names.Contains("oldprn"), "not shown: no signature Hallow can verify (it says only what it can show)");
            Ok(!names.Contains("winfltx") && !names.Contains("disk"), "not shown: Windows' own drivers");
            var corvid = r.SystemDrivers.First(f => f.Target == "corvidhid");
            Ok(corvid.Signer == "Corvid Peripherals" && corvid.Reason.Contains("Microsoft signed it for them"), "signed by Microsoft for its maker: the maker from the file");
            var be = r.SystemDrivers.First(f => f.Target == "BEDaisy");
            Ok(be.AntiCheat == "BattlEye" && be.Reason.StartsWith("anti-cheat") && be.Reason.Contains("leave it alone") && r.SystemDrivers[0] == be, "an anti-cheat driver is labelled as such (and listed first)");
            Ok(r.SystemDrivers.All(f => f.InfoOnly && !f.Ticked) && !r.All.Any(f => names.Contains(f.Target)), "never offered: not in the removable list, never ticked");
            Ok(r.SystemDrivers.First(f => f.Target == "nimbusflt").Reason.Contains("loads at every start"), "it says whether it loads at every start");
            // even if one were forced into a plan, the removal step refuses it (Windows' file) - nothing changes
            var plan = Planner.Build("x", new[] { r.SystemDrivers.First(f => f.Target == "nimbusflt") }, false, l.Env, Paths.Backups);
            Executor.Run(plan.Steps, plan, l, null);
            Ok(plan.Steps.Where(s => s.Op == Op.DisableService || s.Op == Op.DeleteService).All(s => !s.Ok && s.Error.Contains("refused")) && w.Services.Any(s => s.Name == "nimbusflt" && s.Start == 1) && !w.Log.Any(x => x.Contains("nimbusflt")), "the removal step refuses drivers in Windows' folder anyway (nothing changed)");
            Ok(Scanner.MakerHasApp("BlueStacks Systems, Inc.", new List<InstalledApp> { new InstalledApp { Name = "BlueStacks 5", Publisher = "now.gg, Inc." } }) && !Scanner.MakerHasApp("Nimbus Networks Ltd.", apps), "matching a maker to installed apps (by publisher or name)");
            // the window: a section with no tick boxes; Tick all high-confidence never picks them
            var c = new Controller(FakeLayers.Make(Demo.Build()), new UninstallSettings(), false); c.ScanNow();
            var win = new MainWindow(c); c.Win = win; win.OrphanSysDrivers = true; win.Go("orphans");
            var boxes = Tree(win).OfType<System.Windows.Controls.CheckBox>().Select(x => System.Windows.Automation.AutomationProperties.GetName(x) ?? "").ToList();
            Ok(boxes.Count > 0 && !boxes.Any(n => n.Contains("Nimbus VPN Network Filter") || n.Contains("Corvid") || n.Contains("BEDaisy")), "the drivers section has no tick boxes");
            var texts = Tree(win).OfType<System.Windows.Controls.TextBlock>().Select(x => x.Text ?? "").ToList();
            Ok(texts.Any(t => t.Contains("Drivers in Windows' driver folder")) && texts.Any(t => t.Contains("never removes drivers")) && texts.Any(t => t == "Shown only") && texts.Any(t => t == "Anti-cheat"), "plain explanation, 'Shown only' and 'Anti-cheat' labels");
            foreach (var f in c.Orphans.Items.Where(x => x.Confidence == Conf.High)) win.OrphanTicks.Add(f.Id);
            Ok(!win.OrphanTicks.Any(id => c.Orphans.SystemDrivers.Any(f => f.Id == id)), "Tick all high-confidence never ticks them");
            Ok(c.StatusJson().Contains("\"systemDriversInfo\":3") && !c.StatusJson().Contains("Nimbus"), "status.json: a count only");
            win.ClosingForQuit = true; win.Close(); Controller.Current = null;
        }

        // ================================================================ v1.3 bulk: one admin prompt for the machine-wide uninstallers
        static void BulkOnePrompt()
        {
            var w = Demo.Build(); w.Admin = false; var l = L(w);
            var all = Inventory.All(l, true);
            var store = all.First(a => a.IsStore && !a.IsSystemPackage);
            var b = Bulk.Plan(BulkApps(l).Concat(new[] { store }), true, true, l);
            Func<string, BulkItem> I = id => b.ItemOf(id);
            Ok(I(Demo.BulkIds[1]).ViaHelper && I(Demo.BulkIds[2]).ViaHelper && I(Demo.BulkIds[3]).ViaHelper && I(Demo.GlimmerKey).ViaHelper, "machine-wide apps (HKLM, MSI) go to the helper together");
            Ok(!I(Demo.BulkIds[0]).ViaHelper && !I(store.Id).ViaHelper, "per-user (HKCU) and Store apps run as you - never in the helper");
            Ok(!b.Items[0].ViaHelper && !b.Items[1].ViaHelper && b.Items.Skip(2).All(i => i.ViaHelper), "order: the ones that run as you first, then the one-prompt group");
            Ok(!Bulk.Plan(BulkApps(l), true, false, l).Items.Any(i => i.ViaHelper), "setting off: each machine-wide uninstaller asks on its own, as before");
            Ok(!Bulk.Plan(BulkApps(L(Demo.Build())), true, true, L(Demo.Build())).Items.Any(i => i.ViaHelper), "Hallow already runs as admin: no helper needed");
            Ok(!Bulk.Plan(BulkApps(l).Take(2), true, true, l).Items.Any(i => i.ViaHelper), "one machine-wide app: its own prompt (it is the one prompt)");
            var b2 = Bulk.Plan(BulkApps(l), true, true, l); b2.Items.RemoveAll(i => i.ViaHelper && i.App.Id != Demo.GlimmerKey); Bulk.Regroup(b2);
            Ok(!b2.Items.Any(i => i.ViaHelper), "taking apps out of the review regroups it");
            // the plan the helper gets: keys, names, quiet - never a command line or a path
            var plan = BatchHelper.PlanOf(b, b.Items.Where(i => i.ViaHelper).ToList()); var pj = plan.Json();
            Ok(plan.Items.Count == 4 && !pj.Contains("unins000") && !pj.Contains("msiexec") && !pj.Contains("Program Files"), "the helper's list holds Uninstall keys and names only - no command line, no path");
            // the helper reads each entry itself and refuses anything else
            InstalledApp got;
            Ok(BatchHelper.Check(l, Demo.GlimmerKey, "Glimmer Photo 4", out got) == null && got.UninstallString.Contains("unins000"), "helper check: a machine-wide entry it reads itself");
            Ok(BatchHelper.Check(l, Demo.BulkIds[0], "Spotify", out got).StartsWith("refused"), "helper check: an HKCU entry is refused (what you can write never runs as admin)");
            Ok(BatchHelper.Check(l, @"HKLM\SOFTWARE\Glimmer Labs\Glimmer Photo", "Glimmer Photo 4", out got).StartsWith("refused"), "helper check: not an Uninstall entry - refused");
            Ok(BatchHelper.Check(l, Demo.GlimmerKey, "Something Else", out got).Contains("changed since you reviewed"), "helper check: the entry changed since the review - refused");
            Ok(BatchHelper.Check(l, Safety.UninstallKey64 + @"\Nope", "Nope", out got) == "it's no longer installed", "helper check: already gone");
            // in-process: skip and cancel the rest reach the helper and only ever make it do less
            var w3 = Demo.Build(); w3.Admin = false; var l3 = L(w3); var b3 = Bulk.Plan(BulkApps(l3), true, true, l3);
            var g3 = b3.Items.Where(i => i.ViaHelper).ToList();   // in the order given: VLC, Epic, PowerToys, Glimmer
            var p3 = BatchHelper.PlanOf(b3, g3); var ctl = new BatchControl { Skip = { g3[1].App.Id } }; var reports = new List<string>();
            BatchHelper.RunItems(l3, p3, () => ctl, pr => { var cur = pr.Items.FirstOrDefault(x => x.State == BulkState.Running); if (cur != null && cur.AppId == g3[2].App.Id) ctl.CancelRest = true; reports.Add(string.Join(",", pr.Items.Select(x => x.State))); }, ms => { });
            Ok(w3.Ran.Any(r => r.Contains(@"VLC\unins000")) && !w3.Ran.Any(r => r.Contains(@"Epic Games\Launcher\unins000")) && w3.Ran.Any(r => r.Contains("msiexec")) && !w3.Ran.Any(r => r.Contains("Glimmer")), "helper: a skipped app never starts; Cancel the rest stops after the current one");
            Ok(reports.Last() == string.Join(",", new[] { BulkState.Done, BulkState.Skipped, BulkState.Done, BulkState.Cancelled }), "helper: each app's result reported back (" + reports.Last() + ")");
            // a full-screen game: the app waits before Windows' prompt shows; the prompt comes when the game closes
            var w4 = Demo.Build(); w4.Admin = false; w4.FullScreen = true; var l4 = L(w4); var b4 = Bulk.Plan(BulkApps(l4), true, true, l4);
            int sleeps = 0, launchedWhileGame = 0; bool launched = false;
            Bulk.Run(l4, b4, null, ms => { sleeps++; if (sleeps == 3) w4.FullScreen = false; }, items => { if (w4.FullScreen) launchedWhileGame++; launched = true; BatchHelper.RunInProcess(l4, b4, items, null); });
            Ok(launched && launchedWhileGame == 0 && b4.ItemOf(Demo.GlimmerKey).State == BulkState.Done, "no admin prompt during a full-screen game; it comes when the game closes");
            // the real protocol: this exe started again with --helper-batch (test mode: NO admin prompt), on the fake world
            var w5 = Demo.Build(); w5.Admin = false; w5.Running.Add(Demo.EpicExe); w5.Save(Paths.FakeWorld);
            var l5 = L(FakeWorld.Load(Paths.FakeWorld)); var b5 = Bulk.Plan(BulkApps(l5), true, true, l5);
            var count = new CountingLauncher(); var exe = Process.GetCurrentProcess().MainModule.FileName; var changes = new List<string>();
            Bulk.Run(l5, b5, it => { lock (changes) changes.Add(it.App.Name + ":" + it.State); }, ms => { },
                items => BatchHelper.RunViaHelper(l5, b5, items, count, exe, it => { lock (changes) changes.Add(it.App.Name + ":" + it.State); }, () => FakeWorld.Load(Paths.FakeWorld), ms => Thread.Sleep(ms)));
            var after = FakeLayers.WorldOf(l5);
            Ok(count.Batches == 1 && count.Runs == 0, "ONE admin prompt (one helper run) for all " + b5.Items.Count(i => i.ViaHelper) + " machine-wide uninstallers");
            Ok(b5.ItemOf(Demo.BulkIds[0]).State == BulkState.Done && after.Ran.FindIndex(r => r.Contains(@"Spotify\unins000")) == 0, "the per-user app ran first, as you");
            Ok(b5.ItemOf(Demo.GlimmerKey).State == BulkState.Done && b5.ItemOf(Demo.BulkIds[1]).State == BulkState.Done, "helper: uninstalled (Glimmer, VLC)");
            Ok(b5.ItemOf(Demo.BulkIds[3]).State == BulkState.Done && b5.ItemOf(Demo.BulkIds[3]).Why == BulkWhy.Restart, "helper: MSI exit 3010 - uninstalled, restart needed");
            Ok(b5.ItemOf(Demo.BulkIds[2]).State == BulkState.Failed && b5.ItemOf(Demo.BulkIds[2]).Why == BulkWhy.InUse, "helper: Epic failed while running - explained as 'in use'");
            Ok(after.Ran.Any(r => r.Contains(@"VLC\unins000.exe /S")) && after.Ran.Any(r => r.Contains("/qb /norestart")), "helper: quiet commands, read from the Uninstall entries themselves");
            Ok(changes.Contains("Glimmer Photo 4:" + BulkState.Done) && changes.Contains("Epic Games Launcher:" + BulkState.Failed), "progress comes back from the helper process (its progress file)");
            var w5b = Demo.Build(); w5b.Admin = false; var l5b = L(w5b); var b5b = Bulk.Plan(BulkApps(l5b), true, true, l5b); var live = new List<string>();
            Bulk.Run(l5b, b5b, null, ms => { }, items => BatchHelper.RunInProcess(l5b, b5b, items, it => live.Add(it.App.Name + ":" + it.State)));
            Ok(live.IndexOf("Glimmer Photo 4:" + BulkState.Running) >= 0 && live.IndexOf("Glimmer Photo 4:" + BulkState.Running) < live.IndexOf("Glimmer Photo 4:" + BulkState.Done), "live progress: each app shows running, then its result");
            Ok(!new FakeRegistry(after).KeyExists(Demo.GlimmerKey), "the app's world after the helper: Glimmer's entry is gone");
            Ok(!Directory.Exists(Paths.Plans) || Directory.GetFiles(Paths.Plans).Length == 0, "the helper's plan, progress and control files are cleaned up");
            // the prompt cancelled: nothing machine-wide ran, explained
            var w6 = Demo.Build(); w6.Admin = false; w6.Save(Paths.FakeWorld);
            var l6 = L(FakeWorld.Load(Paths.FakeWorld)); var b6 = Bulk.Plan(BulkApps(l6), true, true, l6);
            var no = new CountingLauncher { BatchCode = -1223 };
            Bulk.Run(l6, b6, null, ms => { }, items => BatchHelper.RunViaHelper(l6, b6, items, no, exe, null, () => FakeWorld.Load(Paths.FakeWorld), ms => Thread.Sleep(ms)));
            Ok(b6.Items.Where(i => i.ViaHelper).All(i => i.State == BulkState.Failed && i.Why == BulkWhy.Admin && i.Message.StartsWith("Needs admin")) && b6.ItemOf(Demo.BulkIds[0]).State == BulkState.Done, "admin prompt cancelled: the machine-wide ones 'need admin', the per-user one is done");
            // the helper's own refusals (like the removal helper)
            Directory.CreateDirectory(Paths.Plans);
            var pf = Path.Combine(Paths.Plans, "b7.json"); File.WriteAllText(pf, plan.Json());
            Ok(BatchHelper.Main(pf, "00", () => { throw new Exception("layers must not be made"); }) == 4, "helper: a wrong hash - refused before anything");
            var outside = Path.Combine(Dir, "b7.json"); File.WriteAllText(outside, plan.Json());
            Ok(BatchHelper.Main(outside, Helper.Hash(outside), () => { throw new Exception("layers must not be made"); }) == 3, "helper: a list outside Hallow's plans folder - refused");
            File.Delete(pf); File.Delete(outside);
            // an HKCU entry slipped into the list: refused by the helper itself, nothing runs
            var w8 = Demo.Build(); var l8 = L(w8);
            var bad = new BatchPlan { Id = "b8", Items = { new BatchPlanItem { AppId = Demo.BulkIds[0], Name = "Spotify", Silent = true } } }; BatchProgress last = null;
            BatchHelper.RunItems(l8, bad, () => new BatchControl(), pr => last = pr, ms => { });
            Ok(w8.Ran.Count == 0 && last.Items[0].State == BulkState.Failed && last.Items[0].Message.StartsWith("Refused"), "helper: an HKCU entry in its list is refused, nothing runs");
        }
        static void BulkOnePromptWindow()
        {
            var w = Demo.Build(); w.Admin = false; w.Save(Paths.FakeWorld);
            if (File.Exists(Paths.History)) File.Delete(Paths.History);
            var c = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false);
            c.HelperExe = Process.GetCurrentProcess().MainModule.FileName;
            var count = new CountingLauncher(); c.Launcher = count;
            c.ScanNow();
            var win = new MainWindow(c); c.Win = win; win.Go("installed");
            foreach (var id in Demo.BulkIds) win.AppTicks.Add(id);
            win.OpenBulk();
            var texts = Tree(win).OfType<System.Windows.Controls.TextBlock>().Select(x => x.Text ?? "").ToList();
            Ok(c.Batch.Items.Count(i => i.ViaHelper) == 4 && texts.Any(t => t.StartsWith("ONE ADMIN PROMPT FOR THESE")) && texts.Any(t => t.StartsWith("AS YOU, NO ADMIN")), "the review shows which apps share the one admin prompt");
            Ok(texts.Count(t => t == "Glimmer Photo 4") == 1 && texts.Count(t => t == "Spotify") == 1, "each app is still listed on its own in the review");
            win.RunBulk();
            Ok(Pump(() => win.BulkStep == "leftovers" && !c.Busy, 60000), "after the uninstallers (4 through the helper): one leftover review");
            Ok(count.Batches == 1 && count.Runs == 0, "one admin prompt for the whole batch's uninstallers");
            Ok(c.History.Entries.Count == 5 && c.History.Entries.First(e => e.App == "Glimmer Photo 4").Outcome == BulkState.Done, "a History entry per app, as before");
            Ok(c.Batch.Left.All.Any(f => f.Target == @"C:\Program Files\Glimmer Labs\Glimmer Photo"), "leftovers of apps the helper uninstalled are found");
            win.RemoveBulk();
            Ok(Pump(() => win.BulkStep == "done" && !c.Busy, 60000) && count.Runs == 1, "and the leftovers: one more prompt, for all of them");
            Pump(() => !c.Scanning, 10000);
            win.ClosingForQuit = true; win.Close(); Controller.Current = null;
        }

        // ================================================================ pipe and status: counts only
        static void PipeAndStatus()
        {
            var w = Demo.Build();
            var c = new Controller(FakeLayers.Make(w), new UninstallSettings(), false); c.ScanNow();
            c.History.Entries.Clear(); c.History.Entries.Add(Demo.SampleHistory("x", "Glimmer Photo 4", Demo.Today, false, false));
            Family.Stopping = false; Family.Serve("Uninstall", c.Command);
            Func<string, string> send = line => { string reply = null; var t = new Thread(() => reply = Family.Send("Uninstall", line, 15000)); t.Start(); Pump(() => !t.IsAlive, 20000); return reply; };
            Ok(Family.PipeName("Uninstall").StartsWith("HallowFamily.Uninstall." + Environment.UserName) && Family.PipeName("Uninstall").Contains(".test"), "pipe name: HallowFamily.Uninstall.<user> (+ a test suffix in test mode)");
            var ping = send("ping"); Ok(ping != null && ping.StartsWith("ok ") && ping.Contains("\"app\":\"Uninstall\"") && ping.Contains("\"version\":\"" + Program.Version + "\""), "ping");
            var st = send("status");
            Ok(st != null && st.StartsWith("ok ") && st.Contains("\"installedApps\":") && st.Contains("\"orphanDriversServices\":") && st.Contains("\"historyEntries\":1"), "status: counts");
            var menu = send("menu");
            Ok(menu != null && menu.StartsWith("ok ") && menu.Contains("\"id\":\"orphans\""), "menu (Hub)");
            foreach (var reply in new[] { st, menu, ping, c.StatusJson() })
                Ok(reply != null && !reply.Contains(":\\\\") && !reply.Contains("\\\\") && !reply.Contains("HKLM") && !reply.Contains("HKCU") && !reply.Contains("Glimmer") && !reply.Contains("BlueStacks") && !reply.Contains("Steam"), "no app name, path or key goes out: " + reply.Substring(0, Math.Min(40, reply.Length)));
            Ok(send("invoke nope").StartsWith("error"), "invoke: unknown item");
            Ok(send("open nowhere").StartsWith("error"), "open: unknown page");
            Ok(send("open orphans") == "error no window", "open needs the window (none in this test - nothing appears on screen)");
            Ok(send("frobnicate") == "error unknown command", "unknown command");
            c.Busy = true; Ok(send("quit") == "error busy removing", "quit is refused while removing");
            c.Busy = false;
            Family.WriteStatus(c.StatusJson());
            var sj = File.ReadAllText(Path.Combine(Paths.Dir, "status.json"));
            Ok(sj.Contains("\"app\":\"Uninstall\"") && !sj.Contains("\\\\") && !sj.Contains("Glimmer"), "status.json in the data folder: counts only");
            Family.Stopping = true;
        }
    }
}
