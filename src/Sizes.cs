// Hallow Uninstall - v1.3 folder sizes for apps that don't say theirs (no EstimatedSize), so "Big" and "Biggest first" cover every
// app. Their install folder is walked in the background - at low priority (Windows' background mode: low CPU and disk priority), one
// app at a time, stopped by a rescan, an uninstall or closing the app - and never through a junction or other reparse point. Another
// installed app living inside the folder (Steam\steamapps\common\Game) is left out of it. Store apps: their package folder plus their
// own data folder (%LOCALAPPDATA%\Packages\<family>).
// The sizes are cached in %LOCALAPPDATA%\HallowUninstall\sizes.json (this PC only) and measured again when the app's version or
// install date changes, its folder moves, or the size is a month old.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    public class SizeEntry
    {
        public string Id, Folder, DataFolder, Version, Date, Measured;
        public long Bytes = -1, DataBytes = -1;
    }

    public class SizeCache
    {
        readonly string file;
        public Dictionary<string, SizeEntry> Map = new Dictionary<string, SizeEntry>(StringComparer.OrdinalIgnoreCase);
        public SizeCache(string path) { file = path; }
        public static SizeCache Load(string path)
        {
            var c = new SizeCache(path);
            try
            {
                if (path != null && File.Exists(path))
                    foreach (var e in new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<List<SizeEntry>>(File.ReadAllText(path)) ?? new List<SizeEntry>())
                        if (e != null && e.Id != null) c.Map[e.Id] = e;
            }
            catch { }
            return c;
        }
        public void Save()
        {
            if (file == null) return;
            try
            {
                List<SizeEntry> list; lock (Map) list = Map.Values.ToList();
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var tmp = file + ".tmp";
                File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Serialize(list), new UTF8Encoding(false));
                if (File.Exists(file)) File.Delete(file);
                File.Move(tmp, file);
            }
            catch { }
        }
        public SizeEntry Get(string id) { SizeEntry e; lock (Map) return Map.TryGetValue(id ?? "", out e) ? e : null; }
        public void Put(SizeEntry e) { lock (Map) Map[e.Id] = e; }
    }

    public static class Sizes
    {
        public static int MaxAgeDays = 30;
        // what invalidates a measured size: its version, its install date, the folder itself
        public static string DateKey(InstalledApp a) { return a.Installed.HasValue ? a.Installed.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : ""; }
        public static bool Valid(SizeEntry e, InstalledApp a, string folder, DateTime now)
        {
            if (e == null || e.Bytes < 0) return false;
            if (!string.Equals(e.Version ?? "", a.Version ?? "", StringComparison.Ordinal) || e.Date != DateKey(a)) return false;
            if (!PathX.Same(e.Folder, folder) && !(e.Folder == null && folder == null)) return false;
            if (!string.Equals(e.DataFolder ?? "", a.DataFolder ?? "", StringComparison.OrdinalIgnoreCase)) return false;
            DateTime t; if (!DateTime.TryParse(e.Measured, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || (now - t).TotalDays > MaxAgeDays || t > now.AddDays(1)) return false;
            return true;
        }
        // only apps Windows has no size for (and every Store app: Windows never gives theirs)
        public static bool Wanted(InstalledApp a) { return !a.IsSystemPackage && (a.IsStore || a.SizeBytes <= 0 || a.SizeMeasured); }
        // the folder to walk: its InstallLocation, else the folder its icon / uninstaller is in - never a shared root, a shared vendor
        // folder (Intel, Common Files ...) or anything under one unless it IS the InstallLocation, never inside Windows
        public static string FolderOf(InstalledApp a, Layers l)
        {
            var env = l.Env;
            foreach (var d in a.Folders(env))
            {
                if (d == null || !l.Fs.DirExists(d)) continue;
                var exact = PathX.Same(d, a.InstallLocation);
                if (Safety.IsSharedName(PathX.Leaf(d)) && !(a.IsStore && exact)) continue;
                if (!exact && Safety.UnderShared(d, env)) continue;
                return d;
            }
            return null;
        }
        // other installed apps' folders inside this one: not counted (Steam's games are theirs, not Steam's)
        public static List<string> SkipFor(InstalledApp a, string folder, IList<InstalledApp> all, EnvPaths env)
        {
            var l = new List<string>();
            if (folder == null) return l;
            foreach (var o in all) if (o.Id != a.Id) foreach (var d in o.Folders(env)) if (PathX.Inside(d, folder) && !l.Any(x => PathX.Same(x, d))) l.Add(d);
            return l;
        }
        // the cached sizes, put on the apps at once (so the list doesn't wait for a walk); returns the apps still to measure
        public static List<InstalledApp> Apply(Layers l, IList<InstalledApp> apps, SizeCache cache, DateTime now)
        {
            var todo = new List<InstalledApp>();
            foreach (var a in apps.Where(Wanted))
            {
                string folder; try { folder = FolderOf(a, l); } catch { folder = null; }
                if (folder == null && a.DataFolder == null) continue;   // nothing to walk: stays unknown ("-")
                var e = cache.Get(a.Id);
                if (Valid(e, a, folder, now)) Put(a, e);
                else todo.Add(a);
            }
            return todo;
        }
        static void Put(InstalledApp a, SizeEntry e)
        {
            a.DataBytes = e.DataBytes;
            var total = Math.Max(0, e.Bytes) + Math.Max(0, e.DataBytes);
            if (e.Bytes >= 0 || e.DataBytes >= 0) { a.SizeBytes = total; a.SizeMeasured = true; }
        }
        // walks the apps one after another (call it on a background thread). measured(app) after each one; stops (returns false) as
        // soon as stop() says so - what was measured so far is kept in the cache.
        public static bool Measure(Layers l, IList<InstalledApp> todo, IList<InstalledApp> all, SizeCache cache, Func<bool> stop, Action<InstalledApp> measured)
        {
            foreach (var a in todo)
            {
                if (stop != null && stop()) return false;
                string folder = null; long bytes = -1, data = -1;
                try
                {
                    folder = FolderOf(a, l);
                    if (folder != null) { bytes = l.Fs.Walk(folder, SkipFor(a, folder, all, l.Env), stop); if (bytes < 0 && stop != null && stop()) return false; }
                    if (a.DataFolder != null && l.Fs.DirExists(a.DataFolder)) { data = l.Fs.Walk(a.DataFolder, null, stop); if (data < 0 && stop != null && stop()) return false; }
                }
                catch { }
                var e = new SizeEntry { Id = a.Id, Folder = folder, DataFolder = a.DataFolder, Version = a.Version, Date = DateKey(a), Measured = Fmt.Now.ToString("s", CultureInfo.InvariantCulture), Bytes = bytes, DataBytes = data };
                if (bytes >= 0 || data >= 0) { cache.Put(e); Put(a, e); }
                if (measured != null) measured(a);
            }
            return true;
        }
    }
}
