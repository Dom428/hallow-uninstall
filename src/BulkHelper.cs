// Hallow Uninstall - v1.3: a bulk uninstall's machine-wide uninstallers run through the elevated helper, so the whole batch is ONE admin
// prompt instead of one per app. "HallowUninstall.exe --helper-batch <plan.json> <sha256>":
//   - the plan (in Hallow's own plans folder, hash on the command line, refused otherwise - like the removal helper) holds ONLY each
//     app's Uninstall key, its name as you reviewed it and quiet yes / no - never a command line or a path. The helper reads each
//     Uninstall entry itself from HKLM (HKCU entries are refused: anything you can write must never run as admin), checks it is still
//     the app you reviewed (same name, Windows still lists it, removable), and runs that entry's own uninstaller exactly as the app
//     would (AppUninstaller.Spec), one after another;
//   - it reports each app's progress back in <plan>.progress.json, and reads <plan>.control.json for what you press meanwhile (Skip an
//     app, Cancel the rest, Stop waiting) - both only ever make it do LESS; skip / cancel take effect between apps, never during one;
//   - it never starts an uninstaller while a full-screen game runs (and the app waits for the game to close before the prompt shows).
// Per-user (HKCU) and Store apps still run in the app itself, as you, before the helper's group.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    public class BatchPlanItem { public string AppId, Name; public bool Silent; }
    public class BatchPlan
    {
        public string Id, Created;
        public List<BatchPlanItem> Items = new List<BatchPlanItem>();
        public string Json() { return new JavaScriptSerializer().Serialize(this); }
        public static BatchPlan FromJson(string s) { return new JavaScriptSerializer().Deserialize<BatchPlan>(s); }
    }
    // what you pressed while the helper runs (written by the app)
    public class BatchControl { public bool CancelRest; public List<string> Skip = new List<string>(); public string StopWaiting; }
    // how far the helper is (written by the helper)
    public class BatchProgressItem { public string AppId, State, Why, Message; public int ExitCode; }
    public class BatchProgress { public string Current; public bool Finished; public List<BatchProgressItem> Items = new List<BatchProgressItem>(); }

    public static class BatchHelper
    {
        static readonly StringComparison IC = StringComparison.OrdinalIgnoreCase;
        public static string ControlFile(string planFile) { return Path.ChangeExtension(planFile, ".control.json"); }
        public static string ProgressFile(string planFile) { return Path.ChangeExtension(planFile, ".progress.json"); }

        // which batch apps go to the helper: machine-wide desktop apps that need admin (never Store, never HKCU)
        public static bool Eligible(InstalledApp a) { return a != null && !a.IsStore && !a.IsSystemPackage && OwnRoot(a.Id) != null; }
        static string OwnRoot(string key)
        {
            var k = key ?? "";
            foreach (var r in new[] { Safety.UninstallKey64, Safety.UninstallKey32 })
                if (k.StartsWith(r + "\\", IC) && k.Length > r.Length + 1 && k.IndexOf('\\', r.Length + 1) < 0) return r;
            return null;
        }
        // the helper's own check of one app, on the Uninstall entry it reads itself. null = go ahead (app = what it read)
        public static string Check(Layers l, string appId, string name, out InstalledApp app)
        {
            app = null;
            var root = OwnRoot(appId);
            if (root == null) return "refused: not a machine-wide Uninstall entry";
            if (!l.Reg.KeyExists(appId)) return "it's no longer installed";
            app = Inventory.Read(l.Reg, appId, appId.Substring(root.Length + 1), root == Safety.UninstallKey64 ? "HKLM 64-bit" : "HKLM 32-bit");
            if (app == null) return "refused: Windows no longer lists it";
            if (app.NoRemove || app.NoUninstaller) return "refused: Windows says it can't be removed";
            if (!string.Equals(app.Name, name, StringComparison.Ordinal)) return "refused: its entry changed since you reviewed it";
            return null;
        }

        // ---------------------------------------------------------------- the helper process
        public static int Main(string planFile, string sha, Func<Layers> layers)
        {
            try
            {
                planFile = Path.GetFullPath(planFile);
                if (!PathX.Inside(planFile, Paths.Plans)) return 3;                   // only Hallow's own plans folder
                if (Helper.Hash(planFile) != (sha ?? "").ToLowerInvariant()) return 4;
                var plan = BatchPlan.FromJson(File.ReadAllText(planFile));
                var l = layers();
                var ctlFile = ControlFile(planFile); var progFile = ProgressFile(planFile);
                BatchControl last = new BatchControl();
                Func<BatchControl> control = () => { var c = Read<BatchControl>(ctlFile); if (c != null) last = c; return last; };
                RunItems(l, plan, control, p => Write(progFile, p), ms => Thread.Sleep(ms));
                var fw = FakeLayers.WorldOf(l); if (fw != null && Paths.FakeWorld != null) fw.Save(Paths.FakeWorld);
                return 0;
            }
            catch (Exception e) { Crash.Write(e, "batch helper"); return 1; }
        }
        // one app after another, exactly like Bulk.Run does for the apps that run as you
        public static void RunItems(Layers l, BatchPlan plan, Func<BatchControl> control, Action<BatchProgress> report, Action<int> sleep)
        {
            var p = new BatchProgress { Items = plan.Items.Select(i => new BatchProgressItem { AppId = i.AppId, State = BulkState.Waiting }).ToList() };
            report(p);
            Func<BatchControl> ctl = () => { try { return control() ?? new BatchControl(); } catch { return new BatchControl(); } };
            for (int i = 0; i < plan.Items.Count; i++)
            {
                var it = plan.Items[i]; var pi = p.Items[i];
                Func<BatchControl, bool> skipped = c => c.Skip != null && c.Skip.Contains(it.AppId, StringComparer.OrdinalIgnoreCase);
                var c0 = ctl();
                if (c0.CancelRest) { Set(pi, BulkState.Cancelled, BulkWhy.Cancelled, "Cancelled - not started."); report(p); continue; }
                if (skipped(c0)) { Set(pi, BulkState.Skipped, null, "Skipped - not started."); report(p); continue; }
                while (FullScreen(l))
                {
                    var c1 = ctl(); if (c1.CancelRest || skipped(c1)) break;
                    if (pi.State != BulkState.Paused) { Set(pi, BulkState.Paused, null, "Waiting - a full-screen game is running. It starts when the game closes."); report(p); }
                    sleep(2000);
                }
                c0 = ctl();
                if (c0.CancelRest) { Set(pi, BulkState.Cancelled, BulkWhy.Cancelled, "Cancelled - not started."); report(p); continue; }
                if (skipped(c0)) { Set(pi, BulkState.Skipped, null, "Skipped - not started."); report(p); continue; }
                InstalledApp app; var bad = Check(l, it.AppId, it.Name, out app);
                if (bad != null)
                {
                    if (bad == "it's no longer installed") Set(pi, BulkState.Done, null, "Uninstalled (it was already gone).");
                    else Set(pi, BulkState.Failed, BulkWhy.Failed, char.ToUpperInvariant(bad[0]) + bad.Substring(1) + " - its uninstaller didn't run.");
                    report(p); continue;
                }
                p.Current = it.AppId;
                var silent = it.Silent && Bulk.CanSilent(app);
                Set(pi, BulkState.Running, null, silent ? "Uninstalling quietly..." : "Its uninstaller is open - answer its questions as usual (its window may be behind this one).");
                report(p);
                var tick = DateTime.MinValue; bool stopNow = false;
                Func<bool> stop = () =>
                {
                    if (stopNow) return true;
                    if ((DateTime.Now - tick).TotalMilliseconds < 900) return false;
                    tick = DateTime.Now; stopNow = string.Equals(ctl().StopWaiting, it.AppId, IC); return stopNow;
                };
                string err = null; int code = 0; bool still = true; var running = new List<string>();
                try
                {
                    err = AppUninstaller.Run(l, app, silent, stop, out code);
                    still = AppUninstaller.StillInstalled(l, app);
                    if (still) running = l.Proc.RunningIn(app.Folders(l.Env)) ?? new List<string>();
                }
                catch (Exception e) { err = Crash.NoPaths(e.Message); code = -1; }
                var tmp = new BulkItem { App = app };
                Bulk.Explain(tmp, err, code, still, running);
                pi.State = tmp.State; pi.Why = tmp.Why; pi.Message = tmp.Message; pi.ExitCode = tmp.ExitCode;
                report(p);
            }
            p.Current = null; p.Finished = true; report(p);
        }
        static void Set(BatchProgressItem pi, string state, string why, string msg) { pi.State = state; pi.Why = why; pi.Message = msg; }
        static bool FullScreen(Layers l) { try { return l.Proc.FullScreenGame; } catch { return false; } }

        // small JSON files that are written whole (tmp, then moved) and read tolerantly (null while one is being replaced)
        public static void Write(string file, object o)
        {
            try
            {
                var tmp = file + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(o), new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            catch { }
        }
        public static T Read<T>(string file) where T : class
        {
            try
            {
                if (!File.Exists(file)) return null;
                string s; using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f)) s = r.ReadToEnd();
                return new JavaScriptSerializer().Deserialize<T>(s);
            }
            catch { return null; }
        }

        // ---------------------------------------------------------------- the app's side
        public static BatchPlan PlanOf(BulkBatch b, IList<BulkItem> items)
        {
            return new BatchPlan { Id = b.Id + "-admin", Created = DateTime.Now.ToString("s"), Items = items.Select(i => new BatchPlanItem { AppId = i.App.Id, Name = i.App.Name, Silent = i.Silent }).ToList() };
        }
        static BatchControl ControlOf(BulkBatch b, IList<BulkItem> items)
        {
            var cur = b.Current >= 0 && b.Current < b.Items.Count ? b.Items[b.Current] : null;
            return new BatchControl { CancelRest = b.CancelRest, Skip = items.Where(i => i.Skip).Select(i => i.App.Id).ToList(), StopWaiting = b.StopWaiting && cur != null && items.Contains(cur) ? cur.App.Id : null };
        }
        // what the helper says, onto the batch's items (changed(item) for every item whose state or message changed)
        static void Apply(BulkBatch b, IList<BulkItem> items, BatchProgress p, Action<BulkItem> changed)
        {
            if (p == null || p.Items == null) return;
            foreach (var pi in p.Items)
            {
                var it = items.FirstOrDefault(x => x.App.Id == pi.AppId); if (it == null || pi.State == null) continue;
                if (pi.State == BulkState.Waiting && it.State == BulkState.Waiting) continue;
                if (it.State == pi.State && it.Message == pi.Message) continue;
                it.State = pi.State; it.Why = pi.Why; it.Message = pi.Message; it.ExitCode = pi.ExitCode;
                if (changed != null) changed(it);
            }
            var cur = p.Current == null ? -1 : b.Items.FindIndex(x => x.App.Id == p.Current);
            if (cur != b.Current) { b.Current = cur; b.StopWaiting = false; }
        }
        // hands the items to the helper (ONE admin prompt), follows its progress, passes on Skip / Cancel / Stop waiting
        public static void RunViaHelper(Layers l, BulkBatch b, List<BulkItem> items, IHelperLauncher launcher, string exe, Action<BulkItem> changed, Func<FakeWorld> reloadFake, Action<int> sleep)
        {
            if (items.Count == 0) return;
            Directory.CreateDirectory(Paths.Plans);
            var plan = PlanOf(b, items);
            var file = Path.Combine(Paths.Plans, plan.Id + ".json");
            File.WriteAllText(file, plan.Json(), new UTF8Encoding(false));
            var ctlFile = ControlFile(file); var progFile = ProgressFile(file);
            foreach (var f in new[] { ctlFile, progFile }) try { if (File.Exists(f)) File.Delete(f); } catch { }
            if (l.IsFake && Paths.FakeWorld != null) FakeLayers.WorldOf(l).Save(Paths.FakeWorld);
            foreach (var it in items.Where(x => x.State == BulkState.Waiting)) { it.Message = "Waiting for Windows' admin prompt - one for all " + Fmt.Count(items.Count, "machine-wide app") + "."; if (changed != null) changed(it); }
            int code = int.MinValue;
            var sha = Helper.Hash(file);
            var t = new Thread(() =>
            {
                try { code = launcher.RunBatch(exe, file, sha); }
                catch (System.ComponentModel.Win32Exception e) { code = e.NativeErrorCode == 1223 ? -1223 : -1; }
                catch { code = -1; }
            }) { IsBackground = true, Name = "batch helper" };
            t.Start();
            string lastCtl = null;
            while (true)
            {
                var alive = t.IsAlive;
                var cj = new JavaScriptSerializer().Serialize(ControlOf(b, items));
                if (cj != lastCtl) { Write(ctlFile, ControlOf(b, items)); lastCtl = cj; }
                Apply(b, items, Read<BatchProgress>(progFile), changed);
                if (!alive) break;
                sleep(300);
            }
            t.Join();
            Apply(b, items, Read<BatchProgress>(progFile), changed);
            foreach (var it in items.Where(x => !x.Finished))
            {
                if (code == -1223) { it.State = BulkState.Failed; it.Why = BulkWhy.Admin; it.Message = "Needs admin - Windows' admin prompt was cancelled, so its uninstaller didn't run."; }
                else { it.State = BulkState.Failed; it.Why = BulkWhy.Failed; it.Message = "The admin helper didn't finish (code " + code + ") - its uninstaller may not have run."; }
                if (changed != null) changed(it);
            }
            foreach (var f in new[] { file, ctlFile, progFile }) try { if (File.Exists(f)) File.Delete(f); } catch { }
            if (reloadFake != null) { var w = reloadFake(); if (w != null) Remover.Rebind(l, w); }
            b.Current = -1;
        }
        // --snap: the same steps in this process (nothing real exists there to elevate)
        public static void RunInProcess(Layers l, BulkBatch b, List<BulkItem> items, Action<BulkItem> changed)
        {
            if (items.Count == 0) return;
            RunItems(l, PlanOf(b, items), () => ControlOf(b, items), p => Apply(b, items, p, changed), ms => { });
            b.Current = -1;
        }
    }
}
