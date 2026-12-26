// 1.6 tests: the Phone page. A made-up phone only (PhoneFakes.cs) that answers in adb's own text; the real adb refuses to exist in test
// mode, so no adb.exe is started, no phone is read and nothing is changed anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace HallowUninstall.Tests
{
    public static partial class Run
    {
        static readonly DateTime PhoneNow = new DateTime(2026, 12, 26, 10, 15, 0);
        static PhoneScan ScanOf(FakePhone p) { return new PhoneReader(new FakeAdb(p), "x").Scan(new PhoneDevice { Serial = p.Serial, State = "device" }, PhoneNow); }
        static PhoneRun RunOn(FakePhone p, params string[] steps)   // "remove com.x"
        {
            var r = new PhoneRun { Phone = "Sample Phone" }; foreach (var s in steps) { var w = s.Split(' '); r.Steps.Add(new PhoneStep { Do = w[0], Package = w[1], Name = PhoneTable.Name(w[1]) }); }
            new PhoneRunner(new FakeAdb(p), "x", p.Serial).Go(r, null, null); return r;
        }
        static bool Throws(Action a) { try { a(); return false; } catch (ArgumentException) { return true; } }
        static List<string> Changes(FakePhone p) { return p.Log.Where(l => l.Contains("pm uninstall") || l.Contains("pm disable") || l.Contains("pm enable")).ToList(); }

        static void PhoneTests()
        {
            PhoneCommands(); PhoneFinder(); PhoneParsing(); PhoneTableRules(); PhoneListing(); PhoneChanging(); PhoneTrouble(); PhoneTexts(); PhoneWindow();
        }

        static void PhoneCommands()
        {
            bool threw = false; try { new RealAdb(); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "1.6 phone: the real adb refuses to exist in test mode");
            Ok(new[] { "com.example.app", "com.LogiaGroup.LogiaDeck", "keepass2android.keepass2android", "com.x_y.a1", "a.b" }.All(AdbCmd.ValidPackage), "1.6 phone: ordinary package names are accepted");
            var bad = new[] { null, "", "android", "com.x;reboot", "com.x && rm", "com.x|sh", "com.x$(id)", "com.x`id`", "com.x y", "com.x\n", "com.x\nreboot", "-k.com", ".com.x", "com..x", "com.x.", "com.x/.A", "com.x'", "com.x\"", "com.x>y", "com.\u00e9x", "1com.x", "com." + new string('a', 300) };
            Ok(bad.All(b => !AdbCmd.ValidPackage(b)), "1.6 phone: anything else isn't (shell characters, spaces, a line break at the end, options, other alphabets, too long): " + string.Join(", ", bad.Where(AdbCmd.ValidPackage)));
            Ok(bad.All(b => Throws(() => AdbCmd.Uninstall("FAKE1", b)) && Throws(() => AdbCmd.TurnOff("FAKE1", b)) && Throws(() => AdbCmd.TurnOn("FAKE1", b))), "1.6 phone: no changing command can be made with one");
            Ok(new[] { "", "-e", "a b", "x;y", "x\n", "--help" }.All(s => Throws(() => AdbCmd.UserApps(s))) && !Throws(() => AdbCmd.UserApps("192.168.1.5:5555")), "1.6 phone: a serial is checked too (never an option)");
            Ok(AdbCmd.Uninstall("FAKE1", "com.a.b").CommandLine == "-s FAKE1 shell pm uninstall --user 0 com.a.b" && AdbCmd.TurnOff("FAKE1", "com.a.b").CommandLine == "-s FAKE1 shell pm disable-user --user 0 com.a.b" && AdbCmd.TurnOn("FAKE1", "com.a.b").CommandLine == "-s FAKE1 shell pm enable --user 0 com.a.b" && AdbCmd.Devices().CommandLine == "devices -l", "1.6 phone: the exact commands");
            Ok(Throws(() => AdbCmd.Setting("FAKE1", "adb_enabled")), "1.6 phone: only the settings it needs can be read");
        }
        static void PhoneFinder()
        {
            var c = AdbFinder.Candidates(@"D:\tools\adb.exe", @"C:\Windows;.;tools;\\server\share;""C:\sdk\platform-tools\"";C:\x\..\y", @"C:\Users\you\AppData\Local", @"C:\Users\you");
            Ok(c.SequenceEqual(new[] { @"D:\tools\adb.exe", @"C:\Windows\adb.exe", @"C:\sdk\platform-tools\adb.exe", @"C:\Users\you\AppData\Local\Android\Sdk\platform-tools\adb.exe", @"C:\Users\you\Android\sdk\platform-tools\adb.exe" }), "1.6 phone: where adb.exe is looked for, in order - never a relative or network folder: " + string.Join(" ", c));
            Ok(AdbFinder.Pick(c, p => p.Contains("sdk")) == c[2] && AdbFinder.Pick(c, p => false) == null && !AdbFinder.Usable(@"D:\tools\other.exe") && !AdbFinder.Usable("adb.exe") && !AdbFinder.Usable(null), "1.6 phone: the first one that exists, or none; only a file called adb.exe");
            var old = new JavaScriptSerializer().Deserialize<UninstallSettings>("{\"Look\":\"dark\",\"BulkOnePrompt\":false}");
            Ok(old.AdbPath == null && old.Look == "dark" && !old.BulkOnePrompt, "1.6 phone: a settings file from before still loads");
        }
        static void PhoneParsing()
        {
            var d = PhoneParse.Devices("* daemon not running; starting now at tcp:5037\r\n* daemon started successfully\r\nList of devices attached\r\nR5CX1   device product:a model:SM_A1 transport_id:1\r\nR5CX2\tunauthorized\r\nR5CX3   no permissions; see [http://x]\r\nemulator-5554 offline\r\n\r\n");
            Ok(d.Count == 4 && d[0].Ready && d[0].Model == "SM A1" && d[1].State == "unauthorized" && d[2].State == "no permissions" && d[3].Emulator && !d[3].Ready, "1.6 phone: the devices list, with adb's own start-up lines");
            Ok(PhoneParse.Devices("adb: something broke").Count == 0 && PhoneParse.Devices(null).Count == 0, "1.6 phone: no list, no devices");
            var l = PhoneParse.Packages("package:com.a.b  installer=com.android.vending\r\npackage:com.c.d  installer=null\r\npackage:com.a.b\r\n");
            Ok(l.Count == 2 && l[0].Installer == "com.android.vending" && l[1].Installer == null, "1.6 phone: the package list with who installed each");
            Ok(PhoneParse.Packages("java.lang.SecurityException: Shell does not have permission") == null && PhoneParse.Packages("Error: x") == null, "1.6 phone: an error is not an empty phone");
            const string us = "user=0\n timeRange=\"12/20/2026, 09:00 \u2013 12/26/2026, 10:12\"\n  package=com.a.b totalTimeUsed=\"05:00\" lastTimeUsed=\"2026-12-20 10:00:00\"\n timeRange=\"2/3/2026, 09:00 \u2013 12/26/2026, 10:12\"\n  package=com.a.b totalTimeUsed=\"05:00\" lastTimeUsed=\"2026-12-21 10:00:00\"\n  package=com.a.b lastTimeUsed=\"2026-05-01 10:00:00\"\n  package=com.z.z totalTimeUsed=\"00:00\" lastTimeUsed=\"1969-12-31 19:00:00\"\n  package=com.y.y totalTimeUsed=\"00:00\"\nuser=150\n timeRange=\"1/1/2020, 09:00\"\n  package=com.z.z lastTimeUsed=\"2026-12-25 10:00:00\"\n";
            var u = PhoneParse.Usage(us, PhoneNow);
            Ok(u.Last["com.a.b"] == new DateTime(2026, 12, 21, 10, 0, 0), "1.6 phone: the newest time it was opened counts");
            Ok(!u.Last.ContainsKey("com.z.z") && !u.Last.ContainsKey("com.y.y"), "1.6 phone: 1969-12-31 or nothing = no record; another user's record isn't this one's");
            Ok(u.From == new DateTime(2026, 2, 3), "1.6 phone: the period = the longest range (month first, as the other range shows)");
            Func<string, DateTime?> from = r => PhoneParse.PeriodStart(new[] { r }, PhoneNow);
            Ok(from("25/11/2026, 09:00 \u2013 26/12/2026, 10:12") == new DateTime(2026, 11, 25) && from("25.11.26, 09:00 \u2013 26.12.26, 10:12") == new DateTime(2026, 11, 25) && from("2026-11-25 09:00 \u2013 2026-12-26 10:12") == new DateTime(2026, 11, 25) && from("2026/11/25 9:00 \u2013 2026/12/26 10:12") == new DateTime(2026, 11, 25), "1.6 phone: the period in other languages' date styles");
            Ok(from("3/5/2026, 09:00") == new DateTime(2026, 5, 3), "1.6 phone: day or month first can't be told: the later date, so it never claims too much");
            Ok(from("") == null && from("?") == null && from("12/31/2099, 09:00") == null && from("99/99/2026") == null && PhoneParse.PeriodStart(new string[0], PhoneNow) == null, "1.6 phone: an unreadable period stays unknown");
            Ok(PhoneParse.Component("priority=0 x\ncom.a.b/.Home\n") == "com.a.b" && PhoneParse.Component("android/com.android.internal.app.ResolverActivity") == null && PhoneParse.Component("No activity found") == null, "1.6 phone: the home screen (Android's own chooser isn't one)");
            Ok(PhoneParse.SettingPackages("com.a.b/.X:com.c.d/com.c.d.Y\r\n").SequenceEqual(new[] { "com.a.b", "com.c.d" }) && PhoneParse.SettingPackages("null\n").Count == 0 && PhoneParse.SettingPackages(null).Count == 0, "1.6 phone: settings with several apps, or none");
            var ro = PhoneParse.Roles("roles=[\n {\n name=android.app.role.SMS\n holders=com.a.b\n }\n {\n name=android.app.role.HOME\n holders=[\n com.c.d\n com.e.f\n ]\n }\n {\n name=android.app.role.WALLET\n }\n]");
            Ok(ro.Count == 3 && ro["com.a.b"].EndsWith("SMS") && ro["com.c.d"].EndsWith("HOME") && ro["com.e.f"].EndsWith("HOME") && PhoneParse.Roles("Can't find service: role") == null, "1.6 phone: default-app roles, one or several holders");
            var ad = PhoneParse.Admins("Current Device Policy Manager state:\n Device Owner:\n admin=ComponentInfo{com.work.mdm/com.work.mdm.R}\n Enabled Device Admins (User 0):\n com.a.b/.Admin:\n");
            Ok(ad.SetEquals(new[] { "com.work.mdm", "com.a.b" }) && PhoneParse.Admins("Can't find service: device_policy") == null && PhoneParse.Admins("") == null, "1.6 phone: device admins and the device owner");
        }
        static void PhoneTableRules()
        {
            Ok(PhoneTable.All.All(k => AdbCmd.ValidPackage(k.Package) && k.Name.Length > 0) && PhoneTable.All.All(k => !(k.MayTurnOff && PhoneTable.IsCritical(k.Package))) && PhoneTable.All.Where(k => k.Bloat).All(k => k.Why != null), "1.6 phone: the table holds real package names, nothing critical may be turned off, bloatware always says why");
            Ok(PhoneTable.CareOf("com.samplebank.mobile") == "money" && PhoneTable.CareOf("org.other.authenticator") == "codes" && PhoneTable.CareOf("com.x8bit.bitwarden") == "logins" && PhoneTable.CareOf("com.google.android.apps.work.clouddpc") == "work" && PhoneTable.CareOf("com.example.game") == null, "1.6 phone: money, logins, sign-in codes and work apps get a warning");
            Ok(PhoneTable.BloatOf("com.example.game", "com.LogiaGroup.LogiaDeck") != null && PhoneTable.BloatOf("com.example.game", "com.android.vending") == null && PhoneTable.BloatOf("com.logiagroup.logiadeck", null) == null, "1.6 phone: bloatware by exact name, or put there by a listed installer");
            var none = new PhoneDefaults();
            Ok(new[] { "com.android.systemui", "com.google.android.gms", "com.android.providers.contacts", "com.hallow.keys", "com.hallowremote.app", "bad;name" }.All(p => PhoneRules.Lock(p, false, none) != null && PhoneRules.Lock(p, true, none) != null), "1.6 phone: parts the phone needs and Hallow apps are never offered");
            Ok(PhoneRules.Lock("com.sec.vendor.unknownpart", true, none) != null && PhoneRules.Lock("com.sec.vendor.unknownpart", false, none) == null, "1.6 phone: a built-in app Hallow doesn't know stays locked");
        }
        static void PhoneListing()
        {
            var p = FakeAdb.Demo(); var s = ScanOf(p);
            Ok(s.Problem == null && s.ReadOnly == null && s.UsageRead && s.UsageFrom == new DateTime(2026, 1, 3) && s.Apps.Count == p.Apps.Count, "1.6 phone: the list is read (" + s.Problem + s.ReadOnly + ")");
            Ok(Changes(p).Count == 0 && !p.Log.Any(l => l.Contains("kill-server") || l.Contains("start-server")), "1.6 phone: reading changes nothing");
            foreach (var x in new[] { "com.sec.android.app.launcher", "com.samsung.android.honeyboard", "com.samsung.android.dialer", "com.google.android.apps.messaging", "com.android.chrome", "com.example.findmyfamily", "com.hallow.keys", "com.android.systemui", "com.sec.vendor.unknownpart" })
                Ok(s.Get(x).Locked != null && s.Get(x).Do == null, "1.6 phone: never offered: " + x + " (" + s.Get(x).Locked + ")");
            Ok(s.Get("com.discord").Do == "remove" && s.Get("com.LogiaGroup.LogiaDeck").Do == "off" && s.Get("com.facebook.appmanager").Do == null && s.Get("com.facebook.appmanager").CanTurnOn, "1.6 phone: yours can be removed, a built-in extra only turned off, one that's off turned on");
            Ok(s.Apps.Where(a => a.System).All(a => a.Do != "remove"), "1.6 phone: nothing built in is ever offered for removal");
            Ok(PhoneRules.LongUnused(s.Get("com.hulu.plus"), s, PhoneNow) && PhoneRules.LongUnused(s.Get("com.example.neveropened"), s, PhoneNow) && !PhoneRules.LongUnused(s.Get("com.example.cityparking"), s, PhoneNow), "1.6 phone: not opened in a long time: 90 days, or no record in 90 days of counting");
            var never = PhoneRules.LastTip(s.Get("com.example.neveropened"), s);
            Ok(never.StartsWith("Not opened since 3 Jan 2026") && !never.Contains("never") && PhoneRules.LastText(s.Get("com.example.neveropened"), s) == "not since 3 Jan 2026", "1.6 phone: says since when, never 'never used'");
            p = FakeAdb.Demo(); p.Range = "12/20/2026, 09:00 - 12/26/2026, 10:12"; s = ScanOf(p);
            Ok(!PhoneRules.LongUnused(s.Get("com.example.neveropened"), s, PhoneNow), "1.6 phone: a six-day record says nothing about a long time");
            p = FakeAdb.Demo(); p.NoUsage = true; s = ScanOf(p);
            Ok(s.Problem == null && !s.UsageRead && !s.Apps.Any(a => PhoneRules.LongUnused(a, s, PhoneNow)) && PhoneRules.LastText(s.Get("com.discord"), s) == "no record", "1.6 phone: no usage record: the list still works and claims nothing");
            // Android 9: no roles, the two default-app settings instead
            p = FakeAdb.Demo(); p.Roles = null; p.Sms = "com.whatsapp"; s = ScanOf(p);
            Ok(s.ReadOnly == null && s.Get("com.whatsapp").Locked == "your messages app" && s.Get("com.samsung.android.dialer").Locked != null, "1.6 phone: an older phone without roles: its default apps from the settings");
            p.Sms = "null"; s = ScanOf(p); Ok(s.ReadOnly != null, "1.6 phone: ... and unknown there: look only");
            foreach (var b in new[] { "device_policy", "default_input_method", "enabled_accessibility_services" }) { p = FakeAdb.Demo(); p.BreakOn = b; s = ScanOf(p); Ok(s.ReadOnly != null && s.Apps.Count > 0, "1.6 phone: can't read " + b + ": look only"); }
            foreach (var b in new[] { " -3 ", " -s", " -d" }) { p = FakeAdb.Demo(); p.BreakOn = "packages --user 0" + b.TrimEnd(); s = ScanOf(p); Ok(s.Problem != null && s.Apps.Count == 0, "1.6 phone: a list that can't be read (" + b.Trim() + ") is a problem, not an empty phone"); }
            p = FakeAdb.Demo(); p.Accessibility = "com.example.cityparking/.S"; s = ScanOf(p); Ok(s.Get("com.example.cityparking").Locked != null, "1.6 phone: an accessibility app that's on is kept");
        }
        static void PhoneChanging()
        {
            var p = FakeAdb.Demo(); var n = p.Apps.Count;
            var r = RunOn(p, "remove com.hulu.plus", "off com.LogiaGroup.LogiaDeck", "remove com.king.candycrushsaga");
            Ok(r.Clean && r.Steps.All(s => s.State == "ok") && p.Apps.Count == n - 2 && p.Apps.First(a => a.Package == "com.LogiaGroup.LogiaDeck").Off, "1.6 phone: two removed, the carrier's app manager turned off (" + PhoneWords.Summary(r) + ")");
            Ok(Changes(p).SequenceEqual(new[] { "-s FAKE0001 shell pm uninstall --user 0 com.hulu.plus", "-s FAKE0001 shell pm disable-user --user 0 com.LogiaGroup.LogiaDeck", "-s FAKE0001 shell pm uninstall --user 0 com.king.candycrushsaga" }), "1.6 phone: one at a time, in order, exactly those commands");
            r = RunOn(p, "on com.LogiaGroup.LogiaDeck"); Ok(r.Clean && !p.Apps.First(a => a.Package == "com.LogiaGroup.LogiaDeck").Off, "1.6 phone: turned on again");
            // the lesson: a built-in app is never uninstalled, whoever asks
            p = FakeAdb.Demo(); n = p.Apps.Count; r = RunOn(p, "remove com.LogiaGroup.LogiaDeck", "remove com.samsung.android.arzone");
            Ok(r.Steps.All(s => s.State == "failed" && s.Message.Contains("built in")) && Changes(p).Count == 0 && p.Apps.Count == n, "1.6 phone: asked to remove a built-in app: refused, nothing sent - no 17 junk apps");
            // refused right before it's done, whatever the page thought
            p = FakeAdb.Demo(); r = RunOn(p, "off com.android.systemui", "off com.discord", "remove com.hallow.keys", "remove com.example.findmyfamily", "off com.sec.vendor.unknownpart", "off com.facebook.appmanager", "on com.discord", "remove com.not.there", "wipe com.discord", "remove com.x;reboot");
            Ok(r.Steps.All(s => s.State == "failed" && s.Message.StartsWith("Left alone")) && Changes(p).Count == 0, "1.6 phone: ten wrong requests: each refused, nothing sent");
            p = FakeAdb.Demo(); p.Roles["android.app.role.SMS"] = new[] { "com.whatsapp" }; r = RunOn(p, "remove com.whatsapp"); Ok(r.Steps[0].State == "failed" && Changes(p).Count == 0, "1.6 phone: an app that became a default since the list was read is left alone");
            // something new appears
            p = FakeAdb.Demo(); p.AppearsAfter["com.hulu.plus"] = "com.example.surprise"; r = RunOn(p, "remove com.hulu.plus");
            Ok(r.Appeared.Count == 1 && r.Appeared[0].Package == "com.example.surprise" && r.Appeared[0].Installer == "com.LogiaGroup.LogiaDeck" && !r.Clean, "1.6 phone: a new app that appeared is reported, with who put it there");
            p = FakeAdb.Demo(); r = RunOn(p, "remove com.hulu.plus"); Ok(r.Compared && r.Appeared.Count == 0, "1.6 phone: nothing new");
            foreach (var j in p.Junk) p.Apps.Add(new FakePhoneApp { Package = j, Installer = "com.LogiaGroup.LogiaDeck" }); p.Apps.Add(new FakePhoneApp { Package = "com.hulu.plus" });
            Ok(new PhoneRunner(new FakeAdb(p), "x", p.Serial).Recheck(r) == null && r.Appeared.Count == 18, "1.6 phone: checked again later: 17 new ones, and the removed one that came back");
        }
        static void PhoneTrouble()
        {
            var p = FakeAdb.Demo(); p.Refuse["com.discord"] = "Failure [DELETE_FAILED_DEVICE_POLICY_MANAGER]"; p.Refuse["com.LogiaGroup.LogiaDeck"] = "java.lang.SecurityException: Cannot disable a protected package"; var r = RunOn(p, "remove com.discord", "off com.LogiaGroup.LogiaDeck", "remove com.hulu.plus");
            Ok(r.Steps[0].State == "failed" && r.Steps[0].Message.Contains("device admin") && r.Steps[1].Message.Contains("protects") && r.Steps[2].State == "ok", "1.6 phone: the phone refuses two: said why, the rest goes on");
            p = FakeAdb.Demo(); p.UnplugAfterChanges = 1; r = RunOn(p, "remove com.hulu.plus", "remove com.pinterest", "remove com.spotify.music");
            Ok(r.Steps[0].State == "unsure" && r.Steps[1].State == "notdone" && r.Steps[2].State == "notdone" && r.Problem != null && !r.Compared && PhoneWords.AppearedText(r).Contains("couldn't be compared") && Changes(p).Count == 1, "1.6 phone: unplugged in the middle: that one is 'not sure', the rest isn't tried");
            p = FakeAdb.Demo(); p.UnplugAfterChanges = 0; r = RunOn(p, "remove com.hulu.plus"); Ok(r.Problem != null && r.Problem.StartsWith("Nothing was changed") && Changes(p).Count == 0, "1.6 phone: unplugged before it starts: nothing done");
            p = FakeAdb.Demo(); p.BreakOn = "dumpsys device_policy"; r = RunOn(p, "remove com.hulu.plus"); Ok(r.Steps[0].State == "notdone" && Changes(p).Count == 0, "1.6 phone: what must be kept can't be read: nothing done");
            p = FakeAdb.Demo(); r = new PhoneRun { Steps = { new PhoneStep { Do = "remove", Package = "com.hulu.plus" }, new PhoneStep { Do = "remove", Package = "com.pinterest" } } }; var run = r;
            new PhoneRunner(new FakeAdb(p), "x", p.Serial).Go(r, () => run.Steps[0].State == "ok", null); Ok(r.Steps[0].State == "ok" && r.Steps[1].State == "notdone" && Changes(p).Count == 1, "1.6 phone: Stop: the one running is finished, the next isn't started");
        }
        static void PhoneTexts()
        {
            var s = ScanOf(FakeAdb.Demo()); var l = new[] { "com.hulu.plus", "com.paypal.android.p2pmobile", "com.example.shoppingdeals", "com.LogiaGroup.LogiaDeck" }.Select(s.Get).ToList(); var t = PhoneWords.Confirm(l, "Sample Phone");
            Ok(PhoneWords.Title(l) == "Remove 3 apps and turn off 1 built-in app?" && l.All(a => t.Contains(a.Package)) && t.Contains("NOT cancelled") && t.Contains("with their data") && t.Contains("CHECK FIRST: check for a balance"), "1.6 phone: the confirmation names every app, the data, accounts, and what to check first");
            var p = FakeAdb.Demo(); p.AppearsAfter["com.hulu.plus"] = "com.example.surprise"; var r = RunOn(p, "remove com.hulu.plus", "off com.LogiaGroup.LogiaDeck"); var rep = PhoneWords.Report(r, PhoneNow);
            Ok(rep.Contains("com.hulu.plus") && rep.Contains("com.example.surprise") && rep.Contains("Verizon App Manager") && !rep.Contains(p.Serial), "1.6 phone: the report: results, what's new and who put it there - no serial number");
            Ok(PhoneWords.OnText(s.Get("com.sec.vendor.unknownpart")).Contains("switched off on purpose") && !PhoneWords.OnText(s.Get("com.discord")).Contains("on purpose"), "1.6 phone: turning on a part Hallow doesn't know says so");
        }
        static void PhoneWindow()
        {
            Func<FakePhone, MainWindow> open = p => { var w0 = Demo.Build(); w0.Phone = p; var c0 = new Controller(FakeLayers.Make(w0), new UninstallSettings(), true); c0.ScanNow(); var w = new MainWindow(c0); c0.Win = w; return w; };
            Action<MainWindow> close = w => { w.ClosingForQuit = true; w.Close(); };
            var ph = FakeAdb.Demo(); var win = open(ph); var c = Controller.Current;
            Ok(c.Open("phone") == null && win.Page == "phone" && c.Phone.State == "start" && ph.Log.Count == 0, "1.6 phone: opening the page doesn't touch adb");
            c.Phone.Look(); Ok(c.Phone.State == "list" && win.PhoneTicks.Count == 0 && win.PhoneTicked().Count == 0, "1.6 phone: one phone: read at once, nothing ticked");
            var vis = win.PhoneVisible(); Ok(vis.Any(a => a.Package == "com.LogiaGroup.LogiaDeck") && !vis.Any(a => a.Package == "com.android.systemui"), "1.6 phone: shows yours and built-in extras first");
            win.PhoneFilter = "system"; Ok(win.PhoneVisible().All(a => a.System) && win.PhoneVisible().Any(a => a.Package == "com.android.systemui"), "1.6 phone: filter: built in");
            win.PhoneFilter = "off"; Ok(win.PhoneVisible().Select(a => a.Package).SequenceEqual(new[] { "com.facebook.appmanager" }), "1.6 phone: filter: turned off");
            win.PhoneFilter = "bloat"; Ok(win.PhoneVisible().Count == 6, "1.6 phone: filter: bloatware (" + string.Join(", ", win.PhoneVisible().Select(a => a.Package)) + ")");
            win.PhoneFilter = "unused"; win.PhoneSort = "used"; Ok(win.PhoneVisible().Any(a => a.Package == "com.hulu.plus") && win.PhoneVisible()[0].LastUsed == null, "1.6 phone: filter and sort: longest unopened");
            win.PhoneFilter = "apps"; win.PhoneSort = "name"; win.PhoneSearch = "HULU"; Ok(win.PhoneVisible().Count == 1, "1.6 phone: search"); win.PhoneSearch = "";
            win.PhoneTicks.Add("com.android.systemui"); win.PhoneTicks.Add("com.hulu.plus"); Ok(win.PhoneTicked().Count == 1, "1.6 phone: a tick on something locked counts for nothing");
            win.PhoneGo(); Ok(c.Phone.State == "done" && !c.Busy && c.Phone.Run.Clean && Changes(ph).Count == 1, "1.6 phone: the ticked one is removed");
            ph.Apps.Add(new FakePhoneApp { Package = "com.example.late" }); c.Phone.CheckAgain(); Ok(c.Phone.Run.Appeared.Count == 1, "1.6 phone: Check again finds a late one"); close(win);
            foreach (var x in new[] { new[] { "", "none" }, new[] { "FAKE0001 unauthorized\n", "unauthorized" }, new[] { "FAKE0001 offline\n", "offline" }, new[] { "FAKE0001 device\nFAKE0002 device\n", "several" } })
            { ph = FakeAdb.Demo(); ph.DevicesText = "List of devices attached\n" + x[0]; win = open(ph); win.Go("phone"); Controller.Current.Phone.Look(); Ok(Controller.Current.Phone.State == x[1] && ph.Log.Count == 1, "1.6 phone: " + x[1] + ": said, and nothing more is asked of adb"); close(win); }
            ph = FakeAdb.Demo(); ph.ClashText = "another adb"; win = open(ph); Controller.Current.Phone.Look(); Ok(Controller.Current.Phone.State == "clash" && ph.Log.Count == 0, "1.6 phone: another program's adb of another version: not started"); close(win);
            win = open(null); Controller.Current.Phone.Look(); Ok(Controller.Current.Phone.State == "noadb", "1.6 phone: no adb.exe on this PC: explained"); close(win);
            ph = FakeAdb.Demo(); ph.BreakOn = "device_policy"; win = open(ph); c = Controller.Current; win.Go("phone"); c.Phone.Look(); win.PhoneTicks.Add("com.hulu.plus"); win.PhoneGo(); Ok(c.Phone.State == "list" && win.PhoneTicked().Count == 0 && Changes(ph).Count == 0, "1.6 phone: look only: nothing can be done"); close(win);
        }
    }
}
