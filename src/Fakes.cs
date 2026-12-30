// Hallow Uninstall - the FAKE world used by the tests, --snap and test mode: a made-up registry, disk, services, tasks and
// packages kept in memory (and in <test dir>\fake-world.json so a test-mode helper process sees the same world). Nothing here
// touches this PC: paths like "C:\Program Files\..." are only strings in a list.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    public class FakeVal { public string Kind, Str; public long Num; public string[] Multi; public string Bin; }
    // v1.4: one thing in the fake Recycle Bin, with what it held (so putting it back puts back exactly that)
    public class FakeBinItem
    {
        public string Original, Deleted, Tag; public bool IsDir;   // Deleted: UTC, round-trip format
        public List<string> Dirs = new List<string>(); public Dictionary<string, long> Files = new Dictionary<string, long>(); public Dictionary<string, string> Shortcuts = new Dictionary<string, string>();
    }
    // what a fake uninstaller does when it runs: the keys / folders / files it takes with it (the rest are leftovers)
    public class FakeEffect { public List<string> Keys = new List<string>(), Dirs = new List<string>(), Files = new List<string>(), Packages = new List<string>(); public int ExitCode; public string StartError; }   // StartError: it "didn't start" (e.g. the admin prompt was cancelled)

    public class FakeWorld
    {
        public Dictionary<string, Dictionary<string, FakeVal>> Keys = new Dictionary<string, Dictionary<string, FakeVal>>();
        public List<string> Dirs = new List<string>();
        public Dictionary<string, long> Files = new Dictionary<string, long>();
        public Dictionary<string, string> Shortcuts = new Dictionary<string, string>();
        public Dictionary<string, string> Created = new Dictionary<string, string>();
        public List<ServiceInfo> Services = new List<ServiceInfo>();
        public List<TaskInfo> Tasks = new List<TaskInfo>();
        public List<PackageInfo> Packages = new List<PackageInfo>();
        public Dictionary<string, FakeEffect> Effects = new Dictionary<string, FakeEffect>();
        public List<string> Recycled = new List<string>();     // what went to the (fake) Recycle Bin
        public List<string> Log = new List<string>();          // every change, in order ("disable-service X", "delete-key Y" ...)
        public List<string> Ran = new List<string>();          // processes "started"
        public bool Admin = true;
        public string FailRecycle;                             // tests: make the bin refuse
        public bool FullScreen;                                // v1.2: "a full-screen game is running"
        public List<string> Running = new List<string>();      // v1.2: programs "running" (full paths)
        public List<string> Junctions = new List<string>();    // v1.3: folders that are junctions / reparse points (never followed)
        public Dictionary<string, string> Texts = new Dictionary<string, string>();       // v1.3: small text files (package manifests)
        public Dictionary<string, string> Signers = new Dictionary<string, string>();     // v1.3: file -> who signed it (verified)
        public Dictionary<string, string> Companies = new Dictionary<string, string>();   // v1.3: file -> CompanyName of its version info
        public Dictionary<string, string> Resources = new Dictionary<string, string>();   // v1.3: "@{pkg? ms-resource://...}" -> text
        public int Walked;                                     // v1.3: folders walked for sizes (tests: the cache spares walks)
        public List<FakeBinItem> Bin = new List<FakeBinItem>(); // v1.4: the (fake) Recycle Bin's items - what Recycle took, to put back
        public string FailBinRestore;                          // tests: make putting back from the bin fail
        public Dictionary<string, string> CatalogSigners = new Dictionary<string, string>();   // v1.5: file -> who signed the catalog that vouches for it
        public List<string> Opened = new List<string>();       // v1.5: programs "started" without waiting (a browser's extensions page)
        public string FailCreateService;                       // v1.7 tests: Windows refuses to make a service
        public FakePhone Phone;                                // v1.6: the made-up phone (null: no adb.exe on this PC)

        static readonly StringComparer IC = StringComparer.OrdinalIgnoreCase;
        public void Normalize()
        {
            var k = new Dictionary<string, Dictionary<string, FakeVal>>(IC);
            foreach (var p in Keys) k[p.Key.TrimEnd('\\')] = new Dictionary<string, FakeVal>(p.Value ?? new Dictionary<string, FakeVal>(), IC);
            Keys = k;
            Files = new Dictionary<string, long>(Files, IC); Shortcuts = new Dictionary<string, string>(Shortcuts, IC); Created = new Dictionary<string, string>(Created, IC);
            Effects = new Dictionary<string, FakeEffect>(Effects, IC);
            Texts = new Dictionary<string, string>(Texts ?? new Dictionary<string, string>(), IC); Signers = new Dictionary<string, string>(Signers ?? new Dictionary<string, string>(), IC);
            Companies = new Dictionary<string, string>(Companies ?? new Dictionary<string, string>(), IC); Resources = new Dictionary<string, string>(Resources ?? new Dictionary<string, string>(), IC);
            if (Junctions == null) Junctions = new List<string>();
            if (Bin == null) Bin = new List<FakeBinItem>();
            CatalogSigners = new Dictionary<string, string>(CatalogSigners ?? new Dictionary<string, string>(), IC); if (Opened == null) Opened = new List<string>();
        }
        // v1.4: a made-up item in the Recycle Bin (tests and --snap): deleted at that time (UTC), from that path
        public FakeBinItem AddToBin(string original, DateTime deletedUtc, bool dir)
        {
            var b = new FakeBinItem { Original = PathX.Norm(original), Deleted = deletedUtc.ToString("o"), Tag = "$R" + (Bin.Count + 1).ToString("D4"), IsDir = dir };
            if (dir) b.Dirs.Add(PathX.Norm(original)); else b.Files[PathX.Norm(original)] = 1000;
            Bin.Add(b); return b;
        }
        public static FakeWorld Load(string path)
        {
            var w = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.Deserialize<FakeWorld>(File.ReadAllText(path)); w.Normalize(); return w;
        }
        public void Save(string path)
        {
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.Serialize(this), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        // ---- building a world (tests and snaps)
        public void SetValue(string key, string name, RegValue v)
        {
            key = key.TrimEnd('\\'); AddKey(key);
            Keys[key][name ?? ""] = new FakeVal { Kind = v.Kind.ToString(), Str = v.Str, Num = v.Num, Multi = v.Multi, Bin = v.Bin == null ? null : Convert.ToBase64String(v.Bin) };
        }
        public void AddKey(string key)
        {
            key = key.TrimEnd('\\');
            for (var k = key; k.IndexOf('\\') > 0; k = k.Substring(0, k.LastIndexOf('\\')))
                if (!Keys.ContainsKey(k)) Keys[k] = new Dictionary<string, FakeVal>(IC);
        }
        public void AddDir(string d)
        {
            d = d.TrimEnd('\\');
            for (var x = d; x.Length > 3 && x.IndexOf('\\') > 0; x = Path.GetDirectoryName(x))
                if (!Dirs.Contains(x, IC)) Dirs.Add(x);
        }
        public void AddFile(string f, long size) { AddDir(Path.GetDirectoryName(f)); Files[f] = size; }
        public void AddShortcut(string lnk, string target) { AddFile(lnk, 1024); Shortcuts[lnk] = target; }
        // an Uninstall entry (hive "HKLM" 64-bit, "HKLM32" = WOW6432Node, "HKCU")
        public string AddApp(string hive, string id, string name, string publisher, string version, string location, string uninstall, long sizeKb, string date)
        {
            var root = hive == "HKCU" ? @"HKCU\Software" : hive == "HKLM32" ? @"HKLM\SOFTWARE\WOW6432Node" : @"HKLM\SOFTWARE";
            var key = root + @"\Microsoft\Windows\CurrentVersion\Uninstall\" + id;
            if (name != null) SetValue(key, "DisplayName", RegValue.S(name));
            if (publisher != null) SetValue(key, "Publisher", RegValue.S(publisher));
            if (version != null) SetValue(key, "DisplayVersion", RegValue.S(version));
            if (location != null) SetValue(key, "InstallLocation", RegValue.S(location));
            if (uninstall != null) SetValue(key, "UninstallString", RegValue.S(uninstall));
            if (sizeKb > 0) SetValue(key, "EstimatedSize", RegValue.D(sizeKb));
            if (date != null) SetValue(key, "InstallDate", RegValue.S(date));
            AddKey(key);
            return key;
        }
    }

    public class FakeLayers
    {
        public static Layers Make(FakeWorld w)
        {
            return new Layers { Reg = new FakeRegistry(w), Fs = new FakeFs(w), Svc = new FakeServices(w), Tasks = new FakeTasks(w), Pkgs = new FakePackages(w), Proc = new FakeProcesses(w), Env = EnvPaths.Fake(), Bin = new FakeBin(w), Adb = new FakeAdb(w.Phone), IsFake = true };
        }
        public static FakeWorld WorldOf(Layers l) { var r = l.Reg as FakeRegistry; return r == null ? null : r.W; }
    }

    public class FakeRegistry : IRegistry
    {
        public readonly FakeWorld W; public FakeRegistry(FakeWorld w) { W = w; }
        static string N(string k) { return (k ?? "").TrimEnd('\\'); }
        public bool KeyExists(string key) { return W.Keys.ContainsKey(N(key)); }
        public List<string> SubKeys(string key)
        {
            var p = N(key) + "\\";
            return W.Keys.Keys.Where(k => k.StartsWith(p, StringComparison.OrdinalIgnoreCase) && k.IndexOf('\\', p.Length) < 0).Select(k => k.Substring(p.Length)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        }
        public List<string> ValueNames(string key) { Dictionary<string, FakeVal> v; return W.Keys.TryGetValue(N(key), out v) ? v.Keys.ToList() : new List<string>(); }
        public RegValue Get(string key, string name)
        {
            Dictionary<string, FakeVal> v; FakeVal f;
            if (!W.Keys.TryGetValue(N(key), out v) || !v.TryGetValue(name ?? "", out f)) return null;
            RegKind k; if (!Enum.TryParse(f.Kind, out k)) k = RegKind.String;
            return new RegValue { Kind = k, Str = f.Str, Num = f.Num, Multi = f.Multi, Bin = f.Bin == null ? null : Convert.FromBase64String(f.Bin) };
        }
        public void DeleteKey(string key)
        {
            var k = N(key); if (!KeyExists(k)) throw new InvalidOperationException("no such key");
            foreach (var x in W.Keys.Keys.Where(x => x.Equals(k, StringComparison.OrdinalIgnoreCase) || x.StartsWith(k + "\\", StringComparison.OrdinalIgnoreCase)).ToList()) W.Keys.Remove(x);
            W.Log.Add("delete-key " + k);
        }
        public void DeleteValue(string key, string name)
        {
            Dictionary<string, FakeVal> v; if (!W.Keys.TryGetValue(N(key), out v) || !v.Remove(name ?? "")) throw new InvalidOperationException("no such value");
            W.Log.Add("delete-value " + N(key) + " | " + name);
        }
        public void Import(string regFile)
        {
            foreach (var k in RegFile.Parse(File.ReadAllText(regFile)))
            {
                W.AddKey(k.Key);
                foreach (var v in k.Values) W.SetValue(k.Key, v.Key, v.Value);
            }
            W.Log.Add("import " + Path.GetFileName(regFile));
        }
        public void Set(string key, string name, RegValue v)
        {
            W.SetValue(N(key), name, v);
            W.Log.Add("set-value " + N(key) + " | " + name + " = " + (v.Bin != null ? BitConverter.ToString(v.Bin, 0, Math.Min(4, v.Bin.Length)) : v.Text));
        }
    }

    public class FakeFs : IFileSystem
    {
        readonly FakeWorld W; public FakeFs(FakeWorld w) { W = w; }
        static string N(string p) { return (p ?? "").TrimEnd('\\'); }
        public bool DirExists(string path) { return W.Dirs.Contains(N(path), StringComparer.OrdinalIgnoreCase); }
        public bool FileExists(string path) { return W.Files.ContainsKey(N(path)); }
        static bool Child(string x, string parent) { return x.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase) && x.IndexOf('\\', parent.Length + 1) < 0; }
        public List<string> Dirs(string path) { var p = N(path); return W.Dirs.Where(d => Child(d, p) && !W.Junctions.Contains(d, StringComparer.OrdinalIgnoreCase)).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList(); }
        // v1.3: like the real walk - nothing under a junction counts, stop() is asked for every file
        public long Walk(string path, IList<string> skip, Func<bool> stop)
        {
            var p = N(path);
            if (!DirExists(p) || W.Junctions.Any(j => PathX.SameOrInside(p, j))) return -1;
            W.Walked++;
            long total = 0;
            foreach (var f in W.Files.Where(x => x.Key.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (stop != null && stop()) return -1;
                if (W.Junctions.Any(j => PathX.Inside(f.Key, j))) continue;
                if (skip != null && skip.Any(s => PathX.Inside(f.Key, s))) continue;
                total += f.Value;
            }
            return total;
        }
        public string ReadText(string path, int maxBytes) { string t; return W.Texts.TryGetValue(N(path), out t) && t.Length <= maxBytes ? t : null; }
        public string Signer(string file) { string t; return W.Signers.TryGetValue(N(file), out t) ? t : null; }
        public string CatalogSigner(string file) { string t; return W.CatalogSigners.TryGetValue(N(file), out t) ? t : null; }
        public string Company(string file) { string t; return W.Companies.TryGetValue(N(file), out t) ? t : null; }
        public List<string> Files(string path) { var p = N(path); return W.Files.Keys.Where(f => Child(f, p)).ToList(); }
        public List<string> FilesDeep(string path, string ext, int max)
        {
            var p = N(path) + "\\";
            return W.Files.Keys.Where(f => f.StartsWith(p, StringComparison.OrdinalIgnoreCase) && f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)).Take(max).ToList();
        }
        public long Size(string path, int maxFiles)
        {
            var p = N(path);
            if (W.Files.ContainsKey(p)) return W.Files[p];
            return W.Files.Where(f => f.Key.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)).Sum(f => f.Value);
        }
        public DateTime? Created(string path) { string s; DateTime t; return W.Created.TryGetValue(N(path), out s) && DateTime.TryParse(s, out t) ? t : (DateTime?)null; }
        public string ShortcutTarget(string lnk) { string t; return W.Shortcuts.TryGetValue(N(lnk), out t) ? t : null; }
        public string Recycle(IList<string> paths)
        {
            if (W.FailRecycle != null) return W.FailRecycle;
            foreach (var raw in paths)
            {
                var p = N(raw);
                // v1.4: what goes, goes into the (fake) bin - so it can be put back
                var b = new FakeBinItem { Original = p, Deleted = DateTime.UtcNow.ToString("o"), Tag = "$R" + (W.Bin.Count + 1).ToString("D4"), IsDir = DirExists(p) };
                b.Dirs.AddRange(W.Dirs.Where(d => d.Equals(p, StringComparison.OrdinalIgnoreCase) || d.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)));
                W.Dirs.RemoveAll(d => d.Equals(p, StringComparison.OrdinalIgnoreCase) || d.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase));
                foreach (var f in W.Files.Keys.Where(f => f.Equals(p, StringComparison.OrdinalIgnoreCase) || f.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    b.Files[f] = W.Files[f]; string sc; if (W.Shortcuts.TryGetValue(f, out sc)) b.Shortcuts[f] = sc;
                    W.Files.Remove(f); W.Shortcuts.Remove(f);
                }
                W.Bin.Add(b);
                W.Recycled.Add(p); W.Log.Add("recycle " + p);
            }
            return null;
        }
    }

    public class FakeServices : IServices
    {
        readonly FakeWorld W; public FakeServices(FakeWorld w) { W = w; }
        ServiceInfo Find(string n) { var s = W.Services.FirstOrDefault(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); if (s == null) throw new InvalidOperationException("no such service"); return s; }
        public List<ServiceInfo> All() { return W.Services.ToList(); }
        public void Disable(string name) { Find(name).Start = 4; var k = @"HKLM\SYSTEM\CurrentControlSet\Services\" + name; if (W.Keys.ContainsKey(k)) W.SetValue(k, "Start", RegValue.D(4)); W.Log.Add("disable-service " + name); }
        public void Delete(string name)
        {
            var s = Find(name); W.Services.Remove(s);
            W.Keys.Remove(@"HKLM\SYSTEM\CurrentControlSet\Services\" + name);
            W.Log.Add("delete-service " + name);
        }
        public void Create(ServiceSpec s)
        {
            if (W.FailCreateService != null) throw new InvalidOperationException(W.FailCreateService);
            var k = ServiceBackup.Root + s.Name; if (W.Keys.ContainsKey(k)) throw new InvalidOperationException("The specified service already exists");
            W.Services.Add(new ServiceInfo { Name = s.Name, DisplayName = s.DisplayName, ImagePath = s.ImagePath, Type = s.Type, Start = s.Start });
            W.SetValue(k, "ImagePath", RegValue.X(s.ImagePath)); W.SetValue(k, "Type", RegValue.D(s.Type)); W.SetValue(k, "Start", RegValue.D(s.Start)); W.SetValue(k, "ErrorControl", RegValue.D(s.ErrorControl));
            W.Log.Add("create-service " + s.Name + " as " + (s.Account ?? "LocalSystem") + (s.DependsOn.Length > 0 ? " after " + string.Join(",", s.DependsOn) : ""));
        }
    }

    public class FakeTasks : ITasks
    {
        readonly FakeWorld W; public FakeTasks(FakeWorld w) { W = w; }
        public List<TaskInfo> All() { return W.Tasks.ToList(); }
        public string Xml(string path) { var t = W.Tasks.FirstOrDefault(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)); return t == null ? null : "<Task><Exec><Command>" + System.Security.SecurityElement.Escape(t.Command) + "</Command></Exec></Task>"; }
        public void Delete(string path)
        {
            if (W.Tasks.RemoveAll(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) == 0) throw new InvalidOperationException("no such task");
            W.Log.Add("delete-task " + path);
        }
        public void SetEnabled(string path, bool on)
        {
            var t = W.Tasks.FirstOrDefault(x => x.Path.Equals(path, StringComparison.OrdinalIgnoreCase)); if (t == null) throw new InvalidOperationException("no such task");
            t.Enabled = on; W.Log.Add((on ? "enable-task " : "disable-task ") + path);
        }
    }

    // v1.4: the fake Recycle Bin - putting an item back re-adds exactly what Recycle took (and refuses to overwrite)
    public class FakeBin : IRecycleBin
    {
        readonly FakeWorld W; public FakeBin(FakeWorld w) { W = w; }
        public List<BinItem> Items()
        {
            return W.Bin.Select(b => { DateTime t; DateTime.TryParse(b.Deleted, null, System.Globalization.DateTimeStyles.RoundtripKind, out t); return new BinItem { Original = b.Original, Deleted = t.ToUniversalTime(), Tag = b.Tag, IsDir = b.IsDir, Size = b.Files.Values.Sum() }; }).ToList();
        }
        public string Restore(BinItem item)
        {
            if (W.FailBinRestore != null) return W.FailBinRestore;
            var b = W.Bin.FirstOrDefault(x => x.Tag == item.Tag); if (b == null) return "it isn't in the Recycle Bin any more";
            var fs = new FakeFs(W);
            if (fs.DirExists(b.Original) || fs.FileExists(b.Original)) return "something is at its place now";
            var parent = Path.GetDirectoryName(b.Original); if (parent != null) W.AddDir(parent);
            foreach (var d in b.Dirs) W.AddDir(d);
            foreach (var f in b.Files) W.AddFile(f.Key, f.Value);
            foreach (var s in b.Shortcuts) W.Shortcuts[s.Key] = s.Value;
            W.Bin.Remove(b); W.Log.Add("restore-bin " + b.Original);
            return null;
        }
    }

    public class FakePackages : IPackages
    {
        readonly FakeWorld W; public FakePackages(FakeWorld w) { W = w; }
        public List<PackageInfo> All() { return W.Packages.ToList(); }
        public string Remove(string fullName)
        {
            if (W.Packages.RemoveAll(p => p.FullName == fullName) == 0) return "not installed";
            W.Log.Add("remove-package " + fullName); return null;
        }
        public string Indirect(string resource) { string t; return W.Resources.TryGetValue(resource ?? "", out t) ? t : null; }
    }

    public class FakeProcesses : IProcesses
    {
        readonly FakeWorld W; public FakeProcesses(FakeWorld w) { W = w; }
        public bool IsAdmin { get { return W.Admin; } }
        public int Run(ProcSpec spec, Func<bool> stop, out string error)
        {
            error = null;
            W.Ran.Add((spec.Exe + " " + spec.Args).Trim());
            FakeEffect fx;
            if (W.Effects.TryGetValue(spec.Exe, out fx) || W.Effects.TryGetValue((spec.Exe + " " + spec.Args).Trim(), out fx))
            {
                if (fx.StartError != null) { error = fx.StartError; return -1; }
                var reg = new FakeRegistry(W); var fs = new FakeFs(W);
                foreach (var k in fx.Keys) if (reg.KeyExists(k)) { foreach (var x in W.Keys.Keys.Where(x => x.Equals(k, StringComparison.OrdinalIgnoreCase) || x.StartsWith(k + "\\", StringComparison.OrdinalIgnoreCase)).ToList()) W.Keys.Remove(x); }
                foreach (var d in fx.Dirs) { W.Dirs.RemoveAll(x => x.Equals(d, StringComparison.OrdinalIgnoreCase) || x.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase)); foreach (var f in W.Files.Keys.Where(f => f.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase)).ToList()) W.Files.Remove(f); }
                foreach (var f in fx.Files) W.Files.Remove(f);
                foreach (var p in fx.Packages) W.Packages.RemoveAll(x => x.FullName == p);
                return fx.ExitCode;
            }
            if (spec.Exe.EndsWith("reg.exe", StringComparison.OrdinalIgnoreCase) && spec.Args.StartsWith("import ", StringComparison.OrdinalIgnoreCase))
            {
                try { new FakeRegistry(W).Import(spec.Args.Substring(7).Trim().Trim('"')); return 0; } catch (Exception e) { error = e.Message; return 1; }
            }
            return 0;
        }
        public string RestorePoint(string description) { if (!W.Admin) return "needs admin"; W.Log.Add("restore-point " + description); return null; }
        public string Open(string exe, string args) { W.Opened.Add((exe + " " + args).Trim()); return null; }
        public bool FullScreenGame { get { return W.FullScreen; } }
        public List<string> RunningIn(IList<string> folders)
        {
            return (W.Running ?? new List<string>()).Where(p => folders.Any(d => PathX.Inside(p, d))).Select(p => PathX.Leaf(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
