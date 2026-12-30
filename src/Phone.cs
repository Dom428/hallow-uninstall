// Hallow Uninstall 1.6 - cleaning up an Android phone over USB: the rules and the reading of what adb says (pure, no window, no process).
// - Only the commands in AdbCmd exist: fixed words plus a checked package name and serial. No shell text is ever built from what a phone says.
// - Apps you installed can be removed. BUILT-IN APPS CAN ONLY BE TURNED OFF (pm disable-user, undone with pm enable): "uninstalling" one
//   only rolls it back to its factory version, and a factory-fresh carrier app manager starts installing junk again.
// - A built-in app is only offered when it is on Hallow's list of ones a phone runs fine without; everything else built in stays locked.
// - What can't be read isn't guessed: without knowing the home screen, keyboard, default apps and device admins, nothing can be removed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowUninstall
{
    // ================================================================ the only adb commands there are
    public sealed class AdbCmd
    {
        public readonly string Serial, Package; public readonly bool Changes; public readonly int TimeoutMs;
        readonly string[] words;
        AdbCmd(string serial, string package, bool changes, int timeoutMs, params string[] w) { Serial = serial; Package = package; Changes = changes; TimeoutMs = timeoutMs; words = w; }

        // \z, not $: "$" would let a line break at the end through
        static readonly Regex PkgRx = new Regex(@"\A[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+\z", RegexOptions.CultureInvariant);
        static readonly Regex SerialRx = new Regex(@"\A[A-Za-z0-9][A-Za-z0-9._:\-]*\z", RegexOptions.CultureInvariant);
        static readonly Regex WordRx = new Regex(@"\A[A-Za-z0-9._:\-]+\z", RegexOptions.CultureInvariant);
        public static bool ValidPackage(string p) { return p != null && p.Length <= 255 && PkgRx.IsMatch(p); }
        public static bool ValidSerial(string s) { return s != null && s.Length <= 128 && SerialRx.IsMatch(s); }

        static AdbCmd Shell(string serial, string package, bool changes, int ms, params string[] w)
        {
            if (!ValidSerial(serial)) throw new ArgumentException("not a phone's serial");
            if (changes && !ValidPackage(package)) throw new ArgumentException("not a package name");
            return new AdbCmd(serial, package, changes, ms, new[] { "-s", serial, "shell" }.Concat(w).ToArray());
        }
        public static AdbCmd Devices() { return new AdbCmd(null, null, false, 20000, "devices", "-l"); }
        public static AdbCmd UserApps(string s) { return Shell(s, null, false, 30000, "pm", "list", "packages", "--user", "0", "-3", "-i"); }
        public static AdbCmd SystemApps(string s) { return Shell(s, null, false, 30000, "pm", "list", "packages", "--user", "0", "-s"); }
        public static AdbCmd OffApps(string s) { return Shell(s, null, false, 30000, "pm", "list", "packages", "--user", "0", "-d"); }
        public static AdbCmd Usage(string s) { return Shell(s, null, false, 60000, "dumpsys", "usagestats"); }
        public static AdbCmd Home(string s) { return Shell(s, null, false, 20000, "cmd", "package", "resolve-activity", "--brief", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME"); }
        public static AdbCmd Setting(string s, string name)
        {
            if (!new[] { "default_input_method", "sms_default_application", "dialer_default_application", "enabled_accessibility_services" }.Contains(name)) throw new ArgumentException("not a setting Hallow reads");
            return Shell(s, null, false, 20000, "settings", "get", "secure", name);
        }
        public static AdbCmd Roles(string s) { return Shell(s, null, false, 30000, "dumpsys", "role"); }
        public static AdbCmd Admins(string s) { return Shell(s, null, false, 30000, "dumpsys", "device_policy"); }
        // --user 0: the phone's main user only - a copy in Secure Folder or a work profile keeps its own data
        public static AdbCmd Uninstall(string s, string pkg) { return Shell(s, pkg, true, 90000, "pm", "uninstall", "--user", "0", pkg); }
        public static AdbCmd TurnOff(string s, string pkg) { return Shell(s, pkg, true, 45000, "pm", "disable-user", "--user", "0", pkg); }
        public static AdbCmd TurnOn(string s, string pkg) { return Shell(s, pkg, true, 45000, "pm", "enable", "--user", "0", pkg); }

        // v1.7: every package the phone still has, also ones only another profile uses; and "give it to the main user again" (Android 8 and newer)
        public static AdbCmd Known(string s) { return Shell(s, null, false, 30000, "pm", "list", "packages", "--user", "0", "-u"); }
        public static AdbCmd InstallExisting(string s, string pkg) { return Shell(s, pkg, true, 90000, "cmd", "package", "install-existing", "--user", "0", pkg); }

        public string CommandLine
        {
            get
            {
                if (words.Any(w => !WordRx.IsMatch(w))) throw new InvalidOperationException("a word that can't go into a command");
                return string.Join(" ", words);
            }
        }
        public override string ToString() { return CommandLine; }
    }

    public class AdbResult
    {
        public int Code; public string Out = "", Err = "", StartError; public bool TimedOut;
        public bool Complete = true;   // false: the output may have been cut short
        public bool Ok { get { return StartError == null && !TimedOut && Complete && Code == 0; } }
        public string All { get { return ((Out ?? "") + "\n" + (Err ?? "")).Trim(); } }
    }
    // everything that touches adb goes through this: the real one starts adb.exe, the fake one is a made-up phone (tests, --snap)
    public interface IAdb
    {
        string Find(string chosen);             // the adb.exe to use, or null
        string Clash(string exe);               // why this adb.exe shouldn't be started now (it would stop another tool's adb), or null
        AdbResult Run(string exe, AdbCmd cmd);
    }
    // where an adb.exe may already be: the one you chose, PATH, Android Studio's SDK, a hand-made SDK folder. Nothing is downloaded.
    public static class AdbFinder
    {
        public static bool Usable(string p) { return p != null && Regex.IsMatch(p, @"\A[A-Za-z]:\\[^""<>|*?\r\n]*\\adb\.exe\z", RegexOptions.IgnoreCase) && !p.Contains(@"\..\") && !p.Contains(@"\.\"); }
        public static List<string> Candidates(string chosen, string path, string localAppData, string userProfile)
        {
            var r = new List<string>();
            if (!string.IsNullOrWhiteSpace(chosen)) r.Add(chosen.Trim().Trim('"'));
            foreach (var d in (path ?? "").Split(';')) { var x = d.Trim().Trim('"').TrimEnd('\\'); if (x.Length > 2) r.Add(x + @"\adb.exe"); }
            if (!string.IsNullOrEmpty(localAppData)) r.Add(localAppData.TrimEnd('\\') + @"\Android\Sdk\platform-tools\adb.exe");
            if (!string.IsNullOrEmpty(userProfile)) r.Add(userProfile.TrimEnd('\\') + @"\Android\sdk\platform-tools\adb.exe");
            return r.Where(Usable).Distinct(StringComparer.OrdinalIgnoreCase).ToList();   // full local paths only: never "wherever the current folder is"
        }
        public static string Pick(IEnumerable<string> candidates, Func<string, bool> exists) { return candidates.FirstOrDefault(exists); }
    }

    // ================================================================ what adb says
    public class PhoneDevice
    {
        public string Serial, State, Model;
        public bool Ready { get { return State == "device"; } }
        public bool Emulator { get { return Serial != null && Serial.StartsWith("emulator-", StringComparison.Ordinal); } }
        public string Title { get { return string.IsNullOrEmpty(Model) ? (Emulator ? "Android emulator" : "Android phone") : Model; } }
    }
    public class PhoneUsage
    {
        public DateTime? From;   // since when the phone kept count; null = it didn't say in a way Hallow can read
        public readonly Dictionary<string, DateTime> Last = new Dictionary<string, DateTime>(StringComparer.Ordinal);
    }
    public class PhoneListed { public string Package, Installer; }

    public static class PhoneParse
    {
        static IEnumerable<string> Lines(string s) { return (s ?? "").Split('\n').Select(x => x.Trim('\r', ' ', '\t')); }

        // "adb devices -l": after the "List of devices attached" line, one per line: serial, state, then key:value words
        public static List<PhoneDevice> Devices(string text)
        {
            var r = new List<PhoneDevice>(); bool on = false;
            foreach (var l in Lines(text))
            {
                if (l.StartsWith("List of devices", StringComparison.Ordinal)) { on = true; continue; }
                if (!on || l.Length == 0 || l[0] == '*') continue;
                var w = l.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (w.Length < 2 || !AdbCmd.ValidSerial(w[0])) continue;
                var state = w[1] == "no" ? "no permissions" : w[1];
                var model = w.Skip(2).FirstOrDefault(x => x.StartsWith("model:", StringComparison.Ordinal));
                r.Add(new PhoneDevice { Serial = w[0], State = state, Model = model == null ? null : Regex.Replace(model.Substring(6).Replace('_', ' '), @"[^\w \-+.()]", "") });
            }
            return r;
        }
        // "package:com.x  installer=com.y"; null = this isn't a package list (an error text) - never "no apps"
        public static List<PhoneListed> Packages(string text)
        {
            var r = new List<PhoneListed>(); var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var l in Lines(text))
            {
                if (l.Length == 0) continue;
                if (!l.StartsWith("package:", StringComparison.Ordinal)) { if (Regex.IsMatch(l, "exception|error|failure|not found|can't find", RegexOptions.IgnoreCase)) return null; continue; }
                var w = l.Substring(8).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); if (w.Length == 0 || !seen.Add(w[0])) continue;
                var ins = w.Skip(1).FirstOrDefault(x => x.StartsWith("installer=", StringComparison.Ordinal));
                var who = ins == null ? null : ins.Substring(10);
                r.Add(new PhoneListed { Package = w[0], Installer = string.IsNullOrEmpty(who) || who == "null" ? null : who });
            }
            return r;
        }
        // dumpsys usagestats, the main user's part: per package the newest lastTimeUsed; the period from its timeRange lines
        public static PhoneUsage Usage(string text, DateTime now)
        {
            var u = new PhoneUsage(); var ranges = new List<string>(); int user = 0;
            foreach (var l in Lines(text))
            {
                var m = Regex.Match(l, @"\Auser=([0-9]+)\b"); if (m.Success) { int.TryParse(m.Groups[1].Value, out user); continue; }
                if (user != 0) continue;
                m = Regex.Match(l, "timeRange=\"([^\"]*)\""); if (m.Success) { ranges.Add(m.Groups[1].Value); continue; }
                m = Regex.Match(l, @"\bpackage=([A-Za-z0-9_.]+)"); if (!m.Success) continue;
                var t = Regex.Match(l, "\\blastTimeUsed=\"?([0-9]{4}-[0-9]{2}-[0-9]{2})(?:[ T]([0-9]{2}:[0-9]{2}:[0-9]{2}))?"); if (!t.Success) continue;
                DateTime d; if (!DateTime.TryParseExact(t.Groups[1].Value + " " + (t.Groups[2].Success ? t.Groups[2].Value : "00:00:00"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if (d.Year < 2008) continue;   // "1969-12-31" / "1970-01-01": no record, not a date
                var p = m.Groups[1].Value; DateTime old; if (!u.Last.TryGetValue(p, out old) || d > old) u.Last[p] = d;
            }
            u.From = PeriodStart(ranges, now);
            return u;
        }
        // The dates are written the way the phone's language does: 12/25/2026, 25/12/2026, 25.12.26, 2026-12-25. Where day and month can't be
        // told apart, the LATER start is used - "not opened since" then says less than it could, never more.
        public static DateTime? PeriodStart(IList<string> ranges, DateTime now)
        {
            var found = new List<DateTime>();
            foreach (var dayFirst in new[] { false, true })
            {
                var starts = new List<DateTime>(); bool ok = ranges.Count > 0;
                foreach (var r in ranges)
                {
                    var ms = Regex.Matches(r, @"(?<![0-9:])([0-9]{1,4})[^0-9A-Za-z:]{1,3}([0-9]{1,2})[^0-9A-Za-z:]{1,3}([0-9]{2,4})(?![0-9:])");
                    DateTime a, b; if (ms.Count == 0 || !Date(ms[0], dayFirst, out a) || a > now.AddDays(1)) { ok = false; break; }
                    if (ms.Count > 1 && (!Date(ms[1], dayFirst, out b) || b < a || b > now.AddDays(2))) { ok = false; break; }
                    starts.Add(a);
                }
                if (ok) found.Add(starts.Min());
            }
            if (found.Count == 0) return null;
            var f = found.Max(); return f.Year < 2008 ? (DateTime?)null : f;
        }
        static bool Date(Match m, bool dayFirst, out DateTime d)
        {
            d = DateTime.MinValue; int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value), c = int.Parse(m.Groups[3].Value), y, mo, day;
            if (a > 999) { y = a; mo = b; day = c; } else { y = c < 100 ? 2000 + c : c; mo = dayFirst ? b : a; day = dayFirst ? a : b; }
            if (y < 1900 || y > 9000 || mo < 1 || mo > 12 || day < 1 || day > DateTime.DaysInMonth(y, mo)) return false;
            d = new DateTime(y, mo, day); return true;
        }
        // "com.x/.Activity" (the last such line); null = none, or Android's own "which one?" chooser
        public static string Component(string text)
        {
            var l = Lines(text).LastOrDefault(x => Regex.IsMatch(x, @"\A[A-Za-z0-9_.]+/[A-Za-z0-9_.$]+\z")); if (l == null) return null;
            var p = l.Substring(0, l.IndexOf('/')); return AdbCmd.ValidPackage(p) ? p : null;
        }
        // a settings value: "null" and an empty answer = not set; "com.x/.Service:com.y/.Z" = several
        public static List<string> SettingPackages(string text)
        {
            var v = (text ?? "").Trim(); if (v.Length == 0 || v == "null") return new List<string>();
            return v.Split(':').Select(x => x.Trim()).Select(x => x.IndexOf('/') > 0 ? x.Substring(0, x.IndexOf('/')) : x).Where(AdbCmd.ValidPackage).Distinct().ToList();
        }
        // dumpsys role: name=android.app.role.X, then holders=com.y or holders=[ / com.y / com.z / ]; package -> role. null = not a role list
        public static Dictionary<string, string> Roles(string text)
        {
            var r = new Dictionary<string, string>(StringComparer.Ordinal); string role = null; bool any = false, list = false;
            foreach (var l in Lines(text))
            {
                var m = Regex.Match(l, @"\Aname=(\S+)\z"); if (m.Success) { role = m.Groups[1].Value; list = false; any = any || role.StartsWith("android.app.role.", StringComparison.Ordinal); continue; }
                if (role == null) continue;
                if (l.StartsWith("holders=", StringComparison.Ordinal)) { var v = l.Substring(8); list = v.StartsWith("[", StringComparison.Ordinal) && !v.EndsWith("]", StringComparison.Ordinal); foreach (var p in v.Trim('[', ']').Split(',', ' ')) AddRole(r, p, role); continue; }
                if (list) { if (l.StartsWith("]", StringComparison.Ordinal)) { list = false; continue; } AddRole(r, l.Trim(','), role); }
            }
            return any ? r : null;
        }
        static void AddRole(Dictionary<string, string> r, string p, string role) { if (AdbCmd.ValidPackage(p) && !r.ContainsKey(p)) r[p] = role; }
        // dumpsys device_policy: every app named there as a component counts (admins, device / profile owners). null = not that dump
        public static HashSet<string> Admins(string text)
        {
            if (!Regex.IsMatch(text ?? "", "device ?(admin|policy)", RegexOptions.IgnoreCase) || Regex.IsMatch(text, @"\A\s*(Can't find service|Permission Denial)", RegexOptions.IgnoreCase)) return null;
            var r = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in Regex.Matches(text, @"(?<![A-Za-z0-9_./])([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/\.?[A-Za-z]")) r.Add(m.Groups[1].Value);
            return r;
        }
    }

    // ================================================================ the list
    public class PhoneApp
    {
        public string Package, Name, Installer;   // Name null = not in Hallow's table: the package name is shown
        public bool System, Off;
        public DateTime? LastUsed;
        public string Bloat, Care;                // why it's called bloatware; "money" / "logins" / "codes" / "work"
        public string Locked;                     // why it's never offered (null = it can be)
        public string Title { get { return Name ?? Package; } }
        public string Do { get { return Locked != null ? null : System ? (Off ? null : PhoneDo.TurnOff) : PhoneDo.Remove; } }
        public bool CanTurnOn { get { return Off && AdbCmd.ValidPackage(Package); } }
    }
    public static class PhoneDo { public const string Remove = "remove", TurnOff = "off", TurnOn = "on", Install = "existing"; }   // v1.7 Install: an app the phone still has, back for its main user

    // what must never go: package -> why. Missing = what couldn't be read (then nothing may be removed)
    public class PhoneDefaults
    {
        public readonly Dictionary<string, string> Why = new Dictionary<string, string>(StringComparer.Ordinal);
        public readonly List<string> Missing = new List<string>();
        public void Add(string p, string why) { if (p != null && !Why.ContainsKey(p)) Why[p] = why; }
    }
    public class PhoneScan
    {
        public PhoneDevice Device; public List<PhoneApp> Apps = new List<PhoneApp>(); public PhoneDefaults Defaults = new PhoneDefaults();
        public DateTime? UsageFrom; public bool UsageRead; public string Problem;   // Problem: the list couldn't be read at all
        public string ReadOnly { get { return Defaults.Missing.Count == 0 ? null : "Hallow couldn't read " + string.Join(" or ", Defaults.Missing) + " from this phone, so nothing can be removed or turned off here - only looked at."; } }
        public HashSet<string> Packages { get { return new HashSet<string>(Apps.Select(a => a.Package), StringComparer.Ordinal); } }
        public PhoneApp Get(string p) { return Apps.FirstOrDefault(a => a.Package == p); }
    }

    public static class PhoneRules
    {
        public const int LongDays = 90;
        // null = may be offered (removed if you installed it, turned off if it's built in)
        public static string Lock(string package, bool system, PhoneDefaults d)
        {
            if (!AdbCmd.ValidPackage(package)) return "its name isn't one Hallow can pass on safely";
            if (PhoneTable.IsHallow(package)) return "one of your Hallow apps";
            string w; if (d.Why.TryGetValue(package, out w)) return w;
            if (PhoneTable.IsCritical(package)) return "the phone needs it";
            if (system) { var k = PhoneTable.Get(package); if (k == null || !k.MayTurnOff) return "part of the phone - not on Hallow's list of built-in apps that are safe to turn off"; }
            return null;
        }
        // "Not opened in a long time": last opened over 90 days ago, or no record in at least 90 days of counting
        public static bool LongUnused(PhoneApp a, PhoneScan s, DateTime now)
        {
            if (!s.UsageRead) return false;
            if (a.LastUsed.HasValue) return (now - a.LastUsed.Value).TotalDays > LongDays;
            return s.UsageFrom.HasValue && (now - s.UsageFrom.Value).TotalDays > LongDays;
        }
        public static string LastText(PhoneApp a, PhoneScan s)
        {
            if (a.LastUsed.HasValue) return Fmt.Ago(a.LastUsed);
            return s.UsageRead && s.UsageFrom.HasValue ? "not since " + Fmt.Date(s.UsageFrom) : "no record";
        }
        public static string LastTip(PhoneApp a, PhoneScan s)
        {
            if (a.LastUsed.HasValue) return "Last opened " + Fmt.Date(a.LastUsed) + ", as the phone counted it";
            if (!s.UsageRead) return "The phone's own usage record couldn't be read";
            return s.UsageFrom.HasValue ? "Not opened since " + Fmt.Date(s.UsageFrom) + " - that's how far back the phone's record goes. An app installed since then and not opened yet looks the same." : "The phone has no record of it, and Hallow couldn't read how far back the record goes";
        }
        public static string RoleText(string role)
        {
            switch (role)
            {
                case "android.app.role.HOME": return "your home screen";
                case "android.app.role.DIALER": return "your phone app - it makes and takes calls";
                case "android.app.role.SMS": return "your messages app";
                case "android.app.role.BROWSER": return "your default browser - choose another one on the phone first";
                case "android.app.role.ASSISTANT": return "your default assistant - choose another one on the phone first";
                case "android.app.role.CALL_SCREENING": return "your caller ID and spam app - choose another one on the phone first";
                case "android.app.role.EMERGENCY": return "your emergency app";
                case "android.app.role.WALLET": return "your default wallet - choose another one on the phone first";
            }
            return "it's set as a default app or has a special role on this phone";
        }
    }

    // ================================================================ reading a phone (read only)
    public class PhoneReader
    {
        readonly IAdb adb; readonly string exe;
        public PhoneReader(IAdb a, string e) { adb = a; exe = e; }
        public AdbResult Run(AdbCmd c) { try { return adb.Run(exe, c) ?? new AdbResult { StartError = "no answer" }; } catch (Exception e) { return new AdbResult { StartError = e.Message }; } }

        // what's plugged in; error = adb itself didn't work
        public List<PhoneDevice> Devices(out string error)
        {
            error = null; var r = Run(AdbCmd.Devices());
            if (r.StartError != null) { error = "adb.exe didn't start: " + Crash.NoPaths(r.StartError); return new List<PhoneDevice>(); }
            if (r.TimedOut) { error = "adb didn't answer in time. Unplug the phone, plug it in again and look again."; return new List<PhoneDevice>(); }
            var l = PhoneParse.Devices(r.Out);
            if (l.Count == 0 && r.Code != 0) error = "adb reported a problem: " + PhoneWords.First(r.All);
            return l;
        }
        // the three package lists; null = couldn't be read (never an empty phone)
        public List<PhoneApp> Lists(string serial, out string error)
        {
            error = null;
            var u = Run(AdbCmd.UserApps(serial)); var s = Run(AdbCmd.SystemApps(serial)); var d = Run(AdbCmd.OffApps(serial));
            foreach (var r in new[] { u, s, d }) if (!r.Ok) { error = PhoneWords.Problem(r); return null; }
            var user = PhoneParse.Packages(u.Out); var sys = PhoneParse.Packages(s.Out); var off = PhoneParse.Packages(d.Out);
            if (user == null || sys == null || off == null || sys.Count == 0) { error = "the phone's list of apps came back in a form Hallow doesn't know"; return null; }   // every phone has built-in apps
            var offSet = new HashSet<string>(off.Select(x => x.Package), StringComparer.Ordinal); var sysSet = new HashSet<string>(sys.Select(x => x.Package), StringComparer.Ordinal);
            var list = sys.Select(x => new PhoneApp { Package = x.Package, System = true }).Concat(user.Where(x => !sysSet.Contains(x.Package)).Select(x => new PhoneApp { Package = x.Package, Installer = x.Installer })).ToList();
            foreach (var a in list) { a.Off = offSet.Contains(a.Package); a.Name = PhoneTable.Name(a.Package); }
            return list;
        }
        public PhoneDefaults Defaults(string serial)
        {
            var d = new PhoneDefaults();
            var roles = Good(AdbCmd.Roles(serial)); var rl = roles == null ? null : PhoneParse.Roles(roles);
            if (rl != null) foreach (var x in rl) d.Add(x.Key, PhoneRules.RoleText(x.Value));
            var home = Good(AdbCmd.Home(serial)); var hp = home == null ? null : PhoneParse.Component(home);
            if (hp != null) d.Add(hp, "your home screen"); else if (rl == null || !rl.ContainsValue("android.app.role.HOME")) d.Missing.Add("which app is your home screen");
            var kb = Good(AdbCmd.Setting(serial, "default_input_method")); var kp = kb == null ? new List<string>() : PhoneParse.SettingPackages(kb);
            foreach (var p in kp) d.Add(p, "your keyboard"); if (kp.Count == 0) d.Missing.Add("which app is your keyboard");
            if (rl == null)   // Android 9 and older have no roles
            {
                var sms = Good(AdbCmd.Setting(serial, "sms_default_application")); var dial = Good(AdbCmd.Setting(serial, "dialer_default_application"));
                var sp = PhoneParse.SettingPackages(sms); var dp = PhoneParse.SettingPackages(dial);
                foreach (var p in sp) d.Add(p, "your messages app"); foreach (var p in dp) d.Add(p, "your phone app - it makes and takes calls");
                if (sp.Count == 0 || dp.Count == 0) d.Missing.Add("your default phone and messages apps");
            }
            var adm = Good(AdbCmd.Admins(serial)); var al = adm == null ? null : PhoneParse.Admins(adm);
            if (al == null) d.Missing.Add("which apps are device admins"); else foreach (var p in al) d.Add(p, "a device admin app - switch that off on the phone first (Settings > Security)");
            var acc = Good(AdbCmd.Setting(serial, "enabled_accessibility_services"));
            if (acc == null) d.Missing.Add("which accessibility apps are on"); else foreach (var p in PhoneParse.SettingPackages(acc)) d.Add(p, "an accessibility app that's switched on");
            return d;
        }
        // v1.7: what the phone still has, for any profile; null = couldn't be read
        public HashSet<string> Known(string serial)
        {
            var t = Good(AdbCmd.Known(serial)); var l = t == null ? null : PhoneParse.Packages(t);
            return l == null || l.Count == 0 ? null : new HashSet<string>(l.Select(x => x.Package), StringComparer.Ordinal);
        }
        string Good(AdbCmd c) { var r = Run(c); return r.Ok ? r.Out : null; }

        public PhoneScan Scan(PhoneDevice dev, DateTime now)
        {
            var s = new PhoneScan { Device = dev }; string err;
            var apps = Lists(dev.Serial, out err); if (apps == null) { s.Problem = err; return s; }
            s.Defaults = Defaults(dev.Serial);
            var ur = Run(AdbCmd.Usage(dev.Serial)); PhoneUsage u = null;
            if (ur.Ok && ur.Out.IndexOf("package=", StringComparison.Ordinal) >= 0) { u = PhoneParse.Usage(ur.Out, now); s.UsageRead = true; s.UsageFrom = u.From; }
            s.Apps = apps; Finish(s, u);
            return s;
        }
        public static void Finish(PhoneScan s, PhoneUsage u)
        {
            foreach (var a in s.Apps)
            {
                DateTime t; if (u != null && u.Last.TryGetValue(a.Package, out t)) a.LastUsed = t;
                a.Bloat = PhoneTable.BloatOf(a.Package, a.Installer); a.Care = PhoneTable.CareOf(a.Package);
                a.Locked = PhoneRules.Lock(a.Package, a.System, s.Defaults);
            }
        }
    }

    // ================================================================ removing / turning off / turning on, one at a time
    public class PhoneStep
    {
        public string Package, Name, Do, State = "waiting", Message;   // waiting | running | ok | failed | unsure | notdone
        public string Title { get { return Name ?? Package; } }
        public string When, Installer, Left; public bool Already;   // v1.7, for History: when it was done (UTC), who had installed it, does the phone still have a removed app ("yes" / "no" / null); Already: nothing to do, it was so
    }
    public class PhoneRun
    {
        public List<PhoneStep> Steps = new List<PhoneStep>(); public HashSet<string> Before = new HashSet<string>(StringComparer.Ordinal);
        public List<PhoneListed> Appeared = new List<PhoneListed>(); public string Problem, Phone; public bool Compared; public string HistoryId; public DateTime Started; public DateTime? Checked;
        public int Count(string what, string state) { return Steps.Count(s => s.Do == what && s.State == state); }
        public bool Clean { get { return Problem == null && Appeared.Count == 0 && Steps.All(s => s.State == "ok"); } }
    }
    public class PhoneRunner
    {
        readonly PhoneReader reader; readonly string serial;
        public PhoneRunner(IAdb adb, string exe, string s) { reader = new PhoneReader(adb, exe); serial = s; }

        public void Go(PhoneRun run, Func<bool> stop, Action progress)
        {
            Action tell = () => { if (progress != null) progress(); };
            Action<string> rest = why => { foreach (var s in run.Steps.Where(x => x.State == "waiting")) { s.State = "notdone"; s.Message = why; } };
            string err; var now = reader.Lists(serial, out err);
            if (now == null) { run.Problem = "Nothing was changed: " + err + "."; rest("Not done."); tell(); return; }
            var needsLocks = run.Steps.Any(s => s.Do != PhoneDo.TurnOn && s.Do != PhoneDo.Install); var def = needsLocks ? reader.Defaults(serial) : new PhoneDefaults();   // read again: a default may have changed since the list was drawn
            if (def.Missing.Count > 0) { run.Problem = "Nothing was changed: Hallow couldn't read " + string.Join(" or ", def.Missing) + " from the phone."; rest("Not done."); tell(); return; }
            foreach (var a in now) run.Before.Add(a.Package);
            foreach (var s in run.Steps)
            {
                if (stop != null && stop()) { rest("Not done - you stopped."); break; }
                var a = now.FirstOrDefault(x => x.Package == s.Package);
                if (a != null) s.Installer = a.Installer;
                if (s.Do == PhoneDo.Install && a == null) { var has = reader.Known(serial); if (has != null && !has.Contains(s.Package)) s.Left = "no"; }
                var no = Refuse(s, a, def); if (no != null) { s.State = "failed"; s.Message = "Left alone: " + no + "."; tell(); continue; }
                s.State = "running"; s.When = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture); tell();
                var r = reader.Run(s.Do == PhoneDo.Remove ? AdbCmd.Uninstall(serial, s.Package) : s.Do == PhoneDo.TurnOff ? AdbCmd.TurnOff(serial, s.Package) : s.Do == PhoneDo.Install ? AdbCmd.InstallExisting(serial, s.Package) : AdbCmd.TurnOn(serial, s.Package));
                var after = reader.Lists(serial, out err);   // what the phone says now counts, not what the command printed
                if (after == null)
                {
                    s.State = "unsure"; s.Message = "The phone stopped answering, so Hallow can't tell whether this one went through. Look on the phone.";
                    run.Compared = false; run.Problem = "The phone stopped answering (" + err + "). Nothing more was done."; rest("Not done - the phone stopped answering."); tell(); return;
                }
                now = after; Compare(run, now);
                var b = now.FirstOrDefault(x => x.Package == s.Package);
                var done = s.Do == PhoneDo.Remove ? b == null : s.Do == PhoneDo.Install ? b != null : b != null && b.Off == (s.Do == PhoneDo.TurnOff);
                s.State = done ? "ok" : "failed";
                s.Message = done ? (s.Do == PhoneDo.Remove ? "Removed." : s.Do == PhoneDo.TurnOff ? "Turned off." : s.Do == PhoneDo.Install ? "Put back." : "Turned on.") : PhoneWords.Failed(r);
                tell();
            }
            Compare(run, now);
            var gone = run.Steps.Where(s => s.Do == PhoneDo.Remove && s.State == "ok").ToList();   // v1.7: can they come back? Only what the phone still has
            if (gone.Count > 0) { var has = reader.Known(serial); foreach (var s in gone) s.Left = has == null ? null : has.Contains(s.Package) ? "yes" : "no"; }
            tell();
        }
        static string Refuse(PhoneStep s, PhoneApp a, PhoneDefaults d)
        {
            if (s.Do == PhoneDo.Install)
            {
                if (a != null) { s.Already = true; return "it's already on the phone"; }
                return !AdbCmd.ValidPackage(s.Package) ? "its name isn't one Hallow can pass on safely" : s.Left == "no" ? "Android deleted the app, so it can't be put back from here. Install it again from its store" : null;
            }
            if (a == null) return "it isn't on the phone any more";
            if (s.Do == PhoneDo.TurnOn) s.Already = !a.Off;
            if (s.Do == PhoneDo.TurnOn) return !AdbCmd.ValidPackage(s.Package) ? "its name isn't one Hallow can pass on safely" : a.Off ? null : "it's already on";
            if (s.Do == PhoneDo.Remove && a.System) return "it's built in - built-in apps are only ever turned off, never removed";
            if (s.Do == PhoneDo.TurnOff && !a.System) return "it isn't built in";
            if (s.Do != PhoneDo.Remove && s.Do != PhoneDo.TurnOff) return "Hallow doesn't know what to do with it";
            var l = PhoneRules.Lock(a.Package, a.System, d); if (l != null) return l;
            return s.Do == PhoneDo.TurnOff && a.Off ? "it's already off" : null;
        }
        // anything on the phone now that wasn't there before (an app that was removed and came back counts)
        static void Compare(PhoneRun run, List<PhoneApp> now)
        {
            var gone = new HashSet<string>(run.Steps.Where(s => s.Do == PhoneDo.Remove && s.State == "ok").Select(s => s.Package), StringComparer.Ordinal); var asked = new HashSet<string>(run.Steps.Where(s => s.Do == PhoneDo.Install).Select(s => s.Package), StringComparer.Ordinal);
            run.Appeared = now.Where(a => (!run.Before.Contains(a.Package) && !asked.Contains(a.Package)) || gone.Contains(a.Package)).Select(a => new PhoneListed { Package = a.Package, Installer = a.Installer }).ToList();
            run.Compared = true; run.Checked = Fmt.Clock();
        }
        // "Check again for new apps": an installer app can take minutes. null = compared
        public string Recheck(PhoneRun run)
        {
            string err; var now = reader.Lists(serial, out err); if (now == null) return "Couldn't check: " + err + ".";
            Compare(run, now); return null;
        }
    }

    // ================================================================ the words
    public static class PhoneWords
    {
        public static string First(string s) { var l = (s ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0) ?? "no details"; l = Crash.NoPaths(l); return l.Length > 160 ? l.Substring(0, 160) + "..." : l; }
        public static string Problem(AdbResult r)
        {
            if (r.StartError != null) return "adb.exe didn't start"; if (r.TimedOut) return "the phone didn't answer in time"; if (!r.Complete) return "the phone's answer was cut short";
            var t = r.All.ToLowerInvariant();
            if (t.Contains("unauthorized")) return "the phone hasn't allowed this PC yet";
            if (t.Contains("not found") && t.Contains("device") || t.Contains("no devices") || t.Contains("offline")) return "the phone isn't connected any more";
            return "the phone answered: " + First(r.All);
        }
        public static string Failed(AdbResult r)
        {
            if (r.TimedOut) return "The phone didn't finish in time, and the app is unchanged.";
            var t = r.All;
            if (t.IndexOf("DELETE_FAILED_DEVICE_POLICY_MANAGER", StringComparison.Ordinal) >= 0) return "The phone refused: it's a device admin app. Switch that off on the phone first (Settings > Security).";
            if (t.IndexOf("DELETE_FAILED_USER_RESTRICTED", StringComparison.Ordinal) >= 0 || t.IndexOf("DELETE_FAILED_OWNER_BLOCKED", StringComparison.Ordinal) >= 0) return "The phone refused: its owner or your work doesn't allow removing it.";
            if (Regex.IsMatch(t, "protected package|SecurityException", RegexOptions.IgnoreCase)) return "The phone refused: it protects this app.";
            if (!r.Ok || t.IndexOf("Failure", StringComparison.OrdinalIgnoreCase) >= 0) return "It didn't work: " + First(t.Length == 0 ? "no details" : t);
            return "The phone said yes, but the app is still as it was.";
        }
        static string Line(PhoneApp a)
        {
            var c = PhoneTable.CareText(a.Care);
            return a.Title + (a.Name != null ? " (" + a.Package + ")" : "") + (c == null ? "" : " - CHECK FIRST: " + c);
        }
        public static string Title(IList<PhoneApp> l)
        {
            int r = l.Count(a => a.Do == PhoneDo.Remove), o = l.Count(a => a.Do == PhoneDo.TurnOff);
            var t = new List<string>(); if (r > 0) t.Add("remove " + Fmt.Count(r, "app")); if (o > 0) t.Add("turn off " + Fmt.Count(o, "built-in app"));
            var s = string.Join(" and ", t); return s.Length == 0 ? "Nothing to do" : char.ToUpperInvariant(s[0]) + s.Substring(1) + "?";
        }
        public static string Confirm(IList<PhoneApp> l, string phone)
        {
            var r = l.Where(a => a.Do == PhoneDo.Remove).OrderBy(a => a.Care == null).ThenBy(a => a.Title, StringComparer.OrdinalIgnoreCase).ToList(); var o = l.Where(a => a.Do == PhoneDo.TurnOff).OrderBy(a => a.Title, StringComparer.OrdinalIgnoreCase).ToList();
            var p = new List<string> { "On " + phone + "." };
            if (r.Count > 0) { p.Add("Removed from the phone, with their data on it (there's no Recycle Bin on a phone):"); p.Add("- " + string.Join("\n- ", r.Select(Line))); p.Add("Accounts and subscriptions are NOT cancelled - do that with each service, or in the store you subscribed with."); }
            if (o.Count > 0) { p.Add("Turned off (built in, so they stay on the phone but don't run or show; their data stays, and you can turn them on again):"); p.Add("- " + string.Join("\n- ", o.Select(Line))); }
            return string.Join("\n\n", p);
        }
        public static string OnTitle(PhoneApp a) { return "Turn " + a.Title + " on again?"; }
        public static string OnText(PhoneApp a)
        {
            return "It runs and shows on the phone again, with the data it had." + (a.Bloat != null ? "\n\nKeep in mind: Hallow lists it as bloatware - " + a.Bloat + "." : "") +
                (a.System && a.Bloat == null && (PhoneTable.Get(a.Package) == null || !PhoneTable.Get(a.Package).MayTurnOff) ? "\n\nHallow doesn't know this one. Phone makers ship some parts switched off on purpose - only turn it on if you (or a tool you used) turned it off." : "");
        }
        public static string Summary(PhoneRun r)
        {
            var p = new List<string>(); int rm = r.Count(PhoneDo.Remove, "ok"), off = r.Count(PhoneDo.TurnOff, "ok"), on = r.Count(PhoneDo.TurnOn, "ok"), bad = r.Steps.Count(s => s.State == "failed"), un = r.Steps.Count(s => s.State == "unsure"), nd = r.Steps.Count(s => s.State == "notdone");
            if (rm > 0) p.Add(rm + " removed"); if (off > 0) p.Add(off + " turned off"); if (on > 0) p.Add(on + " turned on"); if (bad > 0) p.Add(bad + " didn't work"); if (un > 0) p.Add(un + " not sure"); if (nd > 0) p.Add(nd + " not done");
            return p.Count == 0 ? "Nothing changed." : string.Join(", ", p) + ".";
        }
        public static string AppearedText(PhoneRun r)
        {
            if (!r.Compared) return "The phone's list of apps couldn't be compared with the one from before. Connect the phone and check again.";
            if (r.Appeared.Count == 0) return "No new apps have appeared on the phone since before the first change. Some installer apps take a few minutes - check again a little later.";
            return Fmt.Count(r.Appeared.Count, "new app") + " appeared on the phone that " + (r.Appeared.Count == 1 ? "wasn't" : "weren't") + " there before. Hallow didn't install " + (r.Appeared.Count == 1 ? "it" : "them") + " - look at who did, and turn that one off first.";
        }
        // the report: app and package names, results - never the phone's serial number
        public static string Report(PhoneRun r, DateTime now)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Hallow Uninstall " + Program.Version + " - phone report").AppendLine(now.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) + "  -  " + r.Phone).AppendLine().AppendLine(Summary(r));
            if (r.Problem != null) sb.AppendLine(r.Problem);
            foreach (var g in new[] { new[] { PhoneDo.Remove, "REMOVE (apps you installed)" }, new[] { PhoneDo.TurnOff, "TURN OFF (built-in apps - they stay on the phone, switched off)" }, new[] { PhoneDo.TurnOn, "TURN ON AGAIN" } })
            {
                var l = r.Steps.Where(s => s.Do == g[0]).ToList(); if (l.Count == 0) continue;
                sb.AppendLine().AppendLine(g[1]);
                foreach (var s in l) sb.AppendLine("  " + s.Title + (s.Name != null ? "  (" + s.Package + ")" : "") + "  -  " + (s.Message ?? s.State));
            }
            sb.AppendLine().AppendLine("NEW ON THE PHONE SINCE").AppendLine("  " + AppearedText(r));
            foreach (var a in r.Appeared) sb.AppendLine("  " + (PhoneTable.Name(a.Package) ?? a.Package) + "  (" + a.Package + ")  -  from: " + PhoneTable.InstallerName(a.Installer));
            sb.AppendLine().AppendLine("Accounts and subscriptions of removed apps are not cancelled by removing the app.");
            return sb.ToString();
        }
    }
}
