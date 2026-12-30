// Hallow Uninstall - removes apps completely, leftovers included. Part of the Hallow family: a normal window (no tray icon), the
// family pipe "HallowFamily.Uninstall.<user>" (counts only), status.json, theme.json light / dark + accent, crash reports that stay
// on this PC (paths scrubbed), updates from GitHub that ask first, --snap for developer screenshots.
//   HallowUninstall.exe                       the window (a second start brings the first one up)
//   HallowUninstall.exe --cmd <line>          a family-pipe command (ping / status / open / menu / invoke / quit)
//   HallowUninstall.exe --helper <plan> <sha> the elevated helper (started by the app itself, with Windows' admin prompt)
//   HallowUninstall.exe --helper-batch <plan> <sha>  v1.3: a bulk uninstall's machine-wide uninstallers (the same helper rules, one prompt)
//   HallowUninstall.exe --snap <folder>       PNGs of every page, dark and light, from a made-up world
//   HallowUninstall.exe --probe [folder] [--list]  read-only counts from this PC (developer check; changes nothing)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("Hallow Uninstall")]
[assembly: AssemblyProduct("Hallow Uninstall")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("Removes apps completely, leftovers included - and finds what Windows forgot")]
[assembly: AssemblyVersion("1.8.0.0")]
[assembly: AssemblyFileVersion("1.8.0.0")]

namespace HallowUninstall
{
    public static class Program
    {
        public const string Version = "1.8";
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            int bi = Array.IndexOf(args, "--helper-batch");   // v1.3: a bulk uninstall's machine-wide uninstallers (one admin prompt)
            if (bi >= 0)
            {
                if (bi + 2 >= args.Length) return 2;
                return BatchHelper.Main(args[bi + 1], args[bi + 2], () => Paths.TestMode ? FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)) : RealLayers.Make());
            }
            int hi = Array.IndexOf(args, "--helper");
            if (hi >= 0)
            {
                if (hi + 2 >= args.Length) return 2;
                return Helper.Main(args[hi + 1], args[hi + 2], () => Paths.TestMode ? FakeLayers.Make(FakeWorld.Load(Paths.FakeWorld)) : RealLayers.Make());
            }
            int pi = Array.IndexOf(args, "--probe");
            if (pi >= 0) return Probe.Run(args.Skip(pi + 1).FirstOrDefault(a => !a.StartsWith("--")), args.Contains("--list"));
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; UninstallSettings.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]); return 0;
            }
            var startS = UninstallSettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowUninstall" + leaf, out created);
            if (!created)
            {
                var page = args.FirstOrDefault(a => !a.StartsWith("--"));
                for (int i = 0; i < 12; i++) { var r = Family.Send("Uninstall", "open" + (page != null ? " " + page : ""), 5000); if (r != null) return r.StartsWith("ok") ? 0 : 1; Thread.Sleep(250); }
                return 2;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            Layers layers;
            if (Paths.TestMode)
            {
                var fw = File.Exists(Paths.FakeWorld) ? FakeWorld.Load(Paths.FakeWorld) : new FakeWorld();
                layers = FakeLayers.Make(fw);
            }
            else layers = RealLayers.Make();
            var c = new Controller(layers, startS, false);
            c.Start();
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowUninstall.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowUninstall\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                var fill = (Color)ColorConverter.ConvertFromString(Accent.FillHex); var line = (Color)ColorConverter.ConvertFromString(Accent.TextHex);
                d["SelBg"] = Frozen(Color.FromArgb((byte)(Look.IsLight ? 0x38 : 0x40), fill.R, fill.G, fill.B));
                d["SelLine"] = Frozen(Color.FromArgb(0xB0, line.R, line.G, line.B));
                d["HoverBg"] = Frozen(Look.IsLight ? Color.FromArgb(0x0E, 0, 0, 0) : Color.FromArgb(0x10, 255, 255, 255));
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowUninstall.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
        public static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }
    }

    public static class Native
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr thread, int priority);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        // v1.3: THREAD_MODE_BACKGROUND_BEGIN / END - this thread's CPU, disk and memory priority go to "background"
        public static void Background(bool on) { try { SetThreadPriority(GetCurrentThread(), on ? 0x00010000 : 0x00020000); } catch { } }
    }

    public class Controller
    {
        public static Controller Current;
        public readonly UninstallSettings S;
        public Layers L;
        public readonly bool SnapMode;
        public List<InstalledApp> Apps = new List<InstalledApp>();
        public ScanResult Orphans = new ScanResult();
        public List<StartupEntry> StartupItems = new List<StartupEntry>();   // v1.4: what starts when you sign in (read with every scan)
        public HistoryStore History;
        public volatile bool Scanning, Busy; public DateTime? LastScan;
        public MainWindow Win;
        public readonly PhoneSession Phone;   // v1.6: the Phone page
        public WatchStore Watches;            // v1.6: "Watch an install"
        public IHelperLauncher Launcher;
        public string HelperExe = Program.ExePath;
        public event Action Changed;
        public string Doing;     // v1.6: what a short piece of work is, for the status bar (null = an uninstall or removal)
        public string Message;   // shown at the top of the window (crash notice, update ...)
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        DispatcherTimer statusSoon; string lastStatus; bool exiting;

        public Controller(Layers l, UninstallSettings s, bool snap)
        {
            Current = this; L = l; S = s ?? new UninstallSettings(); SnapMode = snap; Phone = new PhoneSession(this);
            Watches = snap ? new WatchStore(null) : WatchStore.Load(Paths.Watched); L.Watched = id => Watches.For(id);
            History = snap ? new HistoryStore(null) : HistoryStore.Load(Paths.History);
            Launcher = Paths.TestMode || snap ? (IHelperLauncher)new TestLauncher() : new ElevatedLauncher();
        }
        public void Start()
        {
            Family.Serve("Uninstall", Command);
            Win = new MainWindow(this); Win.Show();
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            ShowCrashNotice();
            Rescan();
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
        }
        void Fire()
        {
            var h = Changed; if (h != null) h(); WriteStatus(false);
            if (sizesPending && !Busy && !Scanning && !sizeWalking && !exiting) StartSizes();   // v1.3: a walk an uninstall paused goes on
        }
        public void Say(string msg) { Message = msg; Fire(); }
        public void SetBusy(bool on) { Busy = on; Doing = on ? "Working on the phone" : null; Fire(); }   // v1.6: while a phone is being changed

        // ================================================================ scanning (read only)
        public void Rescan()
        {
            if (Scanning) return;
            Scanning = true; sizeGen++; Fire();   // v1.3: a rescan stops the size walk (a new one starts after it)
            if (SnapMode) { ScanNow(); Scanning = false; Fire(); return; }
            new Thread(() =>
            {
                List<InstalledApp> apps = null; ScanResult orph = null; string err = null; List<StartupEntry> start = null;
                try
                {
                    apps = Inventory.All(L, true);
                    if (S.MeasureSizes) try { Sizes.Apply(L, apps, Cache, Fmt.Now); } catch { }   // v1.3: sizes measured before (cached) at once
                    orph = Scanner.Orphans(L, apps);
                    try { start = StartupList.Read(L); } catch { start = new List<StartupEntry>(); }   // v1.4
                }
                catch (Exception e) { err = e.Message; }
                ui.BeginInvoke(new Action(() =>
                {
                    Scanning = false;
                    if (apps != null) { Apps = apps; Orphans = orph; StartupItems = start ?? new List<StartupEntry>(); LastScan = DateTime.Now; }
                    if (err != null) Message = "The scan didn't finish: " + Crash.NoPaths(err);
                    Fire();
                    if (apps != null) StartSizes();
                }));
            }) { IsBackground = true, Name = "scan" }.Start();
        }
        // --snap and the tests: everything at once, sizes included (fake world only)
        public void ScanNow()
        {
            Apps = Inventory.All(L, true);
            if (S.MeasureSizes) { var todo = Sizes.Apply(L, Apps, Cache, Fmt.Now); Sizes.Measure(L, todo, Apps, Cache, null, null); if (!SnapMode) Cache.Save(); }
            Orphans = Scanner.Orphans(L, Apps); StartupItems = StartupList.Read(L); LastScan = DateTime.Now;
        }

        // ================================================================ v1.3: folder sizes (background, low priority, cached)
        SizeCache sizeCache; volatile int sizeGen; bool sizeWalking, sizesPending;
        public int SizesLeft;   // apps still to measure (the status bar says so)
        public SizeCache Cache { get { if (sizeCache == null) sizeCache = SnapMode ? new SizeCache(null) : SizeCache.Load(Paths.SizeCache); return sizeCache; } }
        public void StartSizes()
        {
            sizesPending = false;
            if (!S.MeasureSizes || SnapMode) { SizesLeft = 0; return; }
            var gen = ++sizeGen; var all = Apps.ToList(); var cache = Cache; var fake = L.IsFake;
            sizeWalking = true;
            new Thread(() =>
            {
                bool finished = false;
                if (!fake) Native.Background(true);   // low CPU and disk priority for this thread (Windows' background mode)
                try
                {
                    var todo = Sizes.Apply(L, all, cache, Fmt.Now).Where(a => !a.SizeMeasured).ToList();
                    ui.BeginInvoke(new Action(() => { if (gen == sizeGen) { SizesLeft = todo.Count; if (Win != null) Win.SizesChanged(null); } }));
                    finished = Sizes.Measure(L, todo, all, cache, () => gen != sizeGen || Busy || exiting,
                        a => ui.BeginInvoke(new Action(() => { if (gen != sizeGen) return; SizesLeft = Math.Max(0, SizesLeft - 1); if (Win != null) Win.SizesChanged(a); })));
                }
                catch { }
                cache.Save();
                if (!fake) Native.Background(false);
                ui.BeginInvoke(new Action(() =>
                {
                    if (gen != sizeGen) return;
                    sizeWalking = false; SizesLeft = 0; sizesPending = !finished && !exiting;
                    if (Win != null) Win.SizesDone();
                }));
            }) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "sizes" }.Start();
        }
        public bool MeasuringSizes { get { return sizeWalking && SizesLeft > 0; } }
        public void ShowMeasuring(int left) { if (SnapMode) { sizeWalking = true; SizesLeft = left; } }   // --snap only: the status bar while a walk runs
        public void StopSizes() { sizeGen++; sizeWalking = false; sizesPending = false; SizesLeft = 0; if (Win != null) Win.SizesDone(); }

        // ================================================================ uninstalling
        // runs the app's own uninstaller (or msiexec / package removal), then the leftover scan; done(still installed?, leftovers, error)
        public void Uninstall(InstalledApp a, bool silent, Func<bool> stop, Action<bool, ScanResult, string> done)
        {
            Busy = true; Fire();
            new Thread(() =>
            {
                string err = null; bool still = false; ScanResult left = null;
                try
                {
                    err = AppUninstaller.Run(L, a, silent, stop);
                    still = AppUninstaller.StillInstalled(L, a);
                    if (!still) left = LeftoversOf(a);
                }
                catch (Exception e) { err = e.Message; }
                ui.BeginInvoke(new Action(() => { Busy = false; Fire(); done(still, left, err); }));
            }) { IsBackground = true, Name = "uninstall" }.Start();
        }
        public ScanResult LeftoversOf(InstalledApp a)
        {
            var others = Inventory.All(L, true).Where(x => x.Id != a.Id).ToList();
            return Scanner.Leftovers(L, a, others);
        }
        public void LeftoversAsync(InstalledApp a, Action<ScanResult> done)
        {
            if (SnapMode) { done(LeftoversOf(a)); return; }
            Busy = true; Fire();
            new Thread(() => { ScanResult r = null; try { r = LeftoversOf(a); } catch { r = new ScanResult(); } ui.BeginInvoke(new Action(() => { Busy = false; Fire(); done(r); })); }) { IsBackground = true }.Start();
        }

        // ================================================================ v1.6: watch an install (a list before, a list after - read only)
        void WatchWork(Func<WatchSnap> take, Action<WatchSnap> done)
        {
            if (Busy) return; Busy = true; Doing = "Noting what's on this PC..."; Fire(); WatchSnap s = null;
            Action end = () => { Busy = false; Doing = null; if (s == null || !s.Areas.ContainsKey(Watch.Apps)) Say("The list of what's on this PC couldn't be read. Nothing was noted."); else done(s); };
            if (SnapMode) { s = take(); end(); return; }
            new Thread(() => { try { s = take(); } catch { } ui.BeginInvoke(end); }) { IsBackground = true, Name = "watch" }.Start();
        }
        public void StartWatch()
        {
            if (Watches.Watching) return;
            WatchWork(() => Watch.Take(L, Fmt.Clock()), s => { Watches.Data.Before = s; if (!Watches.Save()) { Watches.Data.Before = null; Say("Hallow couldn't save its note, so it isn't watching."); return; } Fire(); });
        }
        public void FinishWatch()
        {
            if (!Watches.Watching) return; var before = Watches.Data.Before; List<WatchRecord> r = null;
            WatchWork(() => { var after = Watch.Take(L, Fmt.Clock()); r = Watch.Difference(L, before, after); return after; }, s =>
            {
                lock (Watches) { Watches.Add(r); Watches.Data.Before = null; }
                Say(Watch.Summary(r) + (Watches.Save() ? "" : " It couldn't be saved, so it's only known until Hallow Uninstall closes.")); Rescan();
            });
        }
        public void CancelWatch() { if (Busy) return; Watches.Data.Before = null; Watches.Save(); Fire(); }
        public void ForgetWatches() { if (Busy) return; lock (Watches) Watches.Data.Records.Clear(); Watches.Save(); Fire(); }

        // ================================================================ v1.2: bulk uninstall
        public BulkBatch Batch;   // the batch running (or under review / done) - null when there's none
        // runs the batch's uninstallers one after another, then the one combined leftover scan; one History entry per app
        public void RunBatch(BulkBatch b, Action<BulkItem> progress, Action done)
        {
            if (Busy || b == null) return;
            Busy = true; Batch = b; Fire();
            Action finish = () =>
            {
                var entries = Bulk.Entries(b); History.Add(entries);
                Busy = false; Fire(); done();
            };
            // v1.3: the machine-wide apps go to the elevated helper together - one admin prompt (in --snap: the same steps, in this process)
            var viaHelper = b.Items.Any(i => i.ViaHelper);
            if (SnapMode) { Bulk.Run(L, b, progress, ms => { }, viaHelper ? items => BatchHelper.RunInProcess(L, b, items, progress) : (Action<List<BulkItem>>)null); Bulk.Leftovers(L, b); finish(); return; }
            new Thread(() =>
            {
                try
                {
                    Action<BulkItem> tell = it => ui.BeginInvoke(new Action(() => { if (progress != null) progress(it); WriteStatus(false); }));
                    Action<List<BulkItem>> elevated = null;
                    if (viaHelper) elevated = items => BatchHelper.RunViaHelper(L, b, items, Launcher, HelperExe, tell, () => L.IsFake && Paths.FakeWorld != null ? FakeWorld.Load(Paths.FakeWorld) : null, ms => Thread.Sleep(ms));
                    Bulk.Run(L, b, tell, ms => Thread.Sleep(ms), elevated);
                    Bulk.Leftovers(L, b);
                }
                catch (Exception e) { b.Problem = "The batch stopped: " + Crash.NoPaths(e.Message); if (b.Left == null) b.Left = new ScanResult(); }
                ui.BeginInvoke(finish);
            }) { IsBackground = true, Name = "bulk" }.Start();
        }
        // removes the batch's ticked leftovers as ONE plan (one admin prompt for all of them); each step goes into its app's History entry
        public void RemoveBatch(BulkBatch b, List<Finding> chosen, bool restorePoint, Action done)
        {
            if (chosen.Count == 0 || Busy) return;
            Busy = true; Fire();
            var plan = Planner.Build("Bulk uninstall (" + Fmt.Count(b.Count(BulkState.Done), "app") + ")", chosen, restorePoint, L.Env, Paths.Backups);
            Action<string> finish = problem =>
            {
                Bulk.Attach(b, plan, problem, chosen); History.Save();
                Busy = false; Fire(); done(); Rescan();
            };
            new Thread(() =>
            {
                string problem = null;
                try { problem = Remover.Run(plan, L, Launcher, HelperExe, null, () => L.IsFake && Paths.FakeWorld != null ? FakeWorld.Load(Paths.FakeWorld) : null); }
                catch (Exception e) { problem = "Removal stopped: " + Crash.NoPaths(e.Message); }
                ui.BeginInvoke(new Action(() => finish(problem)));
            }) { IsBackground = true, Name = "remove" }.Start();
        }
        // removes the ticked findings (admin part through the helper - one prompt), records history, rescans
        public void Remove(string title, List<Finding> chosen, bool restorePoint, Action<HistoryEntry> done) { Remove(title, chosen, null, 0, restorePoint, done); }
        // v1.4: offered = everything the page offered (what wasn't ticked is kept in History, with why - for the removal report)
        public void Remove(string title, List<Finding> chosen, IList<Finding> offered, int protectedAc, bool restorePoint, Action<HistoryEntry> done)
        {
            if (chosen.Count == 0) return;
            Busy = true; Fire();
            var plan = Planner.Build(title, chosen, restorePoint, L.Env, Paths.Backups);
            new Thread(() =>
            {
                string problem = null;
                try { problem = Remover.Run(plan, L, Launcher, HelperExe, null, () => L.IsFake && Paths.FakeWorld != null ? FakeWorld.Load(Paths.FakeWorld) : null); }
                catch (Exception e) { problem = "Removal stopped: " + Crash.NoPaths(e.Message); }
                ui.BeginInvoke(new Action(() =>
                {
                    var entry = History.Record(plan, problem, offered, chosen, protectedAc);
                    Busy = false; Fire(); done(entry); Rescan();
                }));
            }) { IsBackground = true, Name = "remove" }.Start();
        }
        public string RestoreNote;   // v1.7: what the last registry restore did, when it went well
        public void RestoreBackup(HistoryEntry e, Action<string> done)
        {
            var what = RegRestore.For(History, e, L); var plan = what.Plan; RestoreNote = null; if (plan == null) { done("There's no registry backup to restore."); return; }
            Busy = true; Fire();
            new Thread(() =>
            {
                string problem = null;
                try { problem = Remover.Run(plan, L, Launcher, HelperExe, null, () => L.IsFake && Paths.FakeWorld != null ? FakeWorld.Load(Paths.FakeWorld) : null); } catch (Exception x) { problem = Crash.NoPaths(x.Message); }
                ui.BeginInvoke(new Action(() =>
                {
                    bool ok; var said = what.Result(problem, out ok); if (ok) { e.Restored = true; History.Save(); RestoreNote = said; }
                    Busy = false; Fire(); done(ok ? null : said); Rescan();
                }));
            }) { IsBackground = true, Name = "restore" }.Start();
        }
        // ================================================================ v1.4: files back from the Recycle Bin (History)
        // the bin items this app sent there for the entry (read now; matched by original path + time deleted)
        public List<BinPick> BinPicks(HistoryEntry e)
        {
            List<BinItem> bin; try { bin = L.Bin == null ? new List<BinItem>() : L.Bin.Items(); } catch { bin = new List<BinItem>(); }
            return BinRestore.Match(e, bin, p => L.Fs.DirExists(p) || L.Fs.FileExists(p), L.Env);
        }
        public void RestoreFiles(HistoryEntry e, List<BinPick> picks, Action<string> done)
        {
            var plan = BinRestore.Plan(e, picks, Paths.Backups);
            if (plan.Steps.Count == 0) { done("Nothing to put back."); return; }
            Busy = true; Fire();
            new Thread(() =>
            {
                string problem = null;
                try { problem = Remover.Run(plan, L, Launcher, HelperExe, null, () => L.IsFake && Paths.FakeWorld != null ? FakeWorld.Load(Paths.FakeWorld) : null); } catch (Exception x) { problem = Crash.NoPaths(x.Message); }
                ui.BeginInvoke(new Action(() =>
                {
                    int ok = 0, bad = 0;
                    foreach (var s in plan.Steps)
                    {
                        if (!s.Ok) { bad++; continue; }
                        ok++; foreach (var i in e.InBin.Where(x => PathX.Same(x.Target, s.Target))) i.Back = true;
                    }
                    History.Save();
                    Busy = false; Fire();
                    var msg = ok > 0 ? Fmt.Count(ok, "item") + " back where " + (ok == 1 ? "it was" : "they were") + "." : null;
                    if (bad > 0) msg = (msg == null ? "" : msg + " ") + Fmt.Count(bad, "item") + " couldn't be put back: " + string.Join("; ", plan.Steps.Where(s => !s.Ok).Select(s => PathX.Leaf(s.Target) + " - " + Crash.NoPaths(s.Error ?? "failed")).Take(3)) + ".";
                    if (problem != null) msg = (msg == null ? "" : msg + " ") + problem;
                    done(msg); Rescan();
                }));
            }) { IsBackground = true, Name = "unbin" }.Start();
        }

        // ================================================================ v1.4: the startup manager (on / off only - never deleted)
        // changes: entry -> on (true) / off; one plan, one admin prompt for the machine-wide ones; done(what happened)
        public void ApplyStartup(List<KeyValuePair<StartupEntry, bool>> changes, Action<string> done)
        {
            if (Busy) return;
            var plan = StartupList.Plan(changes, Paths.Backups);
            if (plan.Steps.Count == 0) { done("Nothing changed."); return; }
            Busy = true; Fire();
            Action<string> finish = problem =>
            {
                try { StartupItems = StartupList.Read(L); } catch { }
                var on = plan.Steps.Count(s => s.Ok && s.On); var off = plan.Steps.Count(s => s.Ok && !s.On); var bad = plan.Steps.Where(s => !s.Ok).ToList();
                var msg = StartupList.Summary(on, off);
                if (on + off == 0) msg = "Nothing changed.";
                if (bad.Count > 0) msg += " " + Fmt.Count(bad.Count, "change") + " didn't happen: " + string.Join("; ", bad.Select(s => s.Display + " - " + Crash.NoPaths(s.Error ?? "failed")).Take(3)) + ".";
                if (problem != null) msg += " " + problem;
                Busy = false; Fire(); done(msg);
            };
            if (SnapMode) { finish(null); return; }
            new Thread(() =>
            {
                string problem = null;
                try { problem = Remover.Run(plan, L, Launcher, HelperExe, null, () => L.IsFake && Paths.FakeWorld != null ? FakeWorld.Load(Paths.FakeWorld) : null); }
                catch (Exception x) { problem = "It stopped: " + Crash.NoPaths(x.Message); }
                if (problem != null && problem.StartsWith("The admin prompt was cancelled")) problem = "The admin prompt was cancelled - nothing for all users was changed.";
                ui.BeginInvoke(new Action(() => finish(problem)));
            }) { IsBackground = true, Name = "startup" }.Start();
        }

        // ================================================================ v1.4: the removal report (text, nothing that says who or which PC)
        public string ReportText(IList<HistoryEntry> entries)
        {
            var test = SnapMode || Paths.TestMode;
            return Report.Text(entries, L.Env, test ? "you" : Environment.UserName, test ? "DEMO-PC" : Environment.MachineName, test ? "Windows 11 (a made-up PC)" : Crash.WindowsVersion(), SnapMode ? Fmt.Now : DateTime.Now);
        }

        public void OpenRecycleBin() { if (SnapMode || Paths.TestMode) return; try { Process.Start("explorer.exe", "shell:RecycleBinFolder"); } catch { } }
        public void OpenFolder(string dir) { if (SnapMode || Paths.TestMode) return; try { Directory.CreateDirectory(dir); Process.Start("explorer.exe", "\"" + dir + "\""); } catch { } }

        // ================================================================ look
        public void ApplyLook(bool force)
        {
            var light = Look.Resolve(S.Look, Accent.FilePath); var acc = Accent.Pick(S.UseHallowAccent);
            if (!force && light == Look.IsLight && acc == Accent.Hex) return;
            Look.IsLight = light; Accent.Hex = acc; Program.LoadTheme(Application.Current); Look.TitleBars();
            if (Win != null) Win.Rebuild();
            WriteStatus(false);
        }
        void ShowCrashNotice()
        {
            var f = Crash.Files().FirstOrDefault(); if (f == null || f.Name == S.LastCrashShown) return;
            S.LastCrashShown = f.Name; S.Save();
            if (f.LastWriteTime < DateTime.Now.AddDays(-30)) return;
            Message = "Hallow Uninstall closed unexpectedly last time. A crash report was saved on this PC (Settings > About). Nothing was sent anywhere.";
        }

        // ================================================================ the family pipe (counts only)
        bool OnUi(Action a) { var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(10)) == DispatcherOperationStatus.Completed; }
        static string Ok(Dictionary<string, object> d) { return "ok " + Family.Json(d); }
        public string Command(string line)
        {
            var l = (line ?? "").Trim(); if (l.Length == 0) return "error no command";
            int sp = l.IndexOf(' '); var cmd = (sp < 0 ? l : l.Substring(0, sp)).ToLowerInvariant(); var arg = sp < 0 ? "" : l.Substring(sp + 1).Trim().ToLowerInvariant();
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Uninstall" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUi(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open") { string err = null; if (!OnUi(() => err = Open(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "menu") { List<object> items = null; return OnUi(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Uninstall" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; if (!OnUi(() => err = Invoke(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { if (Busy) return "error busy removing"; new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public string Open(string page)
        {
            var p = string.IsNullOrEmpty(page) ? "installed" : page;
            if (p != "installed" && p != "orphans" && p != "startup" && p != "phone" && p != "history" && p != "settings") return "unknown page";   // v1.4: startup, v1.6: phone
            if (Win == null) return "no window";
            Win.Go(p); Win.Bring(); return null;
        }
        public List<object> MenuItems()
        {
            Func<string, string, Dictionary<string, object>> it = (id, label) => new Dictionary<string, object> { { "id", id }, { "label", label } };
            return new List<object> { it("installed", "Installed apps"), it("orphans", "Orphans (" + Orphans.Items.Count + ")"), it("startup", "Startup apps"), it("phone", "Phone"), it("history", "History"), new Dictionary<string, object> { { "id", "-" } }, it("rescan", "Rescan"), it("settings", "Settings") };
        }
        public string Invoke(string id)
        {
            switch (id)
            {
                case "installed": case "orphans": case "startup": case "phone": case "history": case "settings": return Open(id);
                case "rescan": Rescan(); return null;
            }
            return "unknown item";
        }
        public string StatusJson()
        {
            var o = Orphans ?? new ScanResult();
            return Family.Json(new Dictionary<string, object> {
                { "app", "Uninstall" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "installedApps", Apps.Count(a => !a.IsStore) }, { "storeApps", Apps.Count(a => a.IsStore && !a.IsSystemPackage) },
                { "orphans", o.Items.Count }, { "orphanFolders", o.Items.Count(f => f.Kind == FindKind.Folder) },
                { "orphanDriversServices", o.Items.Count(f => f.Kind == FindKind.Driver || f.Kind == FindKind.Service) },
                { "orphanTasksStartup", o.Items.Count(f => f.Kind == FindKind.Task || f.Kind == FindKind.Startup) },
                { "antiCheatAdvanced", o.Advanced.Count }, { "antiCheatProtected", o.AntiCheatProtected },
                { "systemDriversInfo", o.SystemDrivers.Count },   // v1.3: drivers in System32\drivers whose maker has no app here (shown only)
                { "orphanShellExtensions", o.Items.Count(f => f.Kind == FindKind.ShellExt) }, { "browserExtensionsInfo", (o.Browser ?? new List<Finding>()).Count },   // v1.5 (counts only)
                { "historyEntries", History.Entries.Count }, { "scanning", Scanning }, { "busy", Busy },
                { "startupEntries", StartupItems.Count }, { "startupOff", StartupItems.Count(e => !e.Enabled) },   // v1.4: the startup manager (counts only)
                { "bulkQueue", Batch == null ? 0 : Batch.Items.Count(i => !i.Finished && Busy) },   // v1.2: apps still to uninstall in a running batch
                { "look", Look.IsLight ? "light" : "dark" }, { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        public void WriteStatus(bool force)
        {
            if (SnapMode) return;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); var key = System.Text.RegularExpressions.Regex.Replace(json, "\"updated\":\"[^\"]*\"", ""); if (key == lastStatus && !force) return; lastStatus = key; new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            if (force) lastStatus = null;
            statusSoon.Stop(); statusSoon.Start();
        }
        public Action ShutdownApp; public bool Exiting { get { return exiting; } }   // 1.3.1: tests (closing the window without ending the test run)
        public void Quit()
        {
            if (exiting) return; exiting = true;
            try { Family.WriteStatus(StatusJson()); } catch { }
            Family.Stopping = true;
            if (Win != null) { Win.ClosingForQuit = true; Win.Close(); }
            if (ShutdownApp != null) ShutdownApp(); else Application.Current.Shutdown();
        }

        // ================================================================ updates
        GhRelease pending; public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode || SnapMode) return;
            if (manual) UpdateText = "Checking GitHub for a newer Hallow Uninstall...";
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach GitHub - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Uninstall v" + Updater.Ver(r.Version) + " is available."; if (!manual) Message = UpdateText + " Settings > About installs it."; }
                    Fire();
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (Busy) { AskDialog.Tell(owner, "Update Hallow Uninstall", "An uninstall or removal is still running - update when it's done."); return; }
            if (!AskDialog.Confirm(owner, "Install Hallow Uninstall v" + Updater.Ver(pending.Version) + " now?", "It downloads from GitHub, checks the file, and reopens by itself.", "Update now", false)) return;
            var r = pending; UpdateText = "Updating..."; Fire();
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Uninstall reopens by itself."; Fire(); })); }) { IsBackground = true }.Start();
        }
    }

    // ---- "--probe": read-only counts from this PC (developer check). Prints counts, and service names only for clear orphans.
    public static class Probe
    {
        public static int Run(string folder, bool list)
        {
            var o = Family.ConsoleOut();
            try
            {
                if (Paths.TestMode) { o.WriteLine("probe reads the real PC - not in test mode"); return 1; }
                var l = RealLayers.Make();
                var apps = Inventory.All(l, true);
                var r = Scanner.Orphans(l, apps);
                o.WriteLine("installed desktop apps: " + apps.Count(a => !a.IsStore));
                o.WriteLine("  of which MSI: " + apps.Count(a => a.IsMsi) + ", with last-used: " + apps.Count(a => a.LastUsed.HasValue) + ", with size: " + apps.Count(a => a.SizeBytes > 0));
                o.WriteLine("store apps (not part of Windows): " + apps.Count(a => a.IsStore && !a.IsSystemPackage) + ", part of Windows: " + apps.Count(a => a.IsSystemPackage));
                o.WriteLine("orphan folders: " + r.Items.Count(f => f.Kind == FindKind.Folder) + " (high " + r.Items.Count(f => f.Kind == FindKind.Folder && f.Confidence == Conf.High) + ", medium " + r.Items.Count(f => f.Kind == FindKind.Folder && f.Confidence == Conf.Medium) + ")");
                var svc = r.Items.Where(f => f.Kind == FindKind.Driver || f.Kind == FindKind.Service).ToList();
                o.WriteLine("orphan drivers/services: " + svc.Count + " (high " + svc.Count(f => f.Confidence == Conf.High) + ", medium " + svc.Count(f => f.Confidence == Conf.Medium) + ", low " + svc.Count(f => f.Confidence == Conf.Low) + ")");
                foreach (var f in svc.Where(f => f.Confidence == Conf.High)) o.WriteLine("  clear orphan " + f.KindLabel.ToLowerInvariant() + ": " + f.Target);
                o.WriteLine("orphan tasks: " + r.Items.Count(f => f.Kind == FindKind.Task) + ", startup entries: " + r.Items.Count(f => f.Kind == FindKind.Startup));
                o.WriteLine("anti-cheat: advanced " + r.Advanced.Count + ", protected " + r.AntiCheatProtected);
                o.WriteLine("drivers in System32\\drivers with no app from their maker (shown only): " + r.SystemDrivers.Count + " (anti-cheat " + r.SystemDrivers.Count(f => f.AntiCheat != null) + ")");
                o.WriteLine("dead shell extensions: " + r.Items.Count(f => f.Kind == FindKind.ShellExt) + ", browser extensions left behind (shown only): " + r.Browser.Count + ", drivers with a device named: " + r.SystemDrivers.Count(f => f.Device != null));   // v1.5
                if (folder != null) o.WriteLine("folder given: " + (l.Fs.DirExists(folder) ? "exists" : "missing") + ", detected as orphan: " + (r.All.Any(f => f.Kind == FindKind.Folder && PathX.Same(f.Target, folder)) ? "yes" : "no"));
                if (list) foreach (var f in r.All) o.WriteLine("  " + f.KindLabel + " | " + f.Confidence + " | " + f.Target + (f.ValueName != null ? " | " + f.ValueName : "") + " | " + f.Reason);   // developer only: names and paths, to this console
                return 0;
            }
            catch (Exception e) { o.WriteLine("probe failed: " + Crash.NoPaths(e.Message)); return 1; }
        }
    }
}
