// Hallow Uninstall - the window: Installed (search / sort / filter, Uninstall), Orphans (what Windows forgot), the uninstall flow
// (its own uninstaller -> leftovers with tick boxes -> removed), History (restore registry backups, Recycle Bin), Settings.
// All built in code; colours come from Theme.xaml (light / dark + the accent).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowUninstall
{
    public static class Fmt
    {
        public static string Size(long b)
        {
            if (b < 0) return "-";
            if (b < 1024 * 1024) return Math.Max(1, b / 1024) + " KB";
            if (b < 1024L * 1024 * 1024) return (b / 1024.0 / 1024).ToString(b < 10L * 1024 * 1024 ? "0.0" : "0", CultureInfo.InvariantCulture) + " MB";
            return (b / 1024.0 / 1024 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
        }
        public static string Date(DateTime? t) { return t.HasValue ? t.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "-"; }
        public static DateTime Now = DateTime.Now;   // --snap fixes it
        public static DateTime Clock() { return Snap.On ? Now : DateTime.Now; }   // v1.6: the time right now (--snap: the fixed one)
        public static string Ago(DateTime? t)
        {
            if (!t.HasValue) return "-";
            var d = (Now.Date - t.Value.Date).TotalDays;
            if (d < 1) return "today"; if (d < 2) return "yesterday"; if (d < 31) return (int)d + " days ago";
            if (d < 365) { var mo = Math.Max(1, (int)(d / 30.4)); return mo + (mo == 1 ? " month ago" : " months ago"); } return (int)(d / 365) + (d < 730 ? " year ago" : " years ago");
        }
        public static string Count(int n, string one) { return n + " " + (n == 1 ? one : one + "s"); }
    }

    public partial class MainWindow : Window   // v1.4: the startup manager, the removal report and Restore files are in StartupPage.cs
    {
        readonly Controller C; public bool ClosingForQuit;
        public string Page = "installed";
        // Installed
        public string Search = "", Filter = "all", Sort = "name", Publisher;
        // Orphans
        public readonly HashSet<string> OrphanTicks = new HashSet<string>();
        public bool OrphanAdvanced, OrphanRestore;
        public bool OrphanSysDrivers;   // v1.3: the "Drivers in Windows' folder" section is open (shown only)
        // the uninstall flow
        public InstalledApp FlowApp; public string FlowState; public ScanResult FlowLeft; public readonly HashSet<string> FlowTicks = new HashSet<string>();
        public bool FlowSilent, FlowRestore, FlowAdvanced; public HistoryEntry FlowResult; public string FlowError; volatile bool stopWaiting;
        public bool FlowForced;   // v1.2: its uninstaller was skipped (missing or broken) - straight to leftovers, nothing ticked
        // v1.2 bulk uninstall: the apps ticked on Installed, and the batch's steps (review, running, leftovers, removing, done) - the batch is C.Batch
        public readonly HashSet<string> AppTicks = new HashSet<string>();
        public string BulkStep; public readonly HashSet<string> BulkTicks = new HashSet<string>();
        public bool BulkSilent, BulkRestore, BulkAdvanced;
        public string CurrentId;   // v1.2 keyboard: the Installed row the arrow keys are on (Space ticks it, Delete uninstalls)
        readonly Dictionary<string, Action> rowSync = new Dictionary<string, Action>();   // Installed rows: redraw one row's tick / highlight
        readonly Dictionary<string, Border> appRows = new Dictionary<string, Border>();
        ContentControl selHost;
        // History
        public readonly HashSet<string> HistoryOpen = new HashSet<string>();
        public string HistoryNote;
        ScrollViewer listScroll; double keepScroll;
        TextBox searchBox;
        // v1.3: sizes measured in the background are put into the rows where they are - no rebuild (the search box keeps its focus)
        readonly Dictionary<string, TextBlock> sizeCells = new Dictionary<string, TextBlock>();
        ContentControl statusLeft, listHost; TextBlock headerSub, installedSub;

        public MainWindow(Controller c)
        {
            C = c; Title = "Hallow Uninstall"; Width = 1200; Height = 780; MinWidth = 860; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            OrphanRestore = FlowRestore = BulkRestore = c.S.RestorePointByDefault; FlowSilent = c.S.SilentByDefault; BulkSilent = c.S.BulkPreferSilent;
            Rebuild();
            c.Changed += () => { if (!c.SnapMode) Dispatcher.BeginInvoke(new Action(Refresh)); };
            Closing += (s, e) =>
            {
                if (ClosingForQuit) return;
                if (C.Busy && !AskDialog.Confirm(this, "An uninstall or removal is still running", "Close anyway? What already ran stays done; nothing is left half-way in the registry - each key is backed up before it goes.", "Close anyway", true)) { e.Cancel = true; return; }
                e.Cancel = true; Dispatcher.BeginInvoke(new Action(C.Quit));   // 1.3.1: after Closing is over - Quit closes this window itself, which WPF refuses while it is closing (the crash on quit)
            };
            KeyDown += (s, e) => { if (e.Key == Key.F5) C.Rescan(); if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && searchBox != null) { Go("installed"); searchBox.Focus(); } };
            PreviewKeyDown += (s, e) => { if (ListKey(e.Key, Keyboard.FocusedElement)) e.Handled = true; };
        }
        // v1.2 keyboard on Installed: arrows move along the list, Space ticks that row, Delete uninstalls (the ticked apps, or that row)
        public bool ListKey(Key k, IInputElement focus)
        {
            if (Page != "installed" || Keyboard.Modifiers != ModifierKeys.None) return false;
            if (focus is TextBox || focus is ComboBox || focus is ComboBoxItem) return false;
            if (k == Key.Down || k == Key.Up) { MoveCurrent(k == Key.Down ? 1 : -1); return true; }
            if (k == Key.Space && CurrentId != null && !(focus is ButtonBase)) { ToggleTick(CurrentId); return true; }
            if (k == Key.Delete) { UninstallKey(); return true; }
            return false;
        }
        public void MoveCurrent(int by)
        {
            var list = Visible(); if (list.Count == 0) return;
            var i = list.FindIndex(a => a.Id == CurrentId);
            i = i < 0 ? (by > 0 ? 0 : list.Count - 1) : Math.Max(0, Math.Min(list.Count - 1, i + by));
            var old = CurrentId; CurrentId = list[i].Id;
            Action sync; if (old != null && rowSync.TryGetValue(old, out sync)) sync();
            if (rowSync.TryGetValue(CurrentId, out sync)) sync();
            Border row; if (appRows.TryGetValue(CurrentId, out row)) row.BringIntoView();
        }
        public void ToggleTick(string id)
        {
            var a = C.Apps.FirstOrDefault(x => x.Id == id); if (a == null || !Bulk.CanQueue(a) || C.Busy) return;
            if (!AppTicks.Remove(id)) AppTicks.Add(id);
            Action sync; if (rowSync.TryGetValue(id, out sync)) sync();
            if (selHost != null) selHost.Content = SelectionBar();
        }
        void UninstallKey()
        {
            if (C.Busy) return;
            if (TickedApps().Count > 0) { OpenBulk(); return; }
            var a = C.Apps.FirstOrDefault(x => x.Id == CurrentId); if (a == null) return;
            if (Bulk.CanQueue(a)) StartFlow(a); else if (a.NoUninstaller && !a.IsStore) StartForced(a);
        }
        public void Bring() { if (WindowState == System.Windows.WindowState.Minimized) WindowState = System.Windows.WindowState.Normal; Show(); Activate(); }
        public void Go(string page) { Page = page; Rebuild(); }
        void Refresh() { if (listScroll != null) keepScroll = listScroll.VerticalOffset; Rebuild(); }

        public void Rebuild()
        {
            Ui.Prepare(this);
            // v1.1: the Hallow Hub frame - text tabs on top, the page under them, a slim status bar at the bottom
            var right = new DockPanel { LastChildFill = true };
            var top = TopBar(); DockPanel.SetDock(top, Dock.Top); right.Children.Add(top);
            var status = StatusBar(); DockPanel.SetDock(status, Dock.Bottom); right.Children.Add(status);
            if (!string.IsNullOrEmpty(C.Message)) { var m = MessageBar(C.Message, () => C.Say(null)); DockPanel.SetDock(m, Dock.Top); right.Children.Add(m); }
            UIElement body;
            switch (Page)
            {
                case "orphans": body = OrphansPage(); break;
                case "startup": body = StartupPage(); break;   // v1.4
                case "phone": body = PhonePage(); break;   // v1.6
                case "history": body = HistoryPage(); break;
                case "settings": body = SettingsPage(); break;
                case "uninstall": body = FlowPage(); break;
                case "bulk": body = BulkPage(); break;
                default: body = InstalledPage(); break;
            }
            right.Children.Add(body);
            Content = right;
            if (listScroll != null && keepScroll > 0) { var k = keepScroll; listScroll.Loaded += (s, e) => listScroll.ScrollToVerticalOffset(k); listScroll.ScrollToVerticalOffset(k); }
            keepScroll = 0;
        }

        // ================================================================ parts
        static TextBlock T(string text, double size, string brushKey, FontWeight w) { return new TextBlock { Text = text, FontSize = size, Foreground = Ui.Res(brushKey), FontWeight = w, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; }
        static TextBlock Muted(string text) { return T(text, 11.5, "Muted", FontWeights.Normal); }
        static TextBlock Wrap(string text, string brushKey) { return new TextBlock { Text = text, FontSize = 12, Foreground = Ui.Res(brushKey), TextWrapping = TextWrapping.Wrap }; }
        static FrameworkElement Ic(string name, double size, Brush b) { var i = Icons.Make(name, size, b); i.VerticalAlignment = VerticalAlignment.Center; return i; }
        Border MessageBar(string text, Action close)
        {
            var g = new DockPanel();
            if (close != null) { var x = Ui.IconBtn("x", "Dismiss", close); DockPanel.SetDock(x, Dock.Right); g.Children.Add(x); }   // v1.6: no button that does nothing
            var ic = Ic("circle-info", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var tb = Wrap(text, "Text"); tb.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(tb);
            return new Border { Child = g, Background = Ui.Res("Panel"), Padding = new Thickness(24, 6, 16, 6) };
        }
        UIElement Header(string title, string sub, params UIElement[] right)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            foreach (var r in right) { var fe = r as FrameworkElement; if (fe != null) fe.Margin = new Thickness(4, 0, 0, 0); sp.Children.Add(r); }
            DockPanel.SetDock(sp, Dock.Right); dp.Children.Add(sp);
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            headerSub = null;
            if (sub != null) { var s = Wrap(sub, "Muted"); s.Margin = new Thickness(0, 4, 16, 0); left.Children.Add(s); headerSub = s; }
            dp.Children.Add(left);
            return dp;
        }
        static Border Chip(string text, string fg, string bgHex, byte alpha)
        {
            var c = Pal.C(bgHex);
            return new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 3), Background = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Pal.B(fg) } };
        }
        static Border ConfChip(Finding f)
        {
            if (f.AntiCheat != null) return Chip("Anti-cheat", "#E05A64", "#E05A64", 0x30);
            if (f.InfoOnly) return Chip("Shown only", "#8F88A0", "#8F88A0", 0x26);   // v1.3: never offered for removal
            switch (f.Confidence)
            {
                case Conf.High: return Chip("High confidence", "#6ED28C", "#6ED28C", 0x26);
                case Conf.Medium: return Chip("Medium", "#FFB060", "#E0A030", 0x26);
                default: return Chip("Low", "#8F88A0", "#8F88A0", 0x26);
            }
        }
        static string KindIcon(FindKind k)
        {
            switch (k)
            {
                case FindKind.Driver: return "microchip"; case FindKind.Service: return "gear"; case FindKind.Task: return "calendar-days"; case FindKind.Startup: return "rocket";
                case FindKind.Key: return "list"; case FindKind.Shortcut: return "link"; case FindKind.File: return "file";
                case FindKind.ShellExt: return "list-check"; case FindKind.BrowserExt: return "puzzle-piece"; default: return "folder";   // v1.5
            }
        }
        ScrollViewer Scroller(UIElement child) { var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = child, Focusable = false }; listScroll = sv; return sv; }

        // the app's icon (its own, read in the background) or a letter tile
        FrameworkElement AppTile(InstalledApp a, double size)
        {
            var host = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            var h = Math.Abs((a.Name ?? "?").GetHashCode());
            var hues = new[] { "#7FB5E8", "#8FD3C8", "#E8A87F", "#C59BE8", "#E87F9F", "#A8D37F", "#E8D37F", "#7FD3E8" };
            var col = Look.IsLight ? Look.Darken(hues[h % hues.Length], 3.0, "#FFFFFF") : hues[h % hues.Length];
            var cc = Look.C(col);
            var tile = new Border { CornerRadius = new CornerRadius(size * 0.25), Background = new SolidColorBrush(Color.FromArgb((byte)(Look.IsLight ? 0x24 : 0x30), cc.R, cc.G, cc.B)) };
            var letter = (a.Name ?? "?").Trim(); letter = letter.Length > 0 ? letter.Substring(0, 1).ToUpperInvariant() : "?";
            tile.Child = new TextBlock { Text = letter, FontSize = size * 0.46, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(cc), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            host.Children.Add(tile);
            // v1.3: a Store app's logo from its manifest (--snap: the made-up PC's drawn logos)
            if (C.SnapMode && a.LogoPath != null)
            {
                var logo = Demo.Logo(a.LogoPath);
                if (logo != null) { host.Children.Clear(); host.Children.Add(new Image { Source = logo, Width = size, Height = size, Stretch = Stretch.Uniform }); }
            }
            if (!C.SnapMode && !C.L.IsFake)
                AppIcons.Get(a, img => { if (img == null) return; host.Children.Clear(); host.Children.Add(new Image { Source = img, Width = size, Height = size, Stretch = Stretch.Uniform }); });
            return host;
        }

        // ================================================================ navigation (v1.1: Hallow Hub's top bar - text tabs, at most three icons on the right)
        UIElement TopBar()
        {
            var g = new Grid { Height = 56 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Image { Source = Program.AppIcon(), Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            brand.Children.Add(new TextBlock { Text = "HALLOW", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Accent.Brush, VerticalAlignment = VerticalAlignment.Center });
            brand.Children.Add(new TextBlock { Text = " UNINSTALL", FontSize = 15, FontWeight = FontWeights.Normal, Foreground = Ui.Res("Text"), VerticalAlignment = VerticalAlignment.Center });
            g.Children.Add(brand);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal };
            tabs.Children.Add(Tab("installed", "Installed", C.Apps.Count(a => !a.IsSystemPackage)));
            tabs.Children.Add(Tab("orphans", "Orphans", C.Orphans.Items.Count));
            tabs.Children.Add(Tab("startup", "Startup", C.StartupItems.Count));   // v1.4
            tabs.Children.Add(Tab("phone", "Phone", -1));   // v1.6
            tabs.Children.Add(Tab("history", "History", C.History.Entries.Count));
            if (FlowApp != null) tabs.Children.Add(Tab("uninstall", "Uninstalling", -1));
            if (C.Batch != null) tabs.Children.Add(Tab("bulk", "Bulk", C.Batch.Items.Count));
            Grid.SetColumn(tabs, 1); g.Children.Add(tabs);
            var icons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            var rescan = Ui.IconBtn("Rescan", "Rescan (F5)", () => C.Rescan()); rescan.IsEnabled = !C.Scanning;
            var more = Ui.IconBtn("More", "More", null); var menu = MoreMenu();
            more.Click += (s, e) => { menu.PlacementTarget = more; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
            var gear = Ui.IconBtn("Settings", "Settings", () => Go("settings"));
            if (Page == "settings") gear.Foreground = Accent.Brush;
            foreach (var b in new[] { rescan, more, gear }) { b.Margin = new Thickness(2, 0, 0, 0); icons.Children.Add(b); }
            Grid.SetColumn(icons, 2); g.Children.Add(icons);
            return new Border { Child = g, Background = Ui.Res("Bg"), BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(0, 0, 0, 1) };
        }
        UIElement Tab(string page, string label, int count)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), VerticalAlignment = VerticalAlignment.Center });
            if (count >= 0) sp.Children.Add(new TextBlock { Text = count.ToString(CultureInfo.InvariantCulture), FontWeight = FontWeights.Normal, FontSize = 11.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(7, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var t = new SwitchToggle { Content = sp, Style = Ui.St("Tab"), IsChecked = Page == page };
            t.Click += (s, e) => Go(page);
            AutomationName(t, label + (count >= 0 ? " (" + count + ")" : ""));
            return t;
        }
        // the rarer actions, in one place
        ContextMenu MoreMenu()
        {
            var m = new ContextMenu();
            Func<string, string, Action, MenuItem> mi = (text, icon, act) =>
            {
                var it = new MenuItem { Header = text, Icon = Icons.Make(icon, 13, Ui.Res("Text")) };
                if (act != null) it.Click += (s, e) => act();
                return it;
            };
            m.Items.Add(mi("Rescan  (F5)", "arrows-rotate", () => C.Rescan()));
            m.Items.Add(new Separator());
            m.Items.Add(mi("Open Recycle Bin", "trash-can-arrow-up", () => C.OpenRecycleBin()));
            m.Items.Add(mi("Open backups folder", "folder-open", () => C.OpenFolder(Paths.Backups)));
            var watch = mi(C.Watches.Watching ? "Finish watching the install" : "Watch an install...", "eye", () => { if (C.Watches.Watching) C.FinishWatch(); else StartWatch(); }); watch.IsEnabled = !C.Busy; m.Items.Add(watch);   // v1.6
            m.Items.Add(mi("Export the app list (CSV)...", "floppy-disk", ExportList));
            m.Items.Add(mi("Removal report (to share when asking for help)...", "list-check", () => ShowReport(C.History.Entries)));   // v1.4
            m.Items.Add(new Separator());
            m.Items.Add(C.HasUpdate ? mi("Update now", "download", () => C.InstallUpdate(this)) : mi("Check for updates", "arrows-rotate", () => { C.CheckForUpdate(true); Go("settings"); }));
            m.Items.Add(mi("Crash reports", "folder-open", () => C.OpenFolder(Crash.Dir)));
            m.Items.Add(mi("Settings", "gear", () => Go("settings")));
            return m;
        }
        // the slim bar at the bottom: what runs in the background, and the counts
        UIElement StatusBar()
        {
            var dp = new DockPanel { LastChildFill = true };
            var counts = Muted(Fmt.Count(C.Apps.Count(a => !a.IsSystemPackage), "app") + "  ·  " + Fmt.Count(C.Orphans.Items.Count, "orphan") + "  ·  v" + Program.Version);
            DockPanel.SetDock(counts, Dock.Right); dp.Children.Add(counts);
            statusLeft = new ContentControl { Content = StatusLeft(), Focusable = false, VerticalAlignment = VerticalAlignment.Center };
            dp.Children.Add(statusLeft);
            return new Border { Child = dp, Background = Ui.Res("Panel"), Height = 30, Padding = new Thickness(20, 0, 20, 0) };
        }
        UIElement StatusLeft()
        {
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (C.Busy || C.Scanning)
            {
                var ic = Ic(C.Busy ? "hourglass-half" : "spinner", 11, Accent.Brush); ic.Margin = new Thickness(0, 0, 8, 0); left.Children.Add(ic);
                left.Children.Add(Muted(C.Busy ? (C.Doing ?? "Working - an uninstall or removal is running") : "Scanning..."));
            }
            else if (C.MeasuringSizes)
            {
                // v1.3: the background size walk (low priority; stops for a rescan or an uninstall)
                var ic = Ic("hard-drive", 11, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 8, 0); left.Children.Add(ic);
                left.Children.Add(Muted("Measuring folder sizes in the background  ·  " + C.SizesLeft + " left"));
            }
            else if (C.LastScan.HasValue) left.Children.Add(Muted("Scanned " + C.LastScan.Value.ToString("HH:mm", CultureInfo.InvariantCulture) + "  ·  F5 rescans"));
            return left;
        }
        static void AutomationName(UIElement e, string name) { System.Windows.Automation.AutomationProperties.SetName(e, name); }

        // ================================================================ Installed
        public List<InstalledApp> Visible()
        {
            IEnumerable<InstalledApp> q = C.Apps.Where(a => !a.IsSystemPackage);
            var s = (Search ?? "").Trim();
            if (s.Length > 0) q = q.Where(a => (a.Name ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 || (a.Publisher ?? "").IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0);
            var now = Fmt.Now;
            switch (Filter)
            {
                case "big": q = q.Where(a => a.SizeBytes >= 500L * 1024 * 1024); break;
                case "recent": q = q.Where(a => a.Installed.HasValue && (now - a.Installed.Value).TotalDays <= 30); break;
                case "unused": q = q.Where(a => (!a.LastUsed.HasValue || (now - a.LastUsed.Value).TotalDays > 90) && (!a.Installed.HasValue || (now - a.Installed.Value).TotalDays > 30) && !a.IsHallow); break;
                case "store": q = q.Where(a => a.IsStore); break;
                case "desktop": q = q.Where(a => !a.IsStore); break;
                case "quiet": q = q.Where(a => Bulk.CanSilent(a) && Bulk.CanQueue(a)); break;   // v1.2: uninstall with no questions (good for a batch)
            }
            if (Publisher != null) q = q.Where(a => string.Equals(a.Publisher ?? "", Publisher, StringComparison.OrdinalIgnoreCase));
            switch (Sort)
            {
                case "size": q = q.OrderByDescending(a => a.SizeBytes).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase); break;
                case "installed": q = q.OrderByDescending(a => a.Installed ?? DateTime.MinValue).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase); break;
                case "used": q = q.OrderBy(a => a.LastUsed ?? DateTime.MinValue).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase); break;
                case "publisher": q = q.OrderBy(a => a.Publisher ?? "￿", StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase); break;
                default: q = q.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase); break;
            }
            return q.ToList();
        }
        UIElement InstalledPage()
        {
            // v1.2: ticked apps get a bar at the bottom (how many, how big, Uninstall N apps)
            var page = new DockPanel();
            selHost = new ContentControl { Content = SelectionBar(), Focusable = false }; DockPanel.SetDock(selHost, Dock.Bottom); page.Children.Add(selHost);
            page.Children.Add(InstalledBody());
            return page;
        }
        public List<InstalledApp> TickedApps() { return C.Apps.Where(a => AppTicks.Contains(a.Id) && Bulk.CanQueue(a)).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList(); }   // the batch runs in name order
        UIElement SelectionBar()
        {
            var apps = TickedApps(); if (apps.Count == 0) return null;
            var dp = new DockPanel();
            var go = Ui.Danger("Uninstall " + Fmt.Count(apps.Count, "app") + "...", OpenBulk); go.IsEnabled = !C.Busy;
            go.ToolTip = "Review them first: sizes, which uninstall quietly, which ask for admin"; AutomationName(go, "Uninstall " + Fmt.Count(apps.Count, "ticked app"));
            DockPanel.SetDock(go, Dock.Right); dp.Children.Add(go);
            var clear = Ui.Ghost("Untick all", null, () => { AppTicks.Clear(); Refresh(); }); clear.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(clear, Dock.Right); dp.Children.Add(clear);
            var size = apps.Where(a => a.SizeBytes > 0).Sum(a => a.SizeBytes);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(T(Fmt.Count(apps.Count, "app") + " ticked" + (size > 0 ? "  ·  " + Fmt.Size(size) : ""), 13, "Text", FontWeights.SemiBold));
            var quiet = apps.Count(Bulk.CanSilent);
            left.Children.Add(Muted(quiet + " uninstall quietly, " + (apps.Count - quiet) + " open their own uninstaller  ·  one after another"));
            dp.Children.Add(left);
            return new Border { Child = dp, Background = Ui.Res("Panel"), Padding = new Thickness(24, 10, 24, 10) };
        }
        string InstalledSubText()
        {
            var all = C.Apps.Where(a => !a.IsSystemPackage).ToList();
            var total = all.Where(a => a.SizeBytes > 0).Sum(a => a.SizeBytes);
            if (C.Scanning && all.Count == 0) return "Looking at what's installed...";
            return Fmt.Count(all.Count(a => !a.IsStore), "desktop app") + " and " + Fmt.Count(all.Count(a => a.IsStore), "Store app") + " - " + Fmt.Size(total) + " where the size is known";
        }
        // v1.3: where a size came from (Windows' own figure, or Hallow's walk of the folder)
        static string SizeTip(InstalledApp a)
        {
            if (a.SizeBytes <= 0) return a.IsStore || a.SizeMeasured ? "Size not measured yet" : "Windows doesn't know its size, and there's no folder to measure";
            if (a.IsStore) return "The app " + Fmt.Size(Math.Max(0, a.SizeBytes - Math.Max(0, a.DataBytes))) + (a.DataBytes >= 0 ? " + its own data " + Fmt.Size(a.DataBytes) : "") + " - measured by Hallow";
            return a.SizeMeasured ? "Measured by Hallow from its folder (Windows didn't say)" : "As Windows says";
        }
        // v1.3: a size measured in the background - into its row, the header and the status bar, without a rebuild
        public void SizesChanged(InstalledApp a)
        {
            TextBlock t;
            if (a != null && sizeCells.TryGetValue(a.Id, out t)) { t.Text = Fmt.Size(a.SizeBytes); t.ToolTip = SizeTip(a); }
            if (statusLeft != null) statusLeft.Content = StatusLeft();
        }
        public void SizesDone()
        {
            if (statusLeft != null) statusLeft.Content = StatusLeft();
            if (Page != "installed") return;
            if (installedSub != null) installedSub.Text = InstalledSubText();
            if (listHost != null && (Filter == "big" || Sort == "size")) { var k = listScroll == null ? 0 : listScroll.VerticalOffset; listHost.Content = AppList(); if (k > 0) listScroll.ScrollToVerticalOffset(k); }
            else foreach (var a in C.Apps) SizesChanged(a);
        }
        UIElement InstalledBody()
        {
            var outer = new DockPanel { Margin = new Thickness(24, 20, 24, 0) };
            var all = C.Apps.Where(a => !a.IsSystemPackage).ToList();
            var head = Header("Installed apps", InstalledSubText());
            installedSub = headerSub;
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
            if (C.Watches.Watching) { var wc = WatchCard(); DockPanel.SetDock(wc, Dock.Top); outer.Children.Add(wc); }   // v1.6
            // search, sort, publisher
            var bar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(196) });
            var sg = new Grid();
            searchBox = new TextBox { Style = Ui.St("Search"), Text = Search };
            AutomationName(searchBox, "Search apps");
            var hint = Muted("Search apps or publishers  (Ctrl+F)"); hint.Margin = new Thickness(36, 0, 0, 0); hint.IsHitTestVisible = false; hint.Visibility = Search.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var mg = Ic("magnifying-glass", 13, Ui.Res("Muted")); mg.HorizontalAlignment = HorizontalAlignment.Left; mg.Margin = new Thickness(12, 0, 0, 0); mg.IsHitTestVisible = false;
            sg.Children.Add(searchBox); sg.Children.Add(hint); sg.Children.Add(mg);
            var listHost = new ContentControl(); this.listHost = listHost;
            searchBox.TextChanged += (s, e) => { Search = searchBox.Text; hint.Visibility = Search.Length == 0 ? Visibility.Visible : Visibility.Collapsed; listHost.Content = AppList(); };
            bar.Children.Add(sg);
            var sort = new ComboBox { Style = Ui.St("Combo"), Margin = new Thickness(10, 0, 0, 0), Height = 34 };
            var sorts = new[] { new[] { "name", "Sort: Name" }, new[] { "size", "Sort: Biggest first" }, new[] { "installed", "Sort: Newest install" }, new[] { "used", "Sort: Least used" }, new[] { "publisher", "Sort: Publisher" } };
            foreach (var x in sorts) sort.Items.Add(new ComboBoxItem { Content = x[1], Tag = x[0] });
            sort.SelectedIndex = Math.Max(0, Array.FindIndex(sorts, x => x[0] == Sort));
            sort.SelectionChanged += (s, e) => { var it = sort.SelectedItem as ComboBoxItem; if (it != null) { Sort = (string)it.Tag; listHost.Content = AppList(); } };
            Grid.SetColumn(sort, 1); bar.Children.Add(sort);
            var pub = new ComboBox { Style = Ui.St("Combo"), Margin = new Thickness(10, 0, 0, 0), Height = 34 };
            pub.Items.Add(new ComboBoxItem { Content = "All publishers", Tag = null });
            foreach (var p in all.Where(a => !string.IsNullOrEmpty(a.Publisher)).GroupBy(a => a.Publisher, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(60))
                pub.Items.Add(new ComboBoxItem { Content = p.Key + "  (" + p.Count() + ")", Tag = p.Key });
            pub.SelectedIndex = 0;
            for (int i = 1; i < pub.Items.Count; i++) if (string.Equals((string)((ComboBoxItem)pub.Items[i]).Tag, Publisher, StringComparison.OrdinalIgnoreCase)) pub.SelectedIndex = i;
            pub.SelectionChanged += (s, e) => { var it = pub.SelectedItem as ComboBoxItem; Publisher = it == null ? null : it.Tag as string; listHost.Content = AppList(); };
            Grid.SetColumn(pub, 2); bar.Children.Add(pub);
            DockPanel.SetDock(bar, Dock.Top); outer.Children.Add(bar);
            // filter chips
            var chips = new WrapPanel { Margin = new Thickness(-2, 0, 0, 12) };
            var filters = new[] { new[] { "all", "All" }, new[] { "big", "Big (500 MB+)" }, new[] { "recent", "Recent (30 days)" }, new[] { "unused", "Unused (90 days)" }, new[] { "desktop", "Desktop apps" }, new[] { "store", "Store apps" }, new[] { "quiet", "Silent uninstall" } };
            var toggles = new List<ToggleButton>();
            foreach (var f in filters)
            {
                var id = f[0];
                var tb = new SwitchToggle { Content = f[1], Style = Ui.St("Pill"), IsChecked = Filter == id, Margin = new Thickness(0, 0, 4, 4) };
                tb.Click += (s, e) => { Filter = id; foreach (var o in toggles) o.IsChecked = o == tb; listHost.Content = AppList(); };
                if (id == "unused") tb.ToolTip = "No launch seen in 90 days (from Windows' own launch counter) - an estimate";
                if (id == "quiet") tb.ToolTip = "Apps that uninstall with no questions (MSI, Store, or a quiet uninstall) - easy to do several at once";
                toggles.Add(tb); chips.Children.Add(tb);
            }
            DockPanel.SetDock(chips, Dock.Top); outer.Children.Add(chips);
            // column heads
            var heads = AppGrid(); heads.Margin = new Thickness(0, 0, 0, 4);
            Action<string, int, HorizontalAlignment> head1 = (txt, col, al) => { var t = Muted(txt); t.FontSize = 11; t.FontWeight = FontWeights.SemiBold; t.HorizontalAlignment = al; Grid.SetColumn(t, col); heads.Children.Add(t); };
            head1("NAME", 2, HorizontalAlignment.Left); head1("SIZE", 3, HorizontalAlignment.Right); head1("INSTALLED", 4, HorizontalAlignment.Right); head1("LAST USED", 5, HorizontalAlignment.Right);
            var hb = new Border { Child = heads, Padding = new Thickness(12, 0, 16, 0) };   // 16 = the row's 6 + the scroll bar's 10
            DockPanel.SetDock(hb, Dock.Top); outer.Children.Add(hb);
            listHost.Content = AppList();
            outer.Children.Add(listHost);
            return outer;
        }
        static Grid AppGrid()
        {
            var g = new Grid();
            foreach (var w in new[] { 30.0, 44, -1, 76, 96, 96, 112 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            return g;
        }
        UIElement AppList()
        {
            var list = Visible();
            rowSync.Clear(); appRows.Clear(); sizeCells.Clear();
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
            if (list.Count == 0) sp.Children.Add(Ui.Card(Wrap(C.Scanning ? "Looking at what's installed..." : "Nothing matches.", "Muted")));
            foreach (var a in list) sp.Children.Add(AppRow(a));
            var sv = Scroller(sp); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Visible; return sv;   // always room for the bar, so the column heads line up
        }
        UIElement AppRow(InstalledApp a)
        {
            var g = AppGrid(); g.Height = 52;
            // v1.2: a tick box for bulk uninstall (Space ticks the row the arrows are on)
            var cb = new SwitchBox { Style = Ui.St("Tick"), IsChecked = AppTicks.Contains(a.Id), VerticalAlignment = VerticalAlignment.Center, IsEnabled = Bulk.CanQueue(a) && !C.Busy };
            AutomationName(cb, "Tick " + a.Name + " for a bulk uninstall");
            if (!Bulk.CanQueue(a)) cb.Opacity = 0.35;
            g.Children.Add(cb);
            var tile = AppTile(a, 32); Grid.SetColumn(tile, 1); g.Children.Add(tile);
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var nt = new StackPanel { Orientation = Orientation.Horizontal };
            nt.Children.Add(T(a.Name, 13, "Text", FontWeights.SemiBold));
            if (a.IsStore) { var ch = Chip("Store", "#8F88A0", "#8F88A0", 0x22); ch.Margin = new Thickness(8, 0, 0, 0); nt.Children.Add(ch); }
            if (a.IsMsi) { var ch = Chip("MSI", "#8F88A0", "#8F88A0", 0x22); ch.Margin = new Thickness(8, 0, 0, 0); nt.Children.Add(ch); }
            name.Children.Add(nt);
            var second = Muted(string.Join("  ·  ", new[] { a.Publisher, a.Version == null ? null : "v" + a.Version, a.IsStore && a.DataBytes > 0 ? "its data " + Fmt.Size(a.DataBytes) : null }.Where(x => !string.IsNullOrEmpty(x)))); second.FontSize = 11.5; second.Margin = new Thickness(0, 2, 0, 0);
            name.Children.Add(second);
            Grid.SetColumn(name, 2); g.Children.Add(name);
            Func<string, int, string, TextBlock> cell = (txt, col, brush) => { var t = T(txt, 12, brush, FontWeights.Normal); t.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(t, col); g.Children.Add(t); return t; };
            var sizeT = cell(Fmt.Size(a.SizeBytes), 3, "Text"); sizeT.ToolTip = SizeTip(a); sizeCells[a.Id] = sizeT;
            cell(Fmt.Date(a.Installed), 4, "Muted"); cell(Fmt.Ago(a.LastUsed), 5, "Muted");
            // the row's action: a quiet button that shows when the mouse (or the keyboard) is on the row
            var forced = a.NoUninstaller && !a.IsStore && !a.IsSystemPackage;   // v1.2: no uninstaller at all - offer its leftovers instead
            var b = forced ? Ui.Ghost("Leftovers", null, () => StartForced(a)) : Ui.Ghost("Uninstall", null, () => StartFlow(a));
            b.Padding = new Thickness(10, 6, 10, 6); b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Center;
            if (forced) { b.IsEnabled = !C.Busy; b.ToolTip = "It has no uninstaller - look for what it left (nothing is ticked for you)"; }
            else if (a.NoRemove) { b.IsEnabled = false; b.ToolTip = a.IsSystemPackage ? "Part of Windows" : "Windows says this one can't be removed here"; }
            else if (C.Busy) b.IsEnabled = false;
            else b.ToolTip = "Runs " + a.Name + "'s own uninstaller, then looks for leftovers";
            AutomationName(b, (forced ? "Leftovers of " : "Uninstall ") + a.Name);
            Grid.SetColumn(b, 6); g.Children.Add(b);
            var row = HoverRow(g, a.Id, () => AppTicks.Contains(a.Id) ? Ui.Res("SelBg") : Brushes.Transparent, b); row.Padding = new Thickness(12, 0, 6, 0); row.Margin = new Thickness(0, 0, 0, 2);
            row.ToolTip = string.Join("\n", new[] { a.Name, a.InstallLocation, a.Source }.Where(x => !string.IsNullOrEmpty(x)));
            var show = (Action<bool>)row.Tag;
            rowSync[a.Id] = () => { cb.IsChecked = AppTicks.Contains(a.Id); show(row.IsMouseOver || row.IsKeyboardFocusWithin); };
            appRows[a.Id] = row;
            cb.Click += (s, e) => { if (cb.IsChecked == true) AppTicks.Add(a.Id); else AppTicks.Remove(a.Id); CurrentId = a.Id; rowSync[a.Id](); if (selHost != null) selHost.Content = SelectionBar(); };
            return row;
        }
        // v1.1 rows: no frame - a soft background under the mouse, and their actions show on hover or keyboard focus
        public string HoverId;   // --snap: draws this row as if the mouse were on it
        // v1.2: rest is asked each time (a row that gets ticked wears the selection tint); the keyboard's current row counts as hovered.
        // The row's Tag is its show(on) action.
        Border HoverRow(UIElement child, string id, Func<Brush> rest, params UIElement[] actions)
        {
            var row = new Border { Child = child, Background = rest(), CornerRadius = new CornerRadius(8) };
            Action<bool> show = on =>
            {
                on = on || (id != null && (id == HoverId || id == CurrentId));
                var r = rest();
                row.Background = on && r == Brushes.Transparent ? Ui.Res("HoverBg") : r;
                foreach (var x in actions) x.Opacity = on ? 1 : 0;
            };
            row.Tag = show;
            row.MouseEnter += (s, e) => show(true);
            row.MouseLeave += (s, e) => show(row.IsKeyboardFocusWithin);
            row.IsKeyboardFocusWithinChanged += (s, e) => show(row.IsMouseOver || row.IsKeyboardFocusWithin);
            show(false);
            return row;
        }

        // ================================================================ findings (orphans and leftovers share these rows)
        UIElement FindingRow(Finding f, HashSet<string> ticks, Action changed) { return FindingRow(f, ticks, changed, null); }
        // v1.5: action = a button under the chip (a browser extension's "Open in Chrome")
        UIElement FindingRow(Finding f, HashSet<string> ticks, Action changed, Button action)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // v1.3: drivers in Windows' folder are shown only - no tick box at all
            if (!f.InfoOnly && ticks != null)
            {
                var cb = new SwitchBox { Style = Ui.St("Tick"), IsChecked = ticks.Contains(f.Id), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0), IsEnabled = !C.Busy };
                AutomationName(cb, "Remove " + f.Title);
                cb.Click += (s, e) => { if (cb.IsChecked == true) ticks.Add(f.Id); else ticks.Remove(f.Id); if (changed != null) changed(); };
                g.Children.Add(cb);
            }
            var ic = Ic(KindIcon(f.Kind), 14, f.AntiCheat != null ? Pal.B("#E05A64") : Ui.Res("Muted")); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 4, 0, 0); Grid.SetColumn(ic, 1); g.Children.Add(ic);
            var txt = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            var line1 = new StackPanel { Orientation = Orientation.Horizontal };
            line1.Children.Add(T(f.Title ?? f.Target, 13, "Text", FontWeights.SemiBold));
            var kl = Muted("  " + f.KindLabel + (f.Size > 0 ? "  ·  " + Fmt.Size(f.Size) : "")); line1.Children.Add(kl);
            txt.Children.Add(line1);
            var det = Muted(f.Kind == FindKind.Startup ? f.Target + "  ›  " + f.ValueName + (f.Detail != null ? "  =  " + f.Detail : "") : f.Kind == FindKind.Service || f.Kind == FindKind.Driver || f.Kind == FindKind.ShellExt ? f.Target + "  ›  " + f.Detail : f.Kind == FindKind.Shortcut ? f.Target + "  ›  " + f.Detail : f.Detail ?? f.Target);
            det.ToolTip = det.Text; det.Margin = new Thickness(0, 1, 0, 0); txt.Children.Add(det);
            if (f.Device != null) { var dv = Muted("For: " + f.Device); dv.Foreground = Ui.Res("Text"); dv.ToolTip = dv.Text; dv.Margin = new Thickness(0, 2, 0, 0); txt.Children.Add(dv); }   // v1.5: the device a driver was for
            var why = Wrap(Cap(f.Reason), f.AntiCheat != null ? "Text" : "Muted"); why.FontSize = 11.5; why.Margin = new Thickness(0, 3, 0, 0);
            if (f.AntiCheat != null) why.Foreground = Pal.B("#FFB060");
            txt.Children.Add(why);
            Grid.SetColumn(txt, 2); g.Children.Add(txt);
            var chip = ConfChip(f); chip.VerticalAlignment = VerticalAlignment.Top; chip.HorizontalAlignment = HorizontalAlignment.Right;
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Top }; right.Children.Add(chip);
            if (action != null) { action.Margin = new Thickness(0, 8, 0, 0); action.HorizontalAlignment = HorizontalAlignment.Right; right.Children.Add(action); }
            Grid.SetColumn(right, 3); g.Children.Add(right);
            // v1.1: no frame - ticked rows wear the selection tint, anti-cheat ones a faint red, the rest a soft hover
            Brush rest = ticks.Contains(f.Id) ? Ui.Res("SelBg") : f.AntiCheat != null ? (Brush)Pal.Tint(0x1C, "#E05A64") : Brushes.Transparent;
            var row = HoverRow(g, f.Id, () => rest); row.Padding = new Thickness(12, 10, 12, 10); row.Margin = new Thickness(0, 0, 0, 2);
            return row;
        }
        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1) + (s.EndsWith(".") ? "" : "."); }
        static readonly string[][] Groups = { new[] { "Drivers and services", "Driver,Service" }, new[] { "Scheduled tasks", "Task" }, new[] { "Startup entries", "Startup" }, new[] { "Registry keys", "Key" }, new[] { "Right-click menu (shell extensions)", "ShellExt" }, new[] { "Folders and files", "Folder,File" }, new[] { "Shortcuts", "Shortcut" } };
        void AddGroups(StackPanel sp, IList<Finding> items, HashSet<string> ticks, Action changed)
        {
            foreach (var gdef in Groups)
            {
                var kinds = gdef[1].Split(',');
                var mine = items.Where(f => kinds.Contains(f.Kind.ToString())).ToList(); if (mine.Count == 0) continue;
                var lab = Ui.Label(gdef[0].ToUpperInvariant() + "  ·  " + mine.Count); lab.Margin = new Thickness(12, 14, 0, 6); sp.Children.Add(lab);
                foreach (var f in mine) sp.Children.Add(FindingRow(f, ticks, changed));
            }
        }
        UIElement AdvancedSection(ScanResult r, HashSet<string> ticks, bool open, Action<bool> toggle, Action changed)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            if (r.Advanced.Count == 0 && r.AntiCheatProtected == 0) return sp;
            var head = new DockPanel();
            var b = Ui.Ghost(open ? "Hide details" : "Show details", null, () => toggle(!open));
            if (r.Advanced.Count == 0) b.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(b, Dock.Right); head.Children.Add(b);
            var hl = new StackPanel();
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            t.Children.Add(Ic("shield-halved", 14, Pal.B("#FFB060"))); var tt = T("  Advanced: anti-cheat drivers  ·  " + r.Advanced.Count, 13, "Text", FontWeights.SemiBold); t.Children.Add(tt);
            hl.Children.Add(t);
            var expl = r.Advanced.Count > 0 ? "Games' anti-cheat (EasyAntiCheat, BattlEye, Vanguard, ACE, Denuvo ...) whose game seems to be gone. Never ticked for you - remove one only if you're sure no game you play needs it." : "";
            if (r.AntiCheatProtected > 0) expl += (expl.Length > 0 ? " " : "") + Fmt.Count(r.AntiCheatProtected, "anti-cheat driver") + (r.AntiCheatProtected == 1 ? " is" : " are") + " protected and not shown, because a game or game launcher that uses it is installed.";
            var w = Wrap(expl, "Muted"); w.FontSize = 11.5; w.Margin = new Thickness(0, 3, 12, 0); hl.Children.Add(w);
            head.Children.Add(hl);
            sp.Children.Add(new Border { Child = head, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 12, 12), Margin = new Thickness(0, 0, 0, 6) });
            if (open) foreach (var f in r.Advanced) sp.Children.Add(FindingRow(f, ticks, changed));
            return sp;
        }
        // the bar at the bottom: restore point switch, what's ticked, the Remove button
        UIElement RemoveBar(string label, int n, bool restore, Action<bool> setRestore, Action remove, UIElement extra)
        {
            var dp = new DockPanel();
            var go = Ui.Danger(label, remove); go.IsEnabled = n > 0 && !C.Busy;
            DockPanel.SetDock(go, Dock.Right); dp.Children.Add(go);
            if (extra != null) { var fe = extra as FrameworkElement; if (fe != null) fe.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(extra, Dock.Right); dp.Children.Add(extra); }
            var sw = Ui.Switch("Make a restore point first (asks for admin; Windows makes at most one a day)", restore, v => setRestore(v)); sw.VerticalAlignment = VerticalAlignment.Center;
            dp.Children.Add(sw);
            return new Border { Child = dp, Background = Ui.Res("Panel"), Padding = new Thickness(24, 10, 24, 10), Margin = new Thickness(0, 0, 0, 1) };
        }
        public static string RemoveTitle(List<Finding> chosen) { return "Remove " + Fmt.Count(chosen.Count, "item") + "?"; }
        public static string RemoveWarning(List<Finding> chosen)
        {
            var parts = new List<string>();
            int files = chosen.Count(f => f.Kind == FindKind.Folder || f.Kind == FindKind.File || f.Kind == FindKind.Shortcut);
            int keys = chosen.Count(f => f.Kind == FindKind.Key || f.Kind == FindKind.Startup || f.Kind == FindKind.ShellExt);
            int svc = chosen.Count(f => f.Kind == FindKind.Driver || f.Kind == FindKind.Service);
            int tasks = chosen.Count(f => f.Kind == FindKind.Task);
            if (files > 0) parts.Add(Fmt.Count(files, "folder / file") + " go to the Recycle Bin");
            if (keys > 0) parts.Add(Fmt.Count(keys, "registry item") + " are backed up to a .reg file, then deleted");
            if (svc > 0) parts.Add(Fmt.Count(svc, "service / driver") + " are backed up, set to Disabled, then deleted (gone for good after a restart)");
            if (tasks > 0) parts.Add(Fmt.Count(tasks, "scheduled task") + " are saved as XML, then deleted");
            var ac = chosen.Count(f => f.AntiCheat != null);
            return "- " + string.Join("\n- ", parts) + (ac > 0 ? "\n\n" + Fmt.Count(ac, "anti-cheat driver") + " ticked: a game that needs it won't start until it's reinstalled." : "") +
                "\n\nWindows asks for admin once if anything needs it. Everything is listed in History, where registry backups can be restored.";
        }

        // ================================================================ Orphans
        UIElement OrphansPage()
        {
            var r = C.Orphans;
            var dock = new DockPanel();
            var chosen = r.All.Where(f => OrphanTicks.Contains(f.Id)).ToList();
            var bar = RemoveBar(chosen.Count == 0 ? "Remove selected" : "Remove selected (" + chosen.Count + ")", chosen.Count, OrphanRestore, v => OrphanRestore = v, () => RemoveOrphans(), null);
            DockPanel.SetDock(bar, Dock.Bottom); dock.Children.Add(bar);
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            sp.Children.Add(Header("Orphans Windows forgot", "Things an app left behind - or that Windows lost track of: folders no installed app owns, drivers and services that still load from them, tasks and startup entries pointing at missing files, right-click menu handlers whose DLL is gone. Nothing is ticked for you.",
                Ui.Ghost("Tick all high-confidence", null, () => { foreach (var f in r.Items.Where(x => x.Confidence == Conf.High)) OrphanTicks.Add(f.Id); Rebuild(); }),
                Ui.Ghost("Untick all", null, () => { OrphanTicks.Clear(); Rebuild(); })));
            if (r.Items.Count == 0) sp.Children.Add(Ui.Card(Wrap(C.Scanning ? "Looking..." : "Nothing found - Windows hasn't lost track of anything.", "Muted")));
            AddGroups(sp, r.Items, OrphanTicks, Rebuild);
            sp.Children.Add(AdvancedSection(r, OrphanTicks, OrphanAdvanced, v => { OrphanAdvanced = v; Rebuild(); }, Rebuild));
            sp.Children.Add(BrowserSection(r));   // v1.5
            sp.Children.Add(SystemDriversSection(r));
            dock.Children.Add(Scroller(sp));
            return dock;
        }
        // v1.3: drivers in System32\drivers whose maker has no app here - explained, never offered (no tick boxes, not in Remove)
        UIElement SystemDriversSection(ScanResult r)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var list = r.SystemDrivers ?? new List<Finding>();
            if (list.Count == 0) return sp;
            var head = new DockPanel();
            var b = Ui.Ghost(OrphanSysDrivers ? "Hide details" : "Show details", null, () => { OrphanSysDrivers = !OrphanSysDrivers; Rebuild(); });
            DockPanel.SetDock(b, Dock.Right); head.Children.Add(b);
            var hl = new StackPanel();
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            t.Children.Add(Ic("microchip", 14, Ui.Res("Muted"))); t.Children.Add(T("  Drivers in Windows' driver folder  ·  " + list.Count, 13, "Text", FontWeights.SemiBold));
            hl.Children.Add(t);
            var ac = list.Count(f => f.AntiCheat != null);
            var expl = "Kernel drivers in System32\\drivers whose maker has no app installed here and no device is using right now. Often harmless - a driver for something you plug in now and then, or one a removed app left behind. Shown for your information only: Hallow never removes drivers from Windows' folder. To get rid of one, uninstall its app or the device (Device Manager), or ask its maker.";
            if (ac > 0) expl += " " + ac + (ac == 1 ? " of them is" : " of them are") + " anti-cheat: games need " + (ac == 1 ? "it" : "them") + " to start - leave " + (ac == 1 ? "it" : "them") + " alone.";
            var w = Wrap(expl, "Muted"); w.FontSize = 11.5; w.Margin = new Thickness(0, 3, 12, 0); hl.Children.Add(w);
            head.Children.Add(hl);
            sp.Children.Add(new Border { Child = head, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 12, 12), Margin = new Thickness(0, 0, 0, 6) });
            if (OrphanSysDrivers) { var none = new HashSet<string>(); foreach (var f in list) sp.Children.Add(FindingRow(f, none, null)); }
            return sp;
        }
        // v1.5: browser extensions an app that's gone put there, or whose helper program is gone - shown only; "Open in <browser>" goes to
        // the browser's own extensions page, where you remove it. Hallow never edits a browser's profile.
        UIElement BrowserSection(ScanResult r)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var list = r == null || r.Browser == null ? new List<Finding>() : r.Browser;
            if (list.Count == 0) return sp;
            var hl = new StackPanel();
            var t = new StackPanel { Orientation = Orientation.Horizontal };
            t.Children.Add(Ic("puzzle-piece", 14, Ui.Res("Muted"))); t.Children.Add(T("  Browser extensions left behind  ·  " + list.Count, 13, "Text", FontWeights.SemiBold));
            hl.Children.Add(t);
            var w = Wrap("Extensions an app put into your browser that the app no longer looks after, or that need a helper program that's gone. Remove them in the browser itself: Open takes you to its extensions page. Hallow only reads your browsers' profiles - it never changes them.", "Muted");
            w.FontSize = 11.5; w.Margin = new Thickness(0, 3, 12, 0); hl.Children.Add(w);
            sp.Children.Add(new Border { Child = hl, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 12, 12), Margin = new Thickness(0, 0, 0, 6) });
            var none = new HashSet<string>();
            foreach (var f in list)
            {
                var ff = f;
                var b = Ui.Ghost("Open in " + f.Browser, f.OpenExe == null ? f.Browser + " wasn't found - open it and go to " + f.OpenArgs : "Opens " + f.Browser + "'s extensions page" + (f.Browser == "Firefox" ? "" : " at this extension"), () => OpenExtension(ff));
                AutomationName(b, "Open " + f.Title + " in " + f.Browser);
                sp.Children.Add(FindingRow(f, none, null, b));
            }
            return sp;
        }
        public void OpenExtension(Finding f)
        {
            var err = BrowserExts.Open(C.L, f);
            if (err != null && !C.SnapMode && !Paths.TestMode) AskDialog.Tell(this, "Couldn't open " + f.Browser, err);
            LastOpenError = err;
        }
        public string LastOpenError;   // v1.5 tests: what Open said

        public void RemoveOrphans()
        {
            var chosen = C.Orphans.All.Where(f => OrphanTicks.Contains(f.Id)).ToList();
            if (chosen.Count == 0 || C.Busy) return;
            if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, RemoveTitle(chosen), RemoveWarning(chosen), "Remove", true)) return;
            C.Remove("Orphans", chosen, C.Orphans.All.ToList(), C.Orphans.AntiCheatProtected, OrphanRestore, e => { OrphanTicks.Clear(); HistoryNote = Summary(e); Page = "history"; HistoryOpen.Add(e.Id); Rebuild(); });
        }
        static string Summary(HistoryEntry e)
        {
            var s = "Removed " + e.Removed + (e.Failed > 0 ? ", " + e.Failed + " couldn't be removed" : "") + ".";
            if (e.Recycled.Count > 0) s += " Files are in the Recycle Bin.";
            if (e.RegBackups.Count > 0) s += " Registry backup saved.";
            if (e.Problem != null) s += " " + e.Problem;
            if (e.Items.Any(i => i.Op == Op.DeleteService && i.Ok)) s += " Restart Windows to finish removing drivers / services.";
            return s;
        }

        // ================================================================ the uninstall flow
        public void StartFlow(InstalledApp a)
        {
            if (C.Busy) return;
            FlowApp = a; FlowState = "confirm"; FlowLeft = null; FlowTicks.Clear(); FlowResult = null; FlowError = null; FlowAdvanced = false; FlowForced = false;
            FlowSilent = C.S.SilentByDefault && CanSilent(a);
            Go("uninstall");
        }
        // v1.2 forced uninstall: its uninstaller is missing or broken - skip it and go straight to the leftovers. Windows still lists
        // the app, so (as after a failed uninstall) nothing is ticked for you.
        public void StartForced(InstalledApp a)
        {
            if (C.Busy || a == null) return;
            FlowApp = a; FlowLeft = null; FlowTicks.Clear(); FlowResult = null; FlowError = null; FlowAdvanced = false; FlowForced = true;
            FlowState = "scanning"; Page = "uninstall";
            C.LeftoversAsync(a, r => { if (FlowApp != a) return; SetLeftovers(r); FlowTicks.Clear(); Rebuild(); });
            Rebuild();
        }
        static bool CanSilent(InstalledApp a) { return a.IsMsi || !string.IsNullOrWhiteSpace(a.QuietUninstallString); }
        public void SetLeftovers(ScanResult r)
        {
            FlowLeft = r ?? new ScanResult(); FlowTicks.Clear();
            foreach (var f in FlowLeft.Items.Where(x => x.Ticked)) FlowTicks.Add(f.Id);
            FlowState = "leftovers";
        }
        UIElement FlowPage()
        {
            var a = FlowApp; if (a == null) return InstalledPage();
            var dock = new DockPanel();
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var tile = AppTile(a, 44); tile.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(tile, Dock.Left); top.Children.Add(tile);
            var tt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tt.Children.Add(new TextBlock { Text = "Uninstall " + a.Name, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            tt.Children.Add(Muted(string.Join("  ·  ", new[] { a.Publisher, a.Version == null ? null : "v" + a.Version, Fmt.Size(a.SizeBytes) == "-" ? null : Fmt.Size(a.SizeBytes), a.Source }.Where(x => !string.IsNullOrEmpty(x)))));
            top.Children.Add(tt);
            sp.Children.Add(top);
            switch (FlowState)
            {
                case "confirm":
                {
                    var card = new StackPanel();
                    card.Children.Add(Ui.Heading("1. Its own uninstaller"));
                    card.Children.Add(Wrap(a.IsStore ? "Removes the Store app for your account (Windows' PackageManager), then looks for what it left behind." :
                        a.IsMsi ? "Runs Windows Installer (msiexec /x) for it and waits until it's done, then looks for what it left behind." :
                        "Runs " + a.Name + "'s own uninstaller and waits until it's done (answer its questions as usual), then looks for what it left behind.", "Text"));
                    var sil = Ui.Switch(CanSilent(a) ? "Silent - use its quiet uninstall (no questions)" : "Silent - this app has no quiet uninstall", FlowSilent, v => FlowSilent = v);
                    sil.IsEnabled = CanSilent(a) && !a.IsStore; if (a.IsStore) sil.Visibility = Visibility.Collapsed; sil.Margin = new Thickness(0, 12, 0, 0);
                    card.Children.Add(sil);
                    card.Children.Add(Ui.Heading("2. Leftovers")); ((FrameworkElement)card.Children[card.Children.Count - 1]).Margin = new Thickness(0, 16, 0, 6);
                    card.Children.Add(Wrap("Folders, registry keys, services, drivers, tasks, startup entries and shortcuts it left are shown with tick boxes. Only high-confidence ones are ticked. Nothing is removed until you press Remove.", "Muted"));
                    sp.Children.Add(Ui.Card(card));
                    var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                    var cancel = Ui.Ghost("Cancel", null, () => { FlowApp = null; Go("installed"); }); cancel.Margin = new Thickness(0, 0, 8, 0); btns.Children.Add(cancel);
                    if (!a.IsStore)
                    {
                        var force = Ui.Ghost("Skip to leftovers", "Its uninstaller is missing or broken? Look for what it left instead (nothing is ticked for you)", () => StartForced(a));
                        force.Margin = new Thickness(0, 0, 8, 0); force.IsEnabled = !C.Busy; btns.Children.Add(force);
                    }
                    var go = Ui.Danger("Uninstall", RunFlow); go.Padding = new Thickness(18, 8, 18, 8); go.IsEnabled = !C.Busy;
                    AutomationName(go, "Uninstall " + a.Name); btns.Children.Add(go);
                    sp.Children.Add(btns);
                    break;
                }
                case "running":
                {
                    var card = new StackPanel();
                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    row.Children.Add(Ic("hourglass-half", 16, Accent.Brush)); var w = T("  Waiting for the uninstaller to finish...", 14, "Text", FontWeights.SemiBold); row.Children.Add(w);
                    card.Children.Add(row);
                    var ex = Wrap("Its window may be behind this one. When it's done, Hallow Uninstall looks for leftovers by itself. If it finished but Hallow is still waiting, press Stop waiting.", "Muted"); ex.Margin = new Thickness(0, 8, 0, 12); card.Children.Add(ex);
                    var stop = Ui.Ghost("Stop waiting", null, () => { stopWaiting = true; }); stop.HorizontalAlignment = HorizontalAlignment.Left; card.Children.Add(stop);
                    sp.Children.Add(Ui.Card(card));
                    break;
                }
                case "scanning":
                    sp.Children.Add(Ui.Card(Wrap("Looking for leftovers...", "Text")));
                    break;
                case "still":
                {
                    var card = new StackPanel();
                    card.Children.Add(Ui.Heading(FlowError != null ? "The uninstaller didn't finish" : "It's still installed"));
                    card.Children.Add(Wrap((FlowError != null ? FlowError + " " : "") + "Windows still lists " + a.Name + ". The uninstall may have been cancelled, or it needs a restart to finish. You can look for leftovers anyway - nothing of an app that's still installed is ticked for you.", "Text"));
                    var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                    var scan = Ui.Primary("Scan for leftovers", () => { FlowState = "scanning"; Rebuild(); C.LeftoversAsync(a, r => { SetLeftovers(r); foreach (var f in FlowLeft.All) FlowTicks.Remove(f.Id); Rebuild(); }); });
                    scan.Margin = new Thickness(0, 0, 8, 0); btns.Children.Add(scan);
                    btns.Children.Add(Ui.Ghost("Back", null, () => { FlowApp = null; Go("installed"); }));
                    card.Children.Add(btns);
                    sp.Children.Add(Ui.Card(card));
                    break;
                }
                case "leftovers":
                {
                    var r = FlowLeft;
                    var chosen = r.All.Where(f => FlowTicks.Contains(f.Id)).ToList();
                    var skip = Ui.Ghost("Skip leftovers", null, () => { FlowApp = null; Go("installed"); });
                    var bar = RemoveBar(chosen.Count == 0 ? "Remove ticked" : "Remove ticked (" + chosen.Count + ")", chosen.Count, FlowRestore, v => FlowRestore = v, RemoveFlow, skip);
                    DockPanel.SetDock(bar, Dock.Bottom); dock.Children.Add(bar);
                    var hi = r.Items.Count(f => f.Confidence == Conf.High);
                    var head = FlowForced ? (r.Items.Count == 0 && r.Advanced.Count == 0 ? "Its uninstaller was skipped, and Hallow found nothing it left." :
                            "Its uninstaller was skipped. " + Fmt.Count(r.Items.Count, "leftover") + " found - nothing is ticked, as Windows still lists it: tick what you're sure about.") :
                        r.Items.Count == 0 && r.Advanced.Count == 0 ? "The uninstaller finished, and it left nothing behind that Hallow can find." :
                        "The uninstaller finished. " + Fmt.Count(r.Items.Count, "leftover") + " found - " + hi + " high confidence (ticked), " + (r.Items.Count - hi) + " to look at.";
                    var hc = new StackPanel(); var ht = Ui.Heading(head); ht.TextWrapping = TextWrapping.Wrap; hc.Children.Add(ht);
                    hc.Children.Add(Wrap("Files and folders go to the Recycle Bin; registry keys are backed up to a .reg file first; services and drivers are disabled, then deleted. Never anything inside Windows, another installed app's folder, or a shared folder like Common Files.", "Muted"));
                    sp.Children.Add(Ui.Card(hc));
                    AddGroups(sp, r.Items, FlowTicks, Rebuild);
                    sp.Children.Add(AdvancedSection(r, FlowTicks, FlowAdvanced, v => { FlowAdvanced = v; Rebuild(); }, Rebuild));
                    sp.Children.Add(BrowserSection(r));   // v1.5
                    break;
                }
                case "removing":
                    sp.Children.Add(Ui.Card(Wrap("Removing... (Windows may ask for admin once)", "Text")));
                    break;
                case "done":
                {
                    var e = FlowResult;
                    var card = new StackPanel();
                    card.Children.Add(Ui.Heading(FlowForced ? "What " + a.Name + " left is removed" : a.Name + " is uninstalled"));
                    card.Children.Add(Wrap(e == null ? "Nothing else was removed." : Summary(e), "Text"));
                    var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
                    var done = Ui.Primary("Done", () => { FlowApp = null; Go("installed"); });
                    done.Margin = new Thickness(0, 0, 8, 0); btns.Children.Add(done);
                    if (e != null && e.Recycled.Count > 0) { var rb = Ui.Ghost("Open Recycle Bin", null, () => C.OpenRecycleBin()); rb.Margin = new Thickness(0, 0, 4, 0); btns.Children.Add(rb); }
                    if (e != null) btns.Children.Add(Ui.Ghost("History", null, () => { FlowApp = null; HistoryOpen.Add(e.Id); Go("history"); }));
                    card.Children.Add(btns);
                    sp.Children.Add(Ui.Card(card));
                    break;
                }
            }
            dock.Children.Add(Scroller(sp));
            return dock;
        }
        public void RunFlow()
        {
            var a = FlowApp; if (a == null || C.Busy) return;
            FlowState = "running"; stopWaiting = false; Rebuild();
            C.Uninstall(a, FlowSilent && CanSilent(a), () => stopWaiting, (still, left, err) =>
            {
                FlowError = err;
                if (still || left == null) FlowState = "still";
                else SetLeftovers(left);
                Rebuild();
            });
        }
        public void RemoveFlow()
        {
            var a = FlowApp; if (a == null || FlowLeft == null || C.Busy) return;
            var chosen = FlowLeft.All.Where(f => FlowTicks.Contains(f.Id)).ToList(); if (chosen.Count == 0) return;
            if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, RemoveTitle(chosen), RemoveWarning(chosen), "Remove", true)) return;
            FlowState = "removing"; Rebuild();
            C.Remove(a.Name, chosen, FlowLeft.All.ToList(), FlowLeft.AntiCheatProtected, FlowRestore, e => { FlowResult = e; FlowState = "done"; Rebuild(); });
        }

        // ================================================================ v1.2: bulk uninstall
        // review (sizes, quiet or its own window, admin) -> running (one after another, live) -> one leftover review -> done
        public void OpenBulk()
        {
            if (C.Busy) return;
            var apps = TickedApps(); if (apps.Count == 0) return;
            C.Batch = Bulk.Plan(apps, BulkSilent, C.S.BulkOnePrompt, C.L);   // v1.3: machine-wide apps under one admin prompt (Settings)
            BulkStep = "review"; BulkTicks.Clear(); BulkAdvanced = false;
            Go("bulk");
        }
        public void RunBulk()
        {
            var b = C.Batch; if (b == null || C.Busy || BulkStep != "review" || b.Items.Count == 0) return;
            BulkStep = "running"; Rebuild();
            C.RunBatch(b, it => Rebuild(), () =>
            {
                if (C.Batch != b) return;
                if (b.Left != null && b.Left.All.Any()) SetBulkLeftovers(b.Left);
                else { BulkStep = "done"; C.Rescan(); }
                Rebuild();
            });
        }
        public void SetBulkLeftovers(ScanResult r)
        {
            BulkTicks.Clear();
            foreach (var f in r.Items.Where(x => x.Ticked)) BulkTicks.Add(f.Id);
            BulkStep = "leftovers";
        }
        public void RemoveBulk()
        {
            var b = C.Batch; if (b == null || b.Left == null || C.Busy) return;
            var chosen = b.Left.All.Where(f => BulkTicks.Contains(f.Id)).ToList(); if (chosen.Count == 0) return;
            if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, RemoveTitle(chosen), RemoveWarning(chosen), "Remove", true)) return;
            BulkStep = "removing"; Rebuild();
            C.RemoveBatch(b, chosen, BulkRestore, () => { BulkStep = "done"; Rebuild(); });
        }
        void CloseBulk() { C.Batch = null; BulkStep = null; AppTicks.Clear(); BulkTicks.Clear(); Go("installed"); }

        UIElement BulkPage()
        {
            var b = C.Batch; if (b == null) return InstalledPage();
            switch (BulkStep)
            {
                case "running": return BulkRunning(b);
                case "leftovers": return BulkLeftovers(b);
                case "removing": { var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) }; sp.Children.Add(Header("Removing leftovers", null)); sp.Children.Add(Ui.Card(Wrap("Removing the ticked leftovers of " + Fmt.Count(b.Count(BulkState.Done), "app") + "... (Windows asks for admin once, for all of them)", "Text"))); return Scroller(sp); }
                case "done": return BulkDone(b);
                default: return BulkReview(b);
            }
        }
        // a chip in the review / result rows
        static Border Badge(string text, string hex, string tip)
        {
            var c = Chip(text, hex, hex, 0x24); c.Margin = new Thickness(6, 0, 0, 0); if (tip != null) c.ToolTip = tip; return c;
        }
        UIElement BulkReview(BulkBatch b)
        {
            var dock = new DockPanel();
            // the bottom bar: the quiet switch, Cancel, and the one (red) action
            var bar = new DockPanel();
            var go = Ui.Danger("Uninstall " + Fmt.Count(b.Items.Count, "app"), RunBulk); go.IsEnabled = !C.Busy && b.Items.Count > 0;
            AutomationName(go, "Uninstall " + Fmt.Count(b.Items.Count, "app") + " one after another");
            DockPanel.SetDock(go, Dock.Right); bar.Children.Add(go);
            var cancel = Ui.Ghost("Cancel", null, () => { C.Batch = null; BulkStep = null; Go("installed"); }); cancel.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(cancel, Dock.Right); bar.Children.Add(cancel);
            var sw = Ui.Switch("Quiet uninstalls where the app has one (no questions)", BulkSilent, v => { BulkSilent = v; Bulk.SetSilent(b, v); Rebuild(); }); sw.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(sw);
            var barB = new Border { Child = bar, Background = Ui.Res("Panel"), Padding = new Thickness(24, 10, 24, 10) };
            DockPanel.SetDock(barB, Dock.Bottom); dock.Children.Add(barB);

            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            int quiet = b.Items.Count(i => i.Silent), admin = b.Items.Count(i => i.NeedsAdmin), helper = Bulk.HelperCount(b);
            var size = b.TotalSize;
            var sub = (size > 0 ? Fmt.Size(size) + " in all  ·  " : "") + quiet + " quiet, " + (b.Items.Count - quiet) + " open their own uninstaller" +
                (helper > 0 ? "  ·  one admin prompt for " + Fmt.Count(helper, "machine-wide app") : admin > 0 ? "  ·  Windows may ask for admin for " + admin : "  ·  no admin needed");
            sp.Children.Add(Header("Uninstall " + Fmt.Count(b.Items.Count, "app"), sub));
            var how = new StackPanel();
            how.Children.Add(Ui.Label("How it runs"));
            how.Children.Add(Wrap("One at a time, in this order: each app's own uninstaller - quietly where it has a quiet uninstall, its own window otherwise. An uninstaller never starts while a full-screen game is running; Hallow waits for the game to close. Skip an app or cancel the rest at any time - it takes effect between apps, never in the middle of one.", "Text"));
            var then = Wrap("Then one leftover review for all of them: only high-confidence leftovers are ticked, anti-cheat never. Removing them asks for admin once, for the whole batch.", "Muted"); then.Margin = new Thickness(0, 8, 0, 0); how.Children.Add(then);
            sp.Children.Add(Ui.Card(how));
            // v1.3: with one admin prompt the batch runs in two groups - as you first, then the machine-wide apps through the helper
            var groups = helper > 0 ? new[] { b.Items.Where(i => !i.ViaHelper).ToList(), b.Items.Where(i => i.ViaHelper).ToList() } : new[] { b.Items.ToList() };
            for (int gi = 0; gi < groups.Length; gi++)
            {
                if (groups[gi].Count == 0) continue;
                var label = helper == 0 ? "Apps  ·  " + b.Items.Count : gi == 0 ? "As you, no admin  ·  " + groups[gi].Count : "One admin prompt for these  ·  " + groups[gi].Count;
                var lab = Ui.Label(label); lab.Margin = new Thickness(12, gi == 0 ? 4 : 14, 0, gi == 1 ? 2 : 6); sp.Children.Add(lab);
                if (helper > 0 && gi == 1)
                {
                    var ex = Ui.Small("Windows asks for admin once. Hallow's helper then runs exactly these apps' own uninstallers, one after another - read again from Windows' list of apps, nothing else.");
                    ex.Margin = new Thickness(12, 0, 12, 6); sp.Children.Add(ex);
                }
                foreach (var it in groups[gi]) sp.Children.Add(BulkReviewRow(b, it));
            }
            var notes = new List<string>();
            var run = b.Items.Where(i => i.RunningNow.Count > 0).ToList();
            if (run.Count > 0) notes.Add(string.Join(", ", run.Select(i => i.App.Name)) + (run.Count == 1 ? " is" : " are") + " running - close " + (run.Count == 1 ? "it" : "them") + " first, or the uninstaller may fail.");
            if (helper > 0) notes.Add("The leftover review afterwards asks for admin once more, for all of the leftovers - only when you press Remove.");
            else if (admin > 0) notes.Add("Each uninstaller is the app's own program, so Windows shows its own admin prompt for the " + Fmt.Count(admin, "machine-wide app") + " (unless Hallow runs as admin" + (C.S.BulkOnePrompt ? "" : ", or \"one admin prompt\" is on in Settings") + "). The leftover removal afterwards asks once for all of them.");
            foreach (var n in notes) { var t = Ui.Small(n); t.Margin = new Thickness(12, 8, 12, 0); sp.Children.Add(t); }
            dock.Children.Add(Scroller(sp));
            return dock;
        }
        UIElement BulkReviewRow(BulkBatch b, BulkItem it)
        {
            {
                var item = it;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                g.Children.Add(AppTile(item.App, 32));
                var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                name.Children.Add(T(item.App.Name, 13, "Text", FontWeights.SemiBold));
                name.Children.Add(Muted(string.Join("  ·  ", new[] { item.App.Publisher, Fmt.Size(item.App.SizeBytes) == "-" ? "size unknown" : Fmt.Size(item.App.SizeBytes) }.Where(x => !string.IsNullOrEmpty(x)))));
                Grid.SetColumn(name, 1); g.Children.Add(name);
                var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (item.RunningNow.Count > 0) chips.Children.Add(Badge("Running", "#FFB060", "Close " + string.Join(", ", item.RunningNow.Take(3)) + " first, or its uninstaller may fail"));
                chips.Children.Add(item.Silent ? Badge("Quiet", "#6ED28C", item.App.IsStore ? "A Store app: removed for your account, no questions" : "Uses its quiet uninstall - no questions") :
                    Badge("Its own window", "#8F88A0", Bulk.CanSilent(item.App) ? "Quiet uninstalls are switched off below" : "It has no quiet uninstall - answer its questions as usual"));
                if (item.ViaHelper) chips.Children.Add(Badge("Admin", "#8F88A0", "Installed for everyone: runs in Hallow's helper, under the batch's one admin prompt"));
                else if (item.NeedsAdmin) chips.Children.Add(Badge("Admin", "#8F88A0", "Installed for everyone: Windows shows its admin prompt for this uninstaller"));
                Grid.SetColumn(chips, 2); g.Children.Add(chips);
                var drop = Ui.IconBtn("x", "Take " + item.App.Name + " out of the batch", () => { b.Items.Remove(item); AppTicks.Remove(item.App.Id); Bulk.Regroup(b); if (b.Items.Count == 0) { C.Batch = null; Go("installed"); } else Rebuild(); });
                drop.HorizontalAlignment = HorizontalAlignment.Right; drop.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(drop, 3); g.Children.Add(drop);
                var row = HoverRow(g, "bulk|" + item.App.Id, () => Brushes.Transparent, drop); row.Padding = new Thickness(12, 8, 6, 8); row.Margin = new Thickness(0, 0, 0, 2);
                return row;
            }
        }
        static string StateIcon(BulkItem it)
        {
            switch (it.State)
            {
                case BulkState.Running: return "hourglass-half"; case BulkState.Paused: return "gamepad"; case BulkState.Done: return it.Why == BulkWhy.Restart ? "power-off" : "circle-check";
                case BulkState.Failed: return "triangle-exclamation"; case BulkState.Skipped: case BulkState.Cancelled: return "ban"; default: return "clock";
            }
        }
        Brush StateBrush(BulkItem it)
        {
            switch (it.State)
            {
                case BulkState.Running: return Accent.Brush; case BulkState.Paused: return Pal.B("#FFB060"); case BulkState.Done: return Pal.B("#6ED28C");
                case BulkState.Failed: return Pal.B("#FFB060"); default: return Ui.Res("Muted");
            }
        }
        // one app's row in the running / done lists: state icon, name, what happened
        Border BulkRow(BulkItem it, string extra, params UIElement[] actions)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Ic(StateIcon(it), 15, StateBrush(it)); g.Children.Add(ic);
            var tile = AppTile(it.App, 28); Grid.SetColumn(tile, 1); g.Children.Add(tile);
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var line1 = new StackPanel { Orientation = Orientation.Horizontal };
            line1.Children.Add(T(it.App.Name, 13, "Text", FontWeights.SemiBold));
            line1.Children.Add(Muted("  " + (it.Silent ? "quiet" : "its own window") + (it.App.SizeBytes > 0 ? "  ·  " + Fmt.Size(it.App.SizeBytes) : "")));
            txt.Children.Add(line1);
            var msg = it.Message ?? (it.State == BulkState.Waiting ? "Waiting its turn." : "");
            var m = Wrap(msg, it.State == BulkState.Failed || it.State == BulkState.Paused ? "Text" : "Muted"); m.FontSize = 11.5; m.Margin = new Thickness(0, 2, 0, 0);
            if (it.State == BulkState.Failed || it.State == BulkState.Paused) m.Foreground = Pal.B("#FFB060");
            txt.Children.Add(m);
            if (extra != null) { var e = Wrap(extra, "Muted"); e.FontSize = 11.5; e.Margin = new Thickness(0, 2, 0, 0); txt.Children.Add(e); }
            Grid.SetColumn(txt, 2); g.Children.Add(txt);
            var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var a in actions) acts.Children.Add(a);
            Grid.SetColumn(acts, 3); g.Children.Add(acts);
            var lit = it.State == BulkState.Running || it.State == BulkState.Paused;
            var row = new Border { Child = g, Background = lit ? Ui.Res("Panel") : Brushes.Transparent, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 0, 2) };
            return row;
        }
        UIElement BulkRunning(BulkBatch b)
        {
            var dock = new DockPanel();
            var bar = new DockPanel();
            var stop = Ui.Ghost(b.CancelRest ? "Cancelling after this app" : "Cancel the rest", "Lets the current uninstaller finish, then starts no more", () => { b.CancelRest = true; foreach (var w in b.Items.Where(x => x.State == BulkState.Waiting)) w.Message = "Will be cancelled."; Rebuild(); });
            stop.IsEnabled = !b.CancelRest && b.Items.Any(i => !i.Finished && i.State != BulkState.Running);
            DockPanel.SetDock(stop, Dock.Right); bar.Children.Add(stop);
            var cur = b.Items.FirstOrDefault(i => i.State == BulkState.Running || i.State == BulkState.Paused);
            var st = Muted(cur == null ? (b.FinishedCount == b.Items.Count ? "Looking for leftovers..." : "Starting...") : cur.State == BulkState.Paused ? "Paused - a full-screen game is running" : "Now: " + cur.App.Name);
            bar.Children.Add(st);
            var barB = new Border { Child = bar, Background = Ui.Res("Panel"), Padding = new Thickness(24, 10, 24, 10) };
            DockPanel.SetDock(barB, Dock.Bottom); dock.Children.Add(barB);

            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            int n = b.Items.Count, fin = b.FinishedCount;
            sp.Children.Add(Header(fin >= n ? "Looking for leftovers..." : "Uninstalling " + Math.Min(fin + 1, n) + " of " + n,
                "One after another. Skip an app that hasn't started, or cancel the rest - never in the middle of an uninstaller. Nothing starts while a full-screen game runs."));
            var pb = new ProgressBar { Style = Ui.St("Prog"), Minimum = 0, Maximum = Math.Max(1, n), Value = fin, Foreground = Accent.Brush, Margin = new Thickness(0, 0, 0, 16) };
            AutomationName(pb, fin + " of " + n + " done");
            sp.Children.Add(pb);
            foreach (var it in b.Items)
            {
                var item = it;
                var acts = new List<UIElement>();
                if (item.State == BulkState.Running && !item.Silent)
                {
                    var sw = Ui.Ghost("Stop waiting", "Its uninstaller finished but Hallow is still waiting? Go on to the next app", () => { b.StopWaiting = true; });
                    acts.Add(sw);
                }
                if ((item.State == BulkState.Waiting || item.State == BulkState.Paused) && !b.CancelRest)
                {
                    var skip = Ui.Ghost(item.Skip ? "Skipped" : "Skip", "Don't uninstall " + item.App.Name + " in this batch", () => { item.Skip = true; item.Message = "Will be skipped."; Rebuild(); });
                    skip.IsEnabled = !item.Skip; AutomationName(skip, "Skip " + item.App.Name); acts.Add(skip);
                }
                sp.Children.Add(BulkRow(item, null, acts.ToArray()));
            }
            dock.Children.Add(Scroller(sp));
            return dock;
        }
        UIElement BulkLeftovers(BulkBatch b)
        {
            var dock = new DockPanel();
            var r = b.Left ?? new ScanResult();
            var chosen = r.All.Where(f => BulkTicks.Contains(f.Id)).ToList();
            var skip = Ui.Ghost("Skip leftovers", null, () => { BulkStep = "done"; Rebuild(); C.Rescan(); });
            var bar = RemoveBar(chosen.Count == 0 ? "Remove ticked" : "Remove ticked (" + chosen.Count + ")", chosen.Count, BulkRestore, v => BulkRestore = v, RemoveBulk, skip);
            DockPanel.SetDock(bar, Dock.Bottom); dock.Children.Add(bar);
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            var done = b.Items.Where(i => i.Uninstalled).ToList();
            var hi = r.Items.Count(f => f.Confidence == Conf.High);
            sp.Children.Add(Header("Leftovers of " + Fmt.Count(done.Count, "app"), done.Count + " of " + Fmt.Count(b.Items.Count, "app") + " uninstalled. One review for all of them."));
            var hc = new StackPanel();
            { var ht = Ui.Heading(Fmt.Count(r.Items.Count, "leftover") + " found - " + hi + " high confidence (ticked), " + (r.Items.Count - hi) + " to look at."); ht.TextWrapping = TextWrapping.Wrap; hc.Children.Add(ht); }
            hc.Children.Add(Wrap("Files and folders go to the Recycle Bin; registry keys are backed up to a .reg file first; services and drivers are disabled, then deleted. Never anything inside Windows, an app that's still installed, or a shared folder like Common Files.", "Muted"));
            var notDone = b.Items.Where(i => !i.Uninstalled).ToList();
            if (notDone.Count > 0) { var nd = Wrap("Not uninstalled, so nothing of theirs is offered: " + string.Join(", ", notDone.Select(i => i.App.Name)) + ".", "Muted"); nd.Margin = new Thickness(0, 6, 0, 0); hc.Children.Add(nd); }
            sp.Children.Add(Ui.Card(hc));
            var clean = new List<string>();
            foreach (var it in done)
            {
                var mine = b.LeftoversOf(it).Where(f => r.Items.Contains(f)).ToList();
                if (mine.Count == 0) { clean.Add(it.App.Name); continue; }
                var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 18, 0, 0) };
                var tile = AppTile(it.App, 24); tile.Margin = new Thickness(0, 0, 10, 0); head.Children.Add(tile);
                head.Children.Add(T(it.App.Name, 14, "Text", FontWeights.SemiBold));
                var cnt = Muted("  ·  " + Fmt.Count(mine.Count, "leftover") + ", " + mine.Count(f => BulkTicks.Contains(f.Id)) + " ticked"); head.Children.Add(cnt);
                sp.Children.Add(head);
                AddGroups(sp, mine, BulkTicks, Rebuild);
            }
            if (clean.Count > 0) { var c = Ui.Small("Nothing left behind that Hallow can find: " + string.Join(", ", clean) + "."); c.Margin = new Thickness(12, 16, 12, 0); sp.Children.Add(c); }
            sp.Children.Add(AdvancedSection(r, BulkTicks, BulkAdvanced, v => { BulkAdvanced = v; Rebuild(); }, Rebuild));
            sp.Children.Add(BrowserSection(r));   // v1.5
            dock.Children.Add(Scroller(sp));
            return dock;
        }
        UIElement BulkDone(BulkBatch b)
        {
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var done = Ui.Primary("Done", CloseBulk); btns.Children.Add(done);
            var recycled = b.Items.Any(i => i.Entry != null && i.Entry.Recycled.Count > 0);
            if (recycled) { var rb = Ui.Ghost("Open Recycle Bin", null, () => C.OpenRecycleBin()); rb.Margin = new Thickness(4, 0, 0, 0); btns.Children.Add(rb); }
            var hist = Ui.Ghost("History", null, () => { foreach (var x in b.Items.Where(y => y.Entry != null && y.Entry.Items.Count > 0)) HistoryOpen.Add(x.Entry.Id); C.Batch = null; BulkStep = null; AppTicks.Clear(); Go("history"); });
            hist.Margin = new Thickness(4, 0, 0, 0); btns.Children.Add(hist);
            sp.Children.Add(Header("Bulk uninstall finished", Bulk.Summary(b), btns));
            if (b.Problem != null) { var p = MessageBar(b.Problem, null); p.CornerRadius = new CornerRadius(10); p.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(p); }
            foreach (var it in b.Items)
            {
                string extra = null; var e = it.Entry;
                if (e != null && (e.Removed > 0 || e.Failed > 0))
                    extra = Fmt.Count(e.Removed, "leftover") + " removed" + (e.Failed > 0 ? ", " + e.Failed + " couldn't be (in use?)" : "") + (e.Recycled.Count > 0 ? " - files are in the Recycle Bin" : "") + ".";
                else if (it.Uninstalled && b.LeftoversOf(it).Count > 0) extra = "Leftovers kept (not ticked or skipped).";
                if (e != null && e.Problem != null && it.Uninstalled && it.Why != BulkWhy.Restart) extra = (extra == null ? "" : extra + " ") + e.Problem;
                sp.Children.Add(BulkRow(it, extra));
            }
            return Scroller(sp);
        }
        // v1.2: the list as it is filtered now, to a CSV you pick (names, versions, sizes, dates - no paths)
        void ExportList()
        {
            if (C.SnapMode || Paths.TestMode) return;
            var apps = Visible();
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Export the app list", FileName = "Installed apps " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv", Filter = "CSV (Excel)|*.csv", DefaultExt = ".csv", AddExtension = true, OverwritePrompt = true };
            if (d.ShowDialog(this) != true) return;
            try { File.WriteAllText(d.FileName, AppExport.Csv(apps), new System.Text.UTF8Encoding(true)); C.Say("Exported " + Fmt.Count(apps.Count, "app") + " to " + Path.GetFileName(d.FileName) + "."); }
            catch (Exception e) { AskDialog.Tell(this, "Couldn't export the list", Crash.NoPaths(e.Message)); }
        }

        // ================================================================ History
        UIElement HistoryPage()
        {
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            sp.Children.Add(Header("History", "Everything Hallow Uninstall removed. Registry keys and startup entries come back with Restore registry backup; files and folders come back from the Recycle Bin with Restore files.",
                Ui.Ghost("Removal report...", "What was removed, what was kept and why - to share when you ask for help (no user or PC name in it)", () => ShowReport(C.History.Entries)), Ui.Ghost("Open Recycle Bin", null, () => C.OpenRecycleBin())));
            if (!string.IsNullOrEmpty(HistoryNote)) { var n = MessageBar(HistoryNote, () => { HistoryNote = null; Rebuild(); }); n.Margin = new Thickness(0, 0, 0, 12); n.CornerRadius = new CornerRadius(10); n.Padding = new Thickness(16, 8, 8, 8); sp.Children.Add(n); }
            if (C.History.Entries.Count == 0) sp.Children.Add(Ui.Card(Wrap("Nothing removed yet.", "Muted")));
            foreach (var e in C.History.Entries) sp.Children.Add(HistoryCard(e));
            return Scroller(sp);
        }
        UIElement HistoryCard(HistoryEntry e)
        {
            var card = new StackPanel();
            var top = new DockPanel();
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var regs = e.RegBackups;
            var restore = Ui.Ghost(e.Restored ? "Restored" : "Restore registry backup", regs.Count == 0 ? "No registry items were removed" : "Puts back " + Fmt.Count(regs.Count, "backup file") + " (reg import)", null);
            restore.IsEnabled = regs.Count > 0 && !e.Restored && !C.Busy;
            restore.Click += (s, x) =>
            {
                if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, RestoreTitle, RestoreText, "Restore", false)) return;
                C.RestoreBackup(e, err => { HistoryNote = err ?? "Registry backup restored" + (e.Items.Any(i => i.Op == Op.DeleteService && i.Ok) ? " - restart Windows to bring back services / drivers." : "."); Rebuild(); });
            };
            btns.Children.Add(restore);
            // v1.4: files and folders back from the Recycle Bin (only what this app sent there for this entry)
            var inBin = e.InBin.Count; var allBack = e.Recycled.Count > 0 && inBin == 0;
            var files = Ui.Ghost(allBack ? "Files restored" : "Restore files", inBin == 0 ? (allBack ? "Put back from the Recycle Bin" : "No files or folders went to the Recycle Bin") : "Puts back " + Fmt.Count(inBin, "item") + " from the Recycle Bin, to where " + (inBin == 1 ? "it was" : "they were"), () => RestoreFilesOf(e));
            files.IsEnabled = inBin > 0 && !C.Busy; files.Margin = new Thickness(4, 0, 0, 0);
            AutomationName(files, "Restore files of " + e.App + " from the Recycle Bin");
            btns.Children.Add(files);
            var details = Ui.Ghost(HistoryOpen.Contains(e.Id) ? "Hide details" : "Show details", null, () => { if (!HistoryOpen.Remove(e.Id)) HistoryOpen.Add(e.Id); Rebuild(); });
            details.Margin = new Thickness(4, 0, 0, 0); btns.Children.Add(details);
            DockPanel.SetDock(btns, Dock.Right); top.Children.Add(btns);
            var tl = new StackPanel();
            DateTime t; var when = DateTime.TryParse(e.Time, out t) ? t.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) : e.Time;
            tl.Children.Add(T(e.App, 14, "Text", FontWeights.SemiBold));
            var bits = new List<string> { when };
            // v1.2: a bulk uninstall's entry says how its uninstaller went
            if (e.Outcome != null) bits.Add(e.Outcome == BulkState.Done ? "uninstalled (bulk)" : e.Outcome == BulkState.Failed ? "didn't uninstall (bulk)" : e.Outcome == BulkState.Skipped ? "skipped (bulk)" : e.Outcome == BulkState.Cancelled ? "cancelled (bulk)" : e.Outcome);
            if (e.Outcome == null || e.Items.Count > 0) bits.Add(e.Removed + " removed");
            if (e.Failed > 0) bits.Add(e.Failed + " failed"); if (e.RestorePoint) bits.Add("restore point made"); if (e.Restored) bits.Add("registry restored");
            if (allBack) bits.Add("files restored"); else if (e.Items.Any(i => i.Back)) bits.Add(e.Items.Count(i => i.Back) + " put back from the bin");
            if (e.Kept != null && e.Kept.Count > 0) bits.Add(e.Kept.Count + " kept");
            var bl = Wrap(string.Join("  ·  ", bits), "Muted"); bl.FontSize = 11.5; tl.Children.Add(bl);
            if (e.Problem != null) { var p = Wrap(e.Problem, "Muted"); p.Foreground = Pal.B("#FFB060"); p.FontSize = 11.5; tl.Children.Add(p); }
            top.Children.Add(tl);
            card.Children.Add(top);
            if (HistoryOpen.Contains(e.Id))
            {
                var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                foreach (var i in e.Items.Where(x => !x.Op.StartsWith("export") && x.Op != Op.DisableService))
                {
                    var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.Children.Add(Ic(i.Ok ? "circle-check" : "triangle-exclamation", 12, i.Ok ? Pal.B("#6ED28C") : Pal.B("#FFB060")));
                    var what = Muted(i.Op == Op.Recycle ? (i.Kind ?? "Item") + " to Recycle Bin" : OpLabel(i.Op) + (i.Kind != null && i.Op != Op.RestorePoint ? " " + i.Kind.ToLowerInvariant() : "")); Grid.SetColumn(what, 1); g.Children.Add(what);
                    var tgt = T((i.Display ?? "") + (i.Op == Op.RestorePoint ? "" : "  -  " + i.Target) + (i.Ok ? "" : "  (" + (i.Error ?? "failed") + ")") + (i.Back ? "  (put back)" : ""), 12, "Text", FontWeights.Normal); tgt.ToolTip = tgt.Text; Grid.SetColumn(tgt, 2); g.Children.Add(tgt);
                    list.Children.Add(g);
                }
                // v1.4: what was offered but kept (not ticked), and why - the report says the same
                foreach (var k in (e.Kept ?? new List<HistoryItem>()).Take(40))
                {
                    var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.Children.Add(Ic("ban", 12, Ui.Res("Muted")));
                    var what = Muted("Kept " + (k.Kind ?? "item").ToLowerInvariant()); Grid.SetColumn(what, 1); g.Children.Add(what);
                    var tgt = Muted((k.Display ?? "") + "  -  " + k.Target); tgt.ToolTip = (k.Target ?? "") + "\n" + Cap(k.Why); Grid.SetColumn(tgt, 2); g.Children.Add(tgt);
                    list.Children.Add(g);
                }
                if (e.Kept != null && e.Kept.Count > 40) { var more = Ui.Small("... and " + (e.Kept.Count - 40) + " more kept (all of them are in the removal report)."); more.Margin = new Thickness(22, 2, 0, 0); list.Children.Add(more); }
                card.Children.Add(list);
            }
            return Ui.Card(card);
        }
        public const string RestoreTitle = "Put back the registry backup?";
        public const string RestoreText = "The registry keys and startup entries removed here come back.\n\nServices and drivers come back after a restart. Files and folders come back with Restore files.";
        static string OpLabel(string op)
        {
            switch (op)
            {
                case Op.RestorePoint: return "Restore point"; case Op.DeleteService: return "Deleted"; case Op.DeleteTask: return "Deleted";
                case Op.DeleteValue: return "Deleted"; case Op.DeleteKey: return "Deleted"; case Op.Recycle: return "To Recycle Bin"; case Op.ImportReg: return "Restored";
            }
            return op;
        }

        // ================================================================ Settings
        UIElement SettingsPage()
        {
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(Header("Settings", null));
            var look = new StackPanel();
            look.Children.Add(Ui.Label("LOOK"));
            var combo = new ComboBox { Style = Ui.St("Combo"), Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var x in new[] { new[] { "follow", "Follow the Hallow family" }, new[] { "light", "Light" }, new[] { "dark", "Dark" } }) combo.Items.Add(new ComboBoxItem { Content = x[1], Tag = x[0] });
            combo.SelectedIndex = Look.Normalize(C.S.Look) == "light" ? 1 : Look.Normalize(C.S.Look) == "dark" ? 2 : 0;
            combo.SelectionChanged += (s, e) => { var it = combo.SelectedItem as ComboBoxItem; if (it == null) return; C.S.Look = (string)it.Tag; C.S.Save(); C.ApplyLook(true); };
            combo.Margin = new Thickness(0, 0, 0, 6); look.Children.Add(combo);
            look.Children.Add(Ui.Switch("Use the Hallow accent colour (from Hallow Toolkit)", C.S.UseHallowAccent, v => { C.S.UseHallowAccent = v; C.S.Save(); C.ApplyLook(true); }));
            sp.Children.Add(Ui.Card(look));
            var beh = new StackPanel();
            beh.Children.Add(Ui.Label("UNINSTALLING"));
            beh.Children.Add(Ui.Switch("Tick \"Silent\" by default (only for apps that have a quiet uninstall)", C.S.SilentByDefault, v => { C.S.SilentByDefault = v; C.S.Save(); }));
            beh.Children.Add(Ui.Switch("Bulk uninstall: use each app's quiet uninstall where it has one", C.S.BulkPreferSilent, v => { C.S.BulkPreferSilent = v; C.S.Save(); BulkSilent = v; }));
            beh.Children.Add(Ui.Switch("Bulk uninstall: one admin prompt for all machine-wide apps (Hallow's helper runs their own uninstallers)", C.S.BulkOnePrompt, v => { C.S.BulkOnePrompt = v; C.S.Save(); }));
            beh.Children.Add(Ui.Switch("Measure the folders of apps that don't say their size (in the background, low priority)", C.S.MeasureSizes, v => { C.S.MeasureSizes = v; C.S.Save(); if (v) C.StartSizes(); else C.StopSizes(); }));
            beh.Children.Add(Ui.Switch("Offer a restore point before removing (ticked by default)", C.S.RestorePointByDefault, v => { C.S.RestorePointByDefault = v; C.S.Save(); OrphanRestore = FlowRestore = BulkRestore = v; }));
            beh.Children.Add(Ui.Small("Registry backups are kept in " + (C.SnapMode ? @"%LOCALAPPDATA%\HallowUninstall\backups" : Paths.Backups) + ". Files and folders always go to the Recycle Bin."));
            sp.Children.Add(Ui.Card(beh));
            sp.Children.Add(PhoneSettings());   // v1.6
            sp.Children.Add(WatchSettings());
            var about = new StackPanel();
            about.Children.Add(Ui.Label("ABOUT"));
            about.Children.Add(Wrap("Hallow Uninstall " + Program.Version + " - removes apps completely, leftovers included. Nothing leaves this PC; other Hallow apps only see counts.", "Text"));
            var ub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var upd = C.HasUpdate ? Ui.Primary("Update now", () => C.InstallUpdate(this)) : Ui.Btn("Check for updates", null, () => C.CheckForUpdate(true));
            upd.Margin = new Thickness(0, 0, 8, 0); ub.Children.Add(upd);
            var cr = Ui.Ghost("Crash reports", Crash.Files().Count + " saved on this PC", () => C.OpenFolder(Crash.Dir)); ub.Children.Add(cr);
            about.Children.Add(ub);
            if (C.UpdateText != null) { var u = Ui.Small(C.UpdateText); u.Margin = new Thickness(0, 8, 0, 0); about.Children.Add(u); }
            about.Children.Add(Ui.Small("Icons: Font Awesome Free (CC BY 4.0)."));
            sp.Children.Add(Ui.Card(about));
            return Scroller(sp);
        }
    }

    // ---- v1.1: confirmation dialogs in the app's own look (light / dark), instead of Windows' message box. A destructive answer
    // (Remove, Close anyway) is a red button and never the default - Enter / Esc keep things as they are.
    public class AskDialog : Window
    {
        public bool Yes;
        public AskDialog(Window owner, string title, string body, string yes, bool danger)
        {
            Title = "Hallow Uninstall"; Width = 480; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var root = new DockPanel { Margin = new Thickness(24, 22, 24, 20) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
            Button no = null;
            if (yes != null) { no = Ui.Ghost("Cancel", null, () => { Yes = false; Close(); }); no.IsCancel = true; no.Margin = new Thickness(0, 0, 8, 0); btns.Children.Add(no); }
            var ok = yes == null ? Ui.Primary("OK", () => Close()) : danger ? Ui.Danger(yes, () => { Yes = true; Close(); }) : Ui.Primary(yes, () => { Yes = true; Close(); });
            if (yes == null) { ok.IsCancel = true; ok.IsDefault = true; } else if (!danger) ok.IsDefault = true; else no.IsDefault = true;
            btns.Children.Add(ok);
            DockPanel.SetDock(btns, Dock.Bottom); root.Children.Add(btns);
            var head = new DockPanel();
            var ic = Icons.Make(danger ? "triangle-exclamation" : "circle-info", 18, danger ? (Brush)Pal.B("#E0424C") : Accent.Brush);
            ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 2, 14, 0); DockPanel.SetDock(ic, Dock.Left); head.Children.Add(ic);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap });
            foreach (var para in (body ?? "").Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!para.StartsWith("- ")) { text.Children.Add(new TextBlock { Text = para, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Foreground = Ui.Res("Muted") }); continue; }
                var list = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (var line in para.Substring(2).Split(new[] { "\n- " }, StringSplitOptions.None))
                {
                    var g = new Grid { Margin = new Thickness(0, 2, 0, 0) };   // a hanging indent: wrapped lines stay under the text, not the dot
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.Children.Add(new TextBlock { Text = "•", FontSize = 12.5, Foreground = Ui.Res("Muted") });
                    var t = new TextBlock { Text = line, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Text") }; Grid.SetColumn(t, 1); g.Children.Add(t);
                    list.Children.Add(g);
                }
                text.Children.Add(list);
            }
            head.Children.Add(text);
            // v1.6: a long list (a phone's apps) scrolls; the title says how many, the buttons stay in reach
            root.Children.Add(new ScrollViewer { Content = head, MaxHeight = 520, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false });
            Content = root;
            Loaded += (s, e) => { var f = (no != null && danger) ? no : ok; f.Focus(); };
        }
        public static bool Confirm(Window owner, string title, string body, string yes, bool danger) { var d = new AskDialog(owner, title, body, yes, danger); d.ShowDialog(); return d.Yes; }
        public static void Tell(Window owner, string title, string body) { new AskDialog(owner, title, body, null, false).ShowDialog(); }
    }

    // ---- real app icons (DisplayIcon "path,index" or the exe), read in the background, cached
    public static class AppIcons
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint n);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        public static void Get(InstalledApp a, Action<ImageSource> done)
        {
            var src = a.LogoPath ?? a.DisplayIcon; if (string.IsNullOrWhiteSpace(src)) { done(null); return; }   // v1.3: a Store app's manifest logo
            ImageSource img; lock (cache) if (cache.TryGetValue(src, out img)) { done(img); return; }
            var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                ImageSource r = null;
                try
                {
                    var s = src.Trim(); int idx = 0; var comma = s.LastIndexOf(',');
                    if (comma > 2 && int.TryParse(s.Substring(comma + 1).Trim(), out idx)) s = s.Substring(0, comma);
                    s = Environment.ExpandEnvironmentVariables(s.Trim().Trim('"'));
                    if (File.Exists(s))
                    {
                        var large = new IntPtr[1];
                        if (s.EndsWith(".ico", StringComparison.OrdinalIgnoreCase)) { var d = new IconBitmapDecoder(new Uri(s), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); r = d.Frames.OrderByDescending(f => f.PixelWidth).First(); }
                        else if (s.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || s.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                        {
                            var bi = new BitmapImage(); bi.BeginInit(); bi.UriSource = new Uri(s); bi.DecodePixelWidth = 64; bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; bi.EndInit(); r = bi;
                        }
                        else if (ExtractIconEx(s, idx, large, null, 1) > 0 && large[0] != IntPtr.Zero)
                        {
                            try { r = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(large[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); } finally { DestroyIcon(large[0]); }
                        }
                        if (r != null) r.Freeze();
                    }
                }
                catch { r = null; }
                lock (cache) cache[src] = r;
                ui.BeginInvoke(new Action(() => done(r)));
            });
        }
    }
}
