// Hallow Uninstall 1.6 - "Watch an install" (only when you ask for it): a list of what's there before an installer runs, the same list
// afterwards, and the difference is remembered for the app that appeared. Nothing runs in between and nothing is ever written except
// Hallow's own watched.json (names and places only, on this PC).
// When that app is uninstalled, what's still there is offered with its other leftovers - through the same safety checks, Recycle Bin and
// .reg backups. "It appeared at the same time" is not proof (Windows and other programs work in the background too), so nothing found
// ONLY this way is ever ticked, and each says so. What the scan can tie to the app itself keeps its own confidence.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    // the list: area -> what's in it. An area that couldn't be read is left out (then nothing in it can look new)
    public class WatchSnap { public string Time; public Dictionary<string, List<string>> Areas = new Dictionary<string, List<string>>(); }
    public class WatchItem { public string Kind, Target, ValueName; }   // Kind: folder | shortcut | service | task | startup | key (v1.7)
    public class WatchRecord
    {
        public string AppId, App, Started, Ended; public int NewApps = 1;
        public List<WatchItem> Items = new List<WatchItem>();
    }
    public class WatchFile { public WatchSnap Before; public List<WatchRecord> Records = new List<WatchRecord>(); }

    public static class Watch
    {
        public const string Apps = "apps", Services = "services", Tasks = "tasks", Startup = "startup", Shortcuts = "shortcuts", FolderPrefix = "folders:";
        const string Sep = " | ";
        static readonly StringComparer IC = StringComparer.OrdinalIgnoreCase;

        public static WatchSnap Take(Layers l, DateTime now)
        {
            var s = new WatchSnap { Time = now.ToString("o", CultureInfo.InvariantCulture) }; var e = l.Env;
            // needed: an area that always has something in it on a real PC - empty means it couldn't be read
            Action<string, bool, Func<IEnumerable<string>>> add = (name, needed, read) => { try { var v = read().Where(x => !string.IsNullOrEmpty(x)).Distinct(IC).ToList(); if (v.Count > 0 || !needed) s.Areas[name] = v; } catch { } };
            add(Apps, true, () => new[] { Safety.UninstallKey64, Safety.UninstallKey32, Safety.UninstallKeyCU }.SelectMany(k => l.Reg.SubKeys(k).Select(x => k + "\\" + x)));
            foreach (var d in new[] { e.ProgramFiles, e.ProgramFilesX86, e.ProgramData, e.AppData, e.LocalAppData, e.LocalLow, e.LocalPrograms }.Where(x => x != null).Distinct(IC))
            {
                var root = d; var always = root == e.ProgramFiles || root == e.ProgramData || root == e.AppData || root == e.LocalAppData;
                add(FolderPrefix + root, always, () => l.Fs.DirExists(root) ? l.Fs.Dirs(root) : new List<string>());
            }
            add(Services, true, () => l.Svc.All().Select(x => x.Name));
            add(Tasks, true, () => l.Tasks.All().Select(x => x.Path));
            add(Startup, false, () => Safety.RunKeys.SelectMany(k => l.Reg.ValueNames(k).Where(n => n.Length > 0).Select(n => k + Sep + n)));
            add(Shortcuts, false, () => new[] { e.UserStartMenu, e.CommonStartMenu }.Where(x => x != null).SelectMany(x => l.Fs.FilesDeep(Path.Combine(x, "Programs"), ".lnk", 5000)));
            foreach (var d in WatchKeys.Roots) { var root = d; add(WatchKeys.Prefix + root, false, () => WatchKeys.Take(l.Reg, root)); }   // v1.7: settings keys, names only
            return s;
        }
        static List<string> New(WatchSnap a, WatchSnap b, string area)
        {
            List<string> x, y; if (a == null || b == null || !a.Areas.TryGetValue(area, out x) || !b.Areas.TryGetValue(area, out y)) return new List<string>();
            var had = new HashSet<string>(x, IC); return y.Where(v => !had.Contains(v)).ToList();
        }
        public static bool Compared(WatchSnap a, WatchSnap b, string area) { return a.Areas.ContainsKey(area) && b.Areas.ContainsKey(area); }

        // one record per app that appeared; what may never be removed isn't even noted
        public static List<WatchRecord> Difference(Layers l, WatchSnap before, WatchSnap after)
        {
            var r = new List<WatchRecord>(); var e = l.Env;
            var apps = New(before, after, Apps).Where(k => { var n = l.Reg.Get(k, "DisplayName"); return n != null && !string.IsNullOrEmpty(n.Text); }).ToList();
            if (apps.Count == 0) return r;
            var items = new List<WatchItem>();
            foreach (var area in after.Areas.Keys.Where(k => k.StartsWith(FolderPrefix, StringComparison.Ordinal))) items.AddRange(New(before, after, area).Where(d => Safety.CheckPath(d, e) == null).Select(d => new WatchItem { Kind = "folder", Target = d }));
            items.AddRange(New(before, after, Shortcuts).Where(f => Safety.CheckPath(f, e) == null).Select(f => new WatchItem { Kind = "shortcut", Target = f }));
            var fresh = New(before, after, Services); if (fresh.Count > 0) items.AddRange(l.Svc.All().Where(s => fresh.Contains(s.Name, IC) && Safety.CheckService(s, e, l.Fs) == null).Select(s => new WatchItem { Kind = "service", Target = s.Name }));
            items.AddRange(New(before, after, Tasks).Where(t => Safety.CheckTask(t) == null).Select(t => new WatchItem { Kind = "task", Target = t }));
            foreach (var v in New(before, after, Startup)) { int i = v.IndexOf(Sep, StringComparison.Ordinal); var k = v.Substring(0, i); var n = v.Substring(i + Sep.Length); if (Safety.CheckValue(k, n) == null) items.Add(new WatchItem { Kind = "startup", Target = k, ValueName = n }); }
            foreach (var area in after.Areas.Keys.Where(k => k.StartsWith(WatchKeys.Prefix, StringComparison.Ordinal) && before.Areas.ContainsKey(k))) items.AddRange(WatchKeys.New(before, after, area, New(before, after, area)));
            foreach (var k in apps) r.Add(new WatchRecord { AppId = k, App = l.Reg.Get(k, "DisplayName").Text, Started = before.Time, Ended = after.Time, NewApps = apps.Count, Items = items.ToList() });
            return r;
        }
        public static string Summary(IList<WatchRecord> r)
        {
            if (r.Count == 0) return "No new app appeared in Windows' list, so nothing was kept. (An update of an app you already had, or a program with no entry there, can't be watched.)";
            var i = r[0].Items; var keys = WatchKeys.Top(i); Func<string, string, string> n = (k, one) => { var c = i.Count(x => x.Kind == k); return c == 0 ? null : Fmt.Count(c, one); };
            var parts = new[] { n("folder", "folder"), n("service", "service"), n("task", "scheduled task"), n("startup", "startup entry"), n("shortcut", "shortcut"), keys.Count == 0 ? null : Fmt.Count(keys.Count, "settings key") }.Where(x => x != null).Select(x => x.Replace("entrys", "entries")).ToList();
            return "Noted for " + string.Join(", ", r.Select(x => x.App)) + ": " + (parts.Count == 0 ? "nothing besides the app itself." : string.Join(", ", parts) + " appeared.") + WatchKeys.Names(keys) + " When you uninstall " + (r.Count == 1 ? "it" : "one of them") + " with Hallow, whatever is still there is shown.";
        }
    }

    public class WatchStore
    {
        readonly string path; public WatchFile Data = new WatchFile();
        public WatchStore(string p) { path = p; }
        public static WatchStore Load(string p)
        {
            var s = new WatchStore(p);
            try { if (p != null && File.Exists(p)) s.Data = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }.Deserialize<WatchFile>(File.ReadAllText(p)) ?? new WatchFile(); } catch { s.Data = new WatchFile(); }
            if (s.Data.Records == null) s.Data.Records = new List<WatchRecord>();
            s.Data.Records.RemoveAll(r => r == null || r.AppId == null || r.Items == null); foreach (var r in s.Data.Records) r.Items.RemoveAll(i => i == null || i.Target == null || i.Kind == null);
            if (s.Data.Before != null && (s.Data.Before.Areas == null || s.Data.Before.Areas.Values.Any(v => v == null))) s.Data.Before = null;
            return s;
        }
        // written next to it, then swapped in: stopped half-way, the old file is still whole
        public bool Save()
        {
            if (path == null) return true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)); var tmp = path + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }.Serialize(Data), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); return true;
            }
            catch { return false; }
        }
        public bool Watching { get { return Data.Before != null; } }
        public DateTime? Since { get { DateTime t; return Data.Before != null && DateTime.TryParse(Data.Before.Time, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) ? t : (DateTime?)null; } }
        public void Add(IList<WatchRecord> l)
        {
            foreach (var r in l) { Data.Records.RemoveAll(x => string.Equals(x.AppId, r.AppId, StringComparison.OrdinalIgnoreCase)); Data.Records.Add(r); }
            if (Data.Records.Count > 200) Data.Records.RemoveRange(0, Data.Records.Count - 200);
        }
        public WatchRecord For(string appId) { lock (this) return Data.Records.LastOrDefault(r => string.Equals(r.AppId, appId, StringComparison.OrdinalIgnoreCase)); }
    }

    public static partial class Scanner
    {
        // what a watched install noted for this app and is still there: added to its leftovers, never ticked; what the scan found by itself says it too
        static void AddWatched(Layers l, InstalledApp app, IList<InstalledApp> others, ScanResult r, Func<string, bool> othersOwn, Func<string, bool> nameOfOther)
        {
            var rec = l.Watched == null ? null : l.Watched(app.Id); if (rec == null) return;
            const string sure = "it appeared while the app was being installed (watched)";
            var why = "appeared while the app was being installed" + (rec.NewApps > 1 ? " - together with " + Fmt.Count(rec.NewApps - 1, "other app") : "") + ". That's not proof: Windows or another program may have made it - look at it before you tick it";
            List<ServiceInfo> svc = null; List<TaskInfo> tasks = null;
            foreach (var i in rec.Items)
            {
                Finding f = null; int since = 0;
                if (i.Kind == "folder" || i.Kind == "shortcut")
                {
                    var p = PathX.Norm(i.Target); if (p == null || Safety.CheckPath(p, l.Env) != null || Safety.UnderShared(p, l.Env) || othersOwn(p)) continue;
                    var link = i.Kind == "shortcut"; if (link ? !l.Fs.FileExists(p) || !p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) : !l.Fs.DirExists(p)) continue;
                    var name = link ? Path.GetFileNameWithoutExtension(p) : PathX.Leaf(p); if (nameOfOther(name)) continue;
                    string to = link ? PathX.Norm(l.Fs.ShortcutTarget(p)) : null; if (to != null && othersOwn(to)) continue;
                    if (link && r.All.Any(x => x.Kind == FindKind.Folder && PathX.Inside(p, x.Target))) continue;   // its folder is already there
                    f = new Finding { Kind = link ? FindKind.Shortcut : FindKind.Folder, Target = p, Title = name, Detail = link ? to ?? "(unreadable)" : p };
                }
                else if (i.Kind == "service")
                {
                    if (svc == null) svc = l.Svc.All(); var s = svc.FirstOrDefault(x => x.Name.Equals(i.Target, StringComparison.OrdinalIgnoreCase)); if (s == null || Safety.CheckService(s, l.Env, l.Fs) != null) continue;
                    var img = PathX.ImageFile(string.IsNullOrEmpty(s.ServiceDll) ? s.ImagePath : s.ServiceDll, l.Env); if (othersOwn(img) || nameOfOther(s.Name)) continue;
                    f = new Finding { Kind = s.IsDriver ? FindKind.Driver : FindKind.Service, Target = s.Name, Title = string.IsNullOrEmpty(s.DisplayName) ? s.Name : s.DisplayName, Detail = img, Image = s.ImagePath, LoadsAtBoot = s.LoadsAtBoot };
                }
                else if (i.Kind == "task")
                {
                    if (tasks == null) tasks = l.Tasks.All(); var t = tasks.FirstOrDefault(x => x.Path.Equals(i.Target, StringComparison.OrdinalIgnoreCase)); if (t == null || Safety.CheckTask(t.Path) != null) continue;
                    var file = PathX.TargetFile((t.Command ?? "").Contains(" ") && !(t.Command ?? "").StartsWith("\"") ? "\"" + t.Command + "\" " + t.Arguments : t.Command + " " + t.Arguments, l.Env); if ((file != null && othersOwn(file)) || nameOfOther(PathX.Leaf(t.Path))) continue;
                    f = new Finding { Kind = FindKind.Task, Target = t.Path, Title = PathX.Leaf(t.Path), Detail = file };
                }
                else if (i.Kind == "startup")
                {
                    if (Safety.CheckValue(i.Target, i.ValueName) != null) continue; var v = l.Reg.Get(i.Target, i.ValueName); if (v == null) continue;
                    var file = PathX.TargetFile(v.Text, l.Env); if ((file != null && othersOwn(file)) || nameOfOther(i.ValueName)) continue;
                    f = new Finding { Kind = FindKind.Startup, Target = i.Target, ValueName = i.ValueName, Title = i.ValueName, Detail = file };
                }
                else if (i.Kind == "key") f = WatchedKey(l, app, others, r, rec, i.Target, nameOfOther, out since);
                if (f == null) continue;
                var known = r.All.FirstOrDefault(x => string.Equals(x.Id, f.Id, StringComparison.OrdinalIgnoreCase));
                if (known != null) { known.Reason = (known.Reason ?? "").TrimEnd('.') + "; " + sure; continue; }
                if (f.Kind == FindKind.Folder) f.Size = l.Fs.Size(f.Target, 20000);
                f.Confidence = Conf.Medium; f.Reason = why + (since > 0 ? ". " + Fmt.Count(since, "key") + " in it " + (since == 1 ? "was" : "were") + " made since then" : "");   // Medium: never ticked for you
                Place(r, f, f.Kind == FindKind.Folder ? AntiCheat.ForFolder(f.Target) : f.Kind == FindKind.Service || f.Kind == FindKind.Driver ? AntiCheat.ForService(f.Target, f.Title, f.Detail) : null, others, l.Fs);
            }
        }
    }

    public partial class MainWindow
    {
        public const string WatchTitle = "Watch an install?";
        public const string WatchText = "For exact leftovers later. Hallow notes what's there now - the list of apps, the folders in Program Files, ProgramData and AppData, services, tasks, startup entries, Start menu shortcuts, and the names of settings keys in the registry (never what's in them). Names only, kept on this PC.\n\nThen run the installer as usual, and press Finish here when it's done.\n\nNothing is changed or blocked, and nothing runs in between. Close other installers and updates first: what they make would be noted too.";
        public void StartWatch() { if (C.Busy || C.Watches.Watching) return; if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, WatchTitle, WatchText, "Start watching", false)) return; C.StartWatch(); if (Page != "installed") Go("installed"); }
        System.Windows.UIElement WatchCard()
        {
            var since = C.Watches.Since; var dp = new System.Windows.Controls.DockPanel();
            var fin = Ui.Primary("Finish", () => C.FinishWatch()); fin.IsEnabled = !C.Busy; fin.ToolTip = "The installer is done: note what appeared"; AutomationName(fin, "Finish watching the install"); System.Windows.Controls.DockPanel.SetDock(fin, System.Windows.Controls.Dock.Right); dp.Children.Add(fin);
            var no = Ui.Ghost("Stop watching", "Forgets the list, notes nothing", () => C.CancelWatch()); no.IsEnabled = !C.Busy; no.Margin = new System.Windows.Thickness(8, 0, 8, 0); System.Windows.Controls.DockPanel.SetDock(no, System.Windows.Controls.Dock.Right); dp.Children.Add(no);
            var ic = Ic("eye", 16, Accent.Brush); ic.Margin = new System.Windows.Thickness(0, 0, 12, 0); dp.Children.Add(ic);
            var t = new System.Windows.Controls.StackPanel(); t.Children.Add(T("Watching an install" + (since.HasValue ? " since " + since.Value.ToString(since.Value.Date == Fmt.Clock().Date ? "HH:mm" : "d MMM, HH:mm", CultureInfo.InvariantCulture) : ""), 13, "Text", System.Windows.FontWeights.SemiBold));
            var x = Wrap("Run the installer now, and press Finish when it's done - also after a restart.", "Muted"); x.FontSize = 11.5; t.Children.Add(x); dp.Children.Add(t);
            return Ui.Card(dp);
        }
        System.Windows.UIElement WatchSettings()
        {
            var p = new System.Windows.Controls.StackPanel(); int n = C.Watches.Data.Records.Count; p.Children.Add(Ui.Label("WATCHED INSTALLS"));
            p.Children.Add(Wrap(n == 0 ? "None. \"Watch an install...\" in the \"...\" menu notes what an installer adds, for exact leftovers later." : Fmt.Count(n, "watched install") + " noted on this PC. What they added is shown when you uninstall the app - never ticked for you when that's the only sign.", "Text"));
            if (n > 0) { var b = Ui.Ghost("Forget them", "Only the notes - no app or file is touched", () => { if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, "Forget the watched installs?", "Only Hallow's notes go. Apps and files stay as they are.", "Forget them", false)) return; C.ForgetWatches(); }); b.HorizontalAlignment = System.Windows.HorizontalAlignment.Left; b.Margin = new System.Windows.Thickness(0, 8, 0, 0); p.Children.Add(b); }
            return Ui.Card(p);
        }
    }
}
