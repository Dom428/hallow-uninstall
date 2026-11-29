// Hallow Uninstall - everything installed: the Uninstall keys (HKLM 64-bit, HKLM 32-bit = WOW6432Node, HKCU) and Store / MSIX
// packages. Windows updates, components hidden by their installer (SystemComponent = 1) and child entries (ParentKeyName) are left
// out, like Windows' own list. "Last used" comes from UserAssist (Explorer's own launch counter, HKCU, read only) where it knows.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowUninstall
{
    public class InstalledApp
    {
        public string Id;                 // the Uninstall key (or "pkg:" + package full name)
        public string Name, Publisher, Version, InstallLocation, UninstallString, QuietUninstallString, DisplayIcon, ProductCode;
        public string Source;             // "HKLM 64-bit", "HKLM 32-bit", "HKCU", "Store"
        public bool IsMsi, IsStore, IsSystemPackage, NoRemove;
        public bool NoUninstaller;        // v1.2: no uninstall string at all ("Skip to leftovers" is all it offers)
        public long SizeBytes = -1;
        public DateTime? Installed, LastUsed;
        public string PackageFullName, PackageFamily;
        public bool IsHallow { get { return (Publisher ?? "") == "Hallow" && (Name ?? "").StartsWith("Hallow "); } }
        // the folders this app owns (for matching leftovers, orphans, and "never touch another app's folder")
        public List<string> Folders(EnvPaths env)
        {
            var l = new List<string>();
            // what it owns (removal has its own, stricter rules): never Windows, a drive, or one of the shared roots
            Action<string> add = p => { p = PathX.Norm(p); if (p != null && Safety.CheckOwned(p, env) && !l.Any(x => PathX.Same(x, p))) l.Add(p); };
            if (!string.IsNullOrWhiteSpace(InstallLocation)) add(InstallLocation);
            foreach (var cmd in new[] { DisplayIcon == null ? null : DisplayIcon.Split(',')[0], UninstallString })
            {
                if (string.IsNullOrWhiteSpace(cmd)) continue;
                var f = PathX.TargetFile(cmd, env); if (f == null) continue;
                var leaf = PathX.Leaf(f).ToLowerInvariant(); if (leaf == "msiexec.exe" || leaf == "msiexec") continue;
                var dir = PathX.Parent(f);
                // "...\X\uninstall\unins000.exe" -> X
                if (dir != null && Regex.IsMatch(PathX.Leaf(dir), "^(uninst(all)?|_?uninstaller?|bin|x64|x86)$", RegexOptions.IgnoreCase)) dir = PathX.Parent(dir);
                // never the Package Cache / Installer folders of setup engines
                if (dir != null && (dir.IndexOf(@"\Package Cache\", StringComparison.OrdinalIgnoreCase) >= 0 || dir.IndexOf(@"\Installer\", StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                add(dir);
            }
            return l;
        }
    }

    public static class Inventory
    {
        public static readonly string[] UninstallRoots = { Safety.UninstallKey64, Safety.UninstallKey32, Safety.UninstallKeyCU };
        static readonly Regex Guid = new Regex(@"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}");

        public static List<InstalledApp> Win32(IRegistry reg)
        {
            var list = new List<InstalledApp>();
            foreach (var root in UninstallRoots)
            {
                var src = root == Safety.UninstallKey64 ? "HKLM 64-bit" : root == Safety.UninstallKey32 ? "HKLM 32-bit" : "HKCU";
                foreach (var sub in reg.SubKeys(root))
                {
                    try { var a = Read(reg, root + "\\" + sub, sub, src); if (a != null) list.Add(a); } catch { }
                }
            }
            // the same product listed twice (some installers write both views): keep the first
            return list.GroupBy(a => (a.Name + "|" + a.Version + "|" + (a.InstallLocation ?? "")).ToLowerInvariant()).Select(g => g.First()).ToList();
        }
        static string S(IRegistry reg, string key, string name) { var v = reg.Get(key, name); var t = v == null ? null : v.Text; return string.IsNullOrWhiteSpace(t) ? null : t.Trim(); }
        static long N(IRegistry reg, string key, string name) { var v = reg.Get(key, name); if (v == null) return -1; if (v.Kind == RegKind.DWord || v.Kind == RegKind.QWord) return v.Num; long n; return long.TryParse(v.Text, out n) ? n : -1; }
        public static InstalledApp Read(IRegistry reg, string key, string sub, string source)
        {
            var name = S(reg, key, "DisplayName");
            if (name == null) return null;                                                  // no name: Windows doesn't list it either
            if (N(reg, key, "SystemComponent") == 1) return null;
            if (S(reg, key, "ParentKeyName") != null || S(reg, key, "ParentDisplayName") != null) return null;   // updates / child entries
            var rt = S(reg, key, "ReleaseType") ?? ""; if (Regex.IsMatch(rt, "update|hotfix", RegexOptions.IgnoreCase)) return null;
            if (Regex.IsMatch(sub, @"^KB\d{6,}$", RegexOptions.IgnoreCase)) return null;
            var a = new InstalledApp { Id = key, Name = name, Source = source, Publisher = S(reg, key, "Publisher"), Version = S(reg, key, "DisplayVersion"),
                InstallLocation = PathX.Norm(S(reg, key, "InstallLocation")), UninstallString = S(reg, key, "UninstallString"),
                QuietUninstallString = S(reg, key, "QuietUninstallString"), DisplayIcon = S(reg, key, "DisplayIcon") };
            a.NoRemove = N(reg, key, "NoRemove") == 1;
            var wi = N(reg, key, "WindowsInstaller") == 1;
            var gm = Guid.Match(sub);
            if (gm.Success && gm.Value.Length == sub.Length) a.ProductCode = gm.Value;
            if (a.UninstallString != null && Regex.IsMatch(a.UninstallString, @"msiexec", RegexOptions.IgnoreCase))
            {
                var m = Guid.Match(a.UninstallString); if (m.Success) a.ProductCode = a.ProductCode ?? m.Value;
                a.IsMsi = a.ProductCode != null;
            }
            if (wi && a.ProductCode != null) a.IsMsi = true;
            var kb = N(reg, key, "EstimatedSize"); if (kb > 0) a.SizeBytes = kb * 1024;
            a.Installed = ParseDate(S(reg, key, "InstallDate"));
            if (a.UninstallString == null && !a.IsMsi) { a.NoRemove = true; a.NoUninstaller = true; }   // nothing to run
            return a;
        }
        public static DateTime? ParseDate(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            DateTime t;
            foreach (var f in new[] { "yyyyMMdd", "yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy", "d.M.yyyy", "dd.MM.yyyy" })
                if (DateTime.TryParseExact(s.Trim(), f, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t.Year > 1990 && t <= DateTime.Now.AddDays(2)) return t;
            return null;
        }

        public static List<InstalledApp> Store(IPackages pkgs)
        {
            var l = new List<InstalledApp>();
            foreach (var p in pkgs.All())
            {
                if (p.IsFramework || p.IsResource) continue;
                var sys = string.Equals(p.SignatureKind, "System", StringComparison.OrdinalIgnoreCase);
                l.Add(new InstalledApp { Id = "pkg:" + p.FullName, Name = string.IsNullOrEmpty(p.DisplayName) ? Names.Pretty(p.Name) : p.DisplayName, Publisher = PublisherName(p.Publisher),
                    Version = p.Version, InstallLocation = PathX.Norm(p.InstallLocation), Source = "Store", IsStore = true, IsSystemPackage = sys, NoRemove = p.NonRemovable || sys,
                    PackageFullName = p.FullName, PackageFamily = p.FamilyName });
            }
            return l;
        }
        static string PublisherName(string cn) { if (cn == null) return null; var m = Regex.Match(cn, @"CN=([^,]+)"); return m.Success ? m.Groups[1].Value.Trim('"') : cn; }

        // ---- UserAssist: ROT13 value names, 72-byte data with the last run (FILETIME) at offset 60
        public const string UserAssist = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist";
        public static string Rot13(string s)
        {
            var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++)
            {
                var ch = c[i];
                if (ch >= 'a' && ch <= 'z') c[i] = (char)('a' + (ch - 'a' + 13) % 26);
                else if (ch >= 'A' && ch <= 'Z') c[i] = (char)('A' + (ch - 'A' + 13) % 26);
            }
            return new string(c);
        }
        static readonly Dictionary<string, Func<EnvPaths, string>> KnownFolders = new Dictionary<string, Func<EnvPaths, string>>(StringComparer.OrdinalIgnoreCase) {
            { "{6D809377-6AF0-444B-8957-A3773F02200E}", e => e.ProgramFiles }, { "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", e => e.ProgramFilesX86 },
            { "{F38BF404-1D43-42F2-9305-67DE0B28FC23}", e => e.Windows }, { "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", e => e.Windows + @"\System32" },
            { "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}", e => e.Windows + @"\SysWOW64" }, { "{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}", e => e.LocalAppData },
            { "{3EB685DB-65F9-4CF6-A03A-E3EF65729F3D}", e => e.AppData }, { "{62AB5D82-FDC1-4DC3-A9DD-070D1D495D97}", e => e.ProgramData },
            { "{5E6C858F-0E22-4760-9AFE-EA3317B67173}", e => e.UserProfile },
        };
        // path (or AppUserModelID) -> last run
        public static Dictionary<string, DateTime> LastRuns(IRegistry reg, EnvPaths env)
        {
            var d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in reg.SubKeys(UserAssist))
            {
                var key = UserAssist + "\\" + g + @"\Count";
                foreach (var n in reg.ValueNames(key))
                {
                    var v = reg.Get(key, n); if (v == null || v.Bin == null || v.Bin.Length < 68) continue;
                    long ft = BitConverter.ToInt64(v.Bin, 60); if (ft <= 0) continue;
                    DateTime t; try { t = DateTime.FromFileTimeUtc(ft).ToLocalTime(); } catch { continue; }
                    var name = Rot13(n);
                    var m = Regex.Match(name, @"^(\{[0-9A-Fa-f-]{36}\})\\(.*)$");
                    Func<EnvPaths, string> kf;
                    if (m.Success && KnownFolders.TryGetValue(m.Groups[1].Value, out kf) && kf(env) != null) name = Path.Combine(kf(env), m.Groups[2].Value);
                    DateTime old; if (!d.TryGetValue(name, out old) || old < t) d[name] = t;
                }
            }
            return d;
        }
        public static void ApplyLastUsed(List<InstalledApp> apps, Dictionary<string, DateTime> runs, EnvPaths env)
        {
            if (runs.Count == 0) return;
            var exes = runs.Where(r => r.Key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && PathX.LooksAbsolute(r.Key)).ToList();
            foreach (var a in apps)
            {
                DateTime? best = null;
                if (a.IsStore && a.PackageFamily != null)
                {
                    foreach (var r in runs) if (r.Key.StartsWith(a.PackageFamily + "!", StringComparison.OrdinalIgnoreCase) && (best == null || r.Value > best)) best = r.Value;
                }
                else
                {
                    var dirs = a.Folders(env);
                    foreach (var r in exes)
                    {
                        var leaf = PathX.Leaf(r.Key);
                        if (Regex.IsMatch(leaf, @"^(unins\d*|uninstall|setup|install|update|updater)\b", RegexOptions.IgnoreCase)) continue;
                        if (dirs.Any(dd => PathX.Inside(r.Key, dd)) && (best == null || r.Value > best)) best = r.Value;
                    }
                }
                a.LastUsed = best;
            }
        }

        // everything, in one go (sizes for apps without EstimatedSize are left unknown - nothing big is walked here)
        public static List<InstalledApp> All(Layers l, bool includeStore)
        {
            var apps = Win32(l.Reg);
            if (includeStore) { try { apps.AddRange(Store(l.Pkgs)); } catch { } }
            try { ApplyLastUsed(apps, LastRuns(l.Reg, l.Env), l.Env); } catch { }
            return apps;
        }
    }
}
