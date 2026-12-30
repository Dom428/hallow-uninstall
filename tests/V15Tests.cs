// 1.5 tests: dead right-click menu handlers (found, backed up, deleted only while their DLL is still gone, put back from the backup),
// browser extensions left behind (shown only; Open starts the browser at its own extensions page; profiles never written), and
// drivers judged by their catalog's signer with the device they were for. FAKE world only: the registry, files, browser profiles and
// catalogs here are lists in memory. Nothing on this PC is read or changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HallowUninstall.Tests
{
    public static partial class Run
    {
        static FakeWorld World15() { var w = Demo.Build(); Demo.AddShellAndBrowsers(w); Demo.AddDrivers15(w); return w; }
        static Finding Shell(IEnumerable<Finding> l, string leafOrTitle) { return l.FirstOrDefault(f => f.Kind == FindKind.ShellExt && (PathX.Leaf(f.Target) == leafOrTitle || f.Title == leafOrTitle)); }

        static void V15()
        {
            ShellExtOrphans();
            ShellExtSafety();
            ShellExtRemoveAndRestore();
            ShellExtLeftovers();
            BrowserExtensions();
            BrowserLeftoversAndOpen();
            CatalogDriversAndDevices();
            V15Window();
        }

        // ================================================================ shell extensions
        static void ShellExtOrphans()
        {
            var w = World15(); var l = L(w); var apps = Inventory.All(l, true); var r = Scanner.Orphans(l, apps);
            var nz = Shell(r.Items, "NimbusZip"); var lum = Shell(r.Items, "LumenPanel"); var pdf = Shell(r.Items, "OldPdfTool");
            Ok(nz != null && nz.Confidence == Conf.High && nz.Reason.Contains("right-click menu handler for files") && nz.Reason.Contains("DLL is gone") && nz.Detail.EndsWith(@"NimbusZip\nzshell64.dll"), "1.5 shell: a right-click menu handler whose DLL is gone (High)");
            Ok(lum != null && lum.Confidence == Conf.High && lum.Reason.Contains("folder backgrounds") && lum.Detail == @"C:\Program Files\Lumen Display\lumenctx.dll", "1.5 shell: a folder-background handler, its DLL path expanded (%ProgramFiles%)");
            Ok(pdf != null && pdf.Reason.Contains("32-bit apps") && pdf.Target.StartsWith(@"HKLM\SOFTWARE\WOW6432Node\Classes\"), "1.5 shell: a 32-bit handler (WOW6432Node), its class from the 32-bit view");
            var unreg = r.Items.FirstOrDefault(f => f.Kind == FindKind.ShellExt && f.Target.EndsWith("{A1B2C3D4-0000-4000-8000-00000000A004}") && f.Target.Contains(@"\shellex\"));
            Ok(unreg != null && unreg.Confidence == Conf.Low && unreg.Reason.Contains("no class is registered"), "1.5 shell: a handler with nothing registered for it: Low");
            Ok(Shell(r.Items, "7-Zip") == null && Shell(r.Items, "Sharing") == null && Shell(r.Items, "GlimmerEdit") == null, "1.5 shell: not shown: a working handler, Windows' own (its DLL in Windows), an installed app's working one");
            var npp = Shell(r.Items, "ANotepad++64");
            Ok(npp != null && npp.Confidence == Conf.Medium && npp.Reason.Contains("still installed"), "1.5 shell: its DLL is missing but its app is still installed: Medium, says repairing may be better");
            Ok(!r.Items.Any(f => f.Kind == FindKind.ShellExt && f.Target.EndsWith(@"CLSID\{B298D29A-A6ED-11DE-BA8C-A68E55D89593}")), "1.5 shell: an installed app's COM class isn't offered");
            var cls = r.Items.FirstOrDefault(f => f.Kind == FindKind.ShellExt && f.Target == @"HKLM\SOFTWARE\Classes\CLSID\{A1B2C3D4-0000-4000-8000-00000000A001}");
            Ok(cls != null && cls.Confidence == Conf.Medium && cls.Title.Contains("NimbusZip Shell Extension"), "1.5 shell: the dead handler's COM class too (Medium - never ticked for you)");
            Ok(r.Items.Where(f => f.Kind == FindKind.ShellExt).All(f => ShellExts.CheckKey(f.Target) == null) && !r.Items.Any(f => f.Ticked), "1.5 shell: every one is a key the rule allows; nothing ticked in Orphans");
            // the older world (no shell extensions): nothing new appears
            var r0 = Scanner.Orphans(L(Demo.Build()), Inventory.All(L(Demo.Build()), true));
            Ok(!r0.Items.Any(f => f.Kind == FindKind.ShellExt) && r0.Browser.Count == 0, "1.5 shell: a PC without them: no shell or browser findings");
        }
        static void ShellExtSafety()
        {
            Ok(ShellExts.CheckKey(@"HKLM\SOFTWARE\Classes\*\shellex\ContextMenuHandlers\NimbusZip") == null && ShellExts.CheckKey(@"HKCU\Software\Classes\Directory\Background\shellex\DragDropHandlers\X") == null &&
               ShellExts.CheckKey(@"HKLM\SOFTWARE\WOW6432Node\Classes\CLSID\{A1B2C3D4-0000-4000-8000-00000000A001}") == null, "1.5 shell rule: one handler's key, or one CLSID key - allowed");
            var refused = new[] {
                @"HKLM\SOFTWARE\Classes\*\shellex\ContextMenuHandlers", @"HKLM\SOFTWARE\Classes\*\shellex", @"HKLM\SOFTWARE\Classes\*", @"HKLM\SOFTWARE\Classes\.txt",
                @"HKLM\SOFTWARE\Classes\*\shell\open", @"HKLM\SOFTWARE\Classes\CLSID", @"HKLM\SOFTWARE\Classes\CLSID\{A1B2C3D4-0000-4000-8000-00000000A001}\InprocServer32",
                @"HKLM\SOFTWARE\Classes\CLSID\NotAGuid", @"HKLM\SOFTWARE\Classes\txtfile\shellex\ContextMenuHandlers\X", @"HKLM\SOFTWARE\Classes\*\shellex\ContextMenuHandlers\A\B",
                @"HKLM\SOFTWARE\Classes\*\shellex\ContextMenuHandlers\*", @"HKLM\SYSTEM\Classes\*\shellex\ContextMenuHandlers\X", @"HKLM\SOFTWARE\Microsoft\Windows" };
            Ok(refused.All(k => ShellExts.CheckKey(k) != null), "1.5 shell rule: never a type, a handler list, a verb, a file type, a class's sub-key or anything else");
            Ok(Safety.CheckKey(@"HKLM\SOFTWARE\Classes\*\shellex\ContextMenuHandlers\NimbusZip") != null, "1.5 shell rule: the general key rule still refuses Classes (only the shell rule lets these through)");
            Ok(ShellExts.Within(@"HKLM\SOFTWARE\Classes\CLSID\{A1B2C3D4-0000-4000-8000-00000000A001}\InprocServer32") && !ShellExts.Within(@"HKLM\SOFTWARE\Classes\.txt"), "1.5 shell rule: a backup may write back a class's own sub-keys, nothing else");
        }
        static void ShellExtRemoveAndRestore()
        {
            var w = World15(); var l = L(w); var r = Scanner.Orphans(l, Inventory.All(l, true));
            var nz = Shell(r.Items, "NimbusZip"); var cls = r.Items.First(f => f.Target.EndsWith("{A1B2C3D4-0000-4000-8000-00000000A001}") && f.Target.Contains(@"\CLSID\"));
            var lum = Shell(r.Items, "LumenPanel");
            var plan = Planner.Build("Orphans", new[] { nz, cls, lum }, false, l.Env, Paths.Backups);
            Ok(plan.Steps.Count(s => s.Op == Op.ExportKey) == 3 && plan.Steps.Count(s => s.Op == Op.DeleteKey) == 3 && plan.Steps.All(s => s.Admin) && plan.Steps.First(s => s.Op == Op.DeleteKey).Kind == "Shell extension", "1.5 shell: planned as keys - .reg backup, then delete (HKLM: admin)");
            // the Lumen DLL is back by the time it runs (the app was reinstalled): that one is refused, the others go
            w.AddFile(@"C:\Program Files\Lumen Display\lumenctx.dll", 1000);
            Executor.Run(plan.Steps, plan, l, null);
            var dk = plan.Steps.Where(s => s.Op == Op.DeleteKey).ToList();
            Ok(dk.First(s => s.Target == nz.Target).Ok && dk.First(s => s.Target == cls.Target).Ok && !w.Keys.ContainsKey(nz.Target) && !w.Keys.ContainsKey(cls.Target) && !w.Keys.ContainsKey(cls.Target + @"\InprocServer32"), "1.5 shell: the dead handler and its class are deleted");
            var lumStep = dk.First(s => s.Target == lum.Target);
            Ok(!lumStep.Ok && lumStep.Error.Contains("refused") && lumStep.Error.Contains("DLL is there now") && w.Keys.ContainsKey(lum.Target), "1.5 shell: checked again when it runs - its DLL is back, so it's refused (nothing changed)");
            var backups = plan.Steps.Where(s => s.Op == Op.ExportKey && s.Ok && File.Exists(s.Backup)).Select(s => s.Backup).ToList();
            Ok(backups.Count == 3 && File.ReadAllText(backups[1]).Contains("InprocServer32") && File.ReadAllText(backups[0]).Contains(@"[HKEY_LOCAL_MACHINE\SOFTWARE\Classes\*\shellex\ContextMenuHandlers\NimbusZip]"), "1.5 shell: .reg backups first (the class with its InprocServer32)");
            // put back from History (reg import of Hallow's own backups)
            var rp = Planner.Restore("Orphans", backups.Take(2), Paths.Backups);
            Executor.Run(rp.Steps, rp, l, null);
            Ok(rp.Steps.All(s => s.Ok) && w.Keys.ContainsKey(nz.Target) && new FakeRegistry(w).Get(cls.Target + @"\InprocServer32", "").Text.EndsWith("nzshell64.dll"), "1.5 shell: restoring the backups puts the handler and its class back");
            // a tampered backup that writes elsewhere under Classes is refused
            var bad = Path.Combine(Paths.Backups, "tampered-15.reg"); Directory.CreateDirectory(Paths.Backups);
            File.WriteAllText(bad, "Windows Registry Editor Version 5.00\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Classes\\*\\shellex\\ContextMenuHandlers\\Ok]\r\n@=\"x\"\r\n\r\n[HKEY_LOCAL_MACHINE\\SOFTWARE\\Classes\\exefile\\shell\\open\\command]\r\n@=\"evil.exe\"\r\n", System.Text.Encoding.Unicode);
            var tp = Planner.Restore("x", new[] { bad }, Paths.Backups); Executor.Run(tp.Steps, tp, l, null);
            Ok(!tp.Steps[0].Ok && tp.Steps[0].Error.Contains("outside the keys") && !w.Keys.ContainsKey(@"HKLM\SOFTWARE\Classes\exefile\shell\open\command"), "1.5 shell: a backup that writes outside those keys is refused");
            File.Delete(bad);
            // Windows' own handler, forced into a plan: refused
            var win = new Finding { Kind = FindKind.ShellExt, Target = @"HKLM\SOFTWARE\Classes\*\shellex\ContextMenuHandlers\Sharing", Title = "Sharing" };
            var wp = Planner.Build("x", new[] { win }, false, l.Env, Paths.Backups); Executor.Run(wp.Steps, wp, l, null);
            Ok(!wp.Steps.First(s => s.Op == Op.DeleteKey).Ok && w.Keys.ContainsKey(win.Target), "1.5 shell: Windows' own handler is refused when it runs (part of Windows)");
        }
        static void ShellExtLeftovers()
        {
            var w = World15(); var l = L(w); var apps = Inventory.All(l, true); var glim = apps.First(a => a.Id == Demo.GlimmerKey);
            AppUninstaller.Run(l, glim, false, null);
            var others = Inventory.All(l, true);
            var r = Scanner.Leftovers(l, glim, others);
            var ge = Shell(r.Items, "GlimmerEdit"); var gc = r.Items.FirstOrDefault(f => f.Kind == FindKind.ShellExt && f.Target.EndsWith("00000000A005}"));
            Ok(ge != null && ge.Confidence == Conf.High && ge.Ticked && ge.Reason.Contains("in the app's folder") && gc != null && gc.Confidence == Conf.Medium && !gc.Ticked, "1.5 shell leftovers: its handler (ticked) and its class (not ticked)");
            Ok(Shell(r.Items, "NimbusZip") == null && Shell(r.Items, "7-Zip") == null, "1.5 shell leftovers: other apps' handlers aren't this app's");
            // its DLL still exists: deleting the handler is allowed only because its folder goes to the Recycle Bin in the same removal
            var folder = r.Items.First(f => f.Kind == FindKind.Folder && f.Target == @"C:\Program Files\Glimmer Labs\Glimmer Photo");
            var p1 = Planner.Build("Glimmer", new[] { ge }, false, l.Env, Paths.Backups); Executor.Run(p1.Steps, p1, l, null);
            Ok(!p1.Steps.First(s => s.Op == Op.DeleteKey).Ok && w.Keys.ContainsKey(ge.Target), "1.5 shell leftovers: alone (its DLL stays) - refused");
            var p2 = Planner.Build("Glimmer", new[] { ge, folder }, false, l.Env, Paths.Backups); Executor.Run(p2.Steps, p2, l, null);
            Ok(p2.Steps.First(s => s.Op == Op.DeleteKey).Ok && !w.Keys.ContainsKey(ge.Target) && w.Recycled.Contains(folder.Target), "1.5 shell leftovers: with its folder going to the Recycle Bin - removed");
        }

        // ================================================================ browser extensions
        static void BrowserExtensions()
        {
            var w = World15(); var before = new Dictionary<string, string>(w.Texts); var keys0 = w.Keys.Count;
            var l = L(w); var r = Scanner.Orphans(l, Inventory.All(l, true));
            Func<string, Finding> B = n => r.Browser.FirstOrDefault(f => f.Title == n);
            var nim = B("Nimbus VPN Proxy"); var blue = B("BlueStacks Web Helper"); var sync = B("PhotoSync Bridge"); var coup = B("ShopSmart Coupons"); var ff = B("Nimbus VPN for Firefox");
            Ok(nim != null && nim.Reason.Contains("through the registry") && nim.Detail.Contains("Chrome") && nim.Detail.Contains("Personal"), "1.5 browser: an extension an app put there through the registry, whose entry is gone (profile name from Local State)");
            Ok(blue != null && blue.Reason.Contains("its folder has no installed app"), "1.5 browser: one whose installer file is in an orphan folder");
            Ok(sync != null && sync.Reason.Contains("com.photosync.bridge") && sync.Reason.Contains("is gone") && sync.Detail.Contains("v0.9.4"), "1.5 browser: one whose native helper program is gone (name + version from its manifest.json)");
            Ok(coup != null && coup.Browser == "Edge" && coup.Reason.Contains("file it installed it from is gone"), "1.5 browser: Edge, its installer file is gone");
            Ok(ff != null && ff.Browser == "Firefox" && ff.Detail.Contains("default-release") && ff.Reason.Contains("registry"), "1.5 browser: a Firefox add-on an app registered (winreg-app-global), its entry gone");
            Ok(B("Calm Blocker") == null && B("Chrome PDF Viewer") == null && B("Form Autofill") == null && B("Glimmer Photo Clipper") == null && r.Browser.Count == 5, "1.5 browser: not shown: your own, the browser's own, one whose helper works (" + r.Browser.Count + ")");
            Ok(r.Browser.All(f => f.InfoOnly && !f.Ticked && f.Confidence == Conf.Medium) && !r.All.Any(f => f.Kind == FindKind.BrowserExt), "1.5 browser: shown only - never in the removable list");
            var plan = Planner.Build("x", r.Browser, false, l.Env, Paths.Backups);
            Ok(plan.Steps.Count == 0, "1.5 browser: even forced into a plan, nothing is planned for them");
            Ok(w.Texts.Count == before.Count && w.Texts.All(kv => before.ContainsKey(kv.Key) && before[kv.Key] == kv.Value) && w.Keys.Count == keys0 && w.Log.Count == 0, "1.5 browser: the profiles and registry are only read (nothing written)");
            Ok(BrowserExts.Message(l, @"C:\Users\you\AppData\Local\Google\Chrome\User Data\Default\Extensions\" + Demo.ExtId("Glimmer Photo Clipper") + @"\2.1.0_0", "en", "__MSG_APPNAME__") == "Glimmer Photo Clipper", "1.5 browser: __MSG_ names from _locales (any case)");
            Ok(Demo.ExtId("x").Length == 32 && Demo.ExtId("x").All(ch => ch >= 'a' && ch <= 'p'), "1.5 browser: made-up ids look like Chrome's (32 letters a-p)");
        }
        static void BrowserLeftoversAndOpen()
        {
            var w = World15(); var l = L(w); var glim = Inventory.All(l, true).First(a => a.Id == Demo.GlimmerKey);
            AppUninstaller.Run(l, glim, false, null);
            var r = Scanner.Leftovers(l, glim, Inventory.All(l, true));
            var clip = r.Browser.FirstOrDefault(f => f.Title == "Glimmer Photo Clipper");
            Ok(clip != null && clip.Reason.Contains("was in Glimmer Photo 4's folder") && r.Browser.Count == 1, "1.5 browser leftovers: the extension whose helper was in the app's folder - and only that (" + r.Browser.Count + ")");
            Ok(clip.OpenExe == @"C:\Program Files\Google\Chrome\Application\chrome.exe" && clip.OpenArgs == "chrome://extensions/?id=" + Demo.ExtId("Glimmer Photo Clipper"), "1.5 browser: Open = Chrome (App Paths) at its own extensions page, at this extension");
            Ok(BrowserExts.Open(l, clip) == null && w.Opened.Count == 1 && w.Opened[0].EndsWith("chrome://extensions/?id=" + Demo.ExtId("Glimmer Photo Clipper")), "1.5 browser: Open starts the browser (nothing else)");
            var ro = Scanner.Orphans(l, Inventory.All(l, true));
            var ff = ro.Browser.First(f => f.Browser == "Firefox"); var edge = ro.Browser.First(f => f.Browser == "Edge");
            Ok(ff.OpenExe.EndsWith(@"Mozilla Firefox\firefox.exe") && ff.OpenArgs == "about:addons" && edge.OpenExe.EndsWith(@"Edge\Application\msedge.exe") && edge.OpenArgs.StartsWith("edge://extensions/?id="), "1.5 browser: Firefox -> about:addons, Edge found in its usual place");
            w.Files.Remove(@"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe");
            var noEdge = Scanner.Orphans(l, Inventory.All(l, true)).Browser.First(f => f.Browser == "Edge");
            var err = BrowserExts.Open(l, noEdge);
            Ok(noEdge.OpenExe == null && err != null && err.Contains("edge://extensions") && w.Opened.Count == 1, "1.5 browser: the browser isn't found - says where to go, starts nothing");
            Ok(BrowserExts.Open(l, new Finding { Kind = FindKind.Folder, OpenExe = "x.exe" }) != null && w.Opened.Count == 1, "1.5 browser: Open refuses anything that isn't a browser extension");
        }

        // ================================================================ drivers: catalog signers, devices
        static void CatalogDriversAndDevices()
        {
            var w = World15(); var l = L(w); var r = Scanner.Orphans(l, Inventory.All(l, true));
            Func<string, Finding> D = n => r.SystemDrivers.FirstOrDefault(f => f.Target == n);
            var pulse = D("pulsefx"); var aur = D("aurorargb");
            Ok(pulse != null && pulse.Signer == "Pulse Acoustics Inc." && pulse.Reason.Contains("in its Windows catalog") && pulse.InfoOnly, "1.5 drivers: catalog-signed by its maker (no app): shown, judged by the catalog's signer");
            Ok(aur != null && aur.Signer == "Aurora Lighting" && aur.Reason.Contains("Microsoft signed it for them, in its catalog"), "1.5 drivers: catalog-signed by Microsoft for a maker: the maker from the driver package's provider");
            Ok(D("kbdinbox") == null && D("oldprn") == null, "1.5 drivers: not shown: Windows' own (catalog signed by Microsoft Windows), unsigned");
            Ok(pulse.Device == "Pulse Studio USB Headset (MEDIA, oem57.inf)", "1.5 drivers: the device it was for, from Plug and Play (" + pulse.Device + ")");
            Ok(D("corvidhid").Device == "Corvid K90 Macro Keypad (Keyboard)" && aur.Device == "Aurora RGB Lighting Controller (System, oem63.inf)", "1.5 drivers: FriendlyName, or the package's DriverDesc");
            Ok(D("nimbusflt").Device == "Nimbus VPN Network Filter (NDIS) (NetService, oem12.inf)", "1.5 drivers: no device: the INF that copies it says what it's for (" + D("nimbusflt").Device + ")");
            Ok(D("BEDaisy").AntiCheat == "BattlEye" && r.SystemDrivers[0].Target == "BEDaisy" && r.SystemDrivers.All(f => f.InfoOnly) && !r.All.Any(f => f.Kind == FindKind.Driver && f.InfoOnly), "1.5 drivers: still shown only, anti-cheat first and labelled");
            var plan = Planner.Build("x", new[] { pulse }, false, l.Env, Paths.Backups); Executor.Run(plan.Steps, plan, l, null);
            Ok(plan.Steps.Where(s => s.Op == Op.DeleteService).All(s => !s.Ok) && w.Services.Any(s => s.Name == "pulsefx"), "1.5 drivers: forced into a plan, still refused (Windows' folder)");
            var inf = DriverInfo.ParseInf("[Version]\nClass=HIDClass ; c\nProvider=\"%M%\"\n[Manufacturer]\n%M%=Models,NTamd64.10.0\n[Models.NTamd64.10.0]\n%D1%=Inst,HID\\VID_1\n\"Plain; name\"=Inst,HID\\VID_2\n[Strings]\nM=\"Maker; Inc\"\nD1=\"Device One\"\n[Strings.0409]\nD1=\"Ignored\"\n");
            Ok(inf.Class == "HIDClass" && inf.Provider == "Maker; Inc" && inf.Devices.SequenceEqual(new[] { "Device One", "Plain; name" }), "1.5 drivers: INF reading - comments, quotes, [Strings], decorated models sections");
            Ok(DriverInfo.Clean("@oem1.inf,%x%;Real Name") == "Real Name" && DriverInfo.Clean("@oem1.inf,%x%") == null && DriverInfo.Clean("Plain") == "Plain", "1.5 drivers: device descriptions (@inf,%id%;text)");
        }

        // ================================================================ the window
        static void V15Window()
        {
            var c = new Controller(FakeLayers.Make(World15()), new UninstallSettings(), false); c.ScanNow();
            var win = new MainWindow(c); c.Win = win; win.OrphanSysDrivers = true; win.Go("orphans");
            var texts = Tree(win).OfType<System.Windows.Controls.TextBlock>().Select(x => x.Text ?? "").ToList();
            Ok(texts.Any(t => t.StartsWith("RIGHT-CLICK MENU (SHELL EXTENSIONS)")) && texts.Any(t => t.StartsWith("  Browser extensions left behind  ·  5")) && texts.Any(t => t.Contains("never changes them")), "1.5 window: a right-click menu group and a browser extensions section that explains itself");
            Ok(texts.Any(t => t == "For: Pulse Studio USB Headset (MEDIA, oem57.inf)"), "1.5 window: a driver says which device it was for");
            var boxes = Tree(win).OfType<System.Windows.Controls.CheckBox>().Select(x => System.Windows.Automation.AutomationProperties.GetName(x) ?? "").ToList();
            Ok(boxes.Any(n => n == "Remove NimbusZip") && !boxes.Any(n => n.Contains("Nimbus VPN Proxy") || n.Contains("ShopSmart")), "1.5 window: shell extensions have tick boxes; browser extensions don't");
            var open = Tree(win).OfType<System.Windows.Controls.Button>().FirstOrDefault(b => (System.Windows.Automation.AutomationProperties.GetName(b) ?? "") == "Open Nimbus VPN Proxy in Chrome");
            Ok(open != null, "1.5 window: each browser extension has Open in <browser>");
            var w = FakeLayers.WorldOf(c.L);
            if (open != null) open.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Ok(w.Opened.Count == 1 && w.Opened[0].Contains("chrome://extensions/?id=" + Demo.ExtId("Nimbus VPN Proxy")) && win.LastOpenError == null, "1.5 window: Open goes to the browser's own page for that extension");
            var chosen = c.Orphans.All.Where(f => f.Kind == FindKind.ShellExt).Take(2).ToList();
            Ok(MainWindow.RemoveWarning(chosen).Contains("2 registry items are backed up"), "1.5 window: the confirmation counts shell extensions as registry items (backed up first)");
            var st = c.StatusJson();
            Ok(st.Contains("\"orphanShellExtensions\":") && st.Contains("\"browserExtensionsInfo\":5") && !st.Contains("Nimbus") && !st.Contains("chrome://"), "1.5 status.json: counts only");
            // 1.8: every page has its icon in the bar on the left; with the two temporary ones (Uninstalling, Bulk) all still show at the smallest window
            Func<List<RailButton>> rb = () => Tree((System.Windows.DependencyObject)win.Content).OfType<RailButton>().ToList();
            Ok(string.Join(",", rb().Select(b => (string)b.Content).OrderBy(x => x)) == "History,Installed,More,Orphans,Phone,Rescan,Settings,Startup", "1.8 rail: Uninstalling and Bulk are only there while they run");
            win.FlowApp = c.Apps[0]; c.Batch = new BulkBatch(); win.Rebuild(); double last = 0, room = 0; var png = System.IO.Path.Combine(Dir, "rail.png");
            Snap.Save(win, png, win.MinWidth, win.MinHeight - 40, v =>
            {
                var rail = Tree(v).OfType<Rail>().First(); rail.Fit(); rail.UpdateLayout(); room = rail.ActualHeight - rail.End.ActualHeight; var p = rail.Pages.Children.OfType<RailButton>().Last();
                last = p.TranslatePoint(new System.Windows.Point(0, p.ActualHeight), rail).Y;
            });
            System.IO.File.Delete(png); var all = rb(); win.FlowApp = null; c.Batch = null;
            Ok(all.Count == 10 && all.All(b => b.Icon != null) && all.Any(b => (string)b.Content == "Uninstalling") && last > 100 && last <= room, "1.8 rail: every page has an icon, 10 buttons fit at the smallest window (" + Math.Round(last) + " of " + Math.Round(room) + ")");
            Ok(all.Where(b => b.Badge != "").All(b => (string)b.Content == "Orphans") && all.First(b => (string)b.Content == "Orphans").Badge == RailButton.Count(c.Orphans.Items.Count), "1.8 rail: a badge only on Orphans");
            win.ClosingForQuit = true; win.Close(); Controller.Current = null;
            Ok(Program.Version == "1.8", "1.8: version");
        }
    }
}
