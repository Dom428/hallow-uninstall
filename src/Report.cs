// Hallow Uninstall 1.4 - a removal report to share when asking for help: plain text, made from History - what was removed, what
// couldn't be, and what was kept and why. Nothing that says who or which PC: the user folder is written %USERPROFILE%, and the
// user's name and the PC's name are taken out wherever they'd appear. No backup file names, no Recycle Bin internals.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowUninstall
{
    public static class Report
    {
        // the report for these entries (newest first, as History lists them)
        public static string Text(IList<HistoryEntry> entries, EnvPaths env, string user, string machine, string windows, DateTime now)
        {
            var sb = new StringBuilder();
            var line = new string('=', 72); var thin = new string('-', 72);
            sb.AppendLine("Hallow Uninstall " + Program.Version + " - removal report");
            sb.AppendLine("Made " + now.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(windows) ? "" : "  -  " + windows));
            sb.AppendLine("Your user folder is written as %USERPROFILE%. No user name or PC name is in this report.");
            sb.AppendLine(Fmt.Count(entries.Count, "entry").Replace("entrys", "entries") + " from History.");
            if (entries.Count == 0) { sb.AppendLine(); sb.AppendLine("Nothing has been removed yet."); }
            foreach (var e in entries)
            {
                sb.AppendLine(); sb.AppendLine(line);
                DateTime t; var when = DateTime.TryParse(e.Time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out t) ? t.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture) : e.Time;
                var bits = new List<string> { e.App, when };
                if (e.Outcome != null) bits.Add(Outcome(e.Outcome));
                sb.AppendLine(string.Join("  -  ", bits.Where(x => !string.IsNullOrEmpty(x))));
                sb.AppendLine(thin);
                var done = e.Items.Where(i => i.Op != Op.RestorePoint && !i.Op.StartsWith("export") && i.Op != Op.DisableService).ToList();
                var ok = done.Where(i => i.Ok).ToList(); var bad = done.Where(i => !i.Ok).ToList();
                sb.AppendLine((e.Phone != null ? "Done on the phone (" : "Removed (") + ok.Count + "):");
                if (ok.Count == 0) sb.AppendLine("  (nothing)");
                foreach (var i in ok) sb.AppendLine("  [ok] " + Pad(What(i), 34) + i.Target + (!i.Back ? "" : i.Op == Op.Recycle ? "  (put back from the bin since)" : "  (put back since)"));
                if (bad.Count > 0)
                {
                    sb.AppendLine((e.Phone != null ? "Not sure (" : "Couldn't remove (") + bad.Count + "):");
                    foreach (var i in bad) sb.AppendLine("  [!!] " + Pad(What(i), 34) + i.Target + "  -  " + (i.Error ?? "failed"));
                }
                var kept = e.Kept ?? new List<HistoryItem>();
                if (kept.Count > 0)
                {
                    sb.AppendLine("Kept (" + kept.Count + "):");
                    foreach (var k in kept) sb.AppendLine("  [--] " + Pad(k.Kind ?? "Item", 34) + k.Target + "  -  " + (k.Why ?? "not ticked"));
                }
                if (e.AntiCheatProtected > 0) sb.AppendLine("Protected: " + Fmt.Count(e.AntiCheatProtected, "anti-cheat driver") + " not offered at all (a game or game launcher that uses " + (e.AntiCheatProtected == 1 ? "it" : "them") + " is installed).");
                var notes = new List<string>();
                if (e.Items.Any(i => i.Op == Op.RestorePoint)) notes.Add(e.RestorePoint ? "restore point made" : "no restore point (Windows refused)");
                if (e.Items.Any(i => i.Ok && i.Op == Op.PhoneRemove)) notes.Add("a removed phone app's data on the phone went with it");
                if (e.RegBackups.Count > 0) notes.Add("registry backup saved" + (e.Restored ? ", and restored since" : ""));
                if (e.Items.Any(i => i.Op == Op.DeleteService && i.Ok)) notes.Add("services / drivers were disabled before they were deleted (gone after a restart)");
                if (notes.Count > 0) sb.AppendLine("Notes: " + string.Join("; ", notes) + ".");
                if (!string.IsNullOrEmpty(e.Problem)) sb.AppendLine("Problem: " + e.Problem);
            }
            sb.AppendLine(); sb.AppendLine(line);
            sb.AppendLine("Files and folders went to the Recycle Bin; registry keys and startup entries were backed up to .reg files first.");
            return Scrub(sb.ToString(), env, user, machine);
        }
        static string Pad(string s, int n) { s = s ?? ""; return s.Length >= n ? s + " " : s + new string(' ', n - s.Length); }
        static string What(HistoryItem i)
        {
            var k = i.Kind ?? "Item";
            switch (i.Op)
            {
                case Op.Recycle: return k + " -> Recycle Bin";
                case Op.DeleteService: return k + " deleted";
                case Op.DeleteTask: return "Scheduled task deleted";
                case Op.DeleteValue: return k + " deleted";
                case Op.DeleteKey: return k + " deleted";
                case Op.PhoneRemove: return "App removed (" + (i.Display ?? "?") + ")"; case Op.PhoneOff: return "App turned off (" + (i.Display ?? "?") + ")";
            }
            return k + " (" + i.Op + ")";
        }
        static string Outcome(string o)
        {
            if (o == BulkState.Done) return "uninstalled (bulk)"; if (o == BulkState.Failed) return "didn't uninstall (bulk)";
            if (o == BulkState.Skipped) return "skipped (bulk)"; if (o == BulkState.Cancelled) return "cancelled (bulk)";
            return o;
        }
        // the user folder -> %USERPROFILE%, then the user's and the PC's names (as whole words) -> <user> / <pc>
        public static string Scrub(string s, EnvPaths env, string user, string machine)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var t = s;
            if (env != null && !string.IsNullOrEmpty(env.UserProfile) && env.UserProfile.Length > 3)
                t = Regex.Replace(t, Regex.Escape(env.UserProfile.TrimEnd('\\')) + @"(?=\\|\b|$)", "%USERPROFILE%", RegexOptions.IgnoreCase);
            // the profile path written another way (C:\Users\<name> when the profile was moved); other drives keep the drive, name -> <user>
            if (!string.IsNullOrEmpty(user) && user.Length >= 2)
            {
                var drive = env != null && !string.IsNullOrEmpty(env.UserProfile) && env.UserProfile.Length > 1 && env.UserProfile[1] == ':' ? Regex.Escape(env.UserProfile.Substring(0, 2)) : "C:";   // the profile's own drive only
                t = Regex.Replace(t, drive + @"\\Users\\" + Regex.Escape(user) + @"(?=\\|\b|$)", "%USERPROFILE%", RegexOptions.IgnoreCase);
                t = Regex.Replace(t, @"(?<![A-Za-z0-9])" + Regex.Escape(user) + @"(?![A-Za-z0-9])", "<user>", RegexOptions.IgnoreCase);
            }
            if (!string.IsNullOrEmpty(machine) && machine.Length >= 2)
                t = Regex.Replace(t, @"(?<![A-Za-z0-9])" + Regex.Escape(machine) + @"(?![A-Za-z0-9])", "<pc>", RegexOptions.IgnoreCase);
            return t;
        }
    }
}
