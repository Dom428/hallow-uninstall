// 1.6 tests: "Watch an install" on the FAKE world: the list before and after, what's noted, what never is, how it comes back as leftovers
// (never ticked when it's the only sign), and the notes file (old, broken, stopped half-way). Nothing on this PC is read or changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HallowUninstall.Tests
{
    public static partial class Run
    {
        const string OrchardKey = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\OrchardStudio";
        static List<WatchRecord> Watched(FakeWorld w, Action<FakeWorld> meanwhile) { var l = L(w); var a = Watch.Take(l, PhoneNow); meanwhile(w); return Watch.Difference(l, a, Watch.Take(l, PhoneNow.AddMinutes(5))); }
        static bool Noted(WatchRecord r, string target) { return r.Items.Any(i => i.Target == target); }

        static void WatchTests()
        {
            // what's noted
            var w = Demo.Build(); var log = w.Log.Count;
            var r = Watched(w, Snaps.WatchedInstall);
            Ok(w.Log.Count == log && w.Ran.Count == 0, "1.6 watch: taking the lists changes nothing");
            Ok(r.Count == 1 && r[0].AppId == OrchardKey && r[0].App == "Orchard Studio" && r[0].Items.Count == 5 && Noted(r[0], @"C:\ProgramData\osrt-cache") && Noted(r[0], @"\osrt-refresh") && r[0].Items.Any(i => i.Kind == "startup" && i.ValueName == "osrt"), "1.6 watch: the new app, its folders, task and startup entry (" + string.Join(", ", r[0].Items.Select(i => i.Target)) + ")");
            Ok(Watch.Summary(r).Contains("Orchard Studio: 3 folders, 1 scheduled task, 1 startup entry appeared"), "1.6 watch: says what it noted: " + Watch.Summary(r));
            Ok(Watched(Demo.Build(), x => x.AddDir(@"C:\ProgramData\SomethingElse")).Count == 0, "1.6 watch: no new app in Windows' list: nothing noted");
            r = Watched(Demo.Build(), x => { Snaps.WatchedInstall(x); x.AddDir(@"C:\ProgramData\Package Cache"); x.AddDir(@"C:\ProgramData\Microsoft"); x.AddDir(@"C:\Users\you\AppData\Local\HallowUninstall"); x.Tasks.Add(new TaskInfo { Path = @"\Microsoft\Windows\New", Command = "x" }); x.AddFile(@"C:\Windows\System32\newsvc.exe", 1); x.Services.Add(new ServiceInfo { Name = "newsvc", ImagePath = @"C:\Windows\System32\newsvc.exe", Type = 16 }); });
            Ok(r[0].Items.Count == 5, "1.6 watch: shared folders, Windows' own services and tasks and Hallow's folder aren't even noted");
            // an area that couldn't be read is not "everything is new"
            w = Demo.Build(); var l = L(w); var before = Watch.Take(l, PhoneNow); before.Areas.Remove(Watch.FolderPrefix + @"C:\ProgramData"); before.Areas.Remove(Watch.Tasks); Snaps.WatchedInstall(w); r = Watch.Difference(l, before, Watch.Take(l, PhoneNow));
            Ok(r.Count == 1 && !r[0].Items.Any(i => i.Kind == "task" || i.Target.StartsWith(@"C:\ProgramData")) && r[0].Items.Count == 3, "1.6 watch: a part that couldn't be read before is left out, not called new");
            Ok(!Watch.Take(L(new FakeWorld()), PhoneNow).Areas.ContainsKey(Watch.Services), "1.6 watch: an empty list of services is a failed read, not a PC without services");

            // the leftovers
            Func<FakeWorld, WatchRecord, ScanResult> left = (x, rec) => { var lx = L(x); var app = Inventory.All(lx, true).First(a => a.Id == OrchardKey); lx.Watched = id => rec != null && id == rec.AppId ? rec : null; AppUninstaller.Run(lx, app, false, null); return Scanner.Leftovers(lx, app, Inventory.All(lx, true)); };
            w = Demo.Build(); var rec1 = Watched(w, Snaps.WatchedInstall)[0]; var res = left(w, rec1);
            var cache = Find(res.Items, FindKind.Folder, @"C:\ProgramData\osrt-cache"); var noise = Find(res.Items, FindKind.Folder, @"C:\Users\you\AppData\Local\QuillUpdater"); var task = Find(res.Items, FindKind.Task, @"\osrt-refresh");
            Ok(cache != null && noise != null && task != null, "1.6 watch: what it noted and is still there is offered, also when it's named nothing like the app");
            Ok(new[] { cache, noise, task }.All(f => f != null && !f.Ticked && f.Confidence == Conf.Medium && f.Reason.Contains("not proof")), "1.6 watch: ... never ticked, and it says that's not proof");
            var run = res.Items.FirstOrDefault(f => f.Kind == FindKind.Startup && f.ValueName == "osrt");
            Ok(run != null && run.Ticked && run.Confidence == Conf.High && run.Reason.Contains("watched"), "1.6 watch: what the scan ties to the app itself keeps its confidence, and says it was seen too");
            Ok(!res.Items.Any(f => f.Target == @"C:\Program Files\Orchard Studio"), "1.6 watch: what the uninstaller took isn't offered");
            w = Demo.Build(); Watched(w, Snaps.WatchedInstall); Ok(left(w, null).Items.All(f => f.Target != @"C:\ProgramData\osrt-cache"), "1.6 watch: without a note it stays unknown, as before");
            // since then another app moved in, or the note is wrong / edited: the usual checks still decide
            w = Demo.Build(); rec1 = Watched(w, Snaps.WatchedInstall)[0]; w.AddApp("HKLM", "Tenant", "Tenant App", "Tenant Co", "1", @"C:\ProgramData\osrt-cache", "\"C:\\ProgramData\\osrt-cache\\u.exe\"", 1, null);
            foreach (var bad in new[] { @"C:\Windows\System32", @"C:\Program Files", @"C:\Users\you\Documents", @"C:\", @"C:\Program Files\Common Files\X", @"..\x", @"C:\ProgramData\Microsoft\Windows" }) { w.AddDir(@"C:\Program Files\Common Files\X"); rec1.Items.Add(new WatchItem { Kind = "folder", Target = bad }); }
            rec1.Items.Add(new WatchItem { Kind = "task", Target = @"\Microsoft\Windows\Defrag\ScheduledDefrag" }); rec1.Items.Add(new WatchItem { Kind = "startup", Target = @"HKLM\SOFTWARE\Foo", ValueName = "x" }); rec1.Items.Add(new WatchItem { Kind = "shortcut", Target = @"C:\Program Files\VideoLAN\VLC\vlc.exe" }); rec1.Items.Add(new WatchItem { Kind = "nonsense", Target = "x" });
            res = left(w, rec1); var only = res.Items.Where(f => (f.Reason ?? "").Contains("not proof")).Select(f => f.Target).ToList();
            Ok(only.SequenceEqual(new[] { @"C:\Users\you\AppData\Local\QuillUpdater" }) || only.Count == 1 && only[0].EndsWith("QuillUpdater"), "1.6 watch: another app's folder, Windows, shared places and nonsense in the note are never offered (" + string.Join(", ", only) + ")");
            // two apps at once
            r = Watched(Demo.Build(), x => { Snaps.WatchedInstall(x); x.AddApp("HKCU", "Second", "Second App", "Other", "1", null, "u.exe", 1, null); });
            Ok(r.Count == 2 && r.All(x => x.NewApps == 2) && Watch.Summary(r).Contains("Second App"), "1.6 watch: two apps appeared: noted for both, and said");

            // the notes file
            var file = Path.Combine(Dir, "local", "watch-test.json"); var st = WatchStore.Load(file); Ok(!st.Watching && st.Data.Records.Count == 0, "1.6 watch: no file: nothing watched");
            st.Data.Before = Watch.Take(L(Demo.Build()), PhoneNow); Ok(st.Save(), "1.6 watch: saved"); File.WriteAllText(file + ".tmp", "{half"); st = WatchStore.Load(file);
            Ok(st.Watching && st.Since == PhoneNow && st.Data.Before.Areas[Watch.Services].Count > 0, "1.6 watch: goes on after a restart, also with a half-written file next to it");
            st.Add(new[] { rec1 }); st.Add(new[] { rec1 }); st.Data.Before = null; st.Save(); st = WatchStore.Load(file); Ok(!st.Watching && st.Data.Records.Count == 1 && st.For(OrchardKey.ToLowerInvariant()) != null && st.For("x") == null, "1.6 watch: one note per app, found by its entry");
            foreach (var t in new[] { "{broken", "null", "{\"Records\":null}", "{\"Records\":[null,{\"AppId\":\"x\",\"Items\":[null,{}]}],\"Before\":{\"Areas\":null}}" }) { File.WriteAllText(file, t); st = WatchStore.Load(file); Ok(!st.Watching && st.Data.Records.All(x => x.Items.Count == 0), "1.6 watch: a broken notes file is harmless: " + t); }

            // the whole way in the window
            var c = new Controller(FakeLayers.Make(Demo.Build()), new UninstallSettings(), true); c.ScanNow(); var win = new MainWindow(c); c.Win = win;
            c.FinishWatch(); Ok(c.Watches.Data.Records.Count == 0, "1.6 watch: Finish without a start does nothing");
            win.StartWatch(); Ok(c.Watches.Watching && !c.Busy, "1.6 watch: started"); Snaps.WatchedInstall(FakeLayers.WorldOf(c.L)); c.FinishWatch();
            Ok(!c.Watches.Watching && c.Watches.Data.Records.Count == 1 && c.Message.StartsWith("Noted for Orchard Studio"), "1.6 watch: finished and noted");
            var orch = c.Apps.First(a => a.Id == OrchardKey); AppUninstaller.Run(c.L, orch, false, null); win.StartFlow(orch); win.SetLeftovers(c.LeftoversOf(orch));
            Ok(win.FlowLeft.Items.Any(f => f.Target == @"C:\ProgramData\osrt-cache" && !win.FlowTicks.Contains(f.Id)) && win.FlowTicks.Count > 0, "1.6 watch: on the leftovers page, unticked");
            win.StartWatch(); c.CancelWatch(); Ok(!c.Watches.Watching && c.Watches.Data.Records.Count == 1, "1.6 watch: Stop watching notes nothing"); c.ForgetWatches(); Ok(c.Watches.Data.Records.Count == 0, "1.6 watch: forgotten");
            win.ClosingForQuit = true; win.Close();
        }
    }
}
