// 1.4 tests: the startup manager (on / off only, never deleted; protected entries never switched; one admin prompt for the
// machine-wide ones), Restore files from History (only the bin items this app sent there), and the removal report (no user or PC
// name). FAKE world only: the registry, Startup folders, tasks and Recycle Bin here are lists in memory / in the test folder's
// fake-world.json. Nothing on this PC is read or changed; the helper runs only as this test exe, in test mode (no admin prompt).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowUninstall.Tests
{
    public static partial class Run
    {
        static StartupEntry SE(List<StartupEntry> l, string name) { return l.FirstOrDefault(e => e.Name == name); }

        // ================================================================ the startup manager
        static void StartupManager()
        {
            var w = Demo.Build(); Demo.AddStartup(w);
            var l = L(w); var list = StartupList.Read(l);
            Ok(list.Count(e => e.Kind == "run") >= 10 && list.Count(e => e.Kind == "folder") == 3 && list.Count(e => e.Kind == "task") == 4, "1.4 startup: Run values (HKCU, HKLM, HKLM 32-bit), both Startup folders (desktop.ini left out) and tasks at sign-in (" + list.Count + ")");
            Ok(!list.Any(e => e.Kind == "task" && e.Key == @"\NimbusVPN Updater"), "1.4 startup: a task without an at-log-on trigger isn't listed");
            var disc = SE(list, "Discord"); var spot = SE(list, "Spotify"); var steam = SE(list, "Steam"); var logi = SE(list, "Logi Options+"); var old = SE(list, "Old sync tool");
            Ok(disc != null && disc.Enabled && !disc.Admin && disc.ApprovedKey == StartupList.ApprovedRunCU && disc.Signer == "Discord Inc." && disc.Publisher == "Discord Inc." && disc.File.EndsWith(@"\Discord\Update.exe"), "1.4 startup: an entry shows what it starts, its publisher and its verified signer");
            Ok(spot != null && !spot.Enabled, "1.4 startup: Task Manager's StartupApproved 'off' is read (Spotify is off)");
            Ok(steam != null && steam.Admin && steam.ApprovedKey == StartupList.ApprovedRunLM32 && logi != null && logi.Admin && logi.ApprovedKey == StartupList.ApprovedFolderLM && logi.ValueName == "Logi Options+.lnk", "1.4 startup: HKLM 32-bit -> Run32, the all-users folder -> StartupFolder (HKLM) - both need admin");
            Ok(old != null && old.Missing && old.Protected == null, "1.4 startup: a shortcut whose program is gone is shown as missing (and can be switched off)");
            Func<string, string> prot = n => { var e = SE(list, n); return e == null ? "(not listed)" : e.Protected; };
            Ok((prot("SecurityHealth") ?? "").StartsWith("security") && (prot("Malwarebytes Tray") ?? "").StartsWith("security"), "1.4 startup: security software is protected (Windows Security, Malwarebytes)");
            Ok((prot("FACEIT") ?? "").StartsWith("anti-cheat") && (prot("vgtray") ?? "").StartsWith("anti-cheat"), "1.4 startup: anti-cheat is protected (FACEIT, Vanguard's tray task)");
            Ok(prot("RtkAudUService") == "part of Windows" && prot("FamilySafetyMonitor") == "part of Windows", "1.4 startup: Windows' own (a file in Windows, a \\Microsoft\\ task) is protected");
            Ok(prot("Discord") == null && prot("OneDrive") == null && prot("Steam") == null && prot("Glimmer Photo Update") == null && prot("Hallow Notes") == null, "1.4 startup: ordinary apps can be switched (OneDrive too - it isn't in Windows)");
            // the value Task Manager writes
            var offV = StartupList.Value(false, new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc)); var onV = StartupList.Value(true, DateTime.UtcNow);
            Ok(offV.Length == 12 && offV[0] == 3 && BitConverter.ToInt64(offV, 4) == new DateTime(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc).ToFileTimeUtc() && onV[0] == 2 && onV.Skip(1).All(b => b == 0), "1.4 startup: off = 03 + the time, on = 02 + zeros (as Task Manager)");
            Ok(StartupList.IsOn(null) && StartupList.IsOn(RegValue.B(new byte[] { 6, 0, 0, 0 })) && !StartupList.IsOn(RegValue.B(new byte[] { 3, 0, 0, 0 })) && !StartupList.IsOn(RegValue.B(new byte[] { 7 })), "1.4 startup: no value = on, even first byte = on, odd = off");
            // the plan: protected and unchanged entries never get a step
            var ch = new List<KeyValuePair<StartupEntry, bool>> {
                new KeyValuePair<StartupEntry, bool>(disc, false), new KeyValuePair<StartupEntry, bool>(steam, false), new KeyValuePair<StartupEntry, bool>(spot, true),
                new KeyValuePair<StartupEntry, bool>(SE(list, "Glimmer Photo Update"), false), new KeyValuePair<StartupEntry, bool>(SE(list, "Blender Asset Sync"), true),
                new KeyValuePair<StartupEntry, bool>(SE(list, "SecurityHealth"), false), new KeyValuePair<StartupEntry, bool>(SE(list, "vgtray"), false), new KeyValuePair<StartupEntry, bool>(SE(list, "OneDrive"), true) };
            var plan = StartupList.Plan(ch, Paths.Backups);
            Ok(plan.Steps.Count == 5 && plan.Steps.Count(s => s.Admin) == 3 && plan.Steps.All(s => s.Op == Op.StartupOnOff || s.Op == Op.TaskOnOff), "1.4 startup: 5 changes planned (protected ones and the unchanged OneDrive left out); Steam and the 2 tasks need admin");
            // run it: the admin part in the test-mode helper (this exe, no admin prompt), the rest here
            w.Save(Paths.FakeWorld); var l2 = L(FakeWorld.Load(Paths.FakeWorld));
            var problem = Remover.Run(plan, l2, new TestLauncher(), Process.GetCurrentProcess().MainModule.FileName, null, () => FakeWorld.Load(Paths.FakeWorld));
            var after = FakeLayers.WorldOf(l2); var reg = new FakeRegistry(after);
            Ok(problem == null && plan.Steps.All(s => s.Ok), "1.4 startup: applied - one helper run for the machine-wide ones (" + (problem ?? string.Join("; ", plan.Steps.Where(s => !s.Ok).Select(s => s.Display + " " + s.Error))) + ")");
            Ok(!after.Log.Any(x => x.StartsWith("delete") || x.StartsWith("recycle")), "1.4 startup: nothing deleted: " + string.Join(", ", after.Log));
            Ok(reg.Get(StartupList.RunCU, "Discord") != null && reg.Get(StartupList.RunLM32, "Steam") != null && after.Tasks.Any(t => t.Path == @"\Glimmer Photo Update"), "1.4 startup: the Run values and the task are all still there");
            var dv = reg.Get(StartupList.ApprovedRunCU, "Discord"); var sv = reg.Get(StartupList.ApprovedRunLM32, "Steam"); var pv = reg.Get(StartupList.ApprovedRunCU, "Spotify");
            Ok(dv != null && dv.Bin[0] == 3 && sv != null && sv.Bin[0] == 3 && pv != null && pv.Bin[0] == 2, "1.4 startup: StartupApproved says off for Discord (HKCU) and Steam (Run32), on for Spotify");
            Ok(!after.Tasks.First(t => t.Path == @"\Glimmer Photo Update").Enabled && after.Tasks.First(t => t.Path == @"\Blender Asset Sync").Enabled, "1.4 startup: tasks switched through Task Scheduler's Enabled");
            var re = StartupList.Read(l2);
            Ok(!SE(re, "Discord").Enabled && !SE(re, "Steam").Enabled && SE(re, "Spotify").Enabled && SE(re, "SecurityHealth").Enabled && SE(re, "vgtray").Enabled, "1.4 startup: read again, the new states show (and the protected ones are as they were)");
            // refusals: the step that switches checks again - a forged or tampered list can't touch anything else
            var bad = new RemovalPlan { Id = "bad", BackupDir = Path.Combine(Paths.Backups, "bad") };
            bad.Steps.Add(new PlanStep { Op = Op.StartupOnOff, Target = StartupList.RunCU, Name = "Discord", On = false });                                   // the Run key itself
            bad.Steps.Add(new PlanStep { Op = Op.StartupOnOff, Target = StartupList.ApprovedRunLM, Name = "SecurityHealth", On = false });                  // security
            bad.Steps.Add(new PlanStep { Op = Op.StartupOnOff, Target = StartupList.ApprovedRunLM, Name = "FACEIT", On = false });                          // anti-cheat
            bad.Steps.Add(new PlanStep { Op = Op.StartupOnOff, Target = StartupList.ApprovedRunCU, Name = "NotThere", On = false });                         // not an entry
            bad.Steps.Add(new PlanStep { Op = Op.StartupOnOff, Target = @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon", Name = "Shell", On = false });
            bad.Steps.Add(new PlanStep { Op = Op.TaskOnOff, Target = @"\Microsoft\Windows\Shell\FamilySafetyMonitor", On = false });                         // Windows' own
            bad.Steps.Add(new PlanStep { Op = Op.TaskOnOff, Target = @"\Riot Vanguard\vgtray", On = false });                                                 // anti-cheat
            bad.Steps.Add(new PlanStep { Op = Op.TaskOnOff, Target = @"\NimbusVPN Updater", On = false });                                                    // not at sign-in
            var before = after.Log.Count;
            Executor.Run(bad.Steps, bad, l2, null);
            Ok(bad.Steps.All(s => !s.Ok && (s.Error ?? "").StartsWith("refused")) && after.Log.Count == before, "1.4 startup: refused - the Run key itself, security software, anti-cheat, a made-up name, another key, a Windows task, a task not at sign-in (" + string.Join(" / ", bad.Steps.Where(s => s.Ok || !(s.Error ?? "").StartsWith("refused")).Select(s => s.Name ?? s.Target)) + ")");

            // the window: switches stage changes, Apply runs them (helper in test mode), protected ones can't be moved
            var w3 = Demo.Build(); Demo.AddStartup(w3); w3.Save(Paths.FakeWorld);
            var c = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false); c.HelperExe = Process.GetCurrentProcess().MainModule.FileName;
            c.ScanNow(); var win = new MainWindow(c); c.Win = win;
            win.Go("startup"); Ok(win.Content != null && c.StartupItems.Count > 10, "1.4 startup: the page builds");
            win.SetStartup(SE(c.StartupItems, "SecurityHealth"), false); win.SetStartup(SE(c.StartupItems, "FACEIT"), false);
            Ok(win.StartupChanges().Count == 0, "1.4 startup: a protected entry's switch does nothing");
            win.SetStartup(SE(c.StartupItems, "OneDrive"), false); win.SetStartup(SE(c.StartupItems, "Logi Options+"), false); win.SetStartup(SE(c.StartupItems, "Spotify"), true);
            win.SetStartup(SE(c.StartupItems, "Spotify"), false);   // back to how it was: no change
            Ok(win.StartupChanges().Count == 2, "1.4 startup: two changes staged (moving one back drops it)");
            win.ApplyStartupChanges();
            Ok(Pump(() => !c.Busy && win.StartupNote != null, 30000) && win.StartupWant.Count == 0, "1.4 startup: Apply finished: " + win.StartupNote);
            Ok(!SE(c.StartupItems, "OneDrive").Enabled && !SE(c.StartupItems, "Logi Options+").Enabled && (win.StartupNote ?? "").Contains("2 entries switched off"), "1.4 startup: OneDrive (yours) and Logi Options+ (all users, via the helper) are off");
            var lw = FakeLayers.WorldOf(c.L);
            Ok(new FakeRegistry(lw).Get(StartupList.ApprovedFolderLM, "Logi Options+.lnk").Bin[0] == 3 && lw.Files.ContainsKey(StartupList.CommonFolder(EnvPaths.Fake()) + @"\Logi Options+.lnk"), "1.4 startup: the shortcut stays in the all-users Startup folder; StartupFolder (HKLM) says off");
            Ok(c.StatusJson().Contains("\"startupEntries\":" + c.StartupItems.Count) && c.StatusJson().Contains("\"startupOff\":"), "1.4 startup: status.json has the counts (never a name)");
            Ok(c.Open("startup") == null && win.Page == "startup", "1.4 startup: the pipe opens it (open startup)");
            win.ClosingForQuit = true; win.Close(); Controller.Current = null;
        }

        // ================================================================ Restore files from History (the Recycle Bin)
        static void RestoreFromBin()
        {
            var w = Demo.Build(); w.Save(Paths.FakeWorld);
            var l = L(FakeWorld.Load(Paths.FakeWorld));
            var apps = Inventory.All(l, true); var g = apps.First(a => a.Id == Demo.GlimmerKey);
            AppUninstaller.Run(l, g, false, null);
            var left = Scanner.Leftovers(l, g, Inventory.All(l, true));
            var chosen = left.Items.Where(f => f.Ticked).ToList();
            var plan = Planner.Build(g.Name, chosen, false, l.Env, Paths.Backups);
            FakeLayers.WorldOf(l).Save(Paths.FakeWorld);
            Remover.Run(plan, l, new InProcessLauncher(), "unused", null, () => FakeWorld.Load(Paths.FakeWorld));
            var hist = new HistoryStore(null); var e = hist.Record(plan, null, left.All.ToList(), chosen, left.AntiCheatProtected);
            var world = FakeLayers.WorldOf(l);
            var pf = @"C:\Program Files\Glimmer Labs\Glimmer Photo"; var roam = @"C:\Users\you\AppData\Roaming\Glimmer Photo";
            Ok(e.InBin.Count >= 3 && e.InBin.All(i => i.When != null) && world.Bin.Any(b => b.Original == pf) && world.Bin.First(b => b.Original == pf).Files.Count > 0, "1.4 bin: removed folders are in the (fake) bin, and History knows when each went (" + e.InBin.Count + ")");
            Ok(e.Kept.Any(k => k.Target == @"C:\Users\you\Documents\Glimmer Photo" && (k.Why ?? "").Contains("medium confidence") && (k.Why ?? "").Contains("Documents")), "1.4 History: what was offered but not ticked is kept, with why");
            // other things in the bin: the same folder deleted a day earlier by someone else, and a file of the user's at the same moment
            var earlier = world.AddToBin(roam, DateTime.UtcNow.AddDays(-1), true);
            world.AddToBin(@"C:\Users\you\Documents\holiday.jpg", DateTime.UtcNow, false);
            var picks = BinRestore.Match(e, new FakeBin(world).Items(), p => new FakeFs(world).DirExists(p) || new FakeFs(world).FileExists(p), l.Env);
            Ok(picks.Count == e.InBin.Count && picks.All(p => p.Bin != null) && !picks.Any(p => p.Bin.Tag == earlier.Tag) && !picks.Any(p => p.Bin.Original.EndsWith("holiday.jpg")), "1.4 bin: only the items this app sent there match (same path AND that time) - not an older copy, not the user's own file");
            Ok(picks.First(p => p.Item.Target == pf).Admin && !picks.First(p => p.Item.Target == roam).Admin, "1.4 bin: Program Files needs admin (the helper), the user's own folders don't");
            Ok(BinRestore.Title(picks).StartsWith("Put back " + picks.Count) && BinRestore.Text(picks).Contains(pf) && BinRestore.Text(picks).Contains("admin once"), "1.4 bin: the confirmation lists each item and says about the one admin prompt");
            // something is at its place now: that one stays in the bin
            world.AddDir(roam);
            picks = BinRestore.Match(e, new FakeBin(world).Items(), p => new FakeFs(world).DirExists(p) || new FakeFs(world).FileExists(p), l.Env);
            var rp = picks.First(p => p.Item.Target == roam);
            Ok(rp.Bin == null && rp.Why.StartsWith("something is at its place"), "1.4 bin: nothing is put back over something that's there now");
            world.Dirs.Remove(roam);
            picks = BinRestore.Match(e, new FakeBin(world).Items(), p => new FakeFs(world).DirExists(p) || new FakeFs(world).FileExists(p), l.Env);
            var up = BinRestore.Plan(e, picks, Paths.Backups);
            Ok(up.Steps.All(s => s.Op == Op.RestoreBin && s.When != null) && up.Steps.Count == picks.Count, "1.4 bin: the plan = one restore-bin step per item, with the bin item's own date deleted");
            var logFrom = world.Log.Count; world.Save(Paths.FakeWorld); var l2 = L(FakeWorld.Load(Paths.FakeWorld));
            var problem = Remover.Run(up, l2, new TestLauncher(), Process.GetCurrentProcess().MainModule.FileName, null, () => FakeWorld.Load(Paths.FakeWorld));
            var back = FakeLayers.WorldOf(l2); var fs = new FakeFs(back);
            Ok(problem == null && up.Steps.All(s => s.Ok), "1.4 bin: put back (Program Files through the test-mode helper) (" + (problem ?? string.Join("; ", up.Steps.Where(s => !s.Ok).Select(s => s.Target + " " + s.Error))) + ")");
            Ok(fs.DirExists(pf) && fs.FileExists(pf + @"\plugins\filters.dll") && fs.DirExists(roam) && fs.FileExists(roam + @"\settings.json"), "1.4 bin: the folders are back with what was in them");
            Ok(back.Bin.Any(b => b.Tag == earlier.Tag) && back.Bin.Any(b => b.Original.EndsWith("holiday.jpg")), "1.4 bin: the other bin items are untouched");
            var ran = back.Log.Skip(logFrom).ToList(); Ok(ran.Count(x => x.StartsWith("restore-bin ")) == up.Steps.Count && !ran.Any(x => x.StartsWith("delete") || x.StartsWith("recycle")), "1.4 bin: only restore-bin steps ran: " + string.Join(", ", ran));
            // refusals (the helper checks again): into Windows, a time that doesn't match, over something that's there
            var bad = new RemovalPlan { Id = "bad", BackupDir = Paths.Backups };
            bad.Steps.Add(new PlanStep { Op = Op.RestoreBin, Target = @"C:\Windows\System32\drivers\evil.sys", When = DateTime.UtcNow.ToString("o") });
            bad.Steps.Add(new PlanStep { Op = Op.RestoreBin, Target = roam, When = DateTime.UtcNow.AddHours(-5).ToString("o") });
            bad.Steps.Add(new PlanStep { Op = Op.RestoreBin, Target = @"C:\Users\you\Documents\holiday.jpg", When = DateTime.UtcNow.AddDays(-3).ToString("o") });
            bad.Steps.Add(new PlanStep { Op = Op.RestoreBin, Target = roam });
            back.AddToBin(@"C:\Windows\System32\drivers\evil.sys", DateTime.UtcNow, false);
            var n0 = back.Log.Count;
            Executor.Run(bad.Steps, bad, l2, null);
            Ok(bad.Steps.All(s => !s.Ok) && back.Log.Count == n0 && bad.Steps[0].Error.StartsWith("refused"), "1.4 bin: refused - into Windows, a different date deleted, over something there, no date (" + string.Join(" / ", bad.Steps.Select(s => s.Error)) + ")");
            // an entry from before 1.4 (no times recorded): matched by the entry's own time
            var oldE = new HistoryEntry { Id = "old", App = "Old", Time = DateTime.Now.AddMinutes(-3).ToString("s") };
            oldE.Items.Add(new HistoryItem { Op = Op.Recycle, Ok = true, Kind = "Folder", Target = @"C:\Users\you\AppData\Local\OldApp" });
            var w5 = new FakeWorld(); w5.AddToBin(@"C:\Users\you\AppData\Local\OldApp", DateTime.UtcNow.AddMinutes(-4), true); w5.AddToBin(@"C:\Users\you\AppData\Local\OldApp", DateTime.UtcNow.AddDays(-2), true);
            var op = BinRestore.Match(oldE, new FakeBin(w5).Items(), null, EnvPaths.Fake());
            Ok(op.Count == 1 && op[0].Bin != null && Math.Abs((op[0].Bin.Deleted - DateTime.UtcNow.AddMinutes(-4)).TotalMinutes) < 1, "1.4 bin: an older entry (no times) matches the bin item deleted around its own time, not an older one");
            w5.Bin.Clear(); op = BinRestore.Match(oldE, new FakeBin(w5).Items(), null, EnvPaths.Fake());
            Ok(op[0].Bin == null && op[0].Why.Contains("isn't in the Recycle Bin"), "1.4 bin: emptied bin - it says so, nothing runs");

            // the window: Restore files (test mode: no dialog), the entry remembers
            var w6 = Demo.Build(); var sample = Demo.SampleHistory("b", "Glimmer Photo 4", DateTime.Now.AddMinutes(-5), false, false); Demo.Binned(w6, sample); w6.Save(Paths.FakeWorld);
            var c = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false); c.HelperExe = Process.GetCurrentProcess().MainModule.FileName;
            c.ScanNow(); c.History = new HistoryStore(null); c.History.Entries.Add(sample);
            var win = new MainWindow(c); c.Win = win; win.Go("history");
            Ok(win.Content != null && c.BinPicks(sample).Count(p => p.Bin != null) == sample.InBin.Count, "1.4 bin: History page with Restore files; every item of the sample entry is found");
            win.RestoreFilesOf(sample);
            Ok(Pump(() => !c.Busy && win.HistoryNote != null, 30000) && sample.InBin.Count == 0 && sample.Items.Count(i => i.Back) == 3, "1.4 bin: Restore files from the window: all back (" + win.HistoryNote + ")");
            Ok(new FakeFs(FakeLayers.WorldOf(c.L)).DirExists(@"C:\Program Files\Glimmer Labs\Glimmer Photo"), "1.4 bin: ...and the Program Files one came back through the helper");
            Pump(() => !c.Scanning, 10000);
            win.RestoreFilesOf(sample);
            Ok(win.HistoryNote.StartsWith("Nothing to put back"), "1.4 bin: a second time: nothing to put back");
            win.ClosingForQuit = true; win.Close(); Controller.Current = null;
        }

        // ================================================================ the removal report
        static void RemovalReport()
        {
            var env = new EnvPaths { Windows = @"C:\Windows", ProgramFiles = @"C:\Program Files", UserProfile = @"C:\Users\dom", LocalAppData = @"C:\Users\dom\AppData\Local", AppData = @"C:\Users\dom\AppData\Roaming" };
            var e = new HistoryEntry { Id = "r1", App = "Glimmer Photo 4", Time = "2026-12-20T10:12:00", RestorePoint = true, AntiCheatProtected = 2 };
            e.Items.Add(new HistoryItem { Op = Op.RestorePoint, Ok = true, Target = "Hallow Uninstall: Glimmer Photo 4" });
            e.Items.Add(new HistoryItem { Op = Op.ExportKey, Ok = true, Kind = "Registry key", Target = @"HKCU\Software\Glimmer Labs\Glimmer Photo", Backup = @"C:\Users\dom\AppData\Local\HallowUninstall\backups\r1\001.reg" });
            e.Items.Add(new HistoryItem { Op = Op.DeleteKey, Ok = true, Kind = "Registry key", Target = @"HKCU\Software\Glimmer Labs\Glimmer Photo" });
            e.Items.Add(new HistoryItem { Op = Op.Recycle, Ok = true, Kind = "Folder", Target = @"C:\Users\dom\AppData\Roaming\Glimmer Photo", Back = true });
            e.Items.Add(new HistoryItem { Op = Op.Recycle, Ok = true, Kind = "Folder", Target = @"C:\Program Files\Glimmer Labs\Glimmer Photo" });
            e.Items.Add(new HistoryItem { Op = Op.Recycle, Ok = false, Kind = "Folder", Target = @"C:\ProgramData\Glimmer Photo", Error = "it's in use by DESKTOP-7QXDOM\\dom" });
            e.Kept.Add(new HistoryItem { Op = "kept", Kind = "Folder", Target = @"C:\Users\dom\Documents\Glimmer Photo", Why = "not ticked (medium confidence) - named after the app - in Documents" });
            e.Kept.Add(new HistoryItem { Op = "kept", Kind = "Folder", Target = @"D:\Users\dom\Glimmer cache", Why = "not ticked (medium confidence) - on DESKTOP-7QXDOM's other drive" });
            var b = new HistoryEntry { Id = "r2", App = "Orphans", Time = "2026-12-21T09:00:00", Problem = "The admin prompt was cancelled - nothing that needs admin was removed." };
            b.Items.Add(new HistoryItem { Op = Op.DeleteService, Ok = true, Kind = "Kernel driver", Target = "BlueStacksDrv_nxt" });
            var text = Report.Text(new List<HistoryEntry> { b, e }, env, "dom", "DESKTOP-7QXDOM", "Windows 11 25H2 (build 26200)", new DateTime(2026, 12, 22, 12, 0, 0));
            Ok(!Regex.IsMatch(text, @"(?<![A-Za-z0-9])dom(?![A-Za-z0-9])", RegexOptions.IgnoreCase) && text.IndexOf("DESKTOP-7QXDOM", StringComparison.OrdinalIgnoreCase) < 0, "1.4 report: no user name and no PC name anywhere");
            Ok(text.Contains(@"%USERPROFILE%\AppData\Roaming\Glimmer Photo") && text.Contains(@"%USERPROFILE%\Documents\Glimmer Photo") && text.Contains(@"D:\Users\<user>\Glimmer cache"), "1.4 report: the user folder is %USERPROFILE% (another drive's profile path: <user>)");
            Ok(text.Contains("Removed (3):") && text.Contains("Couldn't remove (1):") && text.Contains("in use by <pc>\\<user>") && text.Contains("Kept (2):") && text.Contains("named after the app - in Documents"), "1.4 report: removed, couldn't be removed (why), kept (why)");
            Ok(text.Contains("put back from the bin since") && text.Contains("2 anti-cheat drivers not offered") && text.Contains("restore point made") && text.Contains("Problem: The admin prompt was cancelled"), "1.4 report: put back, protected anti-cheat, restore point, the problem");
            Ok(!text.Contains("001.reg") && !text.Contains("backups\\") && text.IndexOf("Glimmer Photo 4", StringComparison.Ordinal) > text.IndexOf("Orphans", StringComparison.Ordinal), "1.4 report: no backup file names; entries newest first");
            Ok(Report.Scrub("domain dominic Dom's C:\\Users\\Dom\\x", env, "dom", null) == "domain dominic <user>'s %USERPROFILE%\\x", "1.4 report: names are taken out as whole words only (domain stays)");
            Ok(Report.Text(new List<HistoryEntry>(), env, "dom", "PC", null, DateTime.Now).Contains("Nothing has been removed yet."), "1.4 report: an empty History says so");
            // made from the window's History (the controller passes the real user and PC names outside test mode; here the made-up ones)
            var c = new Controller(FakeLayers.Make(Demo.Build()), new UninstallSettings(), false); c.History = new HistoryStore(null);
            c.History.Entries.Add(Demo.SampleHistory("a", "Orphans", DateTime.Now, false, true));
            var t2 = c.ReportText(c.History.Entries);
            Ok(t2.Contains("%USERPROFILE%") || !t2.Contains(@"C:\Users\you"), "1.4 report: the controller's report scrubs too");
            var rd = new ReportDialog(null, t2); Ok(rd.Text == t2 && rd.Content != null, "1.4 report: the report dialog builds (Copy / Save as...)"); rd.Close();
            Controller.Current = null;
            // bulk: each app's entry keeps what it left, minus what was removed after all
            var world = Demo.Build(); world.Admin = false; world.Save(Paths.FakeWorld);
            var lb = L(FakeWorld.Load(Paths.FakeWorld)); var apps = Inventory.All(lb, true);
            var batch = Bulk.Plan(Demo.BulkIds.Select(id => apps.First(a => a.Id == id)), true, lb);
            Bulk.Run(lb, batch, null, ms => { }); Bulk.Leftovers(lb, batch);
            var entries = Bulk.Entries(batch);
            var gl = batch.ItemOf(Demo.GlimmerKey); var all = batch.LeftoversOf(gl);
            Ok(gl.Entry.Kept.Count == all.Count && all.Count > 0, "1.4 bulk: each entry starts with all of its app's leftovers as kept");
            var pick = all.Where(f => f.Ticked).ToList(); var bp = Planner.Build("Bulk", pick, false, lb.Env, Paths.Backups);
            Bulk.Attach(batch, bp, null, pick);
            Ok(gl.Entry.Kept.Count == all.Count - pick.Count && gl.Entry.Kept.All(k => !pick.Any(p => p.Id == k.Ref)), "1.4 bulk: what was removed is no longer listed as kept");
        }
    }
}
