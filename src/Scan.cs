// Hallow Uninstall - what's left behind.
//   Orphans: folders in Program Files / Program Files (x86) / %LOCALAPPDATA%\Programs / ProgramData that no installed app owns;
//            services and kernel drivers whose file is in such a folder (or missing); scheduled tasks and Run / RunOnce entries
//            that point at a missing file or into an orphan folder.
//   Leftovers of one app (after its uninstaller ran): its install folder, folders named after it (or its publisher\it) in the
//            usual places, Software keys, services / drivers / tasks / startup entries / shortcuts pointing into its folders.
// Matching is conservative: exact names are High (ticked), "starts with" is Medium (never ticked), and the Safety rules (Match.cs)
// plus "never another installed app's folder" are applied to every result. Anti-cheat drivers go to Advanced only (AntiCheat).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HallowUninstall
{
    public enum FindKind { Driver, Service, Task, Startup, Key, Folder, File, Shortcut, ShellExt, BrowserExt }   // v1.5: ShellExt (a dead right-click menu handler / its COM class), BrowserExt (shown only)
    public enum Conf { Low, Medium, High }
    public class Finding
    {
        public FindKind Kind; public string Target, ValueName, Title, Detail, Reason, Image, AntiCheat;
        public Conf Confidence; public bool Ticked, LoadsAtBoot; public long Size = -1;
        public string Signer; public bool InfoOnly;   // v1.3: a driver in System32\drivers - shown with who made it, never offered for removal
        public string Device;                         // v1.5: the device a driver was for ("Corvid K90 Macro Keypad (Keyboard, oem42.inf)")
        public string Browser, OpenExe, OpenArgs;     // v1.5: a browser extension: its browser, and how to open the browser's own extensions page
        public string Id { get { return Kind + "|" + Target + "|" + (ValueName ?? ""); } }
        public string KindLabel
        {
            get
            {
                switch (Kind)
                {
                    case FindKind.Driver: return "Kernel driver"; case FindKind.Service: return "Service"; case FindKind.Task: return "Scheduled task";
                    case FindKind.Startup: return "Startup entry"; case FindKind.Key: return "Registry key"; case FindKind.Folder: return "Folder";
                    case FindKind.Shortcut: return "Shortcut"; case FindKind.ShellExt: return "Shell extension"; case FindKind.BrowserExt: return "Browser extension"; default: return "File";
                }
            }
        }
    }
    public class ScanResult
    {
        public List<Finding> Items = new List<Finding>();       // offered
        public List<Finding> Advanced = new List<Finding>();    // anti-cheat whose game is gone: only under "Advanced", never ticked
        public int AntiCheatProtected;                          // anti-cheat whose game (or a launcher) is still here: not offered at all
        public IEnumerable<Finding> All { get { return Items.Concat(Advanced); } }
        // v1.3: drivers in Windows' own driver folder whose maker has no app here - SHOWN ONLY. Deliberately not in All: nothing here can
        // be ticked, planned or removed (and the removal step refuses Windows' files anyway).
        public List<Finding> SystemDrivers = new List<Finding>();
        // v1.5: browser extensions an app that's gone put there, or whose helper program is gone - SHOWN ONLY (also not in All): removed in
        // the browser itself, never by editing its profile
        public List<Finding> Browser = new List<Finding>();
    }

    public static partial class Scanner
    {
        static readonly StringComparison IC = StringComparison.OrdinalIgnoreCase;

        // ================================================================ orphans
        public static ScanResult Orphans(Layers l, IList<InstalledApp> apps)
        {
            var env = l.Env; var r = new ScanResult();
            var owned = apps.SelectMany(a => a.Folders(env)).ToList();
            var orphanDirs = new List<string>();
            var roots = new[] { env.ProgramFiles, env.ProgramFilesX86, env.LocalPrograms, env.ProgramData }.Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var root in roots)
            {
                bool pd = PathX.Same(root, env.ProgramData);
                foreach (var d in Dirs(l.Fs, root))
                {
                    var leaf = PathX.Leaf(d);
                    if (Safety.IsSharedName(leaf) || Safety.CheckPath(d, env) != null) continue;
                    var how = Owner(d, leaf, apps, owned);
                    if (how == "path" || how == "name") continue;
                    // a vendor folder holding something named like an installed app (ProgramData\Vendor\Game): look inside instead
                    if (how == null && Dirs(l.Fs, d).Any(sub => apps.Any(a => Names.Compare(PathX.Leaf(sub), a.Name) != Names.Fit.None))) how = "contains";
                    if (how == "publisher" || how == "contains")
                    {
                        // the vendor has an app installed (or one lives in here): only its sub-folders that no app owns (Vendor\OldProduct)
                        foreach (var sub in Dirs(l.Fs, d))
                        {
                            var sl = PathX.Leaf(sub);
                            if (Safety.IsSharedName(sl) || Owner(sub, sl, apps, owned) != null) continue;
                            if (!LooksLikeProduct(l.Fs, sub)) continue;
                            AddOrphanFolder(l, r, apps, sub, Conf.Medium, "its folder has no installed app (the publisher has other apps here)", orphanDirs);
                        }
                        continue;
                    }
                    AddOrphanFolder(l, r, apps, d, pd ? Conf.Medium : Conf.High, pd ? "its folder has no installed app (ProgramData - often settings or licences)" : "its folder has no installed app", orphanDirs);
                }
            }
            // services and drivers
            foreach (var s in l.Svc.All())
            {
                var img = PathX.ImageFile(string.IsNullOrEmpty(s.ServiceDll) ? s.ImagePath : s.ServiceDll, env);
                if (img == null || Safety.CheckService(s, env, l.Fs) != null) continue;
                var f = new Finding { Kind = s.IsDriver ? FindKind.Driver : FindKind.Service, Target = s.Name, Title = string.IsNullOrEmpty(s.DisplayName) ? s.Name : s.DisplayName, Detail = img, Image = s.ImagePath, LoadsAtBoot = s.LoadsAtBoot };
                var inOrphan = orphanDirs.FirstOrDefault(od => PathX.Inside(img, od));
                if (inOrphan != null)
                {
                    // as sure as its folder is (a ProgramData folder is only medium)
                    var of = r.All.FirstOrDefault(x => x.Kind == FindKind.Folder && PathX.Same(x.Target, inOrphan));
                    f.Confidence = of != null ? of.Confidence : Conf.Medium; f.Reason = "its folder has no installed app";
                }
                else if (!l.Fs.FileExists(img) && DriveThere(l, img))
                {
                    if (owned.Any(o => PathX.Inside(img, o))) { f.Confidence = Conf.Medium; f.Reason = "its file is missing (its app is still installed - repairing the app may be better)"; }
                    else if (PathX.Inside(img, env.Windows)) { f.Confidence = Conf.Low; f.Reason = "its file is missing (it points into Windows - often an optional Windows part)"; }
                    else { f.Confidence = Conf.Medium; f.Reason = "its file is missing"; }
                }
                else continue;
                if (s.LoadsAtBoot && s.Start != 4) f.Reason += s.IsDriver ? " - and it still loads at every start" : " - and it starts with Windows";
                Place(r, f, AntiCheat.ForService(s.Name, s.DisplayName, img), apps, l.Fs);
            }
            // scheduled tasks and startup entries
            foreach (var t in l.Tasks.All())
            {
                if (Safety.CheckTask(t.Path) != null) continue;
                var cmd = (t.Command ?? "").Contains(" ") && !(t.Command ?? "").StartsWith("\"") ? "\"" + t.Command + "\" " + t.Arguments : t.Command + " " + t.Arguments;
                var f = Pointer(l, apps, owned, orphanDirs, cmd); if (f == null) continue;
                f.Kind = FindKind.Task; f.Target = t.Path; f.Title = PathX.Leaf(t.Path.Replace('\\', '/').Replace('/', '\\'));
                Place(r, f, null, apps, l.Fs);
            }
            foreach (var key in Safety.RunKeys)
                foreach (var n in l.Reg.ValueNames(key))
                {
                    if (n.Length == 0) continue;
                    var v = l.Reg.Get(key, n); if (v == null || v.Text == null) continue;
                    var f = Pointer(l, apps, owned, orphanDirs, v.Text); if (f == null) continue;
                    f.Kind = FindKind.Startup; f.Target = key; f.ValueName = n; f.Title = n;
                    Place(r, f, null, apps, l.Fs);
                }
            // v1.5: right-click menu (shell extension) handlers whose DLL is gone
            try { foreach (var f in ShellExts.Orphans(l, owned)) Place(r, f, null, apps, l.Fs); } catch { }
            Sort(r);
            try { r.SystemDrivers = SystemDrivers(l, apps); } catch { }
            try { r.Browser = BrowserExts.Scan(l, orphanDirs, null); } catch { }   // v1.5: shown only
            return r;
        }

        // ================================================================ v1.3: drivers in System32\drivers whose maker has no app (shown only)
        // A kernel driver whose .sys is in Windows' own driver folder, signed by someone other than Microsoft - or signed by Microsoft FOR a
        // maker (Hardware Compatibility), then the maker its file names (v1.5: or the provider its driver package names) - with no installed
        // app from that maker, and no device using it right now. v1.5: a file with no signature of its own is judged by the Windows catalog
        // that vouches for it (the catalog's verified signer), and each one says which device it was for (Plug and Play data, else its INF).
        // Unsigned and can't-tell files are left out: Hallow only says what it can show. Anti-cheat drivers are labelled as such. Nothing
        // here is ever offered for removal.
        public static List<Finding> SystemDrivers(Layers l, IList<InstalledApp> apps)
        {
            var r = new List<Finding>(); var env = l.Env;
            if (env.Windows == null) return r;
            var folder = Path.Combine(env.Windows, "System32", "drivers");
            Dictionary<string, DeviceInfo> devices = null; Dictionary<string, string> infs = null;   // read once, only if a driver needs them
            Func<ServiceInfo, string, DeviceInfo> device = (s, img) =>
            {
                if (devices == null) { try { devices = DriverInfo.Devices(l.Reg); } catch { devices = new Dictionary<string, DeviceInfo>(); } }
                DeviceInfo d; if (devices.TryGetValue(s.Name, out d) && d.Name != null) return d;
                if (infs == null) { try { infs = DriverInfo.ReadInfs(l); } catch { infs = new Dictionary<string, string>(); } }
                DeviceInfo fi = null; try { fi = DriverInfo.FromInf(l, img, infs); } catch { }
                if (d != null && fi != null) { fi.Provider = d.Provider ?? fi.Provider; fi.Inf = d.Inf ?? fi.Inf; fi.Class = d.Class ?? fi.Class; }
                return fi ?? d;
            };
            foreach (var s in l.Svc.All())
            {
                if (!s.IsDriver) continue;
                // no ImagePath: Windows loads System32\drivers\<name>.sys
                var img = string.IsNullOrWhiteSpace(s.ImagePath) ? Path.Combine(folder, s.Name + ".sys") : PathX.ImageFile(s.ImagePath, env);
                if (img == null || !PathX.Same(PathX.Parent(img), folder) || !img.EndsWith(".sys", IC) || !l.Fs.FileExists(img)) continue;
                // a device uses it now (Plug and Play): that's Windows' and the device's business
                var cnt = l.Reg.Get(@"HKLM\SYSTEM\CurrentControlSet\Services\" + s.Name + @"\Enum", "Count");
                if (cnt != null && cnt.Num > 0) continue;
                string signer; try { signer = l.Fs.Signer(img); } catch { signer = null; }
                bool viaCat = false;
                if (string.IsNullOrWhiteSpace(signer)) { try { signer = l.Fs.CatalogSigner(img); } catch { signer = null; } viaCat = !string.IsNullOrWhiteSpace(signer); }
                if (string.IsNullOrWhiteSpace(signer)) continue;
                string maker = signer; bool viaMs = false; DeviceInfo dev = null; bool devRead = false;
                if (IsMicrosoft(signer))
                {
                    if (signer.IndexOf("Hardware Compatibility", IC) < 0) continue;   // Windows' own driver
                    string co; try { co = l.Fs.Company(img); } catch { co = null; }
                    if (string.IsNullOrWhiteSpace(co) || IsMicrosoft(co)) { dev = device(s, img); devRead = true; co = dev == null ? null : dev.Provider; }   // v1.5: the driver package's provider
                    if (string.IsNullOrWhiteSpace(co) || IsMicrosoft(co)) continue;
                    maker = co.Trim(); viaMs = true;
                }
                if (MakerHasApp(maker, apps)) continue;
                if (!devRead) dev = device(s, img);
                var f = new Finding { Kind = FindKind.Driver, Target = s.Name, Title = string.IsNullOrEmpty(s.DisplayName) ? s.Name : s.DisplayName, Detail = img, Image = s.ImagePath,
                    LoadsAtBoot = s.LoadsAtBoot, Confidence = Conf.Low, InfoOnly = true, Signer = maker, Device = DriverInfo.Describe(dev) };
                f.Reason = (viaMs ? "made by " + maker + " (Microsoft signed it for them" + (viaCat ? ", in its catalog)" : ")") : "signed by " + maker + (viaCat ? " (in its Windows catalog)" : "")) + ", and no app from " + maker + " is installed";
                f.Reason += s.Start == 4 ? " - it's switched off (Disabled)" : s.LoadsAtBoot ? " - it loads at every start" : " - it loads only when something asks for it";
                var ac = AntiCheat.ForService(s.Name, s.DisplayName, img);
                if (ac != null) { f.AntiCheat = ac.Name; f.Reason = "anti-cheat (" + ac.Name + ") - games need it to start, leave it alone; " + f.Reason; }
                r.Add(f);
            }
            return r.OrderBy(f => f.AntiCheat == null ? 1 : 0).ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }
        static bool IsMicrosoft(string name) { return Names.PublisherCore(name).StartsWith("microsoft"); }
        // an installed app from this maker: its publisher (or its name) is the maker's ("Glimmer Labs" for "Glimmer Labs Ltd",
        // "BlueStacks" for "BlueStacks Systems, Inc."). Can't tell the maker: counted as having one (not shown).
        public static bool MakerHasApp(string maker, IList<InstalledApp> apps)
        {
            var m = Names.PublisherCore(maker); if (m.Length < 2) return true;
            foreach (var a in apps)
            {
                var p = Names.PublisherCore(a.Publisher);
                if (p.Length >= 2 && (p == m || (Math.Min(p.Length, m.Length) >= 5 && (p.StartsWith(m) || m.StartsWith(p))))) return true;
                var n = Names.Core(a.Name);
                if (n.Length >= 5 && m.Length >= 5 && (m.StartsWith(n) || n.StartsWith(m))) return true;
            }
            return false;
        }
        static List<string> Dirs(IFileSystem fs, string root) { try { return fs.DirExists(root) ? fs.Dirs(root) : new List<string>(); } catch { return new List<string>(); } }
        // something that looks like an installed product (an exe / dll somewhere near the top), not a data folder
        static bool LooksLikeProduct(IFileSystem fs, string dir)
        {
            try
            {
                if (fs.Files(dir).Any(f => f.EndsWith(".exe", IC) || f.EndsWith(".dll", IC) || f.EndsWith(".sys", IC))) return true;
                return fs.Dirs(dir).Take(10).Any(s => fs.Files(s).Any(f => f.EndsWith(".exe", IC) || f.EndsWith(".dll", IC) || f.EndsWith(".sys", IC)));
            }
            catch { return false; }
        }
        // who owns this folder: "path" (an app's folder is it / inside it / around it), "name", "publisher", or null (nobody)
        public static string Owner(string dir, string leaf, IList<InstalledApp> apps, IList<string> owned)
        {
            if (owned.Any(o => PathX.SameOrInside(dir, o))) return "path";
            if (owned.Any(o => PathX.Inside(o, dir))) return "contains";   // an app lives inside (Vendor\App): only its other sub-folders can be orphans
            if (apps.Any(a => Names.Compare(leaf, a.Name) != Names.Fit.None)) return "name";
            var flat = Names.Flat(leaf); var core = Names.PublisherCore(leaf);
            if (flat.Length >= 2 && apps.Any(a => { var p = Names.PublisherCore(a.Publisher); return p.Length >= 2 && (p == flat || p == core || (Math.Min(p.Length, core.Length) >= 5 && (p.StartsWith(core) || core.StartsWith(p))) || (flat.Length >= 4 && p.StartsWith(flat))); })) return "publisher";   // "ASUS" for "ASUSTeK Computer", "Logi" for "Logitech"
            // a product folder named after an installed app's publisher ("HPPrintScanDoctor" while HP has apps here): owned, to be safe.
            // Short publisher names (HP, EA, AMD) count only as a capitalised prefix of the folder's name.
            if (apps.Any(a =>
            {
                var p = Names.PublisherCore(a.Publisher); if (p.Length < 2) return false;
                if (p.Length >= 5) return flat.StartsWith(p);
                return leaf.StartsWith(p.ToUpperInvariant(), StringComparison.Ordinal) && leaf.Length > p.Length && (char.IsUpper(leaf[p.Length]) || !char.IsLetter(leaf[p.Length]));
            })) return "name";
            return null;
        }
        static void AddOrphanFolder(Layers l, ScanResult r, IList<InstalledApp> apps, string d, Conf c, string reason, List<string> orphanDirs)
        {
            orphanDirs.Add(d);
            var size = l.Fs.Size(d, 20000);
            var empty = l.Fs.Files(d).Count == 0 && l.Fs.Dirs(d).Count == 0;
            var f = new Finding { Kind = FindKind.Folder, Target = d, Title = PathX.Leaf(d), Detail = d, Confidence = c, Reason = empty ? "an empty folder with no installed app" : reason, Size = size };
            Place(r, f, AntiCheat.ForFolder(d), apps, l.Fs);
        }
        static bool DriveThere(Layers l, string p)
        {
            if (p == null || p.Length < 3) return false;
            if (l.Env.Windows != null && char.ToUpperInvariant(p[0]) == char.ToUpperInvariant(l.Env.Windows[0])) return true;
            return l.Fs.DirExists(p.Substring(0, 3));
        }
        // a task / Run command: into an orphan folder (High) or at a missing file (Medium); null = nothing wrong (or can't tell)
        static Finding Pointer(Layers l, IList<InstalledApp> apps, IList<string> owned, List<string> orphanDirs, string cmd)
        {
            var file = PathX.TargetFile(cmd, l.Env); if (file == null) return null;
            var f = new Finding { Detail = file };
            if (orphanDirs.Any(od => PathX.Inside(file, od))) { f.Confidence = Conf.High; f.Reason = "it points into a folder with no installed app"; return f; }
            if (l.Fs.FileExists(file) || !DriveThere(l, file)) return null;
            if (PathX.Inside(file, l.Env.Windows)) return null;   // Windows' own (optional parts come and go)
            f.Confidence = Conf.Medium; f.Reason = owned.Any(o => PathX.Inside(file, o)) ? "its file is missing (its app is still installed)" : "its file is missing";
            return f;
        }
        static void Place(ScanResult r, Finding f, AntiCheatRule ac, IList<InstalledApp> apps, IFileSystem fs)
        {
            if (r.All.Any(x => x.Id == f.Id)) return;
            if (ac != null)
            {
                if (AntiCheat.GamePresent(ac, apps, fs)) { r.AntiCheatProtected++; return; }
                f.AntiCheat = ac.Name; f.Ticked = false;
                f.Reason = "anti-cheat (" + ac.Name + ") - its game seems to be gone; " + f.Reason;
                r.Advanced.Add(f); return;
            }
            r.Items.Add(f);
        }
        static void Sort(ScanResult r)
        {
            r.Items = r.Items.OrderBy(f => f.Kind).ThenByDescending(f => f.Confidence).ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase).ToList();
            r.Advanced = r.Advanced.OrderBy(f => f.Kind).ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ================================================================ leftovers of one app
        // app: what it was before its uninstaller ran (its folders, names); others: everything still installed
        public static ScanResult Leftovers(Layers l, InstalledApp app, IList<InstalledApp> others)
        {
            var env = l.Env; var r = new ScanResult();
            others = others.Where(o => o.Id != app.Id).ToList();
            var pub0 = Names.PublisherCore(app.Publisher);
            var otherFolders = others.SelectMany(o => o.Folders(env)).ToList();
            var otherSamePublisher = others.Any(o => Names.PublisherCore(o.Publisher).Length >= 3 && Names.PublisherCore(o.Publisher) == Names.PublisherCore(app.Publisher));
            Func<string, bool> othersOwn = p => otherFolders.Any(o => PathX.SameOrInside(p, o) || PathX.Inside(o, p));
            // a name that also fits another installed app (exactly or "starts like") is never this app's, unless it's exactly this app's
            Func<string, bool> nameOfOther = n => others.Any(o => Names.Compare(n, o.Name) != Names.Fit.None) && Names.Compare(n, app.Name) != Names.Fit.Exact;
            Func<string, bool> isPublisher = n => pub0.Length >= 3 && Names.PublisherCore(n) == pub0;
            var own = app.Folders(env);
            var folders = new List<Finding>();
            Action<string, Conf, string> addFolder = (d, c, why) =>
            {
                d = PathX.Norm(d);
                if (d == null || !l.Fs.DirExists(d) || Safety.CheckPath(d, env) != null || othersOwn(d)) return;
                var exact = PathX.Same(d, app.InstallLocation);
                if (Safety.IsSharedName(PathX.Leaf(d))) return;                  // a shared vendor / Windows folder itself: never, even when exact
                if (!exact && Safety.UnderShared(d, env)) return;                // inside one (Intel\X, Common Files\X): only the exact install folder
                if (folders.Any(x => PathX.Same(d, x.Target))) return;   // nested ones stay separate (a Medium parent never hides a High child)
                folders.Add(new Finding { Kind = FindKind.Folder, Target = d, Title = PathX.Leaf(d), Detail = d, Confidence = c, Reason = why, Size = l.Fs.Size(d, 20000) });
            };
            foreach (var d in own) addFolder(d, Conf.High, PathX.Same(d, app.InstallLocation) ? "the app's install folder" : "the folder its uninstaller / icon was in");
            var pub = Names.PublisherCore(app.Publisher);
            var places = new[] { env.ProgramFiles, env.ProgramFilesX86, env.LocalPrograms, env.ProgramData, env.AppData, env.LocalAppData, env.LocalLow, env.Documents };
            foreach (var root in places.Where(x => x != null).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                bool docs = PathX.Same(root, env.Documents);
                foreach (var d in Dirs(l.Fs, root))
                {
                    var leaf = PathX.Leaf(d);
                    if (Safety.IsSharedName(leaf) || (nameOfOther(leaf) && !isPublisher(leaf))) continue;
                    var fit = Names.Compare(leaf, app.Name);
                    if (fit == Names.Fit.Exact) addFolder(d, docs ? Conf.Medium : Conf.High, docs ? "named after the app - in Documents, so it may hold your own files (saves, projects)" : "named after the app");
                    else if (isPublisher(leaf))
                    {
                        // Publisher\App
                        var subs = Dirs(l.Fs, d); int matched = 0;
                        foreach (var s in subs)
                        {
                            var sf = Names.Compare(PathX.Leaf(s), app.Name);
                            if (sf == Names.Fit.Exact) { addFolder(s, docs ? Conf.Medium : Conf.High, "the publisher's folder for this app"); matched++; }
                            else if (sf == Names.Fit.Close) { addFolder(s, Conf.Medium, "in the publisher's folder, its name starts like the app's"); matched++; }
                        }
                        // the publisher folder itself: only when nothing else of this publisher is installed and it holds nothing else
                        if (!otherSamePublisher && !docs && subs.Count == matched && l.Fs.Files(d).Count == 0)
                            addFolder(d, Conf.Medium, "the publisher's folder - nothing else of theirs is installed");
                    }
                    else if (fit == Names.Fit.Close) addFolder(d, Conf.Medium, "its name starts like the app's");
                }
            }
            var allFolders = own.Concat(folders.Where(f => f.Confidence == Conf.High).Select(f => f.Target)).ToList();
            foreach (var f in folders) Place(r, f, AntiCheat.ForFolder(f.Target), others, l.Fs);

            // registry
            if (l.Reg.KeyExists(app.Id) && Safety.CheckKey(app.Id) == null)
                Place(r, new Finding { Kind = FindKind.Key, Target = app.Id, Title = app.Name + " (Windows' app entry)", Detail = app.Id, Confidence = Conf.High, Reason = "Windows' entry for the app - its uninstaller left it" }, null, others, l.Fs);
            foreach (var root in new[] { @"HKCU\Software", @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\WOW6432Node" })
            {
                foreach (var s in l.Reg.SubKeys(root))
                {
                    var k = root + "\\" + s;
                    if (Safety.CheckKey(k) != null || (nameOfOther(s) && !isPublisher(s))) continue;
                    var fit = Names.Compare(s, app.Name);
                    if (fit == Names.Fit.Exact || (fit == Names.Fit.Close && !isPublisher(s))) { Place(r, KeyFinding(k, fit == Names.Fit.Exact ? Conf.High : Conf.Medium, fit == Names.Fit.Exact ? "settings key named after the app" : "its name starts like the app's"), null, others, l.Fs); continue; }
                    if (!isPublisher(s)) continue;
                    var subs = l.Reg.SubKeys(k); int matched = 0;
                    foreach (var c in subs)
                    {
                        var cf = Names.Compare(c, app.Name); if (cf == Names.Fit.None || nameOfOther(c)) continue;
                        Place(r, KeyFinding(k + "\\" + c, cf == Names.Fit.Exact ? Conf.High : Conf.Medium, "the publisher's key for this app"), null, others, l.Fs); matched++;
                    }
                    if (!otherSamePublisher && subs.Count == matched && matched > 0)
                    {
                        Place(r, KeyFinding(k, Conf.Medium, "the publisher's key - nothing else of theirs is installed"), null, others, l.Fs);
                    }
                }
            }
            // services / drivers, tasks, startup entries, shortcuts pointing into its folders
            Func<string, bool> intoApp = p => p != null && allFolders.Any(d => PathX.SameOrInside(p, d)) && !othersOwn(p);
            foreach (var s in l.Svc.All())
            {
                var img = PathX.ImageFile(string.IsNullOrEmpty(s.ServiceDll) ? s.ImagePath : s.ServiceDll, env);
                if (img == null || Safety.CheckService(s, env, l.Fs) != null) continue;
                Conf c; string why;
                if (intoApp(img)) { c = Conf.High; why = "its file is in the app's folder"; }
                else if (Names.Compare(s.Name, app.Name) == Names.Fit.Exact && !l.Fs.FileExists(img)) { c = Conf.Medium; why = "named after the app, and its file is missing"; }
                else continue;
                if (s.LoadsAtBoot && s.Start != 4) why += s.IsDriver ? " - it loads at every start" : " - it starts with Windows";
                Place(r, new Finding { Kind = s.IsDriver ? FindKind.Driver : FindKind.Service, Target = s.Name, Title = string.IsNullOrEmpty(s.DisplayName) ? s.Name : s.DisplayName, Detail = img, Image = s.ImagePath, Confidence = c, Reason = why, LoadsAtBoot = s.LoadsAtBoot },
                    AntiCheat.ForService(s.Name, s.DisplayName, img), others, l.Fs);
            }
            foreach (var t in l.Tasks.All())
            {
                if (Safety.CheckTask(t.Path) != null) continue;
                var cmd = (t.Command ?? "").Contains(" ") && !(t.Command ?? "").StartsWith("\"") ? "\"" + t.Command + "\" " + t.Arguments : t.Command + " " + t.Arguments;
                var file = PathX.TargetFile(cmd, env); var nm = PathX.Leaf(t.Path);
                Conf c; string why;
                if (intoApp(file)) { c = Conf.High; why = "it runs a file from the app's folder"; }
                else if (Names.Compare(nm, app.Name) == Names.Fit.Exact && file != null && !l.Fs.FileExists(file)) { c = Conf.Medium; why = "named after the app, and its file is missing"; }
                else continue;
                Place(r, new Finding { Kind = FindKind.Task, Target = t.Path, Title = nm, Detail = file, Confidence = c, Reason = why }, null, others, l.Fs);
            }
            foreach (var key in Safety.RunKeys)
                foreach (var n in l.Reg.ValueNames(key))
                {
                    if (n.Length == 0) continue;
                    var v = l.Reg.Get(key, n); if (v == null || v.Text == null) continue;
                    var file = PathX.TargetFile(v.Text, env);
                    Conf c; string why;
                    if (intoApp(file)) { c = Conf.High; why = "it starts a file from the app's folder"; }
                    else if (Names.Compare(n, app.Name) == Names.Fit.Exact && file != null && !l.Fs.FileExists(file)) { c = Conf.Medium; why = "named after the app, and its file is missing"; }
                    else continue;
                    Place(r, new Finding { Kind = FindKind.Startup, Target = key, ValueName = n, Title = n, Detail = file, Confidence = c, Reason = why }, null, others, l.Fs);
                }
            var lnks = new List<string>();
            foreach (var sm in new[] { env.UserStartMenu, env.CommonStartMenu }) if (sm != null) { try { lnks.AddRange(l.Fs.FilesDeep(Path.Combine(sm, "Programs"), ".lnk", 5000)); } catch { } }
            foreach (var dt in new[] { env.Desktop, env.PublicDesktop }) if (dt != null) { try { lnks.AddRange(l.Fs.Files(dt).Where(f => f.EndsWith(".lnk", IC))); } catch { } }
            var lnkFindings = new List<Finding>();
            foreach (var lnk in lnks)
            {
                if (Safety.CheckPath(lnk, env) != null) continue;
                var target = PathX.Norm(l.Fs.ShortcutTarget(lnk));
                var nm = Path.GetFileNameWithoutExtension(lnk);
                Conf c; string why;
                if (intoApp(target)) { c = Conf.High; why = "it opens a file from the app's folder"; }
                else if (Names.Compare(nm, app.Name) == Names.Fit.Exact && (target == null || (!l.Fs.FileExists(target) && !l.Fs.DirExists(target))) && !nameOfOther(nm)) { c = Conf.Medium; why = "named after the app, and what it opens is gone"; }
                else continue;
                lnkFindings.Add(new Finding { Kind = FindKind.Shortcut, Target = lnk, Title = nm, Detail = target ?? "(unreadable)", Confidence = c, Reason = why });
            }
            // a Start menu folder named after the app, whose shortcuts are all leftovers: the folder instead of each shortcut
            foreach (var g in lnkFindings.GroupBy(f => PathX.Parent(f.Target), StringComparer.OrdinalIgnoreCase).ToList())
            {
                var dir = g.Key;
                if (dir == null || Safety.CheckPath(dir, env) != null || Names.Compare(PathX.Leaf(dir), app.Name) != Names.Fit.Exact) continue;
                var inDir = l.Fs.Files(dir).Count; var subDirs = l.Fs.Dirs(dir).Count;
                if (g.Count() < inDir || subDirs > 0) continue;
                lnkFindings.RemoveAll(f => PathX.Same(PathX.Parent(f.Target), dir));
                lnkFindings.Add(new Finding { Kind = FindKind.Folder, Target = dir, Title = PathX.Leaf(dir) + " (Start menu)", Detail = dir, Confidence = g.Any(x => x.Confidence == Conf.High) ? Conf.High : Conf.Medium, Reason = "the app's Start menu folder" });
            }
            foreach (var f in lnkFindings) Place(r, f, null, others, l.Fs);
            // v1.5: right-click menu handlers whose DLL is in its folders; browser extensions it put there or whose helper was in its folder
            try { foreach (var f in ShellExts.Leftovers(l, intoApp)) Place(r, f, null, others, l.Fs); } catch { }
            try { r.Browser = BrowserExts.Scan(l, allFolders.Where(d => !othersOwn(d)).ToList(), app.Name); } catch { }
            try { AddWatched(l, app, others, r, othersOwn, nameOfOther); } catch { }   // v1.6: what a watched install noted
            foreach (var f in r.Items) f.Ticked = f.Confidence == Conf.High && f.AntiCheat == null;
            Sort(r);
            return r;
        }
        static Finding KeyFinding(string k, Conf c, string why) { return new Finding { Kind = FindKind.Key, Target = k, Title = PathX.Leaf(k), Detail = k, Confidence = c, Reason = why }; }
    }
}
