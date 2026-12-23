// Hallow Uninstall 1.5 - three more kinds of things an app leaves behind:
//   ShellExts    right-click menu (and drag-and-drop, Properties page, copy hook) handlers registered for files, folders, drives and the
//                desktop whose DLL is gone. The dead registration can be removed - a .reg backup first, as every key - and the removal
//                step checks again that its DLL is still gone (or going to the Recycle Bin in the same removal) before it deletes it.
//   BrowserExts  extensions in Chrome / Edge / Brave / Firefox profiles that an app put there (the browsers' "external extension"
//                registry keys) or that need a native helper program, when that app or helper is gone. SHOWN ONLY: "Open" takes you
//                to the browser's own extensions page. The profiles are only ever read - Hallow never edits a browser's files.
//   DriverInfo   which device a driver in System32\drivers was for: Plug and Play data in the registry (Enum + the driver's Class key),
//                else the INF in Windows\INF that copies it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    // ================================================================ shell extensions (right-click menu handlers)
    public static class ShellExts
    {
        public static readonly string[] Roots = { @"HKCU\Software\Classes", @"HKLM\SOFTWARE\Classes", @"HKLM\SOFTWARE\WOW6432Node\Classes" };
        public static readonly string[] Types = { "*", "AllFilesystemObjects", "Directory", @"Directory\Background", "Folder", "Drive", "DesktopBackground" };
        public static readonly string[] HandlerKinds = { "ContextMenuHandlers", "DragDropHandlers", "PropertySheetHandlers", "CopyHookHandlers" };
        static readonly Regex GuidRx = new Regex(@"^\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}$");
        static readonly StringComparison IC = StringComparison.OrdinalIgnoreCase;
        public static bool IsGuid(string s) { return s != null && GuidRx.IsMatch(s.Trim()); }

        public class Handler
        {
            public string Key, Root, Name, Type, Kind, Clsid;
            public string ClsidKey, Dll, FriendlyName;   // the COM class it loads (the first view that has it), its DLL (null: can't tell)
            public bool Registered;                      // a CLSID key exists for it in some view
            public string Title { get { return !IsGuid(Name) ? Name : !string.IsNullOrWhiteSpace(FriendlyName) ? FriendlyName.Trim() : Name; } }
        }

        // every handler registered for the common types (files, folders, drives, the desktop) in the three class roots
        public static List<Handler> Read(Layers l)
        {
            var r = new List<Handler>();
            foreach (var root in Roots)
                foreach (var type in Types)
                    foreach (var hk in HandlerKinds)
                    {
                        var k = root + "\\" + type + @"\shellex\" + hk;
                        List<string> subs; try { subs = l.Reg.SubKeys(k); } catch { continue; }
                        foreach (var name in subs)
                        {
                            var key = k + "\\" + name;
                            var h = Make(l, key, root, type, hk, name);
                            if (h != null) r.Add(h);
                        }
                    }
            return r;
        }
        static Handler Make(Layers l, string key, string root, string type, string kind, string name)
        {
            var dv = l.Reg.Get(key, ""); var clsid = dv != null && IsGuid(dv.Text) ? dv.Text.Trim() : IsGuid(name) ? name.Trim() : null;
            if (clsid == null) return null;   // a handler without a class id: nothing to judge
            var h = new Handler { Key = key, Root = root, Name = name, Type = type, Kind = kind, Clsid = clsid };
            Resolve(l, h);
            return h;
        }
        // where Windows looks for the class: the 32-bit views for a WOW6432Node handler, else the user's classes then the machine's
        static string[] Views(string root)
        {
            return root.IndexOf("WOW6432Node", IC) >= 0 ? new[] { @"HKCU\Software\Classes\WOW6432Node\CLSID", @"HKLM\SOFTWARE\WOW6432Node\Classes\CLSID" } : new[] { @"HKCU\Software\Classes\CLSID", @"HKLM\SOFTWARE\Classes\CLSID" };
        }
        static void Resolve(Layers l, Handler h)
        {
            foreach (var v in Views(h.Root))
            {
                var ck = v + "\\" + h.Clsid;
                if (!l.Reg.KeyExists(ck)) continue;
                if (!h.Registered) { h.Registered = true; h.ClsidKey = ck; var fn = l.Reg.Get(ck, ""); h.FriendlyName = fn == null ? null : fn.Text; }
                var dll = DllOf(l, ck);
                if (dll != null) { h.ClsidKey = ck; h.Dll = dll; var fn = l.Reg.Get(ck, ""); if (fn != null && !string.IsNullOrWhiteSpace(fn.Text)) h.FriendlyName = fn.Text; return; }
            }
        }
        // a class's InprocServer32 DLL as a full path; null when there's none or it's a bare name (found by Windows on its own)
        public static string DllOf(Layers l, string clsidKey)
        {
            var v = l.Reg.Get(clsidKey + @"\InprocServer32", ""); if (v == null || string.IsNullOrWhiteSpace(v.Text)) return null;
            var p = PathX.Norm(l.Env.Expand(v.Text.Trim()));
            return PathX.LooksAbsolute(p) ? p : null;
        }
        static bool DriveThere(Layers l, string p)
        {
            if (p == null || p.Length < 3) return false;
            if (l.Env.Windows != null && char.ToUpperInvariant(p[0]) == char.ToUpperInvariant(l.Env.Windows[0])) return true;
            return l.Fs.DirExists(p.Substring(0, 3));
        }
        // "gone": its DLL is missing; "unregistered": no class is registered for it at all; null: it works (or Hallow can't tell -
        // a bare DLL name, a DLL inside Windows, a drive that isn't there now)
        public static string Dead(Layers l, Handler h)
        {
            if (!h.Registered) return "unregistered";
            if (h.Dll == null || PathX.SameOrInside(h.Dll, l.Env.Windows) || !DriveThere(l, h.Dll)) return null;
            return l.Fs.FileExists(h.Dll) ? null : "gone";
        }
        public static string What(Handler h)
        {
            string kind;
            switch (h.Kind)
            {
                case "DragDropHandlers": kind = "a drag-and-drop handler"; break;
                case "PropertySheetHandlers": kind = "a Properties page"; break;
                case "CopyHookHandlers": kind = "a copy hook"; break;
                default: kind = "a right-click menu handler"; break;
            }
            string on;
            switch (h.Type.ToLowerInvariant())
            {
                case "*": on = "files"; break;
                case "allfilesystemobjects": on = "files and folders"; break;
                case @"directory\background": on = "folder backgrounds"; break;
                case "drive": on = "drives"; break;
                case "desktopbackground": on = "the desktop"; break;
                default: on = "folders"; break;
            }
            return kind + " for " + on + (h.Root.IndexOf("WOW6432Node", IC) >= 0 ? " (32-bit apps)" : "");
        }
        static Finding HandlerFinding(Handler h, Conf c, string why)
        {
            return new Finding { Kind = FindKind.ShellExt, Target = h.Key, Title = h.Title, Detail = h.Dll ?? h.Clsid, Confidence = c, Reason = why };
        }
        static Finding ClassFinding(Handler h, Conf c, string why)
        {
            return new Finding { Kind = FindKind.ShellExt, Target = h.ClsidKey, Title = (string.IsNullOrWhiteSpace(h.FriendlyName) ? h.Title : h.FriendlyName.Trim()) + " (its COM class)", Detail = h.Dll ?? h.Clsid, Confidence = c, Reason = why };
        }

        // Orphans: dead handlers anywhere. owned: installed apps' folders (a missing DLL there: repairing the app may be better)
        public static List<Finding> Orphans(Layers l, IList<string> owned)
        {
            var r = new List<Finding>(); var all = Read(l);
            foreach (var h in all)
            {
                var d = Dead(l, h); if (d == null) continue;
                if (d == "unregistered") { r.Add(HandlerFinding(h, Conf.Low, What(h) + " - no class is registered for it any more, so nothing loads it")); continue; }
                var appThere = owned.Any(o => PathX.Inside(h.Dll, o));
                r.Add(HandlerFinding(h, appThere ? Conf.Medium : Conf.High, What(h) + " - its DLL is gone" + (appThere ? " (its app is still installed - repairing the app may be better)" : "")));
            }
            AddClasses(l, all, r, h => Dead(l, h) == "gone" && !owned.Any(o => PathX.Inside(h.Dll, o)), "the handler's COM class - its DLL is gone");   // not while its app is installed
            return r;
        }
        // one app's leftovers: handlers whose DLL is in its folders (they stop working when the folder goes)
        public static List<Finding> Leftovers(Layers l, Func<string, bool> intoApp)
        {
            var r = new List<Finding>(); var all = Read(l);
            Func<Handler, bool> mine = h => h.Dll != null && intoApp(h.Dll) && !PathX.SameOrInside(h.Dll, l.Env.Windows);
            foreach (var h in all.Where(mine)) r.Add(HandlerFinding(h, Conf.High, What(h) + " - its DLL is in the app's folder"));
            AddClasses(l, all, r, mine, "the handler's COM class - its DLL is in the app's folder");
            return r;
        }
        // the COM class of those handlers: only when every handler that uses it is one of them, never twice (Medium: not ticked for you)
        static void AddClasses(Layers l, List<Handler> all, List<Finding> r, Func<Handler, bool> pick, string why)
        {
            foreach (var g in all.Where(h => h.ClsidKey != null && h.Dll != null && pick(h)).GroupBy(h => h.ClsidKey, StringComparer.OrdinalIgnoreCase))
            {
                if (all.Any(o => string.Equals(o.ClsidKey, g.Key, IC) && !pick(o))) continue;
                if (CheckKey(g.Key) != null) continue;
                r.Add(ClassFinding(g.First(), Conf.Medium, why));
            }
        }

        // ---- the hard rule: the only Classes keys Hallow may back up and delete - one handler's key under a common type's shellex, or one
        // CLSID key. Never a type, a handler list, a verb, a file type or anything else under Classes.
        public static string CheckKey(string key)
        {
            var k = (key ?? "").TrimEnd('\\');
            if (k.IndexOf('?') >= 0) return "not a plain key";
            foreach (var root in Roots)
            {
                if (!k.StartsWith(root + "\\", IC)) continue;
                var rest = k.Substring(root.Length + 1);
                if (rest.StartsWith(@"CLSID\", IC) && IsGuid(rest.Substring(6))) return null;
                foreach (var t in Types)
                    foreach (var hk in HandlerKinds)
                    {
                        var pre = t + @"\shellex\" + hk + "\\";
                        if (!rest.StartsWith(pre, IC)) continue;
                        var name = rest.Substring(pre.Length);
                        if (name.Length > 0 && name.IndexOf('\\') < 0 && name.IndexOf('*') < 0 && name.Trim().Length > 0) return null;
                    }
            }
            return "not a shell extension registration";
        }
        // a key a backup of one of those may write back: the key itself or a key inside it (a COM class's InprocServer32)
        public static bool Within(string key)
        {
            for (var k = (key ?? "").TrimEnd('\\'); k.IndexOf('\\') > 0; k = k.Substring(0, k.LastIndexOf('\\'))) if (CheckKey(k) == null) return true;
            return false;
        }
        // ---- checked again by the step that deletes (in the helper too): its DLL is still gone - or going to the Recycle Bin in this same
        // removal - and it isn't Windows'. null = it may go.
        public static string Recheck(Layers l, string key, RemovalPlan plan)
        {
            var bad = CheckKey(key); if (bad != null) return bad;
            if (!l.Reg.KeyExists(key)) return null;   // already gone
            var k = key.TrimEnd('\\');
            string dll;
            if (Regex.IsMatch(k, @"\\CLSID\\\{[^\\]+\}$", RegexOptions.IgnoreCase)) dll = DllOf(l, k);
            else
            {
                var root = Roots.Where(x => k.StartsWith(x + "\\", IC)).OrderByDescending(x => x.Length).First();
                var h = Make(l, k, root, "", "", PathX.Leaf(k));
                if (h == null) return "no handler class";
                if (!h.Registered) return null;       // nothing loads it
                dll = h.Dll;
            }
            if (dll == null) return "its DLL can't be told";
            if (PathX.SameOrInside(dll, l.Env.Windows)) return "part of Windows";
            if (l.Fs.FileExists(dll) && !(plan != null && plan.Steps.Any(s => s.Op == Op.Recycle && PathX.SameOrInside(dll, s.Target)))) return "its DLL is there now";
            return null;
        }
    }

    // ================================================================ browser extensions (shown only)
    public class BrowserDef { public string Name, RegKey, UserData, Exe, Page; public bool Firefox; }
    public static class BrowserExts
    {
        static readonly StringComparison IC = StringComparison.OrdinalIgnoreCase;
        static readonly string[] Hives = { @"HKCU\Software", @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\WOW6432Node" };
        public static List<BrowserDef> Browsers(EnvPaths e)
        {
            return new List<BrowserDef> {
                new BrowserDef { Name = "Chrome", RegKey = @"Google\Chrome", UserData = e.LocalAppData == null ? null : Path.Combine(e.LocalAppData, @"Google\Chrome\User Data"), Exe = "chrome.exe", Page = "chrome://extensions/?id=" },
                new BrowserDef { Name = "Edge", RegKey = @"Microsoft\Edge", UserData = e.LocalAppData == null ? null : Path.Combine(e.LocalAppData, @"Microsoft\Edge\User Data"), Exe = "msedge.exe", Page = "edge://extensions/?id=" },
                new BrowserDef { Name = "Brave", RegKey = @"BraveSoftware\Brave-Browser", UserData = e.LocalAppData == null ? null : Path.Combine(e.LocalAppData, @"BraveSoftware\Brave-Browser\User Data"), Exe = "brave.exe", Page = "brave://extensions/?id=" },
                new BrowserDef { Name = "Firefox", RegKey = @"Mozilla\Firefox", UserData = e.AppData == null ? null : Path.Combine(e.AppData, @"Mozilla\Firefox\Profiles"), Exe = "firefox.exe", Page = "about:addons", Firefox = true },
            };
        }

        // a native messaging host: the helper program an extension talks to. Gone: why it can't run (null = fine)
        public class Host { public string Name, Manifest, Exe, Gone; public bool In; public List<string> Allowed = new List<string>(); }   // In: it is in one of the "gone" folders
        // an "external extension" an app registered for the browser to install: its crx / xpi (null: from the web store, by update URL)
        public class External { public string Id, Key, Path; }

        static object Json(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            try { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 400 }.DeserializeObject(text); } catch { return null; }
        }
        static object At(object o, params string[] path)
        {
            foreach (var p in path) { var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(p, out o)) return null; }
            return o;
        }
        static string Str(object o) { return o == null ? null : o as string ?? (o is int || o is long || o is decimal ? o.ToString() : null); }
        static int Int(object o) { if (o is int) return (int)o; if (o is long) return (int)(long)o; if (o is decimal) return (int)(decimal)o; int n; return int.TryParse(Str(o) ?? "", out n) ? n : -1; }
        static bool DriveThere(Layers l, string p)
        {
            if (p == null || p.Length < 3) return false;
            if (l.Env.Windows != null && char.ToUpperInvariant(p[0]) == char.ToUpperInvariant(l.Env.Windows[0])) return true;
            return l.Fs.DirExists(p.Substring(0, 3));
        }
        // why a file an app left is no good: in a folder that's going / gone (gone), or missing. null = it's there
        static string FileGone(Layers l, string file, IList<string> gone)
        {
            if (file == null) return null;
            if (gone != null && gone.Any(d => PathX.SameOrInside(file, d))) return "in";
            if (!l.Fs.FileExists(file) && !l.Fs.DirExists(file) && DriveThere(l, file)) return "missing";
            return null;
        }

        public static List<Host> Hosts(Layers l, BrowserDef b, IList<string> gone, string app)
        {
            var r = new List<Host>();
            var keys = b.Firefox ? new[] { @"Mozilla\NativeMessagingHosts" } : new[] { b.RegKey + @"\NativeMessagingHosts", @"Google\Chrome\NativeMessagingHosts" };
            foreach (var hive in Hives)
                foreach (var k in keys.Distinct(StringComparer.OrdinalIgnoreCase))
                    foreach (var name in l.Reg.SubKeys(hive + "\\" + k))
                    {
                        var v = l.Reg.Get(hive + "\\" + k + "\\" + name, ""); if (v == null) continue;
                        var man = PathX.Norm(l.Env.Expand(v.Text)); if (!PathX.LooksAbsolute(man)) continue;
                        var text = l.Fs.ReadText(man, 1024 * 1024); if (text == null) continue;   // no manifest: which extension it served can't be told
                        var j = Json(text); var exe = Str(At(j, "path")); if (exe == null) continue;
                        exe = PathX.Norm(l.Env.Expand(exe)); if (!PathX.LooksAbsolute(exe)) exe = PathX.Norm(Path.Combine(PathX.Parent(man) ?? "", exe));
                        var h = new Host { Name = Str(At(j, "name")) ?? name, Manifest = man, Exe = exe };
                        foreach (var o in (At(j, b.Firefox ? "allowed_extensions" : "allowed_origins") as object[]) ?? new object[0])
                        {
                            var s = Str(o); if (s == null) continue;
                            var m = Regex.Match(s, @"^chrome-extension://([a-p]{32})/?$"); h.Allowed.Add(m.Success ? m.Groups[1].Value : s);
                        }
                        var why = FileGone(l, exe, gone);
                        h.In = why == "in";
                        if (why != null) h.Gone = "its helper program (" + h.Name + ")" + (why != "in" ? " is gone" : app == null ? " is in a folder no installed app owns" : " was in " + app + "'s folder");
                        r.Add(h);
                    }
            return r;
        }
        public static List<External> Externals(Layers l, BrowserDef b)
        {
            var r = new List<External>();
            foreach (var hive in Hives)
            {
                if (b.Firefox)
                {
                    var k = hive + @"\Mozilla\Firefox\Extensions";
                    foreach (var n in l.Reg.ValueNames(k)) { if (n.Length == 0) continue; var v = l.Reg.Get(k, n); r.Add(new External { Id = n, Key = k, Path = v == null ? null : PathX.Norm(l.Env.Expand(v.Text)) }); }
                    continue;
                }
                var ek = hive + "\\" + b.RegKey + @"\Extensions";
                foreach (var id in l.Reg.SubKeys(ek))
                {
                    var p = l.Reg.Get(ek + "\\" + id, "path");
                    r.Add(new External { Id = id, Key = ek + "\\" + id, Path = p == null ? null : PathX.Norm(l.Env.Expand(p.Text)) });
                }
            }
            return r;
        }

        // ---- the scan. gone: folders that are gone or going (orphan folders / the app's folders); app: the app's name (leftovers) or null
        public static List<Finding> Scan(Layers l, IList<string> gone, string app)
        {
            var r = new List<Finding>();
            foreach (var b in Browsers(l.Env))
            {
                if (b.UserData == null || !l.Fs.DirExists(b.UserData)) continue;
                List<Host> hosts; List<External> ext;
                try { hosts = Hosts(l, b, gone, app); } catch { hosts = new List<Host>(); }
                try { ext = Externals(l, b); } catch { ext = new List<External>(); }
                var exe = BrowserExe(l, b);
                foreach (var p in b.Firefox ? FirefoxProfiles(l, b) : ChromiumProfiles(l, b))
                    foreach (var e in p.Extensions)
                    {
                        var why = Judge(l, b, e, hosts, ext, gone, app);
                        if (why == null) continue;
                        var id = e.Id;
                        r.Add(new Finding {
                            Kind = FindKind.BrowserExt, InfoOnly = true, Confidence = Conf.Medium, Target = b.Name + "|" + p.Dir + "|" + id,
                            Title = string.IsNullOrWhiteSpace(e.Name) ? id : e.Name.Trim(), Detail = b.Name + "  ·  " + p.Name + "  ·  " + id + (e.Version != null ? "  ·  v" + e.Version : ""),
                            Reason = why, Browser = b.Name, OpenExe = exe, OpenArgs = b.Firefox ? b.Page : b.Page + id });
                    }
            }
            return r.OrderBy(f => f.Browser).ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }
        static string Judge(Layers l, BrowserDef b, ProfileExt e, List<Host> hosts, List<External> ext, IList<string> gone, string app)
        {
            var reasons = new List<string>();
            var x = ext.FirstOrDefault(z => string.Equals(z.Id, e.Id, IC));
            var by = app == null ? "the app" : app;
            if (e.ByApp && x == null && app == null) reasons.Add("an app put it there through the registry, and that app's entry is gone");
            else if (x != null)
            {
                var g = FileGone(l, x.Path, gone);
                if (g == "in") reasons.Add(by + " put it there, and " + (app == null ? "its folder has no installed app" : "its folder is being removed"));
                else if (g == "missing" && app == null) reasons.Add("an app put it there, and the file it installed it from is gone");
            }
            var mine = hosts.Where(h => h.Allowed.Any(a => string.Equals(a, e.Id, IC))).ToList();
            // one app's leftovers: only a helper that was in its folder (another app's missing helper isn't this app's)
            if (mine.Count > 0 && mine.All(h => h.Gone != null) && (app == null || mine.Any(h => h.In))) reasons.Add(mine.First(h => app == null || h.In).Gone + " - it can't do its job without it");
            if (reasons.Count == 0) return null;
            return string.Join("; ", reasons) + ". Remove it in " + b.Name;
        }

        public class ProfileExt { public string Id, Name, Version; public bool ByApp; }
        public class Profile { public string Dir, Name; public List<ProfileExt> Extensions = new List<ProfileExt>(); }
        // Chrome / Edge / Brave: every profile folder with a Preferences file; its extensions from Secure Preferences and Preferences
        static List<Profile> ChromiumProfiles(Layers l, BrowserDef b)
        {
            var r = new List<Profile>();
            var names = At(Json(l.Fs.ReadText(Path.Combine(b.UserData, "Local State"), 16 * 1024 * 1024)), "profile", "info_cache") as Dictionary<string, object>;
            foreach (var d in l.Fs.Dirs(b.UserData))
            {
                if (!l.Fs.FileExists(Path.Combine(d, "Preferences"))) continue;
                var leaf = PathX.Leaf(d); object info = null;
                var p = new Profile { Dir = leaf, Name = names != null && names.TryGetValue(leaf, out info) ? Str(At(info, "name")) ?? leaf : leaf };
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in new[] { "Secure Preferences", "Preferences" })
                {
                    var set = At(Json(l.Fs.ReadText(Path.Combine(d, file), 64 * 1024 * 1024)), "extensions", "settings") as Dictionary<string, object>;
                    if (set == null) continue;
                    foreach (var kv in set)
                    {
                        if (!Regex.IsMatch(kv.Key, "^[a-p]{32}$") || !seen.Add(kv.Key)) continue;
                        var loc = Int(At(kv.Value, "location"));
                        if (loc == 5 || loc == 10) continue;   // the browser's own (component) extensions
                        var man = At(kv.Value, "manifest");
                        var e = new ProfileExt { Id = kv.Key, Name = Str(At(man, "name")), Version = Str(At(man, "version")), ByApp = loc == 3 };   // 3 = EXTERNAL_REGISTRY
                        var dir = ExtDir(l, d, kv.Key, Str(At(kv.Value, "path")));
                        if (e.Name == null && dir != null) { var m = Json(l.Fs.ReadText(Path.Combine(dir, "manifest.json"), 4 * 1024 * 1024)); e.Name = Str(At(m, "name")); if (e.Version == null) e.Version = Str(At(m, "version")); man = man ?? m; }
                        if (e.Name != null && e.Name.StartsWith("__MSG_") && dir != null) e.Name = Message(l, dir, Str(At(man, "default_locale")), e.Name) ?? e.Id;
                        p.Extensions.Add(e);
                    }
                }
                r.Add(p);
            }
            return r;
        }
        static string ExtDir(Layers l, string profile, string id, string path)
        {
            if (!string.IsNullOrEmpty(path)) { var p = PathX.LooksAbsolute(path) ? PathX.Norm(path) : PathX.Norm(Path.Combine(profile, "Extensions", path)); if (l.Fs.DirExists(p)) return p; }
            var root = Path.Combine(profile, "Extensions", id);
            if (!l.Fs.DirExists(root)) return null;
            return l.Fs.Dirs(root).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).LastOrDefault();
        }
        // "__MSG_appName__" -> its text in _locales\<default>\messages.json (keys are case-insensitive)
        public static string Message(Layers l, string dir, string locale, string msg)
        {
            var m = Regex.Match(msg ?? "", "^__MSG_(.+)__$"); if (!m.Success) return msg;
            foreach (var loc in new[] { locale, "en", "en_US" }.Where(x => !string.IsNullOrEmpty(x)).Distinct())
            {
                var d = Json(l.Fs.ReadText(Path.Combine(dir, "_locales", loc, "messages.json"), 2 * 1024 * 1024)) as Dictionary<string, object>;
                if (d == null) continue;
                foreach (var kv in d) if (string.Equals(kv.Key, m.Groups[1].Value, IC)) { var s = Str(At(kv.Value, "message")); if (s != null) return s; }
            }
            return null;
        }
        // Firefox: every profile with an extensions.json; add-ons an app put there through the registry are "winreg-app-..."
        static List<Profile> FirefoxProfiles(Layers l, BrowserDef b)
        {
            var r = new List<Profile>();
            foreach (var d in l.Fs.Dirs(b.UserData))
            {
                var j = Json(l.Fs.ReadText(Path.Combine(d, "extensions.json"), 32 * 1024 * 1024)); if (j == null) continue;
                var leaf = PathX.Leaf(d); var dot = leaf.IndexOf('.');
                var p = new Profile { Dir = leaf, Name = dot >= 0 && dot < leaf.Length - 1 ? leaf.Substring(dot + 1) : leaf };
                foreach (var o in (At(j, "addons") as object[]) ?? new object[0])
                {
                    var id = Str(At(o, "id")); var type = Str(At(o, "type")); var loc = Str(At(o, "location")) ?? "";
                    if (id == null || (type != null && type != "extension")) continue;
                    if (loc.StartsWith("app-builtin") || loc.StartsWith("app-system-defaults") || loc == "app-system-addons") continue;   // Firefox's own
                    p.Extensions.Add(new ProfileExt { Id = id, Name = Str(At(o, "defaultLocale", "name")), Version = Str(At(o, "version")), ByApp = loc.StartsWith("winreg-app") });
                }
                r.Add(p);
            }
            return r;
        }
        // the browser's program (App Paths, else its usual place) - for "Open": its own extensions page
        public static string BrowserExe(Layers l, BrowserDef b)
        {
            foreach (var hive in new[] { @"HKCU\Software", @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\WOW6432Node" })
            {
                var v = l.Reg.Get(hive + @"\Microsoft\Windows\CurrentVersion\App Paths\" + b.Exe, "");
                var p = v == null ? null : PathX.Norm(l.Env.Expand(v.Text));
                if (PathX.LooksAbsolute(p) && l.Fs.FileExists(p)) return p;
            }
            var e = l.Env; var guesses = new List<string>();
            foreach (var pf in new[] { e.ProgramFiles, e.ProgramFilesX86, e.LocalAppData })
            {
                if (pf == null) continue;
                if (b.Name == "Chrome") guesses.Add(Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"));
                if (b.Name == "Edge") guesses.Add(Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"));
                if (b.Name == "Brave") guesses.Add(Path.Combine(pf, @"BraveSoftware\Brave-Browser\Application\brave.exe"));
                if (b.Name == "Firefox") guesses.Add(Path.Combine(pf, @"Mozilla Firefox\firefox.exe"));
            }
            return guesses.FirstOrDefault(g => l.Fs.FileExists(g));
        }
        // "Open": the browser's own extensions page - Hallow itself changes nothing
        public static string Open(Layers l, Finding f)
        {
            if (f == null || f.Kind != FindKind.BrowserExt) return "not a browser extension";
            if (f.OpenExe == null) return "Hallow can't find " + f.Browser + ". Open it and go to " + (f.OpenArgs ?? "its extensions page") + ".";
            return l.Proc.Open(f.OpenExe, f.OpenArgs);
        }
    }

    // ================================================================ which device a driver was for
    public class DeviceInfo { public string Name, Class, Provider, Inf; }
    public class InfInfo { public string Provider, Class; public List<string> Devices = new List<string>(); }
    public static class DriverInfo
    {
        const string Enum = @"HKLM\SYSTEM\CurrentControlSet\Enum", ClassRoot = @"HKLM\SYSTEM\CurrentControlSet\Control\Class";
        // "@oem42.inf,%corvid.desc%;Corvid K90 Macro Keypad" -> "Corvid K90 Macro Keypad"; an unresolved "@..." -> null
        public static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var t = s.Trim(); var i = t.LastIndexOf(';');
            if (t.StartsWith("@")) { if (i < 0) return null; t = t.Substring(i + 1).Trim(); }
            return t.Length == 0 ? null : t;
        }
        // every device Windows has seen (connected now or before): service name -> the device it was for (the first one found)
        public static Dictionary<string, DeviceInfo> Devices(IRegistry reg)
        {
            var r = new Dictionary<string, DeviceInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in reg.SubKeys(Enum))
                foreach (var d in reg.SubKeys(Enum + "\\" + e))
                    foreach (var i in reg.SubKeys(Enum + "\\" + e + "\\" + d))
                    {
                        var k = Enum + "\\" + e + "\\" + d + "\\" + i;
                        var sv = reg.Get(k, "Service"); if (sv == null || string.IsNullOrWhiteSpace(sv.Text)) continue;
                        var fn = reg.Get(k, "FriendlyName"); var dd = reg.Get(k, "DeviceDesc"); var cl = reg.Get(k, "Class"); var drv = reg.Get(k, "Driver");
                        var info = new DeviceInfo { Name = Clean(fn == null ? null : fn.Text) ?? Clean(dd == null ? null : dd.Text), Class = cl == null ? null : cl.Text };
                        if (drv != null && !string.IsNullOrWhiteSpace(drv.Text))
                        {
                            var ck = ClassRoot + "\\" + drv.Text.Trim();
                            var pn = reg.Get(ck, "ProviderName"); var ip = reg.Get(ck, "InfPath"); var ds = reg.Get(ck, "DriverDesc");
                            info.Provider = pn == null ? null : pn.Text; info.Inf = ip == null ? null : ip.Text;
                            if (info.Name == null && ds != null) info.Name = Clean(ds.Text);
                        }
                        DeviceInfo have;
                        if (!r.TryGetValue(sv.Text.Trim(), out have) || (have.Name == null && info.Name != null)) r[sv.Text.Trim()] = info;
                    }
            return r;
        }
        // a small INF reader: [Version] Provider / Class, [Strings], and the device names its models sections list
        public static InfInfo ParseInf(string text)
        {
            var secs = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase); List<string> cur = null;
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = StripComment(raw).Trim(); if (line.Length == 0) continue;
                if (line.StartsWith("[") && line.EndsWith("]")) { var n = line.Substring(1, line.Length - 2).Trim(); if (!secs.TryGetValue(n, out cur)) secs[n] = cur = new List<string>(); continue; }
                if (cur != null) cur.Add(line);
            }
            var strs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var sec in secs.Where(s => s.Key.Equals("Strings", StringComparison.OrdinalIgnoreCase) || s.Key.StartsWith("Strings.", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.Key.Length))
                foreach (var kv in sec.Value.Select(Pair).Where(p => p != null)) if (!strs.ContainsKey(kv[0])) strs[kv[0]] = Unquote(kv[1]);
            Func<string, string> S = v => { if (v == null) return null; v = Unquote(v.Trim()); var m = Regex.Match(v, "^%([^%]+)%$"); string t; return m.Success ? (strs.TryGetValue(m.Groups[1].Value, out t) ? t : null) : v; };
            var info = new InfInfo();
            List<string> ver; if (secs.TryGetValue("Version", out ver))
                foreach (var kv in ver.Select(Pair).Where(p => p != null))
                {
                    if (kv[0].Equals("Provider", StringComparison.OrdinalIgnoreCase)) info.Provider = S(kv[1]);
                    else if (kv[0].Equals("Class", StringComparison.OrdinalIgnoreCase)) info.Class = S(kv[1]);
                }
            List<string> mfg; if (secs.TryGetValue("Manufacturer", out mfg))
                foreach (var kv in mfg.Select(Pair).Where(p => p != null))
                {
                    var parts = kv[1].Split(',').Select(x => x.Trim()).ToList(); if (parts.Count == 0 || parts[0].Length == 0) continue;
                    var names = new List<string> { parts[0] }; foreach (var dec in parts.Skip(1)) names.Add(parts[0] + "." + dec);
                    foreach (var n in names)
                    {
                        List<string> models; if (!secs.TryGetValue(n, out models)) continue;
                        foreach (var m in models.Select(Pair).Where(p => p != null)) { var dn = S(m[0]); if (!string.IsNullOrWhiteSpace(dn) && !info.Devices.Contains(dn)) info.Devices.Add(dn); }
                    }
                }
            return info;
        }
        static string StripComment(string s) { bool q = false; for (int i = 0; i < s.Length; i++) { if (s[i] == '"') q = !q; else if (s[i] == ';' && !q) return s.Substring(0, i); } return s; }
        static string[] Pair(string line) { var i = line.IndexOf('='); return i <= 0 ? null : new[] { line.Substring(0, i).Trim(), line.Substring(i + 1).Trim() }; }
        static string Unquote(string s) { s = (s ?? "").Trim(); return s.Length >= 2 && s.StartsWith("\"") && s.EndsWith("\"") ? s.Substring(1, s.Length - 2).Replace("\"\"", "\"") : s; }

        // the INFs Windows installed for other makers' drivers (Windows\INF\oem*.inf): which one copies this .sys
        public static DeviceInfo FromInf(Layers l, string sysFile, Dictionary<string, string> infCache)
        {
            var leaf = PathX.Leaf(sysFile); if (leaf.Length == 0) return null;
            foreach (var kv in infCache)
            {
                if (kv.Value.IndexOf(leaf, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var inf = ParseInf(kv.Value);
                return new DeviceInfo { Name = inf.Devices.FirstOrDefault(), Class = inf.Class, Provider = inf.Provider, Inf = PathX.Leaf(kv.Key) };
            }
            return null;
        }
        public static Dictionary<string, string> ReadInfs(Layers l)
        {
            var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (l.Env.Windows == null) return r;
            var dir = Path.Combine(l.Env.Windows, "INF");
            List<string> files; try { files = l.Fs.Files(dir); } catch { return r; }
            foreach (var f in files.Where(f => PathX.Leaf(f).StartsWith("oem", StringComparison.OrdinalIgnoreCase) && f.EndsWith(".inf", StringComparison.OrdinalIgnoreCase)).Take(800))
            {
                var t = l.Fs.ReadText(f, 2 * 1024 * 1024); if (t != null) r[f] = t;
            }
            return r;
        }
        // "Corvid K90 Macro Keypad (Keyboard, oem42.inf)"
        public static string Describe(DeviceInfo d)
        {
            if (d == null || (d.Name == null && d.Class == null)) return null;
            var extra = new[] { d.Name != null ? d.Class : null, d.Inf }.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            return (d.Name ?? "a " + d.Class + " device") + (extra.Count > 0 ? " (" + string.Join(", ", extra) + ")" : "");
        }
    }
}
