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
        public static string Ago(DateTime? t)
        {
            if (!t.HasValue) return "-";
            var d = (Now.Date - t.Value.Date).TotalDays;
            if (d < 1) return "today"; if (d < 2) return "yesterday"; if (d < 31) return (int)d + " days ago";
            if (d < 365) { var mo = Math.Max(1, (int)(d / 30.4)); return mo + (mo == 1 ? " month ago" : " months ago"); } return (int)(d / 365) + (d < 730 ? " year ago" : " years ago");
        }
        public static string Count(int n, string one) { return n + " " + (n == 1 ? one : one + "s"); }
    }

    public class MainWindow : Window
    {
        readonly Controller C; public bool ClosingForQuit;
        public string Page = "installed";
        // Installed
        public string Search = "", Filter = "all", Sort = "name", Publisher;
        // Orphans
        public readonly HashSet<string> OrphanTicks = new HashSet<string>();
        public bool OrphanAdvanced, OrphanRestore;
        // the uninstall flow
        public InstalledApp FlowApp; public string FlowState; public ScanResult FlowLeft; public readonly HashSet<string> FlowTicks = new HashSet<string>();
        public bool FlowSilent, FlowRestore, FlowAdvanced; public HistoryEntry FlowResult; public string FlowError; volatile bool stopWaiting;
        // History
        public readonly HashSet<string> HistoryOpen = new HashSet<string>();
        public string HistoryNote;
        ScrollViewer listScroll; double keepScroll;
        TextBox searchBox;

        public MainWindow(Controller c)
        {
            C = c; Title = "Hallow Uninstall"; Width = 1200; Height = 780; MinWidth = 860; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            OrphanRestore = FlowRestore = c.S.RestorePointByDefault; FlowSilent = c.S.SilentByDefault;
            Rebuild();
            c.Changed += () => { if (!c.SnapMode) Dispatcher.BeginInvoke(new Action(Refresh)); };
            Closing += (s, e) =>
            {
                if (ClosingForQuit) return;
                if (C.Busy && !AskDialog.Confirm(this, "An uninstall or removal is still running", "Close anyway? What already ran stays done; nothing is left half-way in the registry - each key is backed up before it goes.", "Close anyway", true)) { e.Cancel = true; return; }
                e.Cancel = true; C.Quit();
            };
            KeyDown += (s, e) => { if (e.Key == Key.F5) C.Rescan(); if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && searchBox != null) { Go("installed"); searchBox.Focus(); } };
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
                case "history": body = HistoryPage(); break;
                case "settings": body = SettingsPage(); break;
                case "uninstall": body = FlowPage(); break;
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
            var x = Ui.IconBtn("x", "Dismiss", close); DockPanel.SetDock(x, Dock.Right); g.Children.Add(x);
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
            if (sub != null) { var s = Wrap(sub, "Muted"); s.Margin = new Thickness(0, 4, 16, 0); left.Children.Add(s); }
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
                case FindKind.Key: return "list"; case FindKind.Shortcut: return "link"; case FindKind.File: return "file"; default: return "folder";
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
            tabs.Children.Add(Tab("history", "History", C.History.Entries.Count));
            if (FlowApp != null) tabs.Children.Add(Tab("uninstall", "Uninstalling", -1));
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
            var t = new ToggleButton { Content = sp, Style = Ui.St("Tab"), IsChecked = Page == page };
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
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (C.Busy || C.Scanning)
            {
                var ic = Ic(C.Busy ? "hourglass-half" : "spinner", 11, Accent.Brush); ic.Margin = new Thickness(0, 0, 8, 0); left.Children.Add(ic);
                left.Children.Add(Muted(C.Busy ? "Working - an uninstall or removal is running" : "Scanning..."));
            }
            else if (C.LastScan.HasValue) left.Children.Add(Muted("Scanned " + C.LastScan.Value.ToString("HH:mm", CultureInfo.InvariantCulture) + "  ·  F5 rescans"));
            dp.Children.Add(left);
            return new Border { Child = dp, Background = Ui.Res("Panel"), Height = 30, Padding = new Thickness(20, 0, 20, 0) };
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
            var outer = new DockPanel { Margin = new Thickness(24, 20, 24, 0) };
            var all = C.Apps.Where(a => !a.IsSystemPackage).ToList();
            var total = all.Where(a => a.SizeBytes > 0).Sum(a => a.SizeBytes);
            var head = Header("Installed apps", C.Scanning && all.Count == 0 ? "Looking at what's installed..." : Fmt.Count(all.Count(a => !a.IsStore), "desktop app") + " and " + Fmt.Count(all.Count(a => a.IsStore), "Store app") + " - " + Fmt.Size(total) + " where the size is known");
            DockPanel.SetDock(head, Dock.Top); outer.Children.Add(head);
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
            var listHost = new ContentControl();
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
            var filters = new[] { new[] { "all", "All" }, new[] { "big", "Big (500 MB+)" }, new[] { "recent", "Recent (30 days)" }, new[] { "unused", "Unused (90 days)" }, new[] { "desktop", "Desktop apps" }, new[] { "store", "Store apps" } };
            var toggles = new List<ToggleButton>();
            foreach (var f in filters)
            {
                var id = f[0];
                var tb = new ToggleButton { Content = f[1], Style = Ui.St("Pill"), IsChecked = Filter == id, Margin = new Thickness(0, 0, 4, 4) };
                tb.Click += (s, e) => { Filter = id; foreach (var o in toggles) o.IsChecked = o == tb; listHost.Content = AppList(); };
                if (id == "unused") tb.ToolTip = "No launch seen in 90 days (from Windows' own launch counter) - an estimate";
                toggles.Add(tb); chips.Children.Add(tb);
            }
            DockPanel.SetDock(chips, Dock.Top); outer.Children.Add(chips);
            // column heads
            var heads = AppGrid(); heads.Margin = new Thickness(0, 0, 0, 4);
            Action<string, int, HorizontalAlignment> head1 = (txt, col, al) => { var t = Muted(txt); t.FontSize = 11; t.FontWeight = FontWeights.SemiBold; t.HorizontalAlignment = al; Grid.SetColumn(t, col); heads.Children.Add(t); };
            head1("NAME", 1, HorizontalAlignment.Left); head1("SIZE", 2, HorizontalAlignment.Right); head1("INSTALLED", 3, HorizontalAlignment.Right); head1("LAST USED", 4, HorizontalAlignment.Right);
            var hb = new Border { Child = heads, Padding = new Thickness(12, 0, 16, 0) };   // 16 = the row's 6 + the scroll bar's 10
            DockPanel.SetDock(hb, Dock.Top); outer.Children.Add(hb);
            listHost.Content = AppList();
            outer.Children.Add(listHost);
            return outer;
        }
        static Grid AppGrid()
        {
            var g = new Grid();
            foreach (var w in new[] { 44.0, -1, 76, 96, 96, 112 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            return g;
        }
        UIElement AppList()
        {
            var list = Visible();
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
            if (list.Count == 0) sp.Children.Add(Ui.Card(Wrap(C.Scanning ? "Looking at what's installed..." : "Nothing matches.", "Muted")));
            foreach (var a in list) sp.Children.Add(AppRow(a));
            var sv = Scroller(sp); sv.VerticalScrollBarVisibility = ScrollBarVisibility.Visible; return sv;   // always room for the bar, so the column heads line up
        }
        UIElement AppRow(InstalledApp a)
        {
            var g = AppGrid(); g.Height = 52;
            g.Children.Add(AppTile(a, 32));
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            var nt = new StackPanel { Orientation = Orientation.Horizontal };
            nt.Children.Add(T(a.Name, 13, "Text", FontWeights.SemiBold));
            if (a.IsStore) { var ch = Chip("Store", "#8F88A0", "#8F88A0", 0x22); ch.Margin = new Thickness(8, 0, 0, 0); nt.Children.Add(ch); }
            if (a.IsMsi) { var ch = Chip("MSI", "#8F88A0", "#8F88A0", 0x22); ch.Margin = new Thickness(8, 0, 0, 0); nt.Children.Add(ch); }
            name.Children.Add(nt);
            var second = Muted(string.Join("  ·  ", new[] { a.Publisher, a.Version == null ? null : "v" + a.Version }.Where(x => !string.IsNullOrEmpty(x)))); second.FontSize = 11.5; second.Margin = new Thickness(0, 2, 0, 0);
            name.Children.Add(second);
            Grid.SetColumn(name, 1); g.Children.Add(name);
            Action<string, int, string> cell = (txt, col, brush) => { var t = T(txt, 12, brush, FontWeights.Normal); t.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(t, col); g.Children.Add(t); };
            cell(Fmt.Size(a.SizeBytes), 2, "Text"); cell(Fmt.Date(a.Installed), 3, "Muted"); cell(Fmt.Ago(a.LastUsed), 4, "Muted");
            // the row's action: a quiet button that shows when the mouse (or the keyboard) is on the row
            var b = Ui.Ghost("Uninstall", null, () => StartFlow(a)); b.Padding = new Thickness(10, 6, 10, 6); b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Center;
            if (a.NoRemove) { b.IsEnabled = false; b.ToolTip = a.IsSystemPackage ? "Part of Windows" : "Windows says this one can't be removed here"; }
            else if (C.Busy) b.IsEnabled = false;
            else b.ToolTip = "Runs " + a.Name + "'s own uninstaller, then looks for leftovers";
            AutomationName(b, "Uninstall " + a.Name);
            Grid.SetColumn(b, 5); g.Children.Add(b);
            var row = HoverRow(g, a.Id, Brushes.Transparent, b); row.Padding = new Thickness(12, 0, 6, 0); row.Margin = new Thickness(0, 0, 0, 2);
            row.ToolTip = string.Join("\n", new[] { a.Name, a.InstallLocation, a.Source }.Where(x => !string.IsNullOrEmpty(x)));
            return row;
        }
        // v1.1 rows: no frame - a soft background under the mouse, and their actions show on hover or keyboard focus
        public string HoverId;   // --snap: draws this row as if the mouse were on it
        Border HoverRow(UIElement child, string id, Brush rest, params UIElement[] actions)
        {
            var row = new Border { Child = child, Background = rest, CornerRadius = new CornerRadius(8) };
            Action<bool> show = on =>
            {
                row.Background = on && rest == Brushes.Transparent ? Ui.Res("HoverBg") : rest;
                foreach (var x in actions) x.Opacity = on ? 1 : 0;
            };
            row.MouseEnter += (s, e) => show(true);
            row.MouseLeave += (s, e) => show(row.IsKeyboardFocusWithin);
            row.IsKeyboardFocusWithinChanged += (s, e) => show(row.IsMouseOver || row.IsKeyboardFocusWithin);
            show(id != null && id == HoverId);
            return row;
        }

        // ================================================================ findings (orphans and leftovers share these rows)
        UIElement FindingRow(Finding f, HashSet<string> ticks, Action changed)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var cb = new CheckBox { Style = Ui.St("Tick"), IsChecked = ticks.Contains(f.Id), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0), IsEnabled = !C.Busy };
            AutomationName(cb, "Remove " + f.Title);
            cb.Click += (s, e) => { if (cb.IsChecked == true) ticks.Add(f.Id); else ticks.Remove(f.Id); if (changed != null) changed(); };
            g.Children.Add(cb);
            var ic = Ic(KindIcon(f.Kind), 14, f.AntiCheat != null ? Pal.B("#E05A64") : Ui.Res("Muted")); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 4, 0, 0); Grid.SetColumn(ic, 1); g.Children.Add(ic);
            var txt = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            var line1 = new StackPanel { Orientation = Orientation.Horizontal };
            line1.Children.Add(T(f.Title ?? f.Target, 13, "Text", FontWeights.SemiBold));
            var kl = Muted("  " + f.KindLabel + (f.Size > 0 ? "  ·  " + Fmt.Size(f.Size) : "")); line1.Children.Add(kl);
            txt.Children.Add(line1);
            var det = Muted(f.Kind == FindKind.Startup ? f.Target + "  ›  " + f.ValueName + (f.Detail != null ? "  =  " + f.Detail : "") : f.Kind == FindKind.Service || f.Kind == FindKind.Driver ? f.Target + "  ›  " + f.Detail : f.Kind == FindKind.Shortcut ? f.Target + "  ›  " + f.Detail : f.Detail ?? f.Target);
            det.ToolTip = det.Text; det.Margin = new Thickness(0, 1, 0, 0); txt.Children.Add(det);
            var why = Wrap(Cap(f.Reason), f.AntiCheat != null ? "Text" : "Muted"); why.FontSize = 11.5; why.Margin = new Thickness(0, 3, 0, 0);
            if (f.AntiCheat != null) why.Foreground = Pal.B("#FFB060");
            txt.Children.Add(why);
            Grid.SetColumn(txt, 2); g.Children.Add(txt);
            var chip = ConfChip(f); chip.VerticalAlignment = VerticalAlignment.Top; Grid.SetColumn(chip, 3); g.Children.Add(chip);
            // v1.1: no frame - ticked rows wear the selection tint, anti-cheat ones a faint red, the rest a soft hover
            Brush rest = ticks.Contains(f.Id) ? Ui.Res("SelBg") : f.AntiCheat != null ? (Brush)Pal.Tint(0x1C, "#E05A64") : Brushes.Transparent;
            var row = HoverRow(g, f.Id, rest); row.Padding = new Thickness(12, 10, 12, 10); row.Margin = new Thickness(0, 0, 0, 2);
            return row;
        }
        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1) + (s.EndsWith(".") ? "" : "."); }
        static readonly string[][] Groups = { new[] { "Drivers and services", "Driver,Service" }, new[] { "Scheduled tasks", "Task" }, new[] { "Startup entries", "Startup" }, new[] { "Registry keys", "Key" }, new[] { "Folders and files", "Folder,File" }, new[] { "Shortcuts", "Shortcut" } };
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
            int keys = chosen.Count(f => f.Kind == FindKind.Key || f.Kind == FindKind.Startup);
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
            sp.Children.Add(Header("Orphans Windows forgot", "Things an app left behind - or that Windows lost track of: folders no installed app owns, drivers and services that still load from them, tasks and startup entries pointing at missing files. Nothing is ticked for you.",
                Ui.Ghost("Tick all high-confidence", null, () => { foreach (var f in r.Items.Where(x => x.Confidence == Conf.High)) OrphanTicks.Add(f.Id); Rebuild(); }),
                Ui.Ghost("Untick all", null, () => { OrphanTicks.Clear(); Rebuild(); })));
            if (r.Items.Count == 0) sp.Children.Add(Ui.Card(Wrap(C.Scanning ? "Looking..." : "Nothing found - Windows hasn't lost track of anything.", "Muted")));
            AddGroups(sp, r.Items, OrphanTicks, Rebuild);
            sp.Children.Add(AdvancedSection(r, OrphanTicks, OrphanAdvanced, v => { OrphanAdvanced = v; Rebuild(); }, Rebuild));
            dock.Children.Add(Scroller(sp));
            return dock;
        }
        public void RemoveOrphans()
        {
            var chosen = C.Orphans.All.Where(f => OrphanTicks.Contains(f.Id)).ToList();
            if (chosen.Count == 0 || C.Busy) return;
            if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, RemoveTitle(chosen), RemoveWarning(chosen), "Remove", true)) return;
            C.Remove("Orphans", chosen, OrphanRestore, e => { OrphanTicks.Clear(); HistoryNote = Summary(e); Page = "history"; HistoryOpen.Add(e.Id); Rebuild(); });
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
            FlowApp = a; FlowState = "confirm"; FlowLeft = null; FlowTicks.Clear(); FlowResult = null; FlowError = null; FlowAdvanced = false;
            FlowSilent = C.S.SilentByDefault && CanSilent(a);
            Go("uninstall");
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
                    var head = r.Items.Count == 0 && r.Advanced.Count == 0 ? "The uninstaller finished, and it left nothing behind that Hallow can find." :
                        "The uninstaller finished. " + Fmt.Count(r.Items.Count, "leftover") + " found - " + hi + " high confidence (ticked), " + (r.Items.Count - hi) + " to look at.";
                    var hc = new StackPanel(); hc.Children.Add(Ui.Heading(head));
                    hc.Children.Add(Wrap("Files and folders go to the Recycle Bin; registry keys are backed up to a .reg file first; services and drivers are disabled, then deleted. Never anything inside Windows, another installed app's folder, or a shared folder like Common Files.", "Muted"));
                    sp.Children.Add(Ui.Card(hc));
                    AddGroups(sp, r.Items, FlowTicks, Rebuild);
                    sp.Children.Add(AdvancedSection(r, FlowTicks, FlowAdvanced, v => { FlowAdvanced = v; Rebuild(); }, Rebuild));
                    break;
                }
                case "removing":
                    sp.Children.Add(Ui.Card(Wrap("Removing... (Windows may ask for admin once)", "Text")));
                    break;
                case "done":
                {
                    var e = FlowResult;
                    var card = new StackPanel();
                    card.Children.Add(Ui.Heading(a.Name + " is uninstalled"));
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
            C.Remove(a.Name, chosen, FlowRestore, e => { FlowResult = e; FlowState = "done"; Rebuild(); });
        }

        // ================================================================ History
        UIElement HistoryPage()
        {
            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            sp.Children.Add(Header("History", "Everything Hallow Uninstall removed. Registry keys and startup entries come back with Restore registry backup; files and folders are in the Recycle Bin under their original paths.",
                Ui.Ghost("Open backups folder", null, () => C.OpenFolder(Paths.Backups)), Ui.Ghost("Open Recycle Bin", null, () => C.OpenRecycleBin())));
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
            var details = Ui.Ghost(HistoryOpen.Contains(e.Id) ? "Hide details" : "Show details", null, () => { if (!HistoryOpen.Remove(e.Id)) HistoryOpen.Add(e.Id); Rebuild(); });
            details.Margin = new Thickness(4, 0, 0, 0); btns.Children.Add(details);
            DockPanel.SetDock(btns, Dock.Right); top.Children.Add(btns);
            var tl = new StackPanel();
            DateTime t; var when = DateTime.TryParse(e.Time, out t) ? t.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) : e.Time;
            tl.Children.Add(T(e.App, 14, "Text", FontWeights.SemiBold));
            var bits = new List<string> { when, e.Removed + " removed" };
            if (e.Failed > 0) bits.Add(e.Failed + " failed"); if (e.RestorePoint) bits.Add("restore point made"); if (e.Restored) bits.Add("registry restored");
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
                    var tgt = T((i.Display ?? "") + (i.Op == Op.RestorePoint ? "" : "  -  " + i.Target) + (i.Ok ? "" : "  (" + (i.Error ?? "failed") + ")"), 12, "Text", FontWeights.Normal); tgt.ToolTip = tgt.Text; Grid.SetColumn(tgt, 2); g.Children.Add(tgt);
                    list.Children.Add(g);
                }
                card.Children.Add(list);
            }
            return Ui.Card(card);
        }
        public const string RestoreTitle = "Put back the registry backup?";
        public const string RestoreText = "The registry keys and startup entries removed here come back.\n\nServices and drivers come back after a restart. Files are restored from the Recycle Bin, not here.";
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
            beh.Children.Add(Ui.Switch("Offer a restore point before removing (ticked by default)", C.S.RestorePointByDefault, v => { C.S.RestorePointByDefault = v; C.S.Save(); OrphanRestore = FlowRestore = v; }));
            beh.Children.Add(Ui.Small("Registry backups are kept in " + (C.SnapMode ? @"%LOCALAPPDATA%\HallowUninstall\backups" : Paths.Backups) + ". Files and folders always go to the Recycle Bin."));
            sp.Children.Add(Ui.Card(beh));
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
            root.Children.Add(head);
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
            var src = a.DisplayIcon; if (string.IsNullOrWhiteSpace(src)) { done(null); return; }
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
