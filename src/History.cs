// Hallow Uninstall - what was removed, when, and how to get it back: history.json (newest first, 200 kept) in
// %LOCALAPPDATA%\HallowUninstall. Registry backups are restored with one click (reg import - through the helper when they hold HKLM
// keys); files and folders go back from the Recycle Bin with one click too (v1.4: only the bin items this app sent there - the
// same original path, deleted at the time History recorded - and never over something that's there now).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    public class HistoryItem
    {
        public string Kind, Display, Target, Op, Backup, Error; public bool Ok;
        public string When;   // v1.4 recycle: when it went to the Recycle Bin (UTC)
        public bool Back;     // v1.4 recycle: put back from the Recycle Bin since
        public string Why;    // v1.4 kept: why it wasn't removed (not ticked: its confidence and the reason Hallow gave)
        public string Ref;    // v1.4 kept: the finding it was (to take it off when it's removed after all)
        public string Sha;    // v1.7: the backup file's SHA-256, taken when it was written
        public string Left, Installer; public bool Unsure;   // v1.7 phone: does the phone still have a removed app itself ("yes" / "no" / null = not known); who installed it; the phone stopped answering
    }
    public class HistoryEntry
    {
        public string Id, Time, App, BackupDir, Problem;
        public string Batch, Outcome, Why;   // v1.2 bulk uninstall: the batch, how its uninstaller went (BulkState) and why (BulkWhy); null for older entries
        public string Phone, PhoneId;        // v1.7: done on this phone (its model; a fingerprint of its serial number, null = can't be told apart) - PhoneHistory.cs
        public bool RestorePoint, Restored;
        public List<HistoryItem> Items = new List<HistoryItem>();
        public List<HistoryItem> Kept = new List<HistoryItem>();   // v1.4: what was offered but left (not ticked) - for the removal report
        public int AntiCheatProtected;                             // v1.4: anti-cheat that wasn't even offered (its game or a launcher is here)
        public int Removed { get { return Items.Count(i => i.Ok && i.Op != Op.RestorePoint && !i.Op.StartsWith("export")); } }
        public int Failed { get { return Items.Count(i => !i.Ok && i.Op != Op.RestorePoint && !i.Op.StartsWith("export")); } }
        public List<string> RegBackups { get { return Items.Where(i => i.Ok && i.Backup != null && i.Backup.EndsWith(".reg", StringComparison.OrdinalIgnoreCase)).Select(i => i.Backup).Distinct().ToList(); } }
        public List<string> Recycled { get { return Items.Where(i => i.Ok && i.Op == Op.Recycle).Select(i => i.Target).ToList(); } }
        public List<HistoryItem> InBin { get { return Items.Where(i => i.Ok && i.Op == Op.Recycle && !i.Back).ToList(); } }   // v1.4: still to put back
    }

    public class HistoryStore
    {
        readonly string file;
        public List<HistoryEntry> Entries = new List<HistoryEntry>();
        public HistoryStore(string path) { file = path; }
        public static HistoryStore Load(string path)
        {
            var h = new HistoryStore(path);
            try { if (path != null && File.Exists(path)) h.Entries = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }.Deserialize<List<HistoryEntry>>(File.ReadAllText(path)) ?? new List<HistoryEntry>(); } catch { }
            foreach (var e in h.Entries) { if (e.Items == null) e.Items = new List<HistoryItem>(); if (e.Kept == null) e.Kept = new List<HistoryItem>(); }
            return h;
        }
        public void Save()
        {
            if (file == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var tmp = file + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }.Serialize(Entries.Take(200).ToList()), new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            catch { }
        }
        public HistoryEntry Record(RemovalPlan plan, string problem) { return Record(plan, problem, null, null, 0); }
        // v1.4: offered = everything that was offered, chosen = what was ticked (the rest is kept, with why); protectedAc = anti-cheat not offered at all
        public HistoryEntry Record(RemovalPlan plan, string problem, IEnumerable<Finding> offered, IEnumerable<Finding> chosen, int protectedAc)
        {
            var e = new HistoryEntry { Id = plan.Id, Time = DateTime.Now.ToString("s"), App = plan.App, BackupDir = plan.BackupDir, Problem = problem, AntiCheatProtected = protectedAc };
            var rp = plan.Steps.FirstOrDefault(s => s.Op == Op.RestorePoint); e.RestorePoint = rp != null && rp.Ok;
            foreach (var s in plan.Steps)
            {
                // the export step's backup belongs to the item it protects
                e.Items.Add(new HistoryItem { Kind = s.Kind, Display = s.Display, Target = s.Name == null ? s.Target : s.Target + " | " + s.Name, Op = s.Op, Backup = s.Ok && File.Exists(s.Backup ?? "") ? s.Backup : null, Ok = s.Ok, Error = s.Error, When = s.When, Sha = s.Ok ? s.Sha : null });
            }
            if (offered != null) e.Kept = Kept(offered, chosen);
            Entries.Insert(0, e); Save();
            return e;
        }
        // v1.4: the findings that were offered but not ticked
        public static List<HistoryItem> Kept(IEnumerable<Finding> offered, IEnumerable<Finding> chosen)
        {
            var done = new HashSet<string>((chosen ?? new Finding[0]).Where(f => f != null).Select(f => f.Id), StringComparer.OrdinalIgnoreCase);
            return offered.Where(f => f != null && !f.InfoOnly && !done.Contains(f.Id)).GroupBy(f => f.Id).Select(g => g.First()).Select(KeptItem).ToList();
        }
        public static HistoryItem KeptItem(Finding f)
        {
            var conf = f.AntiCheat != null ? "anti-cheat, never ticked for you" : f.Confidence == Conf.High ? "high confidence" : f.Confidence == Conf.Medium ? "medium confidence" : "low confidence";
            return new HistoryItem { Op = "kept", Kind = f.KindLabel, Display = f.Title, Target = f.ValueName == null ? f.Target : f.Target + " | " + f.ValueName, Why = "not ticked (" + conf + ") - " + f.Reason, Ref = f.Id, Ok = true };
        }
        // v1.2: a bulk uninstall's entries (one per app, in the batch's order, newest batch on top)
        public void Add(IList<HistoryEntry> entries) { Entries.InsertRange(0, entries); Save(); }
        // the plan that puts an entry's registry backups back (null = nothing to restore)
        public RemovalPlan RestorePlan(HistoryEntry e)
        {
            var files = e.RegBackups.Where(File.Exists).ToList();
            if (files.Count == 0) return null;
            var p = Planner.Restore(e.App, files, Paths.Backups);
            p.BackupDir = e.BackupDir;
            return p;
        }
    }

    // ---- v1.4: files back from the Recycle Bin. Only the bin's items that THIS app sent there for this entry: the same original path,
    // and a date deleted at the time History recorded it going to the bin (entries from before 1.4: around the entry's own time).
    public class BinPick { public HistoryItem Item; public BinItem Bin; public string Why; public bool Admin; }   // Bin null: Why says why it can't come back
    public static class BinRestore
    {
        static DateTime? Utc(string s, bool local)
        {
            DateTime t; if (string.IsNullOrEmpty(s) || !DateTime.TryParse(s, CultureInfo.InvariantCulture, local ? DateTimeStyles.AssumeLocal : DateTimeStyles.RoundtripKind, out t)) return null;
            return t.ToUniversalTime();
        }
        public static List<BinPick> Match(HistoryEntry e, IList<BinItem> bin, Func<string, bool> thereNow, EnvPaths env)
        {
            var r = new List<BinPick>(); var used = new HashSet<BinItem>();
            var entryTime = Utc(e.Time, true);
            foreach (var it in e.InBin.OrderBy(i => (i.Target ?? "").Length))
            {
                var p = new BinPick { Item = it, Admin = Planner.PathNeedsAdmin(it.Target, env) };
                var when = Utc(it.When, false);
                DateTime from, to;
                if (when.HasValue) { from = when.Value.AddMinutes(-10); to = when.Value.AddMinutes(1); }
                else if (entryTime.HasValue) { from = entryTime.Value.AddMinutes(-30); to = entryTime.Value.AddMinutes(2); }   // before 1.4: the entry was written right after
                else { p.Why = "History doesn't say when it was deleted"; r.Add(p); continue; }
                var anchor = when ?? entryTime.Value;
                var b = bin.Where(x => !used.Contains(x) && PathX.Same(x.Original, it.Target) && x.Deleted >= from && x.Deleted <= to).OrderBy(x => Math.Abs((x.Deleted - anchor).TotalSeconds)).FirstOrDefault();
                if (b == null) p.Why = "it isn't in the Recycle Bin any more (emptied, or put back already)";
                else if (thereNow != null && thereNow(it.Target)) p.Why = "something is at its place now";
                else { p.Bin = b; used.Add(b); }
                r.Add(p);
            }
            return r;
        }
        public static RemovalPlan Plan(HistoryEntry e, IEnumerable<BinPick> picks, string backupRoot)
        {
            var p = new RemovalPlan { Id = "unbin-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), App = e.App, Created = DateTime.Now.ToString("s"), BackupDir = backupRoot };
            foreach (var k in picks.Where(x => x.Bin != null).OrderBy(x => x.Item.Target.Length))   // a folder before what was in it
                p.Steps.Add(new PlanStep { Op = Op.RestoreBin, Target = PathX.Norm(k.Item.Target), When = k.Bin.Deleted.ToUniversalTime().ToString("o"), Admin = k.Admin, Display = k.Item.Display, Kind = k.Item.Kind });
            return p;
        }
        public static string Title(IList<BinPick> picks) { var n = picks.Count(p => p.Bin != null); return "Put back " + Fmt.Count(n, "item") + " from the Recycle Bin?"; }
        public static string Text(IList<BinPick> picks)
        {
            var ok = picks.Where(p => p.Bin != null).ToList();
            var sb = new StringBuilder();
            sb.Append("- " + string.Join("\n- ", ok.Select(p => (p.Item.Kind ?? "Item") + ": " + p.Item.Target + "  (deleted " + p.Bin.Deleted.ToLocalTime().ToString("d MMM, HH:mm", CultureInfo.InvariantCulture) + ")")));
            sb.Append("\n\nEach goes back to where it was, under its own name. Only what Hallow Uninstall sent to the Recycle Bin for this entry - and never over something that's there now.");
            var admin = ok.Count(p => p.Admin);
            if (admin > 0) sb.Append(" Windows asks for admin once (" + (admin == ok.Count ? (admin == 1 ? "it was" : "they were") : admin + " of them were") + " in a folder for all users).");
            var gone = picks.Where(p => p.Bin == null).ToList();
            if (gone.Count > 0) sb.Append("\n\n" + Fmt.Count(gone.Count, "item") + (gone.Count == 1 ? " stays in the Recycle Bin: " : " stay in the Recycle Bin: ") + string.Join("; ", gone.Select(p => PathX.Leaf(p.Item.Target) + " (" + p.Why + ")").Take(4)) + (gone.Count > 4 ? "; ..." : "") + ".");
            return sb.ToString();
        }
    }
}
