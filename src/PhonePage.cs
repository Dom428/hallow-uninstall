// Hallow Uninstall 1.6 - the Phone page: an Android phone over USB - what's on it, when each app was last opened and who put it there;
// remove apps you installed, turn built-in extras off (and on again). Nothing touches adb until you press "Look for a phone", nothing
// is ticked for you, and the confirmation lists every app by name.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowUninstall
{
    // what the page works on: finding the phone, reading it, changing it (in the background; --snap: at once, on the made-up phone)
    public class PhoneSession
    {
        public const string ToolsPage = "https://developer.android.com/tools/releases/platform-tools";
        readonly Controller C; readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        public string State = "start";   // start | noadb | clash | looking | none | unauthorized | offline | several | error | reading | list | running | done
        public string Exe, Error; public List<PhoneDevice> Devices = new List<PhoneDevice>(); public PhoneDevice Device;
        public PhoneScan Scan; public PhoneRun Run; public volatile bool Stop; public bool Checking;
        public PhoneSession(Controller c) { C = c; }
        IAdb Adb { get { return C.L.Adb; } }
        public bool Working { get { return State == "looking" || State == "reading" || State == "running" || Checking; } }

        void Async(Action work, Action done)
        {
            if (C.SnapMode) { work(); done(); return; }
            new Thread(() => { try { work(); } catch (Exception e) { Error = Crash.NoPaths(e.Message); } ui.BeginInvoke(done); }) { IsBackground = true, Name = "phone" }.Start();
        }
        void Show() { if (C.Win != null && C.Win.Page == "phone") C.Win.PhoneChanged(); }

        // looks for adb.exe, then for phones; one phone that's ready is read at once
        public void Look()
        {
            if (Working || C.Busy) return;
            State = "looking"; Error = null; Device = null; Scan = null; Run = null; Show();
            string next = "error"; string exe = null; List<PhoneDevice> l = new List<PhoneDevice>();
            Async(() =>
            {
                exe = Adb == null ? null : Adb.Find(C.S.AdbPath); if (exe == null) { next = "noadb"; return; }
                var clash = Adb.Clash(exe); if (clash != null) { Error = clash; next = "clash"; return; }
                string err; l = new PhoneReader(Adb, exe).Devices(out err); if (err != null) { Error = err; return; }
                next = l.Count == 0 ? "none" : l.Count > 1 ? "several" : StateOf(l[0]);
            }, () => { Exe = exe; Devices = l; State = next; if (next == "ready") Read(l[0]); else Show(); });
        }
        public static string StateOf(PhoneDevice d) { return d.Ready ? "ready" : d.State == "unauthorized" || d.State == "authorizing" ? "unauthorized" : "offline"; }
        public void Choose(PhoneDevice d) { if (Working || C.Busy || d == null) return; var s = StateOf(d); if (s == "ready") Read(d); else { Devices = new List<PhoneDevice> { d }; State = s; Show(); } }
        public void Read(PhoneDevice d)
        {
            if (d == null || C.Busy) return;
            Device = d; Run = null; State = "reading"; Error = null; Show(); PhoneScan s = null;
            Async(() => s = new PhoneReader(Adb, Exe).Scan(d, Fmt.Clock()), () =>
            {
                if (s == null || s.Problem != null) { Error = "Hallow couldn't read the phone: " + (s == null ? Error ?? "no details" : s.Problem) + "."; State = "error"; }
                else { Scan = s; State = "list"; }
                Show();
            });
        }
        // one after another; C.Busy keeps the rest of the app (and quitting) waiting
        public void Change(List<PhoneStep> steps)
        {
            if (Working || C.Busy || Device == null || steps.Count == 0) return;
            var run = new PhoneRun { Steps = steps, Phone = Device.Title, Started = Fmt.Clock() }; var serial = Device.Serial; var dev = Device;
            Run = run; Stop = false; State = "running"; C.SetBusy(true); Show(); bool ended = false;
            Async(() =>
            {
                try { new PhoneRunner(Adb, Exe, serial).Go(run, () => Stop, () => { if (!C.SnapMode) ui.BeginInvoke(new Action(() => { if (ended) return; PhoneHistory.Record(C.History, run, dev); Show(); })); }); }
                catch (Exception e) { run.Problem = "It stopped: " + Crash.NoPaths(e.Message); foreach (var s in run.Steps.Where(x => x.State == "waiting" || x.State == "running")) { s.Message = s.State == "running" ? "Hallow can't tell whether this one went through. Look on the phone." : "Not done."; s.State = s.State == "running" ? "unsure" : "notdone"; } }
            }, () => { ended = true; State = "done"; Error = null; PhoneHistory.Record(C.History, run, dev); C.SetBusy(false); Show(); });
        }
        // v1.7: from History - finds the same phone and puts one app back; the Phone page's list is read again if it's that phone's
        public void PutBack(HistoryEntry e, HistoryItem i, Action<string> done)
        {
            if (Working || C.Busy || !PhoneHistory.CanPutBack(e, i)) return;
            PutBackResult r = null; C.SetBusy(true);
            Async(() => { try { r = PhoneHistory.PutBack(Adb, C.S.AdbPath, e, i); } catch (Exception x) { r = new PutBackResult { Message = "It stopped: " + Crash.NoPaths(x.Message) + " Look on the phone.", Left = i.Left }; } }, () =>
            {
                if (r.Back) PhoneHistory.MarkBack(C.History, e.PhoneId, i.Op, i.Target); i.Left = r.Left; C.History.Save(); C.SetBusy(false); done(r.Message);
                if (r.Changed && State == "list" && Device != null && Device.Serial == r.Serial) Read(Device);
            });
        }
        public void CheckAgain()
        {
            if (Working || C.Busy || Run == null || Device == null) return;
            Checking = true; Error = null; Show(); string err = null; var run = Run; var serial = Device.Serial;
            Async(() => err = new PhoneRunner(Adb, Exe, serial).Recheck(run), () => { Checking = false; Error = err ?? Error; Show(); });
        }
        public void OpenToolsPage() { if (C.SnapMode || Paths.TestMode) return; try { using (Process.Start(new ProcessStartInfo(ToolsPage) { UseShellExecute = true })) { } } catch { } }
    }

    public partial class MainWindow
    {
        public readonly HashSet<string> PhoneTicks = new HashSet<string>(StringComparer.Ordinal);
        public string PhoneFilter = "apps", PhoneSearch = "", PhoneSort = "name";
        ContentControl phoneSel, phoneList;
        PhoneSession Ph { get { return C.Phone; } }

        public void PhoneChanged()
        {
            if (Ph.Scan == null) PhoneTicks.Clear(); else PhoneTicks.RemoveWhere(p => { var a = Ph.Scan.Get(p); return a == null || a.Do == null; });
            Refresh();
        }
        // the filtered, sorted list
        public List<PhoneApp> PhoneVisible()
        {
            var s = Ph.Scan; if (s == null) return new List<PhoneApp>();
            var now = Fmt.Clock(); IEnumerable<PhoneApp> q = s.Apps; var t = (PhoneSearch ?? "").Trim();
            if (t.Length > 0) q = q.Where(a => a.Title.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 || a.Package.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 || PhoneTable.InstallerName(a.Installer).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
            switch (PhoneFilter)
            {
                case "bloat": q = q.Where(a => a.Bloat != null); break;
                case "unused": q = q.Where(a => a.Do != null && PhoneRules.LongUnused(a, s, now)); break;
                case "off": q = q.Where(a => a.Off); break;
                case "system": q = q.Where(a => a.System); break;
                default: q = q.Where(a => !a.System || a.Locked == null || a.Bloat != null); break;   // yours, and built-in extras - not the hundreds of parts of the phone itself
            }
            switch (PhoneSort)
            {
                case "used": q = q.OrderBy(a => a.LastUsed ?? DateTime.MinValue).ThenBy(a => a.Title, StringComparer.OrdinalIgnoreCase); break;
                case "from": q = q.OrderBy(a => a.System).ThenBy(a => PhoneTable.InstallerName(a.Installer), StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Title, StringComparer.OrdinalIgnoreCase); break;
                default: q = q.OrderBy(a => a.Title, StringComparer.OrdinalIgnoreCase); break;
            }
            return q.ToList();
        }
        public List<PhoneApp> PhoneTicked() { return Ph.Scan == null || Ph.Scan.ReadOnly != null ? new List<PhoneApp>() : Ph.Scan.Apps.Where(a => a.Do != null && PhoneTicks.Contains(a.Package)).OrderBy(a => a.Title, StringComparer.OrdinalIgnoreCase).ToList(); }
        static List<PhoneStep> StepsOf(IEnumerable<PhoneApp> l) { return l.Select(a => new PhoneStep { Package = a.Package, Name = a.Name, Do = a.Do }).ToList(); }

        public void PhoneGo()
        {
            var l = PhoneTicked(); if (l.Count == 0 || C.Busy || Ph.Working) return;
            if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, PhoneWords.Title(l), PhoneWords.Confirm(l, Ph.Device.Title), l.All(a => a.Do == PhoneDo.TurnOff) ? "Turn off" : l.All(a => a.Do == PhoneDo.Remove) ? "Remove" : "Remove and turn off", true)) return;
            Ph.Change(StepsOf(l));
        }
        public void PhoneTurnOn(PhoneApp a)
        {
            if (a == null || !a.CanTurnOn || C.Busy || Ph.Working) return;
            if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, PhoneWords.OnTitle(a), PhoneWords.OnText(a), "Turn on", false)) return;
            PhoneTicks.Remove(a.Package); Ph.Change(new List<PhoneStep> { new PhoneStep { Package = a.Package, Name = a.Name, Do = PhoneDo.TurnOn } });
        }
        void ChooseAdb()
        {
            if (C.SnapMode || Paths.TestMode) return;
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose adb.exe (in Google's platform-tools folder)", Filter = "adb.exe|adb.exe", CheckFileExists = true };
            if (d.ShowDialog(this) != true) return;
            if (!AdbFinder.Usable(d.FileName)) { AskDialog.Tell(this, "That isn't one Hallow can use", "Choose the file called adb.exe, in a folder on this PC."); return; }
            C.S.AdbPath = d.FileName; C.S.Save(); if (Page == "phone") Ph.Look(); else Rebuild();
        }
        void PhoneReport()
        {
            if (Ph.Run == null || C.SnapMode || Paths.TestMode) return;
            new ReportDialog(this, PhoneWords.Report(Ph.Run, Fmt.Clock()), "Phone report", "What was removed or turned off on the phone, and what appeared since. App names only - the phone's serial number is left out.", "Hallow phone report").ShowDialog();
        }

        UIElement PhonePage()
        {
            switch (Ph.State)
            {
                case "list": return PhoneListPage();
                case "running": case "done": return PhoneRunPage();
            }
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            sp.Children.Add(Header("Phone", "Clean up an Android phone over USB: see what's on it, when each app was last opened and who put it there. Remove apps, and turn off built-in ones you don't want."));
            var card = new StackPanel(); var btns = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            Action<Button> add = b => { b.Margin = new Thickness(0, 0, 8, 4); btns.Children.Add(b); };
            Action<string> h = t => card.Children.Add(Ui.Heading(t));
            Action<string> say = t => { var x = Wrap(t, "Text"); x.Margin = new Thickness(0, card.Children.Count > 1 ? 6 : 0, 0, 8); card.Children.Add(x); };
            Action<string[]> steps = l =>
            {
                for (int i = 0; i < l.Length; i++)
                {
                    var g = new Grid { Margin = new Thickness(0, 2, 0, 4) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.Children.Add(new TextBlock { Text = (i + 1).ToString(CultureInfo.InvariantCulture) + ".", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Accent.Brush });
                    var x = Wrap(l[i], "Text"); Grid.SetColumn(x, 1); g.Children.Add(x); card.Children.Add(g);
                }
            };
            Func<string, Button> look = t => { var b = Ui.Primary(t, Ph.Look); b.IsEnabled = !C.Busy; return b; };
            switch (Ph.State)
            {
                case "looking": h("Looking for a phone..."); say("If the phone asks \"Allow USB debugging?\", unlock it and tap Allow."); break;
                case "reading": h("Reading " + (Ph.Device == null ? "the phone" : Ph.Device.Title) + "..."); say("The list of apps, when each was last opened, and which ones the phone needs. Nothing is changed. This can take up to a minute."); break;
                case "noadb":
                    h("Hallow needs adb, Google's own tool for talking to Android phones");
                    say("It isn't on this PC (or not where Hallow looks: the adb.exe chosen here, the PATH, and Android Studio's SDK folders). Hallow doesn't download it for you.");
                    steps(new[] { "Open Google's page and download \"SDK Platform-Tools for Windows\" (a zip).", "Unpack it to a folder you'll keep, for example C:\\Android.", "Press \"Choose adb.exe\" and pick adb.exe in the platform-tools folder." });
                    add(Ui.Primary("Open Google's page", Ph.OpenToolsPage)); add(Ui.Btn("Choose adb.exe...", null, ChooseAdb)); add(Ui.Ghost("Look again", null, Ph.Look));
                    var url = Ui.Small(PhoneSession.ToolsPage); card.Children.Add(url);
                    break;
                case "clash": h("Another program is using adb"); say(Ph.Error); add(look("Look again")); add(Ui.Btn("Choose adb.exe...", null, ChooseAdb)); break;
                case "none":
                    h("No phone found"); say("Check these, then look again:"); steps(ConnectSteps);
                    say("USB debugging greyed out on a Samsung? Switch off Settings > Security and privacy > Auto Blocker first (and on again when you're done)."); add(look("Look again"));
                    break;
                case "unauthorized":
                    h("The phone hasn't allowed this PC yet");
                    steps(new[] { "Unlock the phone. It asks \"Allow USB debugging?\".", "Tick \"Always allow from this computer\" and tap Allow. Then look again." });
                    say("No box on the phone? In Settings > Developer options, switch USB debugging off and on again. Still nothing: tap \"Revoke USB debugging authorizations\" there, then unplug the phone and plug it in again.");
                    say("USB debugging greyed out on a Samsung? Switch off Settings > Security and privacy > Auto Blocker first (and on again when you're done)."); add(look("Look again"));
                    break;
                case "offline":
                    h("The phone is there, but not answering"); say("adb calls it \"" + (Ph.Devices.Count > 0 ? Ph.Devices[0].State : "offline") + "\". Unlock it, unplug it, plug it in again and look again. If it's in recovery or update mode, restart it normally."); add(look("Look again"));
                    break;
                case "several":
                    h("More than one phone is connected"); say("Which one? Only that one is read or changed.");
                    foreach (var d in Ph.Devices)
                    {
                        var dev = d; var g = new DockPanel(); var st = PhoneSession.StateOf(dev);
                        var use = Ui.Btn(st == "ready" ? "Use this one" : "What to do", null, () => Ph.Choose(dev)); AutomationName(use, (st == "ready" ? "Use " : "What to do about ") + dev.Title); DockPanel.SetDock(use, Dock.Right); g.Children.Add(use);
                        var ic = Ic("mobile-screen", 16, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 12, 0); g.Children.Add(ic);
                        var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; tx.Children.Add(T(dev.Title, 13, "Text", FontWeights.SemiBold));
                        tx.Children.Add(Muted((st == "ready" ? "ready" : st == "unauthorized" ? "hasn't allowed this PC yet" : dev.State) + "  ·  ..." + dev.Serial.Substring(Math.Max(0, dev.Serial.Length - 4)))); g.Children.Add(tx);
                        card.Children.Add(new Border { Child = g, Padding = new Thickness(0, 6, 0, 6) });
                    }
                    add(Ui.Ghost("Look again", null, Ph.Look));
                    break;
                case "error": h("That didn't work"); say(Ph.Error); add(look("Look again")); add(Ui.Ghost("Choose adb.exe...", null, ChooseAdb)); break;
                default:
                    h("Connect the phone"); steps(ConnectSteps);
                    say("Looking starts adb, Google's own tool for this, from the copy that's already on this PC. The phone is only read until you choose what goes and confirm it."); add(look("Look for a phone"));
                    break;
            }
            if (btns.Children.Count > 0) card.Children.Add(btns);
            sp.Children.Add(Ui.Card(card));
            if (Ph.State == "start" || Ph.State == "none" || Ph.State == "noadb")
            {
                var rules = new StackPanel(); rules.Children.Add(Ui.Label("What Hallow does and doesn't do on a phone"));
                var x = Wrap("Apps you installed can be removed; their data on the phone goes with them. Built-in apps are only ever turned off, which you can undo here: uninstalling one just rolls it back to its factory version, and some then start installing other apps again. Your home screen, keyboard, phone and messages apps, other default apps, device admins, parts the phone needs and your Hallow apps are never offered.", "Muted"); rules.Children.Add(x);
                sp.Children.Add(Ui.Card(rules));
            }
            return Scroller(sp);
        }
        static readonly string[] ConnectSteps =
        {
            "Plug the phone into this PC with a USB cable that carries data (some only charge), and unlock it.",
            "Switch on USB debugging: Settings > About phone > Software information, tap Build number seven times; then Settings > Developer options > USB debugging. The names differ a little between phones.",
            "When the phone asks \"Allow USB debugging?\", tick \"Always allow from this computer\" and tap Allow.",
        };

        UIElement PhoneListPage()
        {
            var s = Ph.Scan; var now = Fmt.Clock(); var dock = new DockPanel();
            phoneSel = new ContentControl { Content = PhoneBar(), Focusable = false }; DockPanel.SetDock(phoneSel, Dock.Bottom); dock.Children.Add(phoneSel);
            var outer = new DockPanel { Margin = new Thickness(24, 20, 24, 0) }; dock.Children.Add(outer);
            int mine = s.Apps.Count(a => !a.System), sys = s.Apps.Count - mine, off = s.Apps.Count(a => a.Off);
            var sub = Fmt.Count(mine, "app") + " you or a store installed, " + sys + " built in, " + off + " turned off.  " +
                (!s.UsageRead ? "The phone's usage record couldn't be read, so Hallow can't say when apps were last opened." : s.UsageFrom.HasValue ? "The phone's record of what was opened goes back to " + Fmt.Date(s.UsageFrom) + "." : "The phone doesn't say how far back its record of opened apps goes.");
            var head = Header(s.Device.Title, sub, Ui.Ghost("Read it again", "Reads the phone again (changes nothing)", () => Ph.Read(s.Device)), Ui.Ghost("Another phone", null, Ph.Look));
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            if (s.ReadOnly != null) { var n = MessageBar(s.ReadOnly, null); n.Margin = new Thickness(0, 0, 0, 12); n.CornerRadius = new CornerRadius(10); n.Padding = new Thickness(16, 8, 8, 8); DockPanel.SetDock(n, Dock.Top); outer.Children.Add(n); }
            var bar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(216) });
            var sg = new Grid(); var box = new TextBox { Style = Ui.St("Search"), Text = PhoneSearch }; AutomationName(box, "Search the phone's apps");
            var hint = Muted("Search apps on the phone"); hint.Margin = new Thickness(36, 0, 0, 0); hint.IsHitTestVisible = false; hint.Visibility = PhoneSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var mg = Ic("magnifying-glass", 13, Ui.Res("Muted")); mg.HorizontalAlignment = HorizontalAlignment.Left; mg.Margin = new Thickness(12, 0, 0, 0); mg.IsHitTestVisible = false;
            sg.Children.Add(box); sg.Children.Add(hint); sg.Children.Add(mg); bar.Children.Add(sg);
            var host = new ContentControl { Focusable = false }; phoneList = host;
            box.TextChanged += (x, e) => { PhoneSearch = box.Text; hint.Visibility = PhoneSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed; host.Content = PhoneRows(); };
            var sort = new ComboBox { Style = Ui.St("Combo"), Margin = new Thickness(10, 0, 0, 0), Height = 34 }; AutomationName(sort, "Sort the phone's apps");
            var sorts = new[] { new[] { "name", "Sort: Name" }, new[] { "used", "Sort: Longest unopened" }, new[] { "from", "Sort: Installed by" } };
            foreach (var x in sorts) sort.Items.Add(new ComboBoxItem { Content = x[1], Tag = x[0] });
            sort.SelectedIndex = Math.Max(0, Array.FindIndex(sorts, x => x[0] == PhoneSort));
            sort.SelectionChanged += (x, e) => { var it = sort.SelectedItem as ComboBoxItem; if (it != null) { PhoneSort = (string)it.Tag; host.Content = PhoneRows(); } };
            Grid.SetColumn(sort, 1); bar.Children.Add(sort); DockPanel.SetDock(bar, Dock.Top); outer.Children.Add(bar);
            var chips = new WrapPanel { Margin = new Thickness(-2, 0, 0, 12) }; var toggles = new List<ToggleButton>();
            foreach (var f in new[] { new[] { "apps", "Apps and extras" }, new[] { "bloat", "Bloatware" }, new[] { "unused", "Not opened in a long time" }, new[] { "off", "Turned off" }, new[] { "system", "Built in" } })
            {
                var id = f[0]; var tb = new SwitchToggle { Content = f[1], Style = Ui.St("Pill"), IsChecked = PhoneFilter == id, Margin = new Thickness(0, 0, 4, 4) };
                tb.Click += (x, e) => { PhoneFilter = id; foreach (var o in toggles) o.IsChecked = o == tb; host.Content = PhoneRows(); };
                if (id == "apps") tb.ToolTip = "Installed apps, and built-in ones that can be turned off"; if (id == "system") tb.ToolTip = "Everything that came with the phone, also the parts it needs";
                if (id == "unused") tb.ToolTip = "Last opened over 90 days ago, or no record in at least 90 days of the phone's counting";
                toggles.Add(tb); chips.Children.Add(tb);
            }
            DockPanel.SetDock(chips, Dock.Top); outer.Children.Add(chips);
            var heads = PhoneGrid(); Action<string, int> hd = (t, col) => { var x = Muted(t); x.FontSize = 11; x.FontWeight = FontWeights.SemiBold; Grid.SetColumn(x, col); heads.Children.Add(x); };
            hd("APP", 2); hd("LAST OPENED", 4); hd("INSTALLED BY", 5);
            var hb = new Border { Child = heads, Padding = new Thickness(12, 0, 16, 0), Margin = new Thickness(0, 0, 0, 4) }; DockPanel.SetDock(hb, Dock.Top); outer.Children.Add(hb);
            host.Content = PhoneRows(); outer.Children.Add(host);
            return dock;
        }
        static Grid PhoneGrid()
        {
            var g = new Grid();
            foreach (var w in new[] { 30.0, 44, -1, 0, 134, 128, 92 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : w == 0 ? GridLength.Auto : new GridLength(w) });
            return g;
        }
        UIElement PhoneRows()
        {
            var l = PhoneVisible(); var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
            if (l.Count == 0) sp.Children.Add(Ui.Card(Wrap("Nothing matches.", "Muted")));
            foreach (var a in l) sp.Children.Add(PhoneRow(a));
            var sv = Scroller(sp); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Visible; return sv;
        }
        UIElement PhoneRow(PhoneApp a)
        {
            var s = Ph.Scan; var g = PhoneGrid(); SwitchBox cb = null;
            if (a.Do != null)
            {
                cb = new SwitchBox { Style = Ui.St("Tick"), IsChecked = PhoneTicks.Contains(a.Package), VerticalAlignment = VerticalAlignment.Center, IsEnabled = !C.Busy && s.ReadOnly == null };
                cb.ToolTip = a.Do == PhoneDo.Remove ? "Tick to remove it" : "Tick to turn it off (built in: it can't be removed)"; AutomationName(cb, (a.Do == PhoneDo.Remove ? "Remove " : "Turn off ") + a.Title); g.Children.Add(cb);
            }
            else if (a.Locked != null) { var lk = Ic("lock", 12, Ui.Res("Muted")); lk.HorizontalAlignment = HorizontalAlignment.Left; lk.Margin = new Thickness(5, 0, 0, 0); lk.ToolTip = Cap("never offered: " + a.Locked); g.Children.Add(lk); }
            var tile = AppTile(new InstalledApp { Name = a.Title }, 32); if (a.Off) tile.Opacity = 0.5; Grid.SetColumn(tile, 1); g.Children.Add(tile);
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 8, 8) };
            var t1 = T(a.Title, 13, "Text", FontWeights.SemiBold); if (a.Off) t1.Opacity = 0.6; name.Children.Add(t1);
            if (a.Name != null) { var t2 = Muted(a.Package); t2.Margin = new Thickness(0, 1, 0, 0); name.Children.Add(t2); }
            if (a.Locked != null) { var t3 = Muted(Cap("Kept: " + a.Locked)); t3.ToolTip = t3.Text; t3.Margin = new Thickness(0, 1, 0, 0); name.Children.Add(t3); }
            else if (a.Care != null) { var t3 = Muted(Cap(PhoneTable.CareText(a.Care))); t3.Foreground = Pal.B("#FFB060"); t3.ToolTip = t3.Text; t3.Margin = new Thickness(0, 1, 0, 0); name.Children.Add(t3); }
            Grid.SetColumn(name, 2); g.Children.Add(name);
            var chips = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 12, 6) };
            Action<Border> chip = c => { c.HorizontalAlignment = HorizontalAlignment.Right; c.Margin = new Thickness(0, 1, 0, 1); chips.Children.Add(c); };
            if (a.Bloat != null) chip(Badge("Bloatware", "#FFB060", Cap(a.Bloat)));
            if (!a.Off && PhoneRules.LongUnused(a, s, Fmt.Clock())) chip(Badge("Long unopened", Accent.TextHex, "Not opened in a long time. " + PhoneRules.LastTip(a, s)));
            if (a.Off) chip(Badge("Turned off", "#8F88A0", "It's still on the phone, but doesn't run or show"));
            if (a.System) chip(Badge("Built in", "#8F88A0", "Came with the phone: it can be turned off at most, not removed"));
            Grid.SetColumn(chips, 3); g.Children.Add(chips);
            var last = T(PhoneRules.LastText(a, s), 12, a.LastUsed.HasValue ? "Text" : "Muted", FontWeights.Normal); last.ToolTip = PhoneRules.LastTip(a, s); Grid.SetColumn(last, 4); g.Children.Add(last);
            var from = T(a.System ? "Came with the phone" : PhoneTable.InstallerName(a.Installer), 12, "Muted", FontWeights.Normal); from.ToolTip = a.System ? null : a.Installer == null ? "The phone doesn't say who installed it" : a.Installer; from.Margin = new Thickness(0, 0, 8, 0); Grid.SetColumn(from, 5); g.Children.Add(from);
            if (a.CanTurnOn)
            {
                var on = Ui.Ghost("Turn on", "Turns it on again", () => PhoneTurnOn(a)); on.Padding = new Thickness(10, 6, 10, 6); on.HorizontalAlignment = HorizontalAlignment.Right; on.VerticalAlignment = VerticalAlignment.Center; on.IsEnabled = !C.Busy; AutomationName(on, "Turn on " + a.Title);
                Grid.SetColumn(on, 6); g.Children.Add(on);
            }
            var row = HoverRow(g, "phone|" + a.Package, () => PhoneTicks.Contains(a.Package) ? Ui.Res("SelBg") : Brushes.Transparent); row.Padding = new Thickness(12, 0, 6, 0); row.Margin = new Thickness(0, 0, 0, 2); row.MinHeight = 52;
            var show = (Action<bool>)row.Tag;
            if (cb != null) cb.Click += (x, e) => { if (cb.IsChecked == true) PhoneTicks.Add(a.Package); else PhoneTicks.Remove(a.Package); show(row.IsMouseOver); if (phoneSel != null) phoneSel.Content = PhoneBar(); };
            return row;
        }
        UIElement PhoneBar()
        {
            var l = PhoneTicked(); if (l.Count == 0) return null;
            int r = l.Count(a => a.Do == PhoneDo.Remove), o = l.Count - r; var dp = new DockPanel();
            var go = Ui.Danger((o == 0 ? "Remove " + Fmt.Count(r, "app") : r == 0 ? "Turn off " + Fmt.Count(o, "app") : "Remove " + r + ", turn off " + o) + "...", PhoneGo); go.IsEnabled = !C.Busy; go.ToolTip = "Shows exactly what will happen first"; DockPanel.SetDock(go, Dock.Right); dp.Children.Add(go);
            var clear = Ui.Ghost("Untick all", null, () => { PhoneTicks.Clear(); Refresh(); }); clear.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(clear, Dock.Right); dp.Children.Add(clear);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; left.Children.Add(T(Fmt.Count(l.Count, "app") + " ticked", 13, "Text", FontWeights.SemiBold));
            var care = l.Count(a => a.Care != null);
            var hidden = l.Count - PhoneVisible().Count(a => PhoneTicks.Contains(a.Package));   // ticked under another filter: said, not forgotten
            left.Children.Add(Muted((care > 0 ? care + " to check first (money, logins or work)" : r > 0 ? "Data of removed apps on the phone goes too" : "Turned-off apps can be turned on again") + (hidden > 0 ? "  ·  " + hidden + " not in this view" : ""))); dp.Children.Add(left);
            return new Border { Child = dp, Background = Ui.Res("Panel"), Padding = new Thickness(24, 10, 24, 10) };
        }

        UIElement PhoneRunPage()
        {
            var r = Ph.Run; var busy = Ph.State == "running"; var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) }; UIElement[] right;
            if (busy) { var stop = Ui.Ghost(Ph.Stop ? "Stopping after this one" : "Stop after this one", "The one running now is finished first", () => { Ph.Stop = true; Rebuild(); }); stop.IsEnabled = !Ph.Stop; right = new UIElement[] { stop }; }
            else { var back = Ui.Primary("Back to the list", () => Ph.Read(Ph.Device)); right = new UIElement[] { Ui.Ghost("Report...", "To read, copy or save", PhoneReport), Ui.Ghost("History", "What was done, and Put back where Android allows it", () => Go("history")), back }; }
            var at = r.Steps.Count(x => x.State != "waiting" && x.State != "running");
            sp.Children.Add(Header(busy ? "Working on " + r.Phone : "Done on " + r.Phone, busy ? at + " of " + r.Steps.Count + " done. Keep the phone plugged in." : PhoneWords.Summary(r), right));
            if (r.Problem != null) { var n = MessageBar(r.Problem, null); n.Margin = new Thickness(0, 0, 0, 12); n.CornerRadius = new CornerRadius(10); n.Padding = new Thickness(16, 8, 8, 8); sp.Children.Add(n); }
            if (!busy && r.Before.Count > 0)
            {
                var card = new StackPanel(); var top = new DockPanel(); var again = Ui.Ghost(Ph.Checking ? "Checking..." : "Check again", "Compares the phone's list of apps with the one from before the first change", Ph.CheckAgain); again.IsEnabled = !Ph.Checking && !C.Busy; DockPanel.SetDock(again, Dock.Right); top.Children.Add(again);
                var warn = !r.Compared || r.Appeared.Count > 0; var hl = new StackPanel { Orientation = Orientation.Horizontal }; hl.Children.Add(Ic(warn ? "triangle-exclamation" : "circle-check", 14, Pal.B(warn ? "#FFB060" : "#6ED28C"))); hl.Children.Add(T("  " + (!r.Compared ? "Not compared yet" : r.Appeared.Count > 0 ? Fmt.Count(r.Appeared.Count, "new app") + " appeared" : "No new apps"), 13, "Text", FontWeights.SemiBold)); top.Children.Add(hl); card.Children.Add(top);
                var ex = Wrap(PhoneWords.AppearedText(r) + (r.Compared && r.Checked.HasValue ? " Checked at " + r.Checked.Value.ToString("HH:mm", CultureInfo.InvariantCulture) + "." : ""), "Muted"); ex.Margin = new Thickness(0, 4, 0, 0); card.Children.Add(ex);
                foreach (var a in r.Appeared) { var x = Wrap((PhoneTable.Name(a.Package) ?? a.Package) + "  -  from: " + PhoneTable.InstallerName(a.Installer), "Text"); x.Margin = new Thickness(0, 4, 0, 0); card.Children.Add(x); }
                if (Ph.Error != null) { var x = Wrap(Ph.Error, "Muted"); x.Foreground = Pal.B("#FFB060"); x.Margin = new Thickness(0, 6, 0, 0); card.Children.Add(x); }
                sp.Children.Add(Ui.Card(card));
            }
            foreach (var st in r.Steps)
            {
                var g = new Grid(); foreach (var w in new[] { 28.0, -1, 110 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
                var icon = st.State == "ok" ? "circle-check" : st.State == "running" ? "hourglass-half" : st.State == "waiting" ? "clock" : st.State == "notdone" ? "ban" : "triangle-exclamation";
                var ic = Ic(icon, 14, st.State == "ok" ? Pal.B("#6ED28C") : st.State == "running" ? Accent.Brush : st.State == "failed" || st.State == "unsure" ? Pal.B("#FFB060") : Ui.Res("Muted")); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 3, 0, 0); g.Children.Add(ic);
                var tx = new StackPanel(); tx.Children.Add(T(st.Title, 13, "Text", FontWeights.SemiBold)); var m = Wrap(st.Message ?? (st.State == "running" ? "Working..." : "Waiting"), "Muted"); m.FontSize = 11.5; tx.Children.Add(m); Grid.SetColumn(tx, 1); g.Children.Add(tx);
                var what = Muted(st.Do == PhoneDo.Remove ? "Remove" : st.Do == PhoneDo.TurnOff ? "Turn off" : "Turn on"); what.HorizontalAlignment = HorizontalAlignment.Right; what.VerticalAlignment = VerticalAlignment.Top; Grid.SetColumn(what, 2); g.Children.Add(what);
                sp.Children.Add(new Border { Child = g, Padding = new Thickness(12, 8, 12, 8) });
            }
            return Scroller(sp);
        }
        // Settings: which adb.exe
        UIElement PhoneSettings()
        {
            var p = new StackPanel(); p.Children.Add(Ui.Label("PHONE"));
            p.Children.Add(Wrap("adb.exe (Google's tool for Android phones): " + (string.IsNullOrEmpty(C.S.AdbPath) ? "found automatically - the PATH, then Android Studio's SDK folders." : C.S.AdbPath), "Text"));
            var b = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            b.Children.Add(Ui.Btn("Choose adb.exe...", null, ChooseAdb));
            if (!string.IsNullOrEmpty(C.S.AdbPath)) { var x = Ui.Ghost("Find it automatically", null, () => { C.S.AdbPath = null; C.S.Save(); Rebuild(); }); x.Margin = new Thickness(8, 0, 0, 0); b.Children.Add(x); }
            p.Children.Add(b); return Ui.Card(p);
        }
    }
}
