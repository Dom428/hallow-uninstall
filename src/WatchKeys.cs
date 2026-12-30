// Hallow Uninstall 1.7 - "Watch an install" also notes new settings keys under Software (yours, all users', and the 32-bit ones). Only the
// NAMES of the top two levels are read - Software\<Vendor> and Software\<Vendor>\<App> - never a value, and never what Windows, drivers and
// shared parts keep there (Safety's shared keys, and the noise list below: names that come and go by themselves).
// Later they are leftovers like the rest: checked again, backed up to a .reg first, and never ticked when "it's new" is the only sign.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowUninstall
{
    public static class WatchKeys
    {
        public const string Prefix = "keys:";
        const string TooMany = @"\*"; public const int MaxSubs = 300;   // a key with more than this under it is only noted itself
        // the 32-bit one before the one it is in
        public static readonly string[] Roots = { @"HKCU\Software", @"HKLM\SOFTWARE\WOW6432Node", @"HKLM\SOFTWARE" };
        static readonly StringComparer IC = StringComparer.OrdinalIgnoreCase;
        // shared by many programs, or made by Windows, drivers and toolkits at any time
        static readonly HashSet<string> Noise = new HashSet<string>(IC) {
            "ActiveMovie", "AppDataLow", "Active Setup", "AppEvents", "Netscape", "IM Providers", "SyncEngines", "Setup", "Volatile", "SecureBoot", "DeviceDisplayObjects", "MozillaPlugins", "Caphyon", "InstallShield", "InstalledOptions",
            "Local AppWizard-Generated Applications", "JavaSoft", "JreMetrics", "Macromedia", "Trolltech", "QtProject", "Chromium", "CrashReporter", "Crashpad", "Sysinternals", "Python", "OpenSSH", "WinRAR SFX", "NVIDIA", "Realtek Semiconductor Corp.",
            "AMD Log Utility", "Dolby", "DTS", "Waves Audio", "Nahimic", "SonicFocus", "SRS Labs", "Synaptics", "ThinPrint", "Hallow" };
        public static bool IsNoise(string name) { return string.IsNullOrEmpty(name) || Noise.Contains(name) || Safety.IsSharedName(name); }

        // throws when the root can't be read (or isn't there): then nothing in it can look new
        public static IEnumerable<string> Take(IRegistry reg, string root)
        {
            var top = reg.SubKeys(root); if (top.Count == 0) throw new InvalidOperationException("no keys");
            var r = new List<string>();
            foreach (var s in top)
            {
                var k = root + "\\" + s; if (IsNoise(s) || Safety.CheckKey(k) != null) continue;
                r.Add(k); var subs = reg.SubKeys(k);
                if (subs.Count > MaxSubs) r.Add(k + TooMany); else r.AddRange(subs.Where(x => !IsNoise(x) && Safety.CheckKey(k + "\\" + x) == null).Select(x => k + "\\" + x));
            }
            return r;
        }
        // what's new in one root; a key whose sub-keys weren't counted on either side has no "new" ones
        public static IEnumerable<WatchItem> New(WatchSnap before, WatchSnap after, string area, IEnumerable<string> fresh)
        {
            var skip = new HashSet<string>(before.Areas[area].Concat(after.Areas[area]).Where(x => x.EndsWith(TooMany, StringComparison.Ordinal)).Select(x => x.Substring(0, x.Length - TooMany.Length)), IC);
            return fresh.Where(k => !k.EndsWith(TooMany, StringComparison.Ordinal) && Safety.CheckKey(k) == null && !skip.Contains(Parent(k))).Select(k => new WatchItem { Kind = "key", Target = k });
        }
        static string Parent(string k) { return k.Substring(0, k.LastIndexOf('\\')); }
        // without the ones that lie inside another noted one (they go with it)
        public static List<string> Top(IEnumerable<WatchItem> items)
        {
            var keys = items.Where(i => i.Kind == "key").Select(i => i.Target).ToList(); var all = new HashSet<string>(keys, IC);
            return keys.Where(k => !all.Contains(Parent(k))).ToList();
        }
        public static string Names(IList<string> top) { return top.Count == 0 ? "" : " New settings " + (top.Count == 1 ? "key: " : "keys: ") + string.Join(", ", top.Take(4)) + (top.Count > 4 ? " and " + (top.Count - 4) + " more" : "") + "."; }
    }

    public static partial class Scanner
    {
        // a noted settings key that's still there and that nothing says is another app's; since: how many keys were made in it later
        static Finding WatchedKey(Layers l, InstalledApp app, IList<InstalledApp> others, ScanResult r, WatchRecord rec, string target, Func<string, bool> nameOfOther, out int since)
        {
            since = 0; var k = target.TrimEnd('\\'); var root = WatchKeys.Roots.FirstOrDefault(x => k.StartsWith(x + "\\", IC)); if (root == null) return null;
            var p = k.Substring(root.Length + 1).Split('\\'); if (p.Length > 2 || p.Any(WatchKeys.IsNoise) || Safety.CheckKey(k) != null || !l.Reg.KeyExists(k)) return null;
            var vendor = Names.PublisherCore(p[0]); var own = Names.PublisherCore(app.Publisher); var ours = own.Length >= 3 && vendor == own;
            var theirs = vendor.Length >= 2 && others.Any(o => Names.PublisherCore(o.Publisher) == vendor);
            if (nameOfOther(p[0]) && !ours) return null;
            if (p.Length == 2 && (nameOfOther(p[1]) || (theirs && !ours))) return null;
            if (!r.All.Any(x => x.Kind == FindKind.Key && x.Target.TrimEnd('\\').Equals(k, IC)) && r.All.Any(x => x.Kind == FindKind.Key && k.StartsWith(x.Target.TrimEnd('\\') + "\\", IC))) return null;   // the key it's in is already there
            if (p.Length == 1)
            {
                var subs = l.Reg.SubKeys(k); if (theirs || subs.Any(nameOfOther)) return null;   // another app lives in it: only its own part is offered
                since = subs.Count(s => !WatchKeys.IsNoise(s) && !rec.Items.Any(i => i.Kind == "key" && i.Target.Equals(k + "\\" + s, IC)));
            }
            return KeyFinding(k, Conf.Medium, null);
        }
    }
}
