// Hallow Uninstall - "--snap <folder>": every page drawn to PNGs in dark and light, at 1200 and 860 px wide (+ the confirmation dialogs), from the made-up PC in
// Demo.cs (fake layers only - no registry, disk, service, task or package of this PC is read; nothing is saved; no pipe).
using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace HallowUninstall
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            Fmt.Now = Demo.Today;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                foreach (var wide in new[] { 1200, 860 })   // v1.1: 860 = the window's minimum width
                {
                    double h = wide == 1200 ? 780 : 680; var tag = look + "-" + wide;
                    MainWindow w; Controller c;
                    // Installed (Glimmer Photo drawn as if the mouse were on it: its Uninstall shows on hover)
                    Make(out c, out w); w.HoverId = Demo.GlimmerKey; w.Go("installed");
                    Snap.Save(w, Path.Combine(dir, "installed-" + tag + ".png"), wide, h); Done(w);
                    Make(out c, out w); w.Filter = "unused"; w.Sort = "size"; w.Go("installed");
                    Snap.Save(w, Path.Combine(dir, "installed-unused-" + tag + ".png"), wide, h); Done(w);
                    // v1.3: Big now includes measured sizes (Tessellate CAD has no EstimatedSize; Lumafilm is a Store app with a big data folder)
                    Make(out c, out w); w.Filter = "big"; w.Sort = "size"; w.HoverId = c.Apps.First(a => a.Name == "Tessellate CAD").Id; w.Go("installed");
                    Snap.Save(w, Path.Combine(dir, "installed-big-" + tag + ".png"), wide, h); Done(w);
                    // v1.3: Store apps with their manifest name, publisher, logo and data size
                    Make(out c, out w); w.Filter = "store"; w.Go("installed");
                    Snap.Save(w, Path.Combine(dir, "installed-store-" + tag + ".png"), wide, h); Done(w);
                    // v1.3: the size walk running (status bar)
                    Make(out c, out w); c.ShowMeasuring(3); w.Go("installed");
                    Snap.Save(w, Path.Combine(dir, "installed-measuring-" + tag + ".png"), wide, h); Done(w);
                    // v1.3: drivers in Windows' driver folder (shown only), open
                    Make(out c, out w); w.OrphanSysDrivers = true; w.Go("orphans");
                    Snap.Save(w, Path.Combine(dir, "orphans-drivers-full-" + tag + ".png"), wide, 0); Done(w);
                    // Orphans (the BlueStacks-like case), Advanced open, two ticked
                    Make(out c, out w); w.OrphanAdvanced = true;
                    foreach (var f in c.Orphans.Items.Where(x => x.Target == "BlueStacksDrv_nxt" || x.Title == "BlueStacks_nxt")) w.OrphanTicks.Add(f.Id);
                    w.Go("orphans");
                    Snap.Save(w, Path.Combine(dir, "orphans-" + tag + ".png"), wide, h);
                    // v1.1: the confirmation dialogs (Remove is red, never the default), once per look
                    if (wide == 1200)
                    {
                        var chosen = c.Orphans.All.Where(f => w.OrphanTicks.Contains(f.Id)).ToList();
                        var d = new AskDialog(null, MainWindow.RemoveTitle(chosen), MainWindow.RemoveWarning(chosen), "Remove", true);
                        Snap.Save(d, Path.Combine(dir, "confirm-remove-" + look + ".png"), 480, 0); d.Close();
                        d = new AskDialog(null, MainWindow.RestoreTitle, MainWindow.RestoreText, "Restore", false);
                        Snap.Save(d, Path.Combine(dir, "confirm-restore-" + look + ".png"), 480, 0); d.Close();
                    }
                    Done(w);
                    var w3 = Again(c, w2 => { w2.OrphanAdvanced = true; w2.Go("orphans"); }); Snap.Save(w3, Path.Combine(dir, "orphans-full-" + tag + ".png"), wide, 0); Done(w3);
                    // the uninstall flow: confirm, then leftovers (the fake uninstaller ran), then done
                    Make(out c, out w); var glim = c.Apps.First(a => a.Id == Demo.GlimmerKey);
                    w.StartFlow(glim);
                    Snap.Save(w, Path.Combine(dir, "uninstall-confirm-" + tag + ".png"), wide, h); Done(w);
                    Make(out c, out w); glim = c.Apps.First(a => a.Id == Demo.GlimmerKey);
                    AppUninstaller.Run(c.L, glim, false, null);
                    w.StartFlow(glim); w.SetLeftovers(c.LeftoversOf(glim)); w.Go("uninstall");
                    Snap.Save(w, Path.Combine(dir, "uninstall-leftovers-" + tag + ".png"), wide, h);

                    Snap.Save(w, Path.Combine(dir, "uninstall-leftovers-full-" + tag + ".png"), wide, 0); Done(w);
                    Make(out c, out w); glim = c.Apps.First(a => a.Id == Demo.GlimmerKey);
                    w.StartFlow(glim); w.FlowResult = Demo.SampleHistory("b", "Glimmer Photo 4", Demo.Today, false, false); w.FlowState = "done"; w.Go("uninstall");
                    Snap.Save(w, Path.Combine(dir, "uninstall-done-" + tag + ".png"), wide, h); Done(w);
                    // v1.5: dead right-click menu handlers (two ticked), browser extensions left behind (shown only, Open), drivers with the
                    // device they were for and catalog signers
                    Make15(out c, out w); w.OrphanSysDrivers = true;
                    foreach (var f in c.Orphans.Items.Where(x => x.Kind == FindKind.ShellExt && x.Confidence == Conf.High).Take(2)) w.OrphanTicks.Add(f.Id);
                    w.HoverId = c.Orphans.Browser.Select(x => x.Id).FirstOrDefault(); w.Go("orphans");
                    Snap.Save(w, Path.Combine(dir, "v15-orphans-full-" + tag + ".png"), wide, 0);
                    if (wide == 1200)
                    {
                        var chosen15 = c.Orphans.All.Where(f => w.OrphanTicks.Contains(f.Id)).ToList();
                        var d15 = new AskDialog(null, MainWindow.RemoveTitle(chosen15), MainWindow.RemoveWarning(chosen15), "Remove", true);
                        Snap.Save(d15, Path.Combine(dir, "v15-confirm-remove-" + look + ".png"), 480, 0); d15.Close();
                    }
                    Done(w);
                    Make15(out c, out w); glim = c.Apps.First(a => a.Id == Demo.GlimmerKey);
                    AppUninstaller.Run(c.L, glim, false, null);
                    w.StartFlow(glim); w.SetLeftovers(c.LeftoversOf(glim)); w.Go("uninstall");
                    Snap.Save(w, Path.Combine(dir, "v15-uninstall-leftovers-full-" + tag + ".png"), wide, 0); Done(w);
                    // v1.2 forced uninstall: its uninstaller skipped, straight to the leftovers (nothing ticked)
                    Make(out c, out w); glim = c.Apps.First(a => a.Id == Demo.GlimmerKey);
                    w.StartForced(glim);
                    Snap.Save(w, Path.Combine(dir, "uninstall-forced-" + tag + ".png"), wide, h); Done(w);
                    // v1.2 bulk uninstall: ticked on Installed (the arrows on VLC), the review, running, one leftover review, done
                    MakeBulk(out c, out w); foreach (var id in Demo.BulkIds) w.AppTicks.Add(id); w.CurrentId = Demo.BulkIds[1]; w.Go("installed");
                    Snap.Save(w, Path.Combine(dir, "installed-ticked-" + tag + ".png"), wide, h);
                    w.OpenBulk();
                    Snap.Save(w, Path.Combine(dir, "bulk-review-" + tag + ".png"), wide, h); Done(w);
                    MakeBulk(out c, out w); foreach (var id in Demo.BulkIds) w.AppTicks.Add(id); w.OpenBulk();
                    var b = c.Batch;
                    // v1.3 order: Spotify (as you) first, then the machine-wide ones under one admin prompt: Epic, Glimmer, PowerToys, VLC
                    Func<int, BulkItem> I = n => b.ItemOf(Demo.BulkIds[n]);   // 0 Spotify, 1 VLC, 2 Epic, 3 PowerToys, 4 Glimmer
                    I(0).State = BulkState.Done; I(0).Message = "Uninstalled.";
                    I(2).State = BulkState.Failed; I(2).Why = BulkWhy.InUse; I(2).Message = "It's in use - close EpicGamesLauncher.exe and try it again.";
                    b.ItemOf(Demo.GlimmerKey).State = BulkState.Running; b.ItemOf(Demo.GlimmerKey).Message = "Its uninstaller is open - answer its questions as usual (its window may be behind this one).";
                    b.Current = b.Items.IndexOf(b.ItemOf(Demo.GlimmerKey));
                    I(1).Skip = true; I(1).Message = "Will be skipped.";
                    w.BulkStep = "running"; w.Go("bulk");
                    Snap.Save(w, Path.Combine(dir, "bulk-running-" + tag + ".png"), wide, h);
                    b.ItemOf(Demo.GlimmerKey).State = BulkState.Paused; b.ItemOf(Demo.GlimmerKey).Message = "Waiting - a full-screen game is running. It starts when the game closes."; I(1).Skip = false; I(1).Message = null; w.Go("bulk");
                    Snap.Save(w, Path.Combine(dir, "bulk-paused-" + tag + ".png"), wide, h); Done(w);
                    MakeBulk(out c, out w); foreach (var id in Demo.BulkIds) w.AppTicks.Add(id); w.OpenBulk(); w.RunBulk();   // snap mode: the fake uninstallers run at once
                    Snap.Save(w, Path.Combine(dir, "bulk-leftovers-" + tag + ".png"), wide, h);
                    Snap.Save(w, Path.Combine(dir, "bulk-leftovers-full-" + tag + ".png"), wide, 0);
                    // done: as if the ticked leftovers were removed (nothing runs in --snap; one made-up failure)
                    b = c.Batch; var picked = b.Left.All.Where(f => w.BulkTicks.Contains(f.Id)).ToList();
                    var plan = Planner.Build("Bulk uninstall", picked, true, c.L.Env, @"C:\Users\you\AppData\Local\HallowUninstall\backups");
                    foreach (var s in plan.Steps) s.Ok = true;
                    var bad = plan.Steps.LastOrDefault(s => s.Op == Op.Recycle); if (bad != null) { bad.Ok = false; bad.Error = "it's still there (in use?)"; }
                    Bulk.Attach(b, plan, null, picked); w.BulkStep = "done"; w.Go("bulk");
                    Snap.Save(w, Path.Combine(dir, "bulk-done-" + tag + ".png"), wide, h);
                    w.Go("history");   // each app has its own History entry
                    w.HistoryOpen.Add(b.ItemOf(Demo.GlimmerKey).Entry.Id); w.Go("history");
                    Snap.Save(w, Path.Combine(dir, "history-bulk-" + tag + ".png"), wide, h); Done(w);
                    // History
                    Make(out c, out w);
                    c.History.Entries.Add(Demo.SampleHistory("a", "Orphans", Demo.Today.AddMinutes(-20), false, true));
                    c.History.Entries.Add(Demo.SampleHistory("b", "Glimmer Photo 4", Demo.Today.AddDays(-2), true, false));
                    w.HistoryOpen.Add("a"); w.HistoryNote = "Removed 4, 1 couldn't be removed. Files are in the Recycle Bin. Registry backup saved. Restart Windows to finish removing drivers / services.";
                    w.Go("history");
                    Snap.Save(w, Path.Combine(dir, "history-" + tag + ".png"), wide, h); Done(w);
                    // v1.4 the startup manager: two switches moved (one for all users: one admin prompt), then everything incl. Protected
                    MakeStartup(out c, out w);
                    var disc = c.StartupItems.First(x => x.Name == "Discord"); var steamE = c.StartupItems.First(x => x.Name == "Steam");
                    w.StartupWant[disc.Id] = false; w.StartupWant[steamE.Id] = false; w.Go("startup");
                    Snap.Save(w, Path.Combine(dir, "startup-" + tag + ".png"), wide, h);
                    w.StartupWant.Clear(); w.StartupProtectedOpen = true; w.StartupNote = StartupList.Summary(0, 2); w.Go("startup");
                    Snap.Save(w, Path.Combine(dir, "startup-full-" + tag + ".png"), wide, 0); Done(w);
                    // v1.4 History with Restore files, and its confirmation; the removal report (dialog + the text itself)
                    {
                        var world = Demo.Build(); var hb = Demo.SampleHistory("b", "Glimmer Photo 4", Demo.Today.AddDays(-2), false, false); var ha = Demo.SampleHistory("a", "Orphans", Demo.Today.AddMinutes(-20), false, true);
                        Demo.Binned(world, hb); world.AddDir(@"C:\Users\you\AppData\Roaming\Glimmer Photo");   // the app made its settings folder again: that one stays in the bin
                        c = new Controller(FakeLayers.Make(world), new UninstallSettings(), true); c.ScanNow(); c.LastScan = Demo.Today;
                        w = new MainWindow(c); c.Win = w;
                        c.History.Entries.Add(ha); c.History.Entries.Add(hb); w.HistoryOpen.Add("b"); w.Go("history");
                        Snap.Save(w, Path.Combine(dir, "history-restore-" + tag + ".png"), wide, h);
                        if (wide == 1200)
                        {
                            var picks = c.BinPicks(hb);
                            var d = new AskDialog(null, BinRestore.Title(picks), BinRestore.Text(picks), "Put back", false);
                            Snap.Save(d, Path.Combine(dir, "confirm-restore-files-" + look + ".png"), 480, 0); d.Close();
                            var text = c.ReportText(c.History.Entries);
                            var rd = new ReportDialog(null, text);
                            Snap.Save(rd, Path.Combine(dir, "report-" + look + "-820.png"), 820, 620);
                            Snap.Save(rd, Path.Combine(dir, "report-" + look + "-560.png"), 560, 480); rd.Close();
                            if (!light) File.WriteAllText(Path.Combine(dir, "report.txt"), text, new System.Text.UTF8Encoding(false));
                        }
                        Done(w);
                    }
                    // Settings
                    Make(out c, out w); w.Go("settings");
                    Snap.Save(w, Path.Combine(dir, "settings-" + tag + ".png"), wide, h); Done(w);
                }
            }
        }
        static void Make(out Controller c, out MainWindow w)
        {
            c = new Controller(FakeLayers.Make(Demo.Build()), new UninstallSettings(), true);
            c.ScanNow(); c.LastScan = Demo.Today;
            w = new MainWindow(c); c.Win = w;
        }
        // v1.2: the bulk snaps run as you (so machine-wide apps show "Admin") with the Epic Games Launcher "running"
        static void MakeBulk(out Controller c, out MainWindow w)
        {
            var world = Demo.Build(); world.Admin = false; world.Running.Add(Demo.EpicExe);
            c = new Controller(FakeLayers.Make(world), new UninstallSettings(), true);
            c.ScanNow(); c.LastScan = Demo.Today;
            w = new MainWindow(c); c.Win = w;
        }
        // v1.4: the made-up PC with its startup entries (Demo.AddStartup)
        static void MakeStartup(out Controller c, out MainWindow w)
        {
            var world = Demo.Build(); Demo.AddStartup(world);
            c = new Controller(FakeLayers.Make(world), new UninstallSettings(), true);
            c.ScanNow(); c.LastScan = Demo.Today;
            w = new MainWindow(c); c.Win = w;
        }
        // v1.5: the made-up PC with its shell extensions, browser profiles and more drivers (Demo.AddShellAndBrowsers / AddDrivers15)
        static void Make15(out Controller c, out MainWindow w)
        {
            var world = Demo.Build(); Demo.AddShellAndBrowsers(world); Demo.AddDrivers15(world);
            c = new Controller(FakeLayers.Make(world), new UninstallSettings(), true);
            c.ScanNow(); c.LastScan = Demo.Today;
            w = new MainWindow(c); c.Win = w;
        }
        static MainWindow Again(Controller c, Action<MainWindow> setup) { var w = new MainWindow(c); setup(w); return w; }
        static void Done(MainWindow w) { w.ClosingForQuit = true; w.Close(); }
    }
}
