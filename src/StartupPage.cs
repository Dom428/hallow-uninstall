// Hallow Uninstall 1.4 - the window's new parts: the Startup page (what starts when you sign in - on / off, never deleted; protected
// entries shown but never switchable), Restore files (History: back from the Recycle Bin, asking first) and the removal report
// (a text to share when asking for help - no user or PC name in it).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowUninstall
{
    public partial class MainWindow
    {
        // the switches you moved and haven't applied yet: entry id -> on (true) / off
        public readonly Dictionary<string, bool> StartupWant = new Dictionary<string, bool>();
        public bool StartupProtectedOpen;
        public string StartupNote;

        public List<KeyValuePair<StartupEntry, bool>> StartupChanges()
        {
            var r = new List<KeyValuePair<StartupEntry, bool>>();
            foreach (var e in C.StartupItems)
            {
                bool want; if (!StartupWant.TryGetValue(e.Id, out want) || want == e.Enabled || e.Protected != null) continue;
                r.Add(new KeyValuePair<StartupEntry, bool>(e, want));
            }
            return r;
        }
        public void SetStartup(StartupEntry e, bool on)
        {
            if (e == null || e.Protected != null || C.Busy) return;
            if (on == e.Enabled) StartupWant.Remove(e.Id); else StartupWant[e.Id] = on;
            Refresh();
        }
        public void ApplyStartupChanges()
        {
            var ch = StartupChanges(); if (ch.Count == 0 || C.Busy) return;
            if (C.SnapMode) return;
            C.ApplyStartup(ch, msg => { StartupWant.Clear(); StartupNote = msg; Rebuild(); });
            Rebuild();
        }

        UIElement StartupPage()
        {
            var dock = new DockPanel();
            var changes = StartupChanges();
            // the bottom bar: what will change, Undo, Apply (one admin prompt when any of them is for all users)
            var bar = new DockPanel();
            var go = Ui.Primary(changes.Count == 0 ? "Apply changes" : "Apply changes (" + changes.Count + ")", ApplyStartupChanges); go.IsEnabled = changes.Count > 0 && !C.Busy;
            AutomationName(go, "Apply " + Fmt.Count(changes.Count, "startup change"));
            DockPanel.SetDock(go, Dock.Right); bar.Children.Add(go);
            var undo = Ui.Ghost("Undo changes", null, () => { StartupWant.Clear(); Refresh(); }); undo.Margin = new Thickness(0, 0, 8, 0); undo.IsEnabled = changes.Count > 0;
            DockPanel.SetDock(undo, Dock.Right); bar.Children.Add(undo);
            var admin = changes.Count(c => c.Key.Admin);
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (changes.Count == 0) left.Children.Add(Muted("Switch an entry on or off, then Apply. Nothing is ever deleted."));
            else
            {
                var off = changes.Count(c => !c.Value);
                var what = new List<string>(); if (off > 0) what.Add(off + " to switch off"); if (changes.Count - off > 0) what.Add((changes.Count - off) + " to switch on");
                left.Children.Add(T(Fmt.Count(changes.Count, "change") + "  ·  " + string.Join(", ", what), 13, "Text", FontWeights.SemiBold));
                left.Children.Add(Muted(admin > 0 ? (admin == changes.Count ? (admin == 1 ? "It's for all users" : "They're for all users") : admin + " of them " + (admin == 1 ? "is" : "are") + " for all users") + ": Windows asks for admin once" : "No admin needed - they're all yours"));

            }
            bar.Children.Add(left);
            var barB = ActionBar(bar);
            DockPanel.SetDock(barB, Dock.Bottom); dock.Children.Add(barB);

            var sp = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            var all = C.StartupItems; var free = all.Where(e => e.Protected == null).ToList(); var prot = all.Where(e => e.Protected != null).ToList();
            var sub = C.Scanning && all.Count == 0 ? "Looking at what starts when you sign in..." :
                Fmt.Count(all.Count, "entry").Replace("entrys", "entries") + ", " + all.Count(e => !e.Enabled) + " switched off  ·  Run entries in the registry, the Startup folders and tasks that start at sign-in. Switching one off works like Task Manager's Disable - nothing is deleted, and Task Manager and Settings show the same.";
            sp.Children.Add(Header("Startup apps", sub));
            if (!string.IsNullOrEmpty(StartupNote)) { var n = MessageBar(StartupNote, () => { StartupNote = null; Rebuild(); }); n.Margin = new Thickness(0, 0, 0, 12); n.CornerRadius = new CornerRadius(16); n.Padding = new Thickness(16, 8, 8, 8); sp.Children.Add(n); }
            if (all.Count == 0 && !C.Scanning) sp.Children.Add(Ui.Card(Wrap("Nothing starts when you sign in - or Hallow can't see it.", "Muted")));
            foreach (var g in new[] { new[] { "run", "Registry (Run)" }, new[] { "folder", "Startup folders" }, new[] { "task", "Tasks at sign-in" } })
            {
                var mine = free.Where(e => e.Kind == g[0]).ToList(); if (mine.Count == 0) continue;
                var lab = Ui.Label(g[1] + "  ·  " + mine.Count); lab.Margin = new Thickness(12, 10, 0, 6); sp.Children.Add(lab);
                foreach (var e in mine) sp.Children.Add(StartupRow(e));
            }
            if (prot.Count > 0)
            {
                var box = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
                var head = new DockPanel();
                var b = Ui.Ghost(StartupProtectedOpen ? "Hide" : "Show", null, () => { StartupProtectedOpen = !StartupProtectedOpen; Rebuild(); });
                DockPanel.SetDock(b, Dock.Right); head.Children.Add(b);
                var hl = new StackPanel();
                var t = new StackPanel { Orientation = Orientation.Horizontal };
                t.Children.Add(Ic("shield-halved", 14, Pal.B("#FFB060"))); t.Children.Add(T("  Protected  ·  " + prot.Count, 13, "Text", FontWeights.SemiBold));
                hl.Children.Add(t);
                int ac = prot.Count(e => e.Protected.StartsWith("anti-cheat")), sec = prot.Count(e => e.Protected.StartsWith("security")), win = prot.Count - ac - sec;
                var parts = new List<string>();
                if (ac > 0) parts.Add(ac + " anti-cheat"); if (sec > 0) parts.Add(sec + " security software"); if (win > 0) parts.Add(win + " part of Windows");
                var w = Wrap(string.Join(", ", parts) + ". Shown so you know they're there - Hallow never switches them off. Games need their anti-cheat, and switching off security software or Windows' own parts can leave the PC unprotected or broken.", "Muted");
                w.FontSize = 11.5; w.Margin = new Thickness(0, 3, 12, 0); hl.Children.Add(w);
                head.Children.Add(hl);
                box.Children.Add(new Border { Child = head, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 12, 12, 12), Margin = new Thickness(0, 0, 0, 6) });
                if (StartupProtectedOpen) foreach (var e in prot) box.Children.Add(StartupRow(e));
                sp.Children.Add(box);
            }
            dock.Children.Add(Scroller(sp));
            return dock;
        }

        UIElement StartupRow(StartupEntry e)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            bool want; var pending = StartupWant.TryGetValue(e.Id, out want) && want != e.Enabled && e.Protected == null;
            var on = pending ? want : e.Enabled;
            var icon = e.Protected != null ? "shield-halved" : e.Kind == "task" ? "calendar-days" : e.Kind == "folder" ? "folder" : "rocket";
            var ic = Ic(icon, 14, e.Protected != null ? Pal.B("#FFB060") : on ? Ui.Res("Muted") : Ui.Res("Muted")); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 3, 0, 0);
            if (!on) ic.Opacity = 0.5;
            g.Children.Add(ic);
            var txt = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            var line1 = new StackPanel { Orientation = Orientation.Horizontal };
            var name = T(e.Name, 13, "Text", FontWeights.SemiBold); if (!on) name.Opacity = 0.6; line1.Children.Add(name);
            line1.Children.Add(Muted("  " + e.Where));
            txt.Children.Add(line1);
            var cmd = Muted(e.Command); cmd.ToolTip = e.Command; cmd.Margin = new Thickness(0, 1, 0, 0); txt.Children.Add(cmd);
            // what it starts: the file, who made it, whether its signature checks out
            var who = new List<string>();
            if (e.File == null) who.Add("Hallow can't tell which file it starts");
            else if (e.Missing) who.Add("its file is missing");
            else
            {
                if (!string.IsNullOrEmpty(e.Publisher)) who.Add(e.Publisher);
                who.Add(e.Signer != null ? "signed by " + e.Signer + " (verified)" : "no verified signature");
            }
            var info = Wrap(Cap(string.Join("  ·  ", who)), "Muted"); info.FontSize = 11.5; info.Margin = new Thickness(0, 2, 0, 0);
            if (e.Missing) info.Foreground = Pal.B("#FFB060");
            if (e.File != null) info.ToolTip = e.File;
            txt.Children.Add(info);
            if (e.Protected != null) { var why = Wrap("Protected: " + e.Protected + ".", "Muted"); why.FontSize = 11.5; why.Foreground = Pal.B("#FFB060"); why.Margin = new Thickness(0, 3, 0, 0); txt.Children.Add(why); }
            Grid.SetColumn(txt, 1); g.Children.Add(txt);
            var chips = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
            if (pending) chips.Children.Add(Badge(want ? "Will switch on" : "Will switch off", Accent.TextHex, "Press Apply changes"));
            else if (!e.Enabled) chips.Children.Add(Badge("Off", "#8F959F", "Switched off - Windows doesn't start it when you sign in"));
            if (e.Admin && e.Protected == null) chips.Children.Add(Badge("Admin", "#8F959F", "For all users: switching it asks for admin (once for all your changes)"));
            if (e.Protected != null) chips.Children.Add(Badge("Protected", "#FFB060", Cap(e.Protected)));
            Grid.SetColumn(chips, 2); g.Children.Add(chips);
            if (e.Protected == null)
            {
                var sw = new SwitchBox { Style = Ui.St("Switch"), IsChecked = on, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 0), IsEnabled = !C.Busy };
                sw.ToolTip = on ? "On - starts when you sign in" : "Off - doesn't start (nothing deleted)";
                AutomationName(sw, (on ? "Switch off " : "Switch on ") + e.Name + " at startup");
                var entry = e; sw.Click += (s, x) => SetStartup(entry, sw.IsChecked == true);
                Grid.SetColumn(sw, 3); g.Children.Add(sw);
            }
            else
            {
                var lk = Ic("lock", 13, Ui.Res("Muted")); lk.HorizontalAlignment = HorizontalAlignment.Right; lk.VerticalAlignment = VerticalAlignment.Top; lk.Margin = new Thickness(0, 3, 14, 0);
                Grid.SetColumn(lk, 3); g.Children.Add(lk);
            }
            Brush rest = pending ? Ui.Res("SelBg") : Brushes.Transparent;
            var row = HoverRow(g, "startup|" + e.Id, () => rest); row.Padding = new Thickness(12, 10, 12, 10); row.Margin = new Thickness(0, 0, 0, 2);
            return row;
        }

        // ================================================================ History: Restore files (asks first)
        public void RestoreFilesOf(HistoryEntry e)
        {
            if (e == null || C.Busy) return;
            var picks = C.BinPicks(e);
            var ok = picks.Where(p => p.Bin != null).ToList();
            if (ok.Count == 0)
            {
                var why = picks.Count == 0 ? "No files or folders of this entry are waiting in the Recycle Bin." : string.Join("\n", picks.Select(p => "- " + PathX.Leaf(p.Item.Target) + ": " + p.Why).Take(8));
                if (!C.SnapMode && !Paths.TestMode) AskDialog.Tell(this, "Nothing to put back", why);
                HistoryNote = "Nothing to put back - " + (picks.Count == 0 ? "nothing of this entry is in the Recycle Bin." : picks[0].Why + "."); Rebuild();
                return;
            }
            if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, BinRestore.Title(picks), BinRestore.Text(picks), "Put back", false)) return;
            C.RestoreFiles(e, picks, msg => { HistoryNote = msg; Rebuild(); });
            Rebuild();
        }

        // ================================================================ the removal report
        public void ShowReport(IList<HistoryEntry> entries)
        {
            var text = C.ReportText(entries ?? new List<HistoryEntry>());
            if (C.SnapMode || Paths.TestMode) return;
            new ReportDialog(this, text).ShowDialog();
        }
    }

    // ---- v1.4: the removal report, to read before sharing - Copy, or Save as a .txt
    public class ReportDialog : Window
    {
        public readonly string Text;
        public ReportDialog(Window owner, string text) : this(owner, text, "Removal report", "What Hallow Uninstall removed, what it couldn't, and what was kept and why - to share when you ask for help. Your user folder is written as %USERPROFILE%; your user name and the PC's name are left out. Read it before you share it.", "Hallow Uninstall report") { }
        readonly string fileName;
        // v1.6: the phone report uses the same window
        public ReportDialog(Window owner, string text, string title, string about, string file)
        {
            fileName = file;
            Text = text ?? "";
            Title = "Hallow Uninstall - " + title.ToLowerInvariant(); Width = 820; Height = 620; MinWidth = 560; MinHeight = 400; ShowInTaskbar = false;
            if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Ui.Prepare(this);
            var root = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            head.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text") });
            head.Children.Add(new TextBlock { Text = about, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 4, 0, 0) });
            DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var close = Ui.Ghost("Close", null, () => Close()); close.IsCancel = true; close.Margin = new Thickness(0, 0, 8, 0); btns.Children.Add(close);
            var copy = Ui.Btn("Copy", "Copy the report, to paste into a message", null); copy.Margin = new Thickness(0, 0, 8, 0);
            copy.Click += (s, e) => { try { Clipboard.SetText(Text); copy.Content = "Copied"; } catch { copy.Content = "Couldn't copy"; } };
            btns.Children.Add(copy);
            var save = Ui.Primary("Save as...", SaveAs); save.IsDefault = true; btns.Children.Add(save);
            DockPanel.SetDock(btns, Dock.Bottom); root.Children.Add(btns);
            var box = new TextBox { Style = Ui.St("Code"), Text = Text, TextWrapping = TextWrapping.NoWrap, FontSize = 11.5 };
            box.Resources[SystemColors.ControlBrushKey] = Brushes.Transparent;   // v1.8: no light square where the two scroll bars meet
            System.Windows.Automation.AutomationProperties.SetName(box, "The " + title.ToLowerInvariant());
            root.Children.Add(box);
            Content = root;
        }
        void SaveAs()
        {
            var d = new Microsoft.Win32.SaveFileDialog { Title = "Save the report", FileName = fileName + " " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt", Filter = "Text|*.txt", DefaultExt = ".txt", AddExtension = true, OverwritePrompt = true };
            if (d.ShowDialog(this) != true) return;
            try { File.WriteAllText(d.FileName, Text, new System.Text.UTF8Encoding(false)); Close(); }
            catch (Exception e) { AskDialog.Tell(this, "Couldn't save the report", Crash.NoPaths(e.Message)); }
        }
    }
}
