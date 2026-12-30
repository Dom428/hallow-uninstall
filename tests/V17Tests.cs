// 1.7 tests, all on the FAKE world: a phone's apps in History and Put back (a made-up phone; no adb), new settings keys in "Watch an install",
// and a deleted service made again from its backup (no real service manager or registry: the fake world's lists only).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace HallowUninstall.Tests
{
    public static partial class Run
    {
        static void V17() { PhoneInHistory(); PhonePutBackRules(); PhoneHistoryWindow(); WatchSettingsKeys(); ServiceBackupStrict(); ServiceAgain(); ServiceAgainWindow(); }

        // ================================================================ phone: History
        static PhoneDevice Dev(FakePhone p) { return new PhoneDevice { Serial = p.Serial, State = "device", Model = p.Model.Replace('_', ' ') }; }
        static HistoryEntry Done(HistoryStore h, FakePhone p, params string[] steps) { var r = RunOn(p, steps); r.Started = PhoneNow; return PhoneHistory.Record(h, r, Dev(p)); }

        static void PhoneInHistory()
        {
            Ok(AdbCmd.InstallExisting("FAKE1", "com.a.b").CommandLine == "-s FAKE1 shell cmd package install-existing --user 0 com.a.b" && AdbCmd.InstallExisting("FAKE1", "com.a.b").Changes && AdbCmd.Known("FAKE1").CommandLine == "-s FAKE1 shell pm list packages --user 0 -u" && !AdbCmd.Known("FAKE1").Changes, "1.7 phone: the exact commands");
            Ok(new[] { null, "com.x;reboot", "com.x\n", "-k.com" }.All(b => Throws(() => AdbCmd.InstallExisting("FAKE1", b))), "1.7 phone: ... never with anything but a package name");
            var file = Path.Combine(Dir, "local", "phone-history.json"); var h = HistoryStore.Load(file); var p = FakeAdb.Demo(); p.Elsewhere.Add("com.hulu.plus");
            var e = Done(h, p, "remove com.hulu.plus", "remove com.pinterest", "off com.LogiaGroup.LogiaDeck", "remove com.android.systemui");
            Ok(e != null && e.Phone == "Sample Phone 5" && e.Time == "2026-12-26T10:15:00" && e.Items.Count == 3, "1.7 phone: one entry: which phone, when, and what was done (not what was refused)");
            DateTime t; Ok(e.Items.All(i => i.Ok && !i.Back && DateTime.TryParse(i.When, out t)) && e.Items[0].Display == "Hulu" && e.Items[0].Target == "com.hulu.plus" && e.Items[0].Op == Op.PhoneRemove && e.Items[2].Op == Op.PhoneOff, "1.7 phone: each app by name and package, removed or turned off, with its time (" + e.Items[0].Display + ")");
            Ok(e.Items[0].Left == "yes" && e.Items[1].Left == "no" && e.Items[1].Installer == "com.android.vending", "1.7 phone: whether the phone still has the app is asked right after");
            Ok(PhoneHistory.CanPutBack(e, e.Items[0]) && !PhoneHistory.CanPutBack(e, e.Items[1]) && PhoneHistory.CanPutBack(e, e.Items[2]), "1.7 phone: Put back: what the phone still has, and what was turned off - not an app Android deleted");
            var n = PhoneHistory.Note(e, e.Items[1]); Ok(n.Contains("can't put it back") && n.Contains("from the Play Store") && n.Contains("data") && PhoneHistory.Note(e, e.Items[0]).Contains("empty"), "1.7 phone: ... and it says so: " + n);
            Ok(!File.ReadAllText(file).Contains(p.Serial) && e.PhoneId.Length == 32, "1.7 phone: the serial number itself isn't kept");
            h = HistoryStore.Load(file); Ok(h.Entries.Count == 1 && h.Entries[0].PhoneId == e.PhoneId && h.Entries[0].Items[0].Left == "yes" && PhoneHistory.CanPutBack(h.Entries[0], h.Entries[0].Items[0]), "1.7 phone: still there after a restart");
            File.WriteAllText(file, "[{\"Id\":\"old\",\"App\":\"Old\",\"Time\":\"2026-01-01T10:00:00\",\"Items\":[{\"Op\":\"recycle\",\"Target\":\"C:\\\\x\",\"Ok\":true}]}]"); h = HistoryStore.Load(file); Ok(h.Entries.Count == 1 && h.Entries[0].Phone == null && h.Entries[0].Removed == 1, "1.7: a history file from before still loads");
            // nothing done: nothing written
            h = new HistoryStore(null); p = FakeAdb.Demo(); Ok(Done(h, p, "remove com.android.systemui") == null && Done(h, p, "on com.facebook.appmanager") == null && h.Entries.Count == 0, "1.7 phone: only refused, or only turned on: no entry");
            // stopped half-way: written down after every step
            p = FakeAdb.Demo(); var run = new PhoneRun { Started = PhoneNow, Steps = { new PhoneStep { Do = "remove", Package = "com.hulu.plus" }, new PhoneStep { Do = "remove", Package = "com.pinterest" } } }; int most = 0; bool unsure = false;
            new PhoneRunner(new FakeAdb(p), "x", p.Serial).Go(run, null, () => { var x = PhoneHistory.Record(h, run, Dev(p)); if (x != null) { most = Math.Max(most, h.Entries.Count); unsure |= x.Items.Count == 1 && x.Items[0].Unsure; } });
            Ok(most == 1 && unsure && h.Entries.Count == 1 && h.Entries[0].Items.Count == 2 && h.Entries[0].Items.All(i => i.Ok), "1.7 phone: noted while it runs (the one running as 'not sure'), as one entry");
            p.Refuse["com.discord"] = "Failure [X]"; run = new PhoneRun { Started = PhoneNow, Steps = { new PhoneStep { Do = "remove", Package = "com.discord" } } }; h = new HistoryStore(null); new PhoneRunner(new FakeAdb(p), "x", p.Serial).Go(run, null, () => PhoneHistory.Record(h, run, Dev(p))); Ok(h.Entries.Count == 0, "1.7 phone: ... and taken out again when the phone refused it");
            p = FakeAdb.Demo(); p.UnplugAfterChanges = 1; e = Done(h, p, "remove com.hulu.plus", "remove com.pinterest"); Ok(e.Items.Count == 1 && e.Items[0].Unsure && !e.Items[0].Ok && e.Problem != null && PhoneHistory.CanPutBack(e, e.Items[0]) && PhoneHistory.Note(e, e.Items[0]).Contains("can't tell"), "1.7 phone: unplugged: that one is 'not sure', the one not tried isn't listed");
            p = FakeAdb.Demo(); p.BreakOn = "--user 0 -u"; e = Done(h, p, "remove com.hulu.plus"); Ok(e.Items[0].Ok && e.Items[0].Left == null && PhoneHistory.Note(e, e.Items[0]).Contains("couldn't check"), "1.7 phone: can't tell whether the phone still has it: said, not guessed");
            foreach (var s in new[] { "192.168.1.5:5555", "emulator-5554" }) { p = FakeAdb.Demo(); p.Serial = s; e = Done(h, p, "off com.LogiaGroup.LogiaDeck"); Ok(e.PhoneId == null && !PhoneHistory.CanPutBack(e, e.Items[0]) && PhoneHistory.Note(e, e.Items[0]).Contains("Phone page"), "1.7 phone: not on a cable (" + s + "): it can't be told apart later, so no Put back"); }
            // the report
            h = new HistoryStore(null); p = FakeAdb.Demo(); e = Done(h, p, "remove com.hulu.plus", "off com.LogiaGroup.LogiaDeck"); e.Items[1].Back = true; var rep = Report.Text(h.Entries, EnvPaths.Fake(), "you", "PC", null, PhoneNow);
            Ok(rep.Contains("Phone: Sample Phone 5") && rep.Contains("App removed (Hulu)") && rep.Contains("com.LogiaGroup.LogiaDeck  (put back since)") && !rep.Contains(p.Serial) && !rep.Contains(e.PhoneId), "1.7 phone: in the removal report too, without anything that says which phone exactly");
        }

        static void PhonePutBackRules()
        {
            Func<HistoryEntry, int, FakePhone, PutBackResult> back = (en, i, ph) => PhoneHistory.PutBack(new FakeAdb(ph), null, en, en.Items[i]);
            var h = new HistoryStore(null); var p = FakeAdb.Demo(); p.Elsewhere.Add("com.hulu.plus"); var e = Done(h, p, "remove com.hulu.plus", "off com.LogiaGroup.LogiaDeck", "remove com.pinterest"); p.Log.Clear();
            var r = back(e, 0, p); Ok(r.Back && r.Changed && p.Apps.Any(a => a.Package == "com.hulu.plus") && p.Log.Count(l => l.Contains("install-existing")) == 1 && Changes(p).Count == 0 && r.Message == "Hulu is back on Sample Phone 5, empty.", "1.7 put back: an app the phone still has: " + r.Message);
            r = back(e, 1, p); Ok(r.Back && !p.Apps.First(a => a.Package == "com.LogiaGroup.LogiaDeck").Off && Changes(p).Single().EndsWith("pm enable --user 0 com.LogiaGroup.LogiaDeck"), "1.7 put back: a turned-off app is on again");
            p.Log.Clear(); r = back(e, 1, p); Ok(r.Back && !r.Changed && Changes(p).Count == 0 && r.Message.Contains("already on"), "1.7 put back: already on: nothing sent, marked");
            r = back(e, 0, p); Ok(r.Back && !r.Changed && r.Message.Contains("already on the phone"), "1.7 put back: already there: nothing sent, marked");
            p.Log.Clear(); r = back(e, 2, p); Ok(!r.Back && p.Log.Count == 0, "1.7 put back: one Android deleted: adb isn't even asked");
            // not known before, gone now
            e.Items[2].Left = null; r = back(e, 2, p); Ok(!r.Back && r.Left == "no" && r.Message.Contains("Android deleted the app") && !p.Log.Any(l => l.Contains("install-existing")), "1.7 put back: not known, then the phone says it's gone: " + r.Message);

            // only the same phone
            Func<Action<FakePhone>, FakePhone> phone = f => { var x = FakeAdb.Demo(); x.Apps.First(a => a.Package == "com.LogiaGroup.LogiaDeck").Off = true; f(x); return x; };
            Func<FakePhone, bool> untouched = x => Changes(x).Count == 0 && !x.Log.Any(l => l.Contains("install-existing")) && x.Apps.First(a => a.Package == "com.LogiaGroup.LogiaDeck").Off;
            var o = phone(x => x.Serial = "FAKE0002"); r = back(e, 1, o); Ok(!r.Back && untouched(o) && o.Log.Count == 1 && r.Message.StartsWith("A different phone is connected"), "1.7 put back: another phone of the same model: nothing is asked of it but its name - " + r.Message);
            o = phone(x => x.Model = "Other_Phone"); r = back(e, 1, o); Ok(!r.Back && untouched(o) && r.Message.Contains("Other Phone"), "1.7 put back: the same serial number on another model (cheap phones share them): refused");
            const string head = "List of devices attached\n";
            o = phone(x => x.DevicesText = head); r = back(e, 1, o); Ok(!r.Back && untouched(o) && r.Message.StartsWith("No phone found"), "1.7 put back: no phone");
            o = phone(x => x.DevicesText = head + "FAKE0001 unauthorized\n"); r = back(e, 1, o); Ok(!r.Back && untouched(o) && r.Message.Contains("hasn't allowed"), "1.7 put back: not allowed yet");
            o = phone(x => x.DevicesText = head + "FAKE0001 offline\n"); r = back(e, 1, o); Ok(!r.Back && untouched(o) && r.Message.Contains("isn't answering"), "1.7 put back: not answering");
            o = phone(x => x.DevicesText = head + "FAKE0009 device model:Sample_Phone_5\nFAKE0001 device model:Sample_Phone_5\n"); r = back(e, 1, o); Ok(r.Back && Changes(o).Single().StartsWith("-s FAKE0001 "), "1.7 put back: two phones: the right one is used");
            o = phone(x => x.ClashText = "another adb"); r = back(e, 1, o); Ok(!r.Back && o.Log.Count == 0, "1.7 put back: another program's adb: not started"); o = phone(x => x.Adb = null); r = back(e, 1, o); Ok(!r.Back && r.Message.Contains("needs adb"), "1.7 put back: no adb.exe");
            // the phone refuses, or goes away in the middle
            o = phone(x => x.Refuse["com.LogiaGroup.LogiaDeck"] = "java.lang.SecurityException: no"); r = back(e, 1, o); Ok(!r.Back && !r.Changed && r.Message.Contains("protects"), "1.7 put back: the phone refuses: " + r.Message);
            o = phone(x => x.UnplugAfterChanges = 1); r = back(e, 1, o); Ok(!r.Back && r.Changed && r.Message.Contains("can't tell"), "1.7 put back: unplugged in the middle: not claimed as done");
            // an edited history file
            foreach (var bad in new[] { "com.x;reboot", "", null, "android" }) { e.Items[1].Target = bad; o = phone(x => { }); r = back(e, 1, o); Ok(!r.Back && o.Log.Count == 0, "1.7 put back: a wrong name in the file: nothing is started (" + bad + ")"); }
        }

        static void PhoneHistoryWindow()
        {
            var ph = FakeAdb.Demo(); ph.Elsewhere.Add("com.hulu.plus"); var w0 = Demo.Build(); w0.Phone = ph; var c = new Controller(FakeLayers.Make(w0), new UninstallSettings(), true); c.ScanNow(); var win = new MainWindow(c); c.Win = win; win.Go("phone");
            c.Phone.Look(); win.PhoneTicks.Add("com.hulu.plus"); win.PhoneTicks.Add("com.LogiaGroup.LogiaDeck"); win.PhoneGo();
            Ok(c.History.Entries.Count == 1 && c.History.Entries[0].Items.Count == 2, "1.7 phone: removing on the page writes History"); win.Go("history"); var e = c.History.Entries[0];
            win.PhonePutBack(e, e.Items.First(i => i.Target == "com.hulu.plus")); Ok(ph.Apps.Any(a => a.Package == "com.hulu.plus") && e.Items.First(i => i.Target == "com.hulu.plus").Back && !c.Busy && win.HistoryNote.StartsWith("Hulu is back") && win.Page == "history", "1.7 phone: Put back in History");
            win.Go("phone"); c.Phone.Read(c.Phone.Device); win.PhoneTurnOn(c.Phone.Scan.Get("com.LogiaGroup.LogiaDeck")); Ok(e.Items.All(i => i.Back) && c.History.Entries.Count == 1, "1.7 phone: turned on again on the Phone page: History knows");
            c.Phone.Read(c.Phone.Device); Ok(win.PhoneTicked().Count == 0, "1.7 phone: what was put back isn't still ticked for removal"); win.PhoneTicks.Add("com.LogiaGroup.LogiaDeck"); win.PhoneGo(); c.Phone.Read(c.Phone.Device); Ok(c.History.Entries.Count == 2 && !c.History.Entries[0].Items[0].Back && c.Phone.Scan.Get("com.LogiaGroup.LogiaDeck").Off, "1.7 phone: turned off once more: a new entry");
            win.PhonePutBack(c.History.Entries[0], c.History.Entries[0].Items[0]); Ok(c.Phone.State == "list" && !c.Phone.Scan.Get("com.LogiaGroup.LogiaDeck").Off, "1.7 phone: ... and the Phone page's list follows a Put back (" + c.Phone.State + ", " + win.HistoryNote + ")");
            win.ClosingForQuit = true; win.Close();
        }

        // ================================================================ watch: settings keys
        static void WatchSettingsKeys()
        {
            var noisy = new NamesOnly(); var w = Demo.Build(); noisy.In = new FakeRegistry(w); var l = L(w); l.Reg = noisy; var before = Watch.Take(l, PhoneNow);
            Ok(noisy.ValuesRead.All(k => Safety.RunKeys.Contains(k, StringComparer.OrdinalIgnoreCase)) && noisy.Got == 0, "1.7 watch: not one value outside the startup lists is looked at");
            Ok(noisy.Deepest <= 3 && WatchKeys.Roots.All(r => before.Areas.ContainsKey(WatchKeys.Prefix + r)), "1.7 watch: two levels under Software, in all three places (" + string.Join(", ", before.Areas.Keys.Where(k => k.StartsWith("keys:"))) + ")");
            Ok(!before.Areas.Where(a => a.Key.StartsWith("keys:")).SelectMany(a => a.Value).Any(k => k.IndexOf(@"\Microsoft", StringComparison.OrdinalIgnoreCase) >= 0 || k.IndexOf(@"\Classes", StringComparison.OrdinalIgnoreCase) >= 0), "1.7 watch: Windows' own keys aren't even listed");
            var r0 = Watched(Demo.Build(), x => { Snaps.WatchedInstall(x); Snaps.WatchedKeys(x); }); var keys = r0[0].Items.Where(i => i.Kind == "key").Select(i => i.Target).ToList();
            Ok(keys.OrderBy(k => k).SequenceEqual(new[] { @"HKCU\Software\osrt", @"HKCU\Software\osrt\Session", @"HKLM\SOFTWARE\Orchard Software", @"HKLM\SOFTWARE\Orchard Software\Orchard Studio", @"HKLM\SOFTWARE\WOW6432Node\Quillmark", @"HKLM\SOFTWARE\WOW6432Node\Quillmark\Shared" }.OrderBy(k => k)), "1.7 watch: the new keys, without Windows' and the graphics driver's (" + string.Join(", ", keys) + ")");
            var say = Watch.Summary(r0); Ok(say.Contains("3 settings keys appeared") && say.Contains(@"HKCU\Software\osrt,") && !say.Contains("Session"), "1.7 watch: shown when it's done: " + say);
            Ok(new[] { "Microsoft", "NVIDIA Corporation", "Classes", "SyncEngines", "Hallow", "" }.All(n => WatchKeys.IsNoise(n) || Safety.CheckKey(@"HKCU\Software\" + n) != null) && !WatchKeys.IsNoise("Orchard Software"), "1.7 watch: the noise list");
            // a new key under a vendor that was there
            var had = Demo.Build(); had.AddKey(@"HKCU\Software\Vend\Old"); var rv = Watched(had, x => { Snaps.WatchedInstall(x); x.AddKey(@"HKCU\Software\Vend\New\Deep"); }); Ok(rv[0].Items.Where(i => i.Kind == "key").Select(i => i.Target).SequenceEqual(new[] { @"HKCU\Software\Vend\New" }), "1.7 watch: only the new key under a vendor that was there, nothing deeper");
            // a watch started by 1.6, a root that couldn't be read, a key with too much in it
            w = Demo.Build(); l = L(w); before = Watch.Take(l, PhoneNow); foreach (var k in before.Areas.Keys.Where(k => k.StartsWith("keys:")).ToList()) before.Areas.Remove(k); Snaps.WatchedInstall(w); Snaps.WatchedKeys(w);
            Ok(!Watch.Difference(l, before, Watch.Take(l, PhoneNow))[0].Items.Any(i => i.Kind == "key"), "1.7 watch: a list started by 1.6 has no keys: then none is called new");
            Ok(!Watch.Take(L(new FakeWorld()), PhoneNow).Areas.Keys.Any(k => k.StartsWith("keys:")), "1.7 watch: a Software that can't be read is left out");
            had = Demo.Build(); for (int i = 0; i <= WatchKeys.MaxSubs; i++) had.AddKey(@"HKCU\Software\Huge\k" + i); Ok(!Watched(had, x => { Snaps.WatchedInstall(x); foreach (var k in x.Keys.Keys.Where(k => k.StartsWith(@"HKCU\Software\Huge\k1")).ToList()) x.Keys.Remove(k); x.AddKey(@"HKCU\Software\Huge\fresh"); })[0].Items.Any(i => i.Kind == "key"), "1.7 watch: a key with hundreds in it before and fewer after: nothing is called new");

            // the leftovers later
            Func<FakeWorld, WatchRecord, ScanResult> left = (x, rec) => { var lx = L(x); var app = Inventory.All(lx, true).First(a => a.Id == OrchardKey); lx.Watched = id => rec != null && id == rec.AppId ? rec : null; AppUninstaller.Run(lx, app, false, null); return Scanner.Leftovers(lx, app, Inventory.All(lx, true)); };
            Func<ScanResult, string, Finding> key = (s, k) => Find(s.Items, FindKind.Key, k);
            w = Demo.Build(); var note = Watched(w, x => { Snaps.WatchedInstall(x); Snaps.WatchedKeys(x); })[0]; w.AddKey(@"HKCU\Software\osrt\Later"); var res = left(w, note); var os = key(res, @"HKCU\Software\osrt"); var studio = key(res, @"HKLM\SOFTWARE\Orchard Software\Orchard Studio");
            Ok(os != null && !os.Ticked && os.Confidence == Conf.Medium && os.Reason.Contains("not proof") && os.Reason.Contains("1 key in it was made since"), "1.7 watch: a key named nothing like the app: offered, not ticked, and why - " + (os == null ? "missing" : os.Reason));
            Ok(key(res, @"HKCU\Software\osrt\Session") == null && key(res, @"HKLM\SOFTWARE\WOW6432Node\Quillmark") != null && !key(res, @"HKLM\SOFTWARE\WOW6432Node\Quillmark").Ticked, "1.7 watch: a key inside an offered one isn't listed twice");
            Ok(studio != null && studio.Ticked && studio.Confidence == Conf.High && studio.Reason.Contains("watched"), "1.7 watch: the key named after the app keeps its own confidence, and says it was seen too (" + string.Join(" / ", res.Items.Where(f => f.Kind == FindKind.Key).Select(f => f.Target + " " + f.Confidence + ": " + f.Reason)) + ")");
            Ok(res.Items.Where(f => f.Kind == FindKind.Key && f.Ticked).All(f => f.Confidence == Conf.High) && left(CloneWatched(), null).Items.All(f => f.Target != @"HKCU\Software\osrt"), "1.7 watch: without the note it stays unknown");
            // removed like any key: backed up first
            var plan = Planner.Build("x", new[] { os }, false, EnvPaths.Fake(), Paths.Backups); var lw = L(w); Executor.Run(plan.Steps, plan, lw, null); Ok(plan.Steps.Select(s => s.Op).SequenceEqual(new[] { Op.ExportKey, Op.DeleteKey }) && plan.Steps.All(s => s.Ok) && File.ReadAllText(plan.Steps[0].Backup).Contains("osrt\\Later"), "1.7 watch: ticked by you: exported to a .reg first, then deleted");
            // another app's by now, or nonsense in the notes file
            w = Demo.Build(); note = Watched(w, x => { Snaps.WatchedInstall(x); Snaps.WatchedKeys(x); })[0]; w.AddApp("HKCU", "Q", "Unrelated", "Quillmark", "1", null, "u.exe", 1, null); w.AddApp("HKCU", "O", "osrt", "Someone", "1", null, "u.exe", 1, null);
            foreach (var bad in new[] { @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\Microsoft\Windows", @"HKLM\SYSTEM\CurrentControlSet\Services\x", @"HKCU\Software\Classes\x", @"HKCU\Software\A\B\C", @"HKCU\Software\\", "", @"HKLM\SOFTWARE\WOW6432Node", @"HKCU\Software\Policies\X", @"HKLM\SOFTWARE\NVIDIA Corporation\NewDriver" }) { if (bad.Length > 0) w.AddKey(bad); note.Items.Add(new WatchItem { Kind = "key", Target = bad }); }
            res = left(w, note); var odd = res.Items.Where(f => f.Kind == FindKind.Key && f.Reason.Contains("not proof")).Select(f => f.Target).ToList(); Ok(odd.Count == 0, "1.7 watch: keys of apps installed since, Windows' and shared keys, and nonsense are never offered (" + string.Join(", ", odd) + ")");
        }
        static FakeWorld CloneWatched() { var w = Demo.Build(); Snaps.WatchedInstall(w); Snaps.WatchedKeys(w); return w; }
        // a registry that notes what is asked of it
        class NamesOnly : IRegistry
        {
            public FakeRegistry In; public readonly List<string> ValuesRead = new List<string>(); public int Got, Deepest;
            public bool KeyExists(string key) { return In.KeyExists(key); }
            public List<string> SubKeys(string key) { var root = WatchKeys.Roots.FirstOrDefault(r => (key + "\\").StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)); if (root != null && key.IndexOf(@"\Uninstall", StringComparison.OrdinalIgnoreCase) < 0) Deepest = Math.Max(Deepest, key.Substring(root.Length).Count(c => c == '\\') + 1); return In.SubKeys(key); }
            public List<string> ValueNames(string key) { ValuesRead.Add(key); return In.ValueNames(key); }
            public RegValue Get(string key, string name) { Got++; return In.Get(key, name); }
            public void DeleteKey(string key) { throw new InvalidOperationException(); } public void DeleteValue(string key, string name) { throw new InvalidOperationException(); } public void Import(string f) { throw new InvalidOperationException(); } public void Set(string key, string name, RegValue v) { throw new InvalidOperationException(); }
        }

        // ================================================================ a service made again
        const string NimbusExe = @"C:\Program Files (x86)\Nimbus VPN\nimbussvc.exe", NimbusKey = @"HKLM\SYSTEM\CurrentControlSet\Services\OldVpnSvc";
        // the made-up PC with a service whose program is there, with everything a real service's key has
        static FakeWorld Nimbus()
        {
            var w = Demo.Build(); w.AddFile(NimbusExe, 5000);
            w.SetValue(NimbusKey, "ErrorControl", RegValue.D(1)); w.SetValue(NimbusKey, "ObjectName", RegValue.S(@"NT AUTHORITY\LocalService")); w.SetValue(NimbusKey, "DependOnService", RegValue.M("Tcpip", "nsi")); w.SetValue(NimbusKey, "DependOnGroup", RegValue.M("NetGroup"));
            w.SetValue(NimbusKey, "Description", RegValue.S("Keeps \"Nimbus\" going\r\nalways")); w.SetValue(NimbusKey, "FailureActions", RegValue.B(new byte[] { 1, 2, 3 })); w.SetValue(NimbusKey + @"\Parameters", "Server", RegValue.S("vpn.example")); return w;
        }
        static RemovalPlan RemoveService(FakeWorld w, string name)
        {
            var s = w.Services.First(x => x.Name == name); var l = L(w); var p = Planner.Build("Orphans", new[] { new Finding { Kind = s.IsDriver ? FindKind.Driver : FindKind.Service, Target = s.Name, Title = s.DisplayName, Image = s.ImagePath } }, false, l.Env, Paths.Backups);
            Executor.Run(p.Steps, p, l, null); foreach (var k in w.Keys.Keys.Where(k => k.StartsWith(ServiceBackup.Root + name + "\\")).ToList()) w.Keys.Remove(k); return p;
        }
        static string Reg(Action<FakeWorld> change) { var w = Nimbus(); change(w); var sb = new StringBuilder(); RegFile.ExportKey(new FakeRegistry(w), NimbusKey, sb, 0); return RegFile.Document(sb.ToString()); }
        static byte[] Utf16(string s) { return new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(s)).ToArray(); }

        static void ServiceBackupStrict()
        {
            string why; var good = Reg(w => { }); var s = ServiceBackup.Read(Utf16(good), "OldVpnSvc", out why);
            Ok(s != null && why == null && s.DisplayName == "Nimbus VPN Service" && s.ImagePath == "\"" + NimbusExe + "\"" && s.Type == 16 && s.Start == 2 && s.ErrorControl == 1 && s.Account == @"NT AUTHORITY\LocalService" && s.DependsOn.SequenceEqual(new[] { "Tcpip", "nsi", "+NetGroup" }), "1.7 service: read from its backup, dependencies included (" + why + ")");
            Ok(ServiceBackup.Read(Utf16(Reg(w => w.SetValue(NimbusKey, "ObjectName", RegValue.S("LocalSystem")))), "OldVpnSvc", out why).Account == null && ServiceBackup.Read(Utf16(Reg(w => w.SetValue(NimbusKey, "ObjectName", RegValue.S(@"NT SERVICE\OldVpnSvc")))), "OldVpnSvc", out why) != null, "1.7 service: LocalSystem and its own service account");
            Action<string, string, string> no = (text, says, what) => { string y; var x = ServiceBackup.Read(text == null ? null : Utf16(text), "OldVpnSvc", out y); Ok(x == null && y != null && y.Contains(says), "1.7 service: refused: " + what + " (" + y + ")"); };
            no(null, "form", "no file"); no("", "form", "an empty file"); no(good.Substring(0, good.Length / 2), "form", "half a file"); no(good + "; a note\r\n", "form", "a line that isn't Hallow's"); no(good.Replace("\r\n", "\n"), "form", "saved again by an editor");
            no(good + "[-HKEY_LOCAL_MACHINE\\SOFTWARE\\X]\r\n\r\n", "form", "a 'delete this key' line"); no(good.Replace("\"Start\"=dword:00000002", "\"Start\"=dword:zz"), "form", "a broken number");
            no(good + "[HKEY_LOCAL_MACHINE\\SOFTWARE\\X]\r\n\r\n", "something else", "another key in it"); no(good + "[HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\OldVpnSvc2]\r\n\r\n", "something else", "another service in it"); no(good.Replace("OldVpnSvc", "Other"), "something else", "another service's backup");
            Ok(ServiceBackup.Read(Encoding.UTF8.GetBytes(good), "OldVpnSvc", out why) == null, "1.7 service: refused: not UTF-16");
            foreach (var t in new[] { 1, 2, 8 }) no(Reg(w => w.SetValue(NimbusKey, "Type", RegValue.D(t))), "driver", "a driver (type " + t + ")"); foreach (var t in new[] { 0x50, 0xE0, 0 }) no(Reg(w => w.SetValue(NimbusKey, "Type", RegValue.D(t))), "plain", "another kind (type " + t + ")");
            foreach (var t in new[] { 0, 1, 5 }) no(Reg(w => w.SetValue(NimbusKey, "Start", RegValue.D(t))), "form", "a start type services don't have (" + t + ")");
            no(Reg(w => w.SetValue(NimbusKey, "ObjectName", RegValue.S(@".\someone"))), "password", "an account with a password"); no(Reg(w => w.SetValue(NimbusKey, "ObjectName", RegValue.S(@"NT SERVICE\Other"))), "password", "another service's account");
            no(Reg(w => w.SetValue(NimbusKey + @"\Parameters", "ServiceDll", RegValue.X(@"C:\x.dll"))), "svchost", "a DLL in svchost"); no(Reg(w => w.SetValue(NimbusKey, "LaunchProtected", RegValue.D(3))), "protected", "a protected one"); no(Reg(w => w.SetValue(NimbusKey, "DeleteFlag", RegValue.D(1))), "already deleting", "one that was being deleted"); no(Reg(w => w.Keys[NimbusKey].Remove("ImagePath")), "program", "no program");
            Ok(new[] { "", " ", null, "a\\b", "a/b", "a\nb", new string('x', 257) }.All(n => !ServiceBackup.ValidName(n)) && ServiceBackup.ValidName("Old Vpn$1"), "1.7 service: names");
        }

        static HistoryEntry RemovedService(FakeWorld w, string name, out HistoryStore h) { var p = RemoveService(w, name); h = new HistoryStore(null); return h.Record(p, null); }
        static void ServiceAgain()
        {
            HistoryStore h; var w = Nimbus(); var before = Reg(x => { }); var e = RemovedService(w, "OldVpnSvc", out h); w.Log.Clear();
            Ok(!w.Services.Any(s => s.Name == "OldVpnSvc") && !w.Keys.ContainsKey(NimbusKey) && e.Items.Any(i => i.Sha != null && i.Sha.Length == 64), "1.7 service: removed, its backup's hash kept in History");
            // through the helper (the real protocol, on the fake world)
            w.Save(Paths.FakeWorld); var l = L(FakeWorld.Load(Paths.FakeWorld)); var r = RegRestore.For(h, e, l);
            Ok(r.Now.SequenceEqual(new[] { "Nimbus VPN Service" }) && r.Later.Count == 0 && r.Plan.Steps.Select(s => s.Op).SequenceEqual(new[] { Op.RecreateService, Op.ImportReg }) && r.Plan.Steps.All(s => s.Admin) && r.Text().Contains("not started"), "1.7 service: the restore says it's back at once, not started, both steps in the helper's list");
            var problem = Remover.Run(r.Plan, l, new InProcessLauncher(), "unused", null, () => FakeWorld.Load(Paths.FakeWorld)); var after = FakeLayers.WorldOf(l); bool ok; var said = r.Result(problem, out ok); var svc = after.Services.FirstOrDefault(s => s.Name == "OldVpnSvc");
            Ok(ok && svc != null && svc.Start == 2 && svc.Type == 16 && after.Log.SequenceEqual(new[] { @"create-service OldVpnSvc as NT AUTHORITY\LocalService after Tcpip,nsi,+NetGroup", "import 001.reg" }) && after.Ran.All(x => x.StartsWith("reg.exe import")), "1.7 service: made again with its own start type, then the rest imported; nothing started: " + said);
            var sb = new StringBuilder(); RegFile.ExportKey(new FakeRegistry(after), NimbusKey, sb, 0); Ok(RegFile.Document(sb.ToString()) == before, "1.7 service: every value is as it was, sub-keys too");
            Ok(said.Contains("Nimbus VPN Service is there again (not started)") && !said.Contains("estart Windows"), "1.7 service: ... and says so");

            // what isn't made: the old way (import, back after a restart), with the reason
            Action<string, string, FakeWorld, HistoryStore, HistoryEntry, string> later = (what, says, x, hs, en, name) =>
            {
                x.Log.Clear(); var lx = L(x); var rr = RegRestore.For(hs, en, lx); Executor.Run(rr.Plan.Steps, rr.Plan, lx, null); bool fine; var t = rr.Result(null, out fine);
                Ok(rr.Now.Count == 0 && rr.Later.Count == 1 && rr.Later[0].Contains(says) && fine && x.Log.SequenceEqual(new[] { "import 001.reg" }) && x.Keys.ContainsKey(ServiceBackup.Root + name) && t.Contains("Restart Windows to bring back"), "1.7 service: " + what + ": put back as before, after a restart (" + string.Join(", ", rr.Later) + ")");
            };
            w = Nimbus(); e = RemovedService(w, "OldVpnSvc", out h); w.Files.Remove(NimbusExe); later("its program is gone", "put its files back first", w, h, e, "OldVpnSvc");
            w = Nimbus(); e = RemovedService(w, "BlueStacksDrv_nxt", out h); later("a kernel driver", "driver", w, h, e, "BlueStacksDrv_nxt");
            w = Nimbus(); w.AddFile(@"C:\Program Files (x86)\EasyAntiCheat\EasyAntiCheat.exe", 1); e = RemovedService(w, "EasyAntiCheat", out h); later("anti-cheat", "anti-cheat", w, h, e, "EasyAntiCheat");
            w = Nimbus(); e = RemovedService(w, "OldVpnSvc", out h); foreach (var i in e.Items) i.Sha = null; later("a backup from 1.6", "before version 1.7", w, h, e, "OldVpnSvc");
            w = Nimbus(); w.SetValue(NimbusKey, "ObjectName", RegValue.S(@"OFFICE\someone")); e = RemovedService(w, "OldVpnSvc", out h); later("an account with a password", "password", w, h, e, "OldVpnSvc");

            // a backup changed since: neither made nor imported
            w = Nimbus(); e = RemovedService(w, "OldVpnSvc", out h); var file = e.RegBackups[0]; File.WriteAllText(file, File.ReadAllText(file).Replace("\"Start\"=dword:00000002", "\"Start\"=dword:00000003"), Encoding.Unicode); w.Log.Clear();
            l = L(w); r = RegRestore.For(h, e, l); Executor.Run(r.Plan.Steps, r.Plan, l, null); said = r.Result(null, out ok); Ok(!ok && r.Now.Count == 0 && r.Changed.Count == 1 && r.Text().Contains("changed since") && w.Log.Count == 0 && !w.Keys.ContainsKey(NimbusKey) && said.Contains("changed since"), "1.7 service: a changed backup is refused altogether: " + said);

            // one with that name is there, or Windows is still deleting it: left alone, not written over
            foreach (var deleting in new[] { false, true })
            {
                w = Nimbus(); e = RemovedService(w, "OldVpnSvc", out h); w.SetValue(NimbusKey, "ImagePath", RegValue.X(@"C:\New\new.exe")); if (deleting) w.SetValue(NimbusKey, "DeleteFlag", RegValue.D(1)); w.Log.Clear();
                l = L(w); r = RegRestore.For(h, e, l); Executor.Run(r.Plan.Steps, r.Plan, l, null); said = r.Result(null, out ok);
                Ok(!ok && w.Log.Count == 0 && l.Reg.Get(NimbusKey, "ImagePath").Str == @"C:\New\new.exe" && said.Contains(deleting ? "restart Windows, then restore it again" : "there already"), "1.7 service: " + (deleting ? "still being deleted" : "a new one with its name") + ": " + said);
            }
            // Windows refuses: the old way
            w = Nimbus(); e = RemovedService(w, "OldVpnSvc", out h); w.FailCreateService = "Access is denied"; w.Log.Clear(); l = L(w); r = RegRestore.For(h, e, l); Executor.Run(r.Plan.Steps, r.Plan, l, null); said = r.Result(null, out ok); Ok(ok && w.Log.SequenceEqual(new[] { "import 001.reg" }) && said.Contains("comes back after a restart") && said.Contains("Access is denied"), "1.7 service: Windows refuses to make it: " + said);

            // a made-up list for the helper: each checked again there
            w = Nimbus(); e = RemovedService(w, "OldVpnSvc", out h); file = e.RegBackups[0]; var sha = ServiceBackup.HashFile(file); w.Log.Clear(); l = L(w);
            var copy = Path.Combine(Paths.Backups, "001.reg"); File.Copy(file, copy, true); var outside = Path.Combine(Dir, "001.reg"); File.Copy(file, outside, true); var other = Path.Combine(e.BackupDir, "mine.reg"); File.Copy(file, other, true);
            Func<string, string, string, string, string> tryIt = (name, backup, hash, dir) => { var p = new RemovalPlan { Id = "x", BackupDir = dir }; p.Steps.Add(new PlanStep { Op = Op.RecreateService, Target = name, Backup = backup, Sha = hash, Admin = true }); Executor.Run(p.Steps, p, l, null); return p.Steps[0].Ok ? null : p.Steps[0].Error; };
            foreach (var t in new[] { new[] { "OldVpnSvc", copy, sha, e.BackupDir, "from another folder" }, new[] { "OldVpnSvc", outside, sha, Dir, "from outside the backups" }, new[] { "OldVpnSvc", e.BackupDir + @"\..\..\..\001.reg", sha, e.BackupDir, "a path that climbs out" }, new[] { "OldVpnSvc", other, sha, e.BackupDir, "a name Hallow doesn't give" }, new[] { "OldVpnSvc", file, null, e.BackupDir, "no hash" }, new[] { "OldVpnSvc", file, "00", e.BackupDir, "a wrong hash" }, new[] { "Other", file, sha, e.BackupDir, "another name" }, new[] { @"..\x", file, sha, e.BackupDir, "not a name" }, new[] { "OldVpnSvc", null, sha, e.BackupDir, "no file" }, new[] { "OldVpnSvc", file, sha, null, "no folder" } })
            { var err = tryIt(t[0], t[1], t[2], t[3]); Ok(err != null && err.StartsWith("refused") && w.Log.Count == 0, "1.7 service: the helper refuses " + t[4] + " (" + err + ")"); }
            Ok(tryIt("OldVpnSvc", file, sha, e.BackupDir) == null && w.Log.Count == 1, "1.7 service: ... and does the right one");
        }

        static void ServiceAgainWindow()
        {
            HistoryStore h; var w = Nimbus(); var e = RemovedService(w, "OldVpnSvc", out h); w.Save(Paths.FakeWorld); if (File.Exists(Paths.History)) File.Delete(Paths.History);
            var c = new Controller(FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)), new UninstallSettings(), false); c.Launcher = new InProcessLauncher(); c.ScanNow(); var win = new MainWindow(c); c.Win = win; c.History.Entries.Add(e); c.History.Save(); c.History = HistoryStore.Load(Paths.History); e = c.History.Entries[0]; win.Go("history");
            string msg = "pending"; c.RestoreBackup(e, m => msg = m); Ok(Pump(() => msg != "pending", 30000) && msg == null && e.Restored && c.RestoreNote.Contains("is there again") && FakeLayers.WorldOf(c.L).Services.Any(s => s.Name == "OldVpnSvc"), "1.7 service: from History, after a restart of the app: " + (msg ?? c.RestoreNote));
            Pump(() => !c.Scanning && !c.Busy, 10000); win.ClosingForQuit = true; win.Close();
        }
    }
}
