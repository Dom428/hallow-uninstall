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
                    b.Items[1].State = BulkState.Done; b.Items[1].Message = "Uninstalled.";   // name order: Epic, Glimmer, PowerToys, Spotify, VLC
                    b.Items[2].State = BulkState.Done; b.Items[2].Message = "Uninstalled - restart Windows to finish."; b.Items[2].Why = BulkWhy.Restart;
                    b.Items[0].State = BulkState.Failed; b.Items[0].Why = BulkWhy.InUse; b.Items[0].Message = "It's in use - close EpicGamesLauncher.exe and try it again.";
                    b.Items[3].State = BulkState.Running; b.Items[3].Message = "Uninstalling quietly...";
                    b.Items[4].Skip = true; b.Items[4].Message = "Will be skipped.";
                    w.BulkStep = "running"; w.Go("bulk");
                    Snap.Save(w, Path.Combine(dir, "bulk-running-" + tag + ".png"), wide, h);
                    b.Items[3].State = BulkState.Paused; b.Items[3].Message = "Waiting - a full-screen game is running. It starts when the game closes."; b.Items[4].Skip = false; b.Items[4].Message = null; w.Go("bulk");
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
        static MainWindow Again(Controller c, Action<MainWindow> setup) { var w = new MainWindow(c); setup(w); return w; }
        static void Done(MainWindow w) { w.ClosingForQuit = true; w.Close(); }
    }
}
