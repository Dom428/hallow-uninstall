// Hallow Uninstall 1.7 - what was removed or turned off on a phone, in History: which phone, which app, what was done and when - and Put
// back. What Android allows: a turned-off built-in app is turned on again, with its data; a removed app only while the phone still has the
// app itself (another profile on it, like Secure Folder or work, uses it too) - and it comes back empty. Otherwise Android deleted it,
// and the entry says so instead of offering a button that can't work.
// Put back is only done on the same phone: the same serial number (kept as a fingerprint, never as itself) and the same model.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace HallowUninstall
{
    public class PutBackResult { public string Message, Serial; public bool Back, Changed; public string Left; }

    public static class PhoneHistory
    {
        // which phone it is, without its serial number. null = can't be told for sure (over Wi-Fi the "serial" is only an address; emulators share theirs)
        public static string IdOf(PhoneDevice d)
        {
            if (d == null || d.Emulator || !AdbCmd.ValidSerial(d.Serial) || d.Serial.Contains(":")) return null;
            return ServiceBackup.Hash(Encoding.UTF8.GetBytes("hallow-uninstall-phone|" + d.Serial)).Substring(0, 32);
        }
        static bool Worth(PhoneStep s) { return (s.Do == PhoneDo.Remove || s.Do == PhoneDo.TurnOff) && (s.State == "ok" || s.State == "unsure" || s.State == "running"); }

        // called after every step, so what was already done is written down even if the app is stopped half-way. One entry per run.
        // An app that's on or on the phone again takes the mark off the older entries of the same phone.
        public static HistoryEntry Record(HistoryStore h, PhoneRun run, PhoneDevice dev)
        {
            var id = IdOf(dev); bool changed = false;
            if (id != null) foreach (var s in run.Steps.Where(x => x.State == "ok" && (x.Do == PhoneDo.TurnOn || x.Do == PhoneDo.Install))) changed |= MarkBack(h, id, s.Do == PhoneDo.TurnOn ? Op.PhoneOff : Op.PhoneRemove, s.Package);
            var items = run.Steps.Where(Worth).Select(s => new HistoryItem
            {
                Op = s.Do == PhoneDo.Remove ? Op.PhoneRemove : Op.PhoneOff, Kind = s.Do == PhoneDo.Remove ? "Phone app" : "Built-in phone app", Display = s.Title, Target = s.Package, Ok = s.State == "ok", Unsure = s.State != "ok",
                Error = s.State == "ok" ? null : s.State == "running" ? "Hallow was closed before the phone answered. Look on the phone." : s.Message, When = s.When, Left = s.Left, Installer = s.Installer
            }).ToList();
            var e = run.HistoryId == null ? null : h.Entries.FirstOrDefault(x => x.Id == run.HistoryId);
            if (items.Count == 0) { if (e != null) { h.Entries.Remove(e); changed = true; } if (changed) h.Save(); return null; }
            if (e == null)
            {
                run.HistoryId = "phone-" + run.Started.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
                e = new HistoryEntry { Id = run.HistoryId, Time = run.Started.ToString("s", CultureInfo.InvariantCulture), App = "Phone: " + dev.Title, Phone = dev.Title, PhoneId = id }; h.Entries.Insert(0, e);
            }
            e.Problem = run.Problem; e.Items = items; h.Save(); return e;
        }
        public static bool MarkBack(HistoryStore h, string phoneId, string op, string package)
        {
            bool any = false;
            foreach (var i in h.Entries.Where(e => e.PhoneId == phoneId).SelectMany(e => e.Items).Where(i => i.Op == op && i.Target == package && !i.Back)) { i.Back = true; any = true; }
            return any;
        }

        public static bool CanPutBack(HistoryEntry e, HistoryItem i)
        {
            if (e == null || i == null || e.Phone == null || e.PhoneId == null || i.Back || !(i.Ok || i.Unsure) || !AdbCmd.ValidPackage(i.Target)) return false;
            return i.Op == Op.PhoneOff || (i.Op == Op.PhoneRemove && i.Left != "no");
        }
        static string Again(string installer)
        {
            switch (installer) { case "com.android.vending": case "com.sec.android.app.samsungapps": case "com.amazon.venezia": return "from the " + PhoneTable.InstallerName(installer); case "org.fdroid.fdroid": return "from F-Droid"; }
            return "from where you got it";
        }
        // the honest line under each app
        public static string Note(HistoryEntry e, HistoryItem i)
        {
            if (i.Back) return i.Op == Op.PhoneOff ? "It's on again." : "It's on the phone again.";
            var a = i.Unsure ? (i.Error ?? "Hallow can't tell whether this went through. Look on the phone.") + " " : "";
            if (i.Op == Op.PhoneRemove && i.Left == "no") return a + "Android deleted the app, so Hallow can't put it back: install it again " + Again(i.Installer) + ". Its data on the phone is gone.";
            if (e.PhoneId == null) return a + "The phone wasn't on a USB cable, so Hallow can't tell later that it's the same one. " + (i.Op == Op.PhoneOff ? "Turn it on again on the Phone page." : "Install it again " + Again(i.Installer) + ".");
            if (i.Op == Op.PhoneOff) return a + "It stays on the phone with its data. Put back turns it on again.";
            return a + (i.Left == "yes" ? "The app itself is still on the phone, because another profile there uses it. Put back brings it back, empty." : "Hallow couldn't check whether the phone still has a copy. Put back looks, and brings it back empty if it does.");
        }
        public static string AskTitle(HistoryEntry e, HistoryItem i) { return (i.Op == Op.PhoneOff ? "Turn " + i.Display + " on again" : "Put " + i.Display + " back") + " on " + e.Phone + "?"; }
        public static string AskText(HistoryItem i)
        {
            var bloat = PhoneTable.BloatOf(i.Target, i.Installer);
            return "Connect the same phone with its USB cable and unlock it first. Hallow looks for it with adb and checks that it's the same one.\n\n" +
                (i.Op == Op.PhoneOff ? "The app runs and shows again, with the data it had." : "The app comes back empty: its data went when it was removed.") + (bloat == null ? "" : "\n\nKeep in mind: Hallow lists it as bloatware - " + bloat + ".");
        }

        // looks for the phone, makes sure it's the one, does it, and reads the phone again to see whether it worked
        public static PutBackResult PutBack(IAdb adb, string chosenAdb, HistoryEntry e, HistoryItem i)
        {
            var r = new PutBackResult { Left = i.Left }; if (!CanPutBack(e, i)) { r.Message = "This one can't be put back."; return r; }
            var exe = adb == null ? null : adb.Find(chosenAdb); if (exe == null) { r.Message = "Hallow needs adb, Google's own phone tool, and it isn't on this PC. The Phone page says where to get it."; return r; }
            var clash = adb.Clash(exe); if (clash != null) { r.Message = clash; return r; }
            string err; var l = new PhoneReader(adb, exe).Devices(out err); if (err != null) { r.Message = err; return r; }
            if (l.Count == 0) { r.Message = "No phone found. Connect " + e.Phone + " with its USB cable, unlock it and try again. Nothing was changed."; return r; }
            var d = l.FirstOrDefault(x => IdOf(x) == e.PhoneId);
            if (d == null) { r.Message = (l.Count == 1 ? "A different phone is connected" : "None of the connected phones is the right one") + ": this was done on " + e.Phone + ". Connect that one. Nothing was changed."; return r; }
            if (!d.Ready) { r.Message = PhoneSession.StateOf(d) == "unauthorized" ? "The phone hasn't allowed this PC yet. Unlock it, tap Allow and try again." : "The phone is connected, but isn't answering. Unlock it, plug it in again and try again."; return r; }
            if (d.Title != e.Phone) { r.Message = "The connected phone says it's a " + d.Title + ", but this was done on " + e.Phone + ". Nothing was changed."; return r; }
            r.Serial = d.Serial;
            var s = new PhoneStep { Package = i.Target, Name = i.Display == i.Target ? null : i.Display, Do = i.Op == Op.PhoneOff ? PhoneDo.TurnOn : PhoneDo.Install }; var run = new PhoneRun { Steps = { s }, Phone = d.Title, Started = Fmt.Clock() };
            new PhoneRunner(adb, exe, d.Serial).Go(run, null, null);
            r.Back = s.State == "ok" || s.Already; r.Changed = s.State == "ok" || s.State == "unsure"; r.Left = s.Left ?? i.Left;
            r.Message = s.State == "ok" ? (i.Op == Op.PhoneOff ? i.Display + " is on again on " + e.Phone + "." : i.Display + " is back on " + e.Phone + ", empty.") : s.Already ? i.Display + (i.Op == Op.PhoneOff ? " is already on." : " is already on the phone.") : i.Display + ": " + (run.Problem != null && s.State != "unsure" ? run.Problem : s.Message);
            if (run.Appeared.Count > 0) r.Message += " " + Fmt.Count(run.Appeared.Count, "other new app") + " appeared on the phone meanwhile: " + string.Join(", ", run.Appeared.Select(a => PhoneTable.Name(a.Package) ?? a.Package).Take(3)) + (run.Appeared.Count > 3 ? "..." : "") + ".";
            return r;
        }
    }

    public partial class MainWindow
    {
        public void PhonePutBack(HistoryEntry e, HistoryItem i)
        {
            if (C.Busy || Ph.Working || !PhoneHistory.CanPutBack(e, i)) return;
            if (!C.SnapMode && !Paths.TestMode && !AskDialog.Confirm(this, PhoneHistory.AskTitle(e, i), PhoneHistory.AskText(i), i.Op == Op.PhoneOff ? "Turn on" : "Put back", false)) return;
            PhoneTicks.Remove(i.Target);   // what comes back isn't still ticked for removal on the Phone page
            Ph.PutBack(e, i, msg => { HistoryNote = msg; Refresh(); });
        }
        UIElement PhoneHistoryCard(HistoryEntry e)
        {
            const int few = 5; var card = new StackPanel(); var top = new DockPanel(); var open = e.Items.Count <= few || HistoryOpen.Contains(e.Id);
            if (e.Items.Count > few) { var b = Ui.Ghost(open ? "Hide details" : "Show details", null, () => { if (!HistoryOpen.Remove(e.Id)) HistoryOpen.Add(e.Id); Rebuild(); }); DockPanel.SetDock(b, Dock.Right); top.Children.Add(b); }
            var ic = Ic("mobile-screen", 15, Ui.Res("Muted")); ic.Margin = new Thickness(0, 3, 12, 0); ic.VerticalAlignment = VerticalAlignment.Top; top.Children.Add(ic);
            DateTime t; var bits = new List<string> { DateTime.TryParse(e.Time, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) : e.Time };
            int rm = e.Items.Count(i => i.Ok && i.Op == Op.PhoneRemove), off = e.Items.Count(i => i.Ok && i.Op == Op.PhoneOff), un = e.Items.Count(i => i.Unsure), back = e.Items.Count(i => i.Back);
            if (rm > 0) bits.Add(rm + " removed"); if (off > 0) bits.Add(off + " turned off"); if (un > 0) bits.Add(un + " not sure"); if (back > 0) bits.Add(back + " put back");
            var tl = new StackPanel(); tl.Children.Add(T(e.App, 14, "Text", FontWeights.SemiBold)); var bl = Wrap(string.Join("  \u00B7  ", bits), "Muted"); bl.FontSize = 11.5; tl.Children.Add(bl);
            if (e.Problem != null) { var p = Wrap(e.Problem, "Muted"); p.Foreground = Pal.B("#FFB060"); p.FontSize = 11.5; tl.Children.Add(p); }
            top.Children.Add(tl); card.Children.Add(top);
            if (open) foreach (var x in e.Items)
            {
                var i = x; var g = new Grid { Margin = new Thickness(0, 10, 0, 0) };
                foreach (var w in new[] { 27.0, 104, -1, 0 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : w == 0 ? GridLength.Auto : new GridLength(w) });
                var st = Ic(i.Unsure ? "triangle-exclamation" : "circle-check", 12, Pal.B(i.Unsure ? "#FFB060" : "#6ED28C")); st.VerticalAlignment = VerticalAlignment.Top; st.HorizontalAlignment = HorizontalAlignment.Left; st.Margin = new Thickness(1, 3, 0, 0); g.Children.Add(st);
                var what = Muted(i.Unsure ? "Not sure" : i.Op == Op.PhoneRemove ? "Removed" : "Turned off"); what.VerticalAlignment = VerticalAlignment.Top; what.Margin = new Thickness(0, 1, 0, 0); Grid.SetColumn(what, 1); g.Children.Add(what);
                var tx = new StackPanel(); var nm = T(i.Display + (i.Display == i.Target ? "" : "  -  " + i.Target), 12, "Text", FontWeights.Normal); nm.ToolTip = nm.Text; tx.Children.Add(nm);
                var note = Wrap(PhoneHistory.Note(e, i), "Muted"); note.FontSize = 11.5; tx.Children.Add(note); Grid.SetColumn(tx, 2); g.Children.Add(tx);
                if (PhoneHistory.CanPutBack(e, i))
                {
                    var b = Ui.Ghost("Put back", "Connect the same phone first - Hallow checks that it is", () => PhonePutBack(e, i)); b.IsEnabled = !C.Busy && !Ph.Working; b.VerticalAlignment = VerticalAlignment.Top; b.Margin = new Thickness(12, -4, 0, 0); AutomationName(b, "Put back " + i.Display + " on " + e.Phone);
                    Grid.SetColumn(b, 3); g.Children.Add(b);
                }
                card.Children.Add(g);
            }
            return Ui.Card(card);
        }
    }
}
