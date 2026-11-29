// Hallow Uninstall - what was removed, when, and how to get it back: history.json (newest first, 200 kept) in
// %LOCALAPPDATA%\HallowUninstall. Registry backups are restored with one click (reg import - through the helper when they hold HKLM
// keys); files and folders are in the Recycle Bin under their original paths (Restore from there).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    public class HistoryItem { public string Kind, Display, Target, Op, Backup, Error; public bool Ok; }
    public class HistoryEntry
    {
        public string Id, Time, App, BackupDir, Problem;
        public string Batch, Outcome, Why;   // v1.2 bulk uninstall: the batch, how its uninstaller went (BulkState) and why (BulkWhy); null for older entries
        public bool RestorePoint, Restored;
        public List<HistoryItem> Items = new List<HistoryItem>();
        public int Removed { get { return Items.Count(i => i.Ok && i.Op != Op.RestorePoint && !i.Op.StartsWith("export")); } }
        public int Failed { get { return Items.Count(i => !i.Ok && i.Op != Op.RestorePoint && !i.Op.StartsWith("export")); } }
        public List<string> RegBackups { get { return Items.Where(i => i.Ok && i.Backup != null && i.Backup.EndsWith(".reg", StringComparison.OrdinalIgnoreCase)).Select(i => i.Backup).Distinct().ToList(); } }
        public List<string> Recycled { get { return Items.Where(i => i.Ok && i.Op == Op.Recycle).Select(i => i.Target).ToList(); } }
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
        public HistoryEntry Record(RemovalPlan plan, string problem)
        {
            var e = new HistoryEntry { Id = plan.Id, Time = DateTime.Now.ToString("s"), App = plan.App, BackupDir = plan.BackupDir, Problem = problem };
            var rp = plan.Steps.FirstOrDefault(s => s.Op == Op.RestorePoint); e.RestorePoint = rp != null && rp.Ok;
            foreach (var s in plan.Steps)
            {
                // the export step's backup belongs to the item it protects
                e.Items.Add(new HistoryItem { Kind = s.Kind, Display = s.Display, Target = s.Name == null ? s.Target : s.Target + " | " + s.Name, Op = s.Op, Backup = s.Ok && File.Exists(s.Backup ?? "") ? s.Backup : null, Ok = s.Ok, Error = s.Error });
            }
            Entries.Insert(0, e); Save();
            return e;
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
}
