// Hallow Uninstall - v1.2 bulk uninstall: tick several apps, review them, run their uninstallers one after another (silent where the
// app has a quiet uninstall, its own window otherwise), then ONE combined leftover review for all of them.
//   - never starts an uninstaller while a full-screen game (or anything full-screen) runs: it waits, and says so
//   - skip a waiting app or cancel the rest at any time; both only take effect between apps, never in the middle of an uninstaller
//   - each app's result is explained (needs admin, uninstaller failed, app in use, restart needed, cancelled ...) and gets its own
//     History entry; the leftovers removed for it are added to that entry (one plan, so one admin prompt for all of them)
//   - leftovers use the same rules as one app: only high-confidence ticked, anti-cheat only under Advanced and never ticked, nothing
//     of an app that is still installed (the scan runs after ALL uninstallers, against what is still installed then)
// Also: the installed-apps list as CSV (Export), which never holds paths.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HallowUninstall
{
    public static class BulkState
    {
        public const string Waiting = "waiting", Paused = "paused", Running = "running", Done = "done", Failed = "failed", Skipped = "skipped", Cancelled = "cancelled";
    }
    // why an app didn't uninstall (or, for Restart, that it did but Windows needs a restart to finish)
    public static class BulkWhy
    {
        public const string Admin = "admin", Failed = "failed", InUse = "in-use", Restart = "restart", Cancelled = "cancelled", NoUninstaller = "no-uninstaller", Still = "still";
    }

    public class BulkItem
    {
        public InstalledApp App;
        public bool Silent;                  // its quiet uninstall (MSI /qb, QuietUninstallString, Store) - else its own window
        public bool NeedsAdmin;              // Windows will probably show its admin prompt for this one's uninstaller
        public bool ViaHelper;               // v1.3: runs in the elevated helper with the batch's other machine-wide apps (one prompt for all)
        public List<string> RunningNow = new List<string>();   // its programs that were running when the review was made
        public string State = BulkState.Waiting, Why, Message;
        public int ExitCode;
        public volatile bool Skip;           // skip it (only before it starts)
        public HistoryEntry Entry;           // its History entry, once the uninstallers are done
        public bool Uninstalled { get { return State == BulkState.Done; } }
        public bool Finished { get { return State != BulkState.Waiting && State != BulkState.Paused && State != BulkState.Running; } }
    }

    public class BulkBatch
    {
        public string Id;
        public List<BulkItem> Items = new List<BulkItem>();
        public volatile bool CancelRest, StopWaiting;   // cancel the apps not started yet / stop waiting for the current uninstaller
        public volatile int Current = -1;
        public ScanResult Left;                          // the combined leftovers (after every uninstaller ran)
        public Dictionary<string, string> Owner = new Dictionary<string, string>();   // finding id -> app id (whose leftover it is)
        public string Problem;                           // the run itself broke (shown, and in each entry)
        public long TotalSize { get { return Items.Where(i => i.App.SizeBytes > 0).Sum(i => i.App.SizeBytes); } }
        public int Count(string state) { return Items.Count(i => i.State == state); }
        public int FinishedCount { get { return Items.Count(i => i.Finished); } }
        public BulkItem ItemOf(string appId) { return Items.FirstOrDefault(i => i.App.Id == appId); }
        public List<Finding> LeftoversOf(BulkItem it) { return Left == null ? new List<Finding>() : Left.All.Where(f => { string o; return Owner.TryGetValue(f.Id, out o) && o == it.App.Id; }).ToList(); }
    }

    public static class Bulk
    {
        // apps that can go in a batch: they have something to run and Windows lets them be removed
        public static bool CanQueue(InstalledApp a) { return a != null && !a.NoRemove && !a.IsSystemPackage; }
        // no questions: Store packages, MSI (/qb), or an app with a QuietUninstallString
        public static bool CanSilent(InstalledApp a) { return a.IsStore || a.IsMsi || !string.IsNullOrWhiteSpace(a.QuietUninstallString); }
        // Store and per-user (HKCU) apps uninstall as you; machine-wide ones usually bring up Windows' admin prompt
        public static bool NeedsAdmin(InstalledApp a, Layers l)
        {
            if (l.Proc.IsAdmin) return false;   // Hallow already runs as admin: the uninstallers inherit it
            if (a.IsStore) return false;
            if (a.IsMsi) return true;
            return a.Source != "HKCU";
        }

        public static BulkBatch Plan(IEnumerable<InstalledApp> apps, bool preferSilent, Layers l) { return Plan(apps, preferSilent, false, l); }
        // v1.3 onePrompt: the machine-wide apps that need admin go to the elevated helper together - they run after the ones that run
        // as you (each group in the order given), so Windows asks for admin once for all of them
        public static BulkBatch Plan(IEnumerable<InstalledApp> apps, bool preferSilent, bool onePrompt, Layers l)
        {
            var b = new BulkBatch { Id = "bulk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4) };
            foreach (var a in apps.Where(CanQueue).GroupBy(x => x.Id).Select(g => g.First()))
            {
                var it = new BulkItem { App = a, Silent = preferSilent && CanSilent(a), NeedsAdmin = NeedsAdmin(a, l) };
                if (a.IsStore) it.Silent = true;
                it.ViaHelper = onePrompt && it.NeedsAdmin && BatchHelper.Eligible(a);
                try { if (!a.IsStore) it.RunningNow = l.Proc.RunningIn(a.Folders(l.Env)) ?? new List<string>(); } catch { }
                b.Items.Add(it);
            }
            if (b.Items.Count(i => i.ViaHelper) < 2) foreach (var it in b.Items) it.ViaHelper = false;   // one machine-wide app: its own prompt is the same one prompt
            b.Items = b.Items.Where(i => !i.ViaHelper).Concat(b.Items.Where(i => i.ViaHelper)).ToList();
            return b;
        }
        public static int HelperCount(BulkBatch b) { return b.Items.Count(i => i.ViaHelper); }
        // an app taken out of the review: one machine-wide app left needs no helper
        public static void Regroup(BulkBatch b) { if (HelperCount(b) < 2) foreach (var it in b.Items) it.ViaHelper = false; }
        public static void SetSilent(BulkBatch b, bool preferSilent) { foreach (var it in b.Items) it.Silent = it.App.IsStore || (preferSilent && CanSilent(it.App)); }

        // runs the uninstallers one after another (call it on a background thread). changed(item) after every change of state;
        // sleep(ms) waits while a full-screen game runs (tests pass one that doesn't really sleep).
        public static void Run(Layers l, BulkBatch b, Action<BulkItem> changed, Action<int> sleep) { Run(l, b, changed, sleep, null); }
        // v1.3 elevated(items): runs the batch's ViaHelper apps through the elevated helper (one prompt). Without it they run here,
        // each with its own prompt, as before.
        public static void Run(Layers l, BulkBatch b, Action<BulkItem> changed, Action<int> sleep, Action<List<BulkItem>> elevated)
        {
            Action<BulkItem> tell = it => { if (changed != null) changed(it); };
            var group = new List<BulkItem>();
            for (int i = 0; i < b.Items.Count; i++)
            {
                var it = b.Items[i];
                if (it.ViaHelper && elevated != null) { group.Add(it); continue; }
                if (b.CancelRest) { Cancel(it); tell(it); continue; }
                if (it.Skip) { it.State = BulkState.Skipped; it.Message = "Skipped - not started."; tell(it); continue; }
                // never during a full-screen game: wait until it closes (skip / cancel still work while waiting)
                while (FullScreen(l) && !b.CancelRest && !it.Skip)
                {
                    if (it.State != BulkState.Paused) { it.State = BulkState.Paused; it.Message = "Waiting - a full-screen game is running. It starts when the game closes."; tell(it); }
                    sleep(2000);
                }
                if (b.CancelRest) { Cancel(it); tell(it); continue; }
                if (it.Skip) { it.State = BulkState.Skipped; it.Message = "Skipped - not started."; tell(it); continue; }
                b.Current = i; b.StopWaiting = false;
                it.State = BulkState.Running; it.Message = it.Silent ? "Uninstalling quietly..." : "Its uninstaller is open - answer its questions as usual (its window may be behind this one).";
                tell(it);
                string err = null; int code = 0; bool still = true; var running = new List<string>();
                try
                {
                    err = AppUninstaller.Run(l, it.App, it.Silent, () => b.StopWaiting, out code);
                    still = AppUninstaller.StillInstalled(l, it.App);
                    if (still && !it.App.IsStore) running = l.Proc.RunningIn(it.App.Folders(l.Env)) ?? new List<string>();
                }
                catch (Exception e) { err = Crash.NoPaths(e.Message); code = -1; }
                Explain(it, err, code, still, running);
                tell(it);
            }
            b.Current = -1;
            if (group.Count == 0) return;
            // the machine-wide group: no admin prompt while a full-screen game runs - wait for it here, before Windows asks
            while (FullScreen(l) && !b.CancelRest && group.Any(x => !x.Skip))
            {
                foreach (var it in group.Where(x => x.State == BulkState.Waiting && !x.Skip)) { it.State = BulkState.Paused; it.Message = "Waiting - a full-screen game is running. Windows asks for admin when the game closes."; tell(it); }
                sleep(2000);
            }
            foreach (var it in group.Where(x => x.State == BulkState.Paused)) { it.State = BulkState.Waiting; it.Message = null; tell(it); }
            foreach (var it in group)
            {
                if (b.CancelRest) { Cancel(it); tell(it); }
                else if (it.Skip) { it.State = BulkState.Skipped; it.Message = "Skipped - not started."; tell(it); }
            }
            var go = group.Where(x => !x.Finished).ToList();
            if (go.Count == 0) return;
            try { elevated(go); }
            catch (Exception e) { foreach (var it in go.Where(x => !x.Finished)) { it.State = BulkState.Failed; it.Why = BulkWhy.Failed; it.Message = "The admin helper didn't run: " + Crash.NoPaths(e.Message); tell(it); } }
            b.Current = -1;
        }
        static bool FullScreen(Layers l) { try { return l.Proc.FullScreenGame; } catch { return false; } }
        static void Cancel(BulkItem it) { it.State = BulkState.Cancelled; it.Why = BulkWhy.Cancelled; it.Message = "Cancelled - not started."; }

        // turns what happened into a state and one plain sentence
        public static void Explain(BulkItem it, string err, int code, bool still, IList<string> running)
        {
            it.ExitCode = code; it.Why = null;
            var restart = code == 3010 || code == 1641;
            if (!still)
            {
                it.State = BulkState.Done;
                if (restart) { it.Why = BulkWhy.Restart; it.Message = "Uninstalled - restart Windows to finish."; }
                else it.Message = "Uninstalled.";
                return;
            }
            it.State = BulkState.Failed;
            var e = err ?? "";
            if (e.IndexOf("admin prompt was cancelled", StringComparison.OrdinalIgnoreCase) >= 0 || code == 740 || code == 5)
            { it.Why = BulkWhy.Admin; it.Message = "Needs admin - Windows' admin prompt was cancelled or refused, so its uninstaller didn't run."; }
            else if (code == 1602 || e.IndexOf("was cancelled", StringComparison.OrdinalIgnoreCase) >= 0)
            { it.Why = BulkWhy.Cancelled; it.Message = "Cancelled in its own uninstaller - it's still installed."; }
            else if (e.IndexOf("no uninstaller", StringComparison.OrdinalIgnoreCase) >= 0)
            { it.Why = BulkWhy.NoUninstaller; it.Message = "It has no uninstaller - open it on its own and use Skip to leftovers."; }
            else if (running != null && running.Count > 0)
            { it.Why = BulkWhy.InUse; it.Message = "It's in use - close " + string.Join(", ", running.Take(3)) + " and try it again."; }
            else if (restart)
            { it.Why = BulkWhy.Restart; it.Message = "Restart needed - Windows still lists it until you restart."; }
            else if (code == 1618)
            { it.Why = BulkWhy.Failed; it.Message = "Another install or uninstall was running - try it again when that's done."; }
            else if (code == -2)
            { it.Why = BulkWhy.Still; it.Message = "You stopped waiting, and Windows still lists it - its uninstaller may still be open."; }
            else if (err != null)
            { it.Why = BulkWhy.Failed; it.Message = (it.App.IsStore ? "Windows couldn't remove the package: " : "") + Crash.NoPaths(err).TrimEnd('.') + "."; }
            else if (code != 0)
            { it.Why = BulkWhy.Failed; it.Message = "Its uninstaller failed (exit code " + code.ToString(CultureInfo.InvariantCulture) + ") - it's still installed."; }
            else
            { it.Why = BulkWhy.Still; it.Message = "Its uninstaller finished, but Windows still lists it - it may have been cancelled, or need a restart."; }
        }

        // ONE leftover review for every app that uninstalled: each app's own leftover scan (against what is still installed now),
        // merged. A finding two apps share shows once (under the first); anything anti-cheat for either goes to Advanced.
        public static ScanResult Leftovers(Layers l, BulkBatch b)
        {
            var r = new ScanResult(); b.Owner.Clear();
            var done = b.Items.Where(i => i.Uninstalled).ToList();
            if (done.Count == 0) { b.Left = r; return r; }
            var now = Inventory.All(l, true);
            foreach (var it in done)
            {
                var one = Scanner.Leftovers(l, it.App, now.Where(x => x.Id != it.App.Id).ToList());
                r.AntiCheatProtected = Math.Max(r.AntiCheatProtected, one.AntiCheatProtected);
                foreach (var f in one.Advanced)
                {
                    r.Items.RemoveAll(x => x.Id == f.Id);
                    if (!r.Advanced.Any(x => x.Id == f.Id)) { r.Advanced.Add(f); if (!b.Owner.ContainsKey(f.Id)) b.Owner[f.Id] = it.App.Id; }
                }
                foreach (var f in one.Items)
                {
                    if (r.Advanced.Any(x => x.Id == f.Id)) continue;
                    var have = r.Items.FirstOrDefault(x => x.Id == f.Id);
                    if (have == null) { r.Items.Add(f); b.Owner[f.Id] = it.App.Id; }
                    else if (f.Confidence > have.Confidence) have.Confidence = f.Confidence;
                }
                foreach (var f in one.Browser) if (!r.Browser.Any(x => x.Id == f.Id)) r.Browser.Add(f);   // v1.5: shown only
            }
            // the same rule as one app: only high confidence is ticked; anti-cheat never
            foreach (var f in r.Items) f.Ticked = f.Confidence == Conf.High && f.AntiCheat == null;
            foreach (var f in r.Advanced) f.Ticked = false;
            b.Left = r;
            return r;
        }

        // one History entry per app (made when the uninstallers are done; the leftovers removed are added later by Attach)
        public static List<HistoryEntry> Entries(BulkBatch b)
        {
            var l = new List<HistoryEntry>(); int n = 0;
            foreach (var it in b.Items)
            {
                n++;
                var e = new HistoryEntry { Id = b.Id + "-" + n.ToString("D2"), Time = DateTime.Now.ToString("s"), App = it.App.Name, Batch = b.Id, Outcome = it.State, Why = it.Why,
                    Problem = it.State == BulkState.Done && it.Why != BulkWhy.Restart ? null : it.Message };
                if (b.Problem != null) e.Problem = (e.Problem == null ? "" : e.Problem + " ") + b.Problem;
                foreach (var f in b.LeftoversOf(it)) e.Kept.Add(HistoryStore.KeptItem(f));   // v1.4: what it left, until some of it is removed (Attach)
                it.Entry = e; l.Add(e);
            }
            return l;
        }

        // the leftovers removed for the batch (one plan) go into each app's entry: every step to the app whose finding it came from
        public static void Attach(BulkBatch b, RemovalPlan plan, string problem, IList<Finding> chosen)
        {
            var targets = new Dictionary<string, BulkItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in chosen)
            {
                string owner; if (!b.Owner.TryGetValue(f.Id, out owner)) continue;
                var it = b.ItemOf(owner); if (it == null) continue;
                targets[f.Target + "|" + (f.ValueName ?? "")] = it;
                if (f.Kind == FindKind.Service || f.Kind == FindKind.Driver) targets[@"HKLM\SYSTEM\CurrentControlSet\Services\" + f.Target + "|"] = it;
            }
            var first = b.Items.FirstOrDefault(i => i.Uninstalled && i.Entry != null) ?? b.Items.FirstOrDefault(i => i.Entry != null);
            if (first == null) return;
            var touched = new HashSet<BulkItem>();
            foreach (var s in plan.Steps.Where(x => x.Op != Op.RestorePoint))
            {
                BulkItem it; if (!targets.TryGetValue(s.Target + "|" + (s.Name ?? ""), out it) || it.Entry == null) it = first;
                touched.Add(it);
                it.Entry.Items.Add(Item(s));
            }
            foreach (var f in chosen) { string owner; if (!b.Owner.TryGetValue(f.Id, out owner)) continue; var it = b.ItemOf(owner); if (it != null && it.Entry != null) it.Entry.Kept.RemoveAll(k => k.Ref == f.Id); }   // v1.4: removed after all
            var rp = plan.Steps.FirstOrDefault(x => x.Op == Op.RestorePoint);
            foreach (var it in touched)
            {
                var e = it.Entry; e.BackupDir = plan.BackupDir; e.Time = DateTime.Now.ToString("s");
                if (rp != null) { e.Items.Insert(0, Item(rp)); e.RestorePoint = rp.Ok; }
                if (problem != null) e.Problem = (e.Problem == null ? "" : e.Problem + " ") + problem;
            }
        }
        static HistoryItem Item(PlanStep s)
        {
            return new HistoryItem { Kind = s.Kind, Display = s.Display, Target = s.Name == null ? s.Target : s.Target + " | " + s.Name, Op = s.Op,
                Backup = s.Ok && System.IO.File.Exists(s.Backup ?? "") ? s.Backup : null, Ok = s.Ok, Error = s.Error, When = s.When, Sha = s.Ok ? s.Sha : null };
        }

        // the one-line summary for the end of a batch
        public static string Summary(BulkBatch b)
        {
            var bits = new List<string>();
            int ok = b.Count(BulkState.Done), bad = b.Count(BulkState.Failed), skipped = b.Count(BulkState.Skipped) + b.Count(BulkState.Cancelled);
            bits.Add(ok + " uninstalled");
            if (bad > 0) bits.Add(bad + " didn't");
            if (skipped > 0) bits.Add(skipped + " skipped");
            var removed = b.Items.Where(i => i.Entry != null).Sum(i => i.Entry.Removed);
            var failed = b.Items.Where(i => i.Entry != null).Sum(i => i.Entry.Failed);
            if (removed > 0 || failed > 0) bits.Add(Fmt.Count(removed, "leftover") + " removed" + (failed > 0 ? ", " + failed + " couldn't be" : ""));
            var s = string.Join("  ·  ", bits);
            if (b.Items.Any(i => i.Why == BulkWhy.Restart) || b.Items.Any(i => i.Entry != null && i.Entry.Items.Any(x => x.Op == Op.DeleteService && x.Ok))) s += "  ·  restart Windows to finish";
            return s;
        }
    }

    // ---- v1.2: the installed-apps list as CSV (UTF-8 with a BOM so Excel reads it). Names, publishers, versions, sizes and dates only -
    // no folders, keys or paths.
    public static class AppExport
    {
        public static string Csv(IEnumerable<InstalledApp> apps)
        {
            var sb = new StringBuilder();
            sb.Append("Name,Publisher,Version,Size (MB),Installed,Last used,Kind,Silent uninstall\r\n");
            foreach (var a in apps)
            {
                var mb = a.SizeBytes > 0 ? (a.SizeBytes / 1024.0 / 1024).ToString("0.0", CultureInfo.InvariantCulture) : "";
                var kind = a.IsStore ? "Store" : a.IsMsi ? "MSI" : "Desktop";
                sb.Append(string.Join(",", new[] { Q(a.Name), Q(a.Publisher), Q(a.Version), mb, D(a.Installed), D(a.LastUsed), kind, Bulk.CanSilent(a) ? "yes" : "no" })).Append("\r\n");
            }
            return sb.ToString();
        }
        static string D(DateTime? t) { return t.HasValue ? t.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : ""; }
        // quoted when needed; a leading = + - @ is defused so a spreadsheet never runs it as a formula
        public static string Q(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if ("=+-@".IndexOf(s[0]) >= 0) s = "'" + s;
            return s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 || s != s.Trim() ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}
