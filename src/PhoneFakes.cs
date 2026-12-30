// Hallow Uninstall 1.6 - a made-up phone behind the same IAdb as the real one (tests, --snap, test mode). It answers in adb's own text
// formats, so the real reading code is what's used, and it behaves like the phone this page was made for: "uninstalling" a built-in app
// only rolls it back, and a rolled-back carrier app manager starts installing apps. Nothing is started and no phone is needed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HallowUninstall
{
    public class FakePhoneApp { public string Package, Installer, LastUsed; public bool System, Off; }   // LastUsed: "yyyy-MM-dd HH:mm:ss"
    public class FakePhone
    {
        public string Adb = @"C:\Android\platform-tools\adb.exe", ClashText;                // Adb null = no adb.exe on this PC
        public string DevicesText;                                                          // null = one phone, ready
        public string Serial = "FAKE0001", Model = "Sample_Phone_5";
        public List<FakePhoneApp> Apps = new List<FakePhoneApp>();
        public string Home = "com.sec.android.app.launcher/.activities.LauncherActivity", Keyboard = "com.samsung.android.honeyboard/.service.HoneyBoardService", Accessibility = "null",
            Sms = "com.google.android.apps.messaging", Dialer = "com.samsung.android.dialer";
        public Dictionary<string, string[]> Roles = new Dictionary<string, string[]>();     // null = a phone without roles (Android 9)
        public List<string> Admins = new List<string>();
        public string Range = "1/3/2026, 09:00 - 12/26/2026, 10:12"; public bool NoUsage;
        public Dictionary<string, string> Refuse = new Dictionary<string, string>();        // package -> what pm says instead of doing it
        public List<string> Junk = new List<string>();                                      // what a carrier app manager installs when it's rolled back
        public Dictionary<string, string> AppearsAfter = new Dictionary<string, string>();  // package -> new package that shows up once it's changed
        public string BreakOn;                                                              // a command containing this answers with an error
        public List<string> Elsewhere = new List<string>();                                 // v1.7: packages another profile uses too: the phone keeps them when they're removed here
        public int UnplugAfterChanges = -1;                                                 // unplugged once that many changes ran
        public List<string> Log = new List<string>(); public int Changes;
    }

    public class FakeAdb : IAdb
    {
        public readonly FakePhone P; public FakeAdb(FakePhone p) { P = p ?? new FakePhone { Adb = null }; }
        public string Find(string chosen) { return AdbFinder.Usable(chosen) ? chosen : P.Adb; }
        public string Clash(string exe) { return P.ClashText; }
        static AdbResult Text(string s) { return new AdbResult { Out = s.Replace("\n", "\r\n") }; }
        static AdbResult Bad(string s) { return new AdbResult { Code = 1, Err = s }; }

        public AdbResult Run(string exe, AdbCmd cmd)
        {
            var line = cmd.CommandLine; lock (P) P.Log.Add(line);
            if (P.BreakOn != null && line.Contains(P.BreakOn)) return Bad("Error: made-up problem");
            if (line == "devices -l") return Text(P.DevicesText ?? "List of devices attached\n" + P.Serial + "               device product:sample model:" + P.Model + " device:sample transport_id:1\n\n");
            if (cmd.Serial != P.Serial || (P.UnplugAfterChanges >= 0 && P.Changes >= P.UnplugAfterChanges)) return Bad("adb.exe: device '" + cmd.Serial + "' not found");
            var w = line.Split(' ').Skip(3).ToArray(); var sh = string.Join(" ", w);   // after: -s <serial> shell
            if (sh == "pm list packages --user 0 -u") return Text(string.Join("\n", P.Apps.Select(a => a.Package).Union(P.Elsewhere).Select(x => "package:" + x)) + "\n");
            if (sh.StartsWith("pm list packages"))
            {
                var l = P.Apps.Where(a => sh.Contains(" -3") ? !a.System : sh.Contains(" -s") ? a.System : a.Off);
                return Text(string.Join("\n", l.Select(a => "package:" + a.Package + (sh.Contains(" -i") ? "  installer=" + (a.Installer ?? "null") : ""))) + "\n");
            }
            if (sh == "dumpsys usagestats") return P.NoUsage ? Text("") : Text(Usage());
            if (sh.StartsWith("cmd package resolve-activity")) return Text("priority=0 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=true\n" + P.Home + "\n");
            if (sh == "dumpsys role") return P.Roles == null ? Text("Can't find service: role\n") : Text(RolesText());
            if (sh == "dumpsys device_policy") return Text("Current Device Policy Manager state:\n  Immutable state:\n  Enabled Device Admins (User 0, provisioningState: 0):\n" + string.Join("", P.Admins.Select(a => "    " + a + ":\n      uid=10123\n")) + "    mPasswordOwner=-1\n");
            if (sh.StartsWith("settings get secure ")) { var n = w.Last(); return Text((n == "default_input_method" ? P.Keyboard : n == "sms_default_application" ? P.Sms : n == "dialer_default_application" ? P.Dialer : P.Accessibility) + "\n"); }
            var pkg = w.Last(); var app = P.Apps.FirstOrDefault(a => a.Package == pkg); string no;
            if (P.Refuse.TryGetValue(pkg, out no)) return Bad(no);
            if (sh.StartsWith("cmd package install-existing --user 0 "))
            {
                if (app == null && !P.Elsewhere.Contains(pkg)) return Bad("android.content.pm.PackageManager$NameNotFoundException: Package " + pkg + " doesn't exist");
                P.Changes++; Appear(pkg); if (app == null) P.Apps.Add(new FakePhoneApp { Package = pkg }); return Text("Package " + pkg + " installed for user: 0\n");
            }
            if (sh.StartsWith("pm uninstall "))
            {
                if (app == null) return Bad("Failure [not installed for 0]");
                P.Changes++; Appear(pkg);
                if (app.System) { foreach (var j in P.Junk) Add(j, pkg); return Text("Success\n"); }   // rolled back to the factory version - and it starts over
                P.Apps.Remove(app); return Text("Success\n");
            }
            if (sh.StartsWith("pm disable-user ") || sh.StartsWith("pm enable "))
            {
                if (app == null) return Bad("java.lang.IllegalArgumentException: Unknown package: " + pkg);
                P.Changes++; Appear(pkg); app.Off = sh.StartsWith("pm disable-user ");
                return Text("Package " + pkg + " new state: " + (app.Off ? "disabled-user" : "enabled") + "\n");
            }
            return Bad("unknown command");
        }
        void Add(string p, string by) { if (!P.Apps.Any(a => a.Package == p)) P.Apps.Add(new FakePhoneApp { Package = p, Installer = by }); }
        void Appear(string pkg) { string n; if (P.AppearsAfter.TryGetValue(pkg, out n)) Add(n, "com.LogiaGroup.LogiaDeck"); }
        string Usage()
        {
            var b = new StringBuilder("user=0\n  Last 24 hour events (timeRange=\"" + P.Range + "\")\n    time=\"2026-12-26 10:00:00\" type=ACTIVITY_RESUMED package=com.example.events class=x\n  In-memory yearly stats\n    timeRange=\"" + P.Range + "\"\n    packages\n");
            foreach (var a in P.Apps) b.Append("      package=").Append(a.Package).Append(" totalTimeUsed=\"").Append(a.LastUsed == null ? "00:00" : "12:34").Append("\" lastTimeUsed=\"").Append(a.LastUsed ?? "1969-12-31 19:00:00").Append("\" totalTimeVisible=\"00:00\" lastTimeVisible=\"1969-12-31 19:00:00\"\n");
            return b.Append("user=150\n  In-memory yearly stats\n    timeRange=\"" + P.Range + "\"\n    packages\n      package=com.example.neveropened totalTimeUsed=\"01:00\" lastTimeUsed=\"2026-12-25 08:00:00\"\n").ToString();
        }
        string RolesText()
        {
            var b = new StringBuilder("ROLE STATE:\nuser_states={\n  user_id=0\n  version=1\n  roles=[\n");
            foreach (var r in P.Roles) b.Append("    {\n      fallback_enabled=true\n      name=").Append(r.Key).Append("\n").Append(r.Value.Length == 0 ? "" : r.Value.Length == 1 ? "      holders=" + r.Value[0] + "\n" : "      holders=[\n        " + string.Join("\n        ", r.Value) + "\n      ]\n").Append("    }\n");
            return b.Append("  ]\n}\n").ToString();
        }

        // the made-up phone of --snap and the tests
        public static FakePhone Demo()
        {
            var p = new FakePhone();
            Action<string, string, string> user = (pkg, ins, used) => p.Apps.Add(new FakePhoneApp { Package = pkg, Installer = ins, LastUsed = used });
            Action<string, string, bool> sys = (pkg, used, off) => p.Apps.Add(new FakePhoneApp { Package = pkg, System = true, LastUsed = used, Off = off });
            const string play = "com.android.vending";
            user("com.discord", play, "2026-12-26 08:40:00"); user("com.whatsapp", play, "2026-12-25 21:10:00"); user("com.paypal.android.p2pmobile", play, "2026-05-02 12:00:00");
            user("com.hulu.plus", play, "2026-06-14 20:00:00"); user("com.pinterest", play, null); user("tv.twitch.android.app", play, "2026-02-11 09:00:00");
            user("com.x8bit.bitwarden", play, "2026-12-24 18:00:00"); user("com.king.candycrushsaga", "com.LogiaGroup.LogiaDeck", null); user("com.example.neveropened", null, null);
            user("com.example.cityparking", play, "2026-11-30 10:00:00"); user("com.example.shoppingdeals", "com.LogiaGroup.LogiaDeck", null); user("com.hallow.keys", null, "2026-12-26 09:00:00");
            user("com.samplebank.mobile", play, "2026-12-20 09:00:00"); user("com.example.findmyfamily", play, "2026-12-26 07:00:00"); user("com.spotify.music", play, "2026-12-26 07:30:00");
            sys("com.LogiaGroup.LogiaDeck", null, false); sys("com.facebook.system", null, false); sys("com.facebook.appmanager", null, true); sys("com.samsung.android.app.spage", "2026-03-01 10:00:00", false);
            sys("com.samsung.android.arzone", null, false); sys("com.android.chrome", "2026-12-26 09:55:00", false); sys("com.google.android.youtube", "2026-12-25 23:00:00", false);
            sys("com.android.systemui", "2026-12-26 10:00:00", false); sys("com.android.settings", "2026-12-26 09:58:00", false); sys("com.sec.android.app.launcher", "2026-12-26 10:01:00", false);
            sys("com.samsung.android.honeyboard", "2026-12-26 10:01:00", false); sys("com.samsung.android.dialer", "2026-12-25 15:00:00", false); sys("com.google.android.apps.messaging", "2026-12-26 09:30:00", false);
            sys("com.google.android.gms", null, false); sys("com.android.vending", "2026-12-25 12:00:00", false); sys("com.sec.vendor.unknownpart", null, false);
            p.Roles["android.app.role.HOME"] = new[] { "com.sec.android.app.launcher" }; p.Roles["android.app.role.DIALER"] = new[] { "com.samsung.android.dialer" };
            p.Roles["android.app.role.SMS"] = new[] { "com.google.android.apps.messaging" }; p.Roles["android.app.role.BROWSER"] = new[] { "com.android.chrome" }; p.Roles["android.app.role.EMERGENCY"] = new string[0];
            p.Admins.Add("com.example.findmyfamily/.AdminReceiver");
            for (int i = 1; i <= 17; i++) p.Junk.Add("com.example.junk" + i.ToString(CultureInfo.InvariantCulture));
            return p;
        }
    }
}
