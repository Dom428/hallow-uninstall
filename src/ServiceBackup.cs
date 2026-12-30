// Hallow Uninstall 1.7 - a deleted service back from its .reg backup without a restart: Windows' Service Control Manager makes it again
// (CreateService) from the values in the backup; the usual reg import then adds the rest (description, recovery actions, Parameters).
// It is made, never started. Only for a plain service (own or shared process) whose backup is exactly the file this app wrote - its hash
// was taken when it was written - and only while its program is still there. Kernel drivers, anti-cheat, services inside svchost, protected
// ones and ones that sign in with a password are not made here: their registry backup is put back and they return after a restart, as before.
// The app asks Can() to say beforehand what will happen; the elevated helper asks the same again, itself, right before it does it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowUninstall
{
    // what CreateService gets - all of it from the backup
    public class ServiceSpec
    {
        public string Name, DisplayName, ImagePath, Group, Account;   // Account null = LocalSystem
        public string[] DependsOn = new string[0];                    // services, and groups with a "+" in front
        public int Type, Start, ErrorControl;
    }

    public static class ServiceBackup
    {
        public const string Root = @"HKLM\SYSTEM\CurrentControlSet\Services\";
        const int MaxBytes = 4 * 1024 * 1024;
        public static string Hash(byte[] b) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }
        public static string HashFile(string file) { try { return new FileInfo(file).Length > MaxBytes ? null : Hash(File.ReadAllBytes(file)); } catch { return null; } }
        public static bool ValidName(string n) { return !string.IsNullOrWhiteSpace(n) && n.Length <= 256 && !n.Any(c => c == '\\' || c == '/' || char.IsControl(c)); }

        // null = this step's backup can make its service again; else why not. Changes nothing.
        public static string Can(PlanStep s, RemovalPlan plan, Layers l, out ServiceSpec spec)
        {
            spec = null;
            if (!ValidName(s.Target)) return "not a service's name";
            string file; try { file = Path.GetFullPath(s.Backup ?? ""); } catch { return "there's no backup"; }
            // <backups>\<this removal>\<number>.reg, the way Hallow names them
            if (plan == null || plan.BackupDir == null || !PathX.Inside(plan.BackupDir, Paths.Backups) || !PathX.Same(Path.GetDirectoryName(file), Path.GetFullPath(plan.BackupDir)) || !PathX.Inside(file, Paths.Backups) || !Regex.IsMatch(Path.GetFileName(file), @"\A[0-9]{3,6}\.reg\z", RegexOptions.IgnoreCase))
                return "its backup isn't one of this removal's";
            if (string.IsNullOrEmpty(s.Sha)) return "its backup is from before version 1.7";
            byte[] b; try { if (new FileInfo(file).Length > MaxBytes) return "its backup is too big"; b = File.ReadAllBytes(file); } catch { return "its backup can't be read"; }   // read once: what is checked is what is used
            if (!string.Equals(Hash(b), s.Sha, StringComparison.OrdinalIgnoreCase)) return "its backup was changed since Hallow made it";
            string why; var x = Read(b, s.Target, out why); if (x == null) return why;
            if (AntiCheat.ForService(x.Name, x.DisplayName, PathX.ImageFile(x.ImagePath, l.Env)) != null) return "it's part of an anti-cheat";
            var img = PathX.ImageFile(x.ImagePath, l.Env); if (img == null) return "its program can't be told from the backup";
            if (PathX.Leaf(img).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) return "it runs inside Windows' svchost";
            if (!l.Fs.FileExists(img)) return "its program isn't there - put its files back first";
            var bad = Safety.CheckService(new ServiceInfo { Name = x.Name, ImagePath = x.ImagePath, Type = x.Type, Start = x.Start }, l.Env, l.Fs); if (bad != null) return bad;
            spec = x; return null;
        }

        // the backup's text -> the service, strictly: only this service's own key and what's under it, and nothing in the file that isn't understood
        public static ServiceSpec Read(byte[] file, string name, out string why)
        {
            why = "its backup isn't in the form Hallow writes";
            if (file == null || file.Length < 4 || file[0] != 0xFF || file[1] != 0xFE) return null;
            var text = Encoding.Unicode.GetString(file, 2, file.Length - 2); List<RegKeyDump> keys;
            try { keys = RegFile.Parse(text); } catch { return null; }
            // written out again it has to be the same text: no line that was skipped, no "delete this key", nothing extra
            var again = new StringBuilder(); try { foreach (var k in keys) { again.Append("[").Append(RegFile.LongRoot(k.Key)).Append("]\r\n"); foreach (var v in k.Values) again.Append(RegFile.ValueLine(v.Key, v.Value)).Append("\r\n"); again.Append("\r\n"); } } catch { return null; }
            if (keys.Count == 0 || RegFile.Document(again.ToString()) != text) return null;
            var root = Root + name;
            if (!keys[0].Key.Equals(root, StringComparison.OrdinalIgnoreCase) || keys.Skip(1).Any(k => !k.Key.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) || keys.Select(k => k.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != keys.Count) { why = "its backup holds something else than this service"; return null; }
            var vals = new Dictionary<string, RegValue>(StringComparer.OrdinalIgnoreCase); foreach (var v in keys[0].Values) { if (vals.ContainsKey(v.Key)) return null; vals[v.Key] = v.Value; }
            Func<string, int?> num = n => { RegValue v; return vals.TryGetValue(n, out v) && v.Kind == RegKind.DWord && v.Num >= 0 && v.Num <= int.MaxValue ? (int)v.Num : (int?)null; };
            Func<string, string> str = n => { RegValue v; return vals.TryGetValue(n, out v) && (v.Kind == RegKind.String || v.Kind == RegKind.Expand) && !string.IsNullOrWhiteSpace(v.Str) ? v.Str : null; };
            Func<string, string[]> many = n => { RegValue v; return vals.TryGetValue(n, out v) && v.Kind == RegKind.Multi ? (v.Multi ?? new string[0]).Where(x => x.Length > 0).ToArray() : new string[0]; };
            int? type = num("Type"), start = num("Start"), error = num("ErrorControl");
            if (type.HasValue && (type.Value & 0xF) != 0) { why = "it's a driver"; return null; }
            if (!type.HasValue || !new[] { 0x10, 0x20, 0x110, 0x120 }.Contains(type.Value)) { why = "it isn't a plain service"; return null; }   // own / shared process, with or without "interactive"
            if (!start.HasValue || start < 2 || start > 4 || (vals.ContainsKey("ErrorControl") && (!error.HasValue || error > 3))) return null;
            if (keys.Any(k => k.Values.Any(v => v.Key.Equals("ServiceDll", StringComparison.OrdinalIgnoreCase)))) { why = "it runs inside Windows' svchost"; return null; }
            if (num("LaunchProtected").GetValueOrDefault() != 0) { why = "it's a protected service"; return null; }
            if (vals.ContainsKey("DeleteFlag")) { why = "Windows was already deleting it when it was backed up"; return null; }
            var image = str("ImagePath"); if (image == null) { why = "its program can't be told from the backup"; return null; }
            var account = str("ObjectName"); if (!NoPassword(account, name)) { why = "it signs in as a user, and Windows doesn't keep that password in a backup"; return null; }
            var s = new ServiceSpec { Name = name, DisplayName = str("DisplayName"), ImagePath = image, Group = str("Group"), Type = type.Value, Start = start.Value, ErrorControl = error ?? 1,
                Account = account == null || account.Equals("LocalSystem", StringComparison.OrdinalIgnoreCase) ? null : account, DependsOn = many("DependOnService").Concat(many("DependOnGroup").Select(g => g.StartsWith("+") ? g : "+" + g)).ToArray() };
            why = null; return s;
        }
        static bool NoPassword(string account, string service)
        {
            return account == null || new[] { "LocalSystem", @"NT AUTHORITY\LocalService", @"NT AUTHORITY\NetworkService", @"NT AUTHORITY\Local Service", @"NT AUTHORITY\Network Service", @"NT SERVICE\" + service }.Any(a => a.Equals(account, StringComparison.OrdinalIgnoreCase));
        }

        // the step itself (in the helper). null = the service is there again, not started
        public static string Recreate(PlanStep s, RemovalPlan plan, Layers l)
        {
            ServiceSpec spec; var why = Can(s, plan, l, out spec); if (why != null) return "refused: " + why;
            if (l.Reg.KeyExists(Root + spec.Name))
                return l.Reg.Get(Root + spec.Name, "DeleteFlag") != null ? "Windows is still deleting the old one - restart Windows, then restore it again" : "a service with this name is there already - it's left as it is";
            l.Svc.Create(spec);
            return l.Svc.All().Any(x => x.Name.Equals(spec.Name, StringComparison.OrdinalIgnoreCase)) ? null : "Windows didn't make it (it didn't say why)";
        }
    }

    // what "Restore registry backup" does for one entry, and the words for it
    public class RegRestore
    {
        public RemovalPlan Plan;                                        // null: nothing to restore
        public readonly List<string> Now = new List<string>(), Later = new List<string>(), Changed = new List<string>();   // services made again at once / back after a restart ("name (why)"); backups that aren't as Hallow wrote them
        public static RegRestore For(HistoryStore h, HistoryEntry e, Layers l)
        {
            var r = new RegRestore { Plan = h.RestorePlan(e) }; if (r.Plan == null) return r;
            foreach (var s in r.Plan.Steps.Where(x => x.Op == Op.ImportReg))   // since 1.7 each backup's hash is known: a changed one is refused
            {
                var i = e.Items.FirstOrDefault(x => x.Sha != null && x.Backup != null && PathX.Same(x.Backup, s.Target)); if (i == null) continue;
                s.Sha = i.Sha; if (!string.Equals(ServiceBackup.HashFile(s.Target), i.Sha, StringComparison.OrdinalIgnoreCase)) r.Changed.Add(i.Display ?? i.Target);
            }
            foreach (var del in e.Items.Where(i => i.Ok && i.Op == Op.DeleteService && i.Target != null).ToList())
            {
                var x = e.Items.FirstOrDefault(i => i.Ok && i.Op == Op.ExportKey && i.Backup != null && string.Equals(i.Target, ServiceBackup.Root + del.Target, StringComparison.OrdinalIgnoreCase));
                var import = x == null ? null : r.Plan.Steps.FirstOrDefault(s => s.Op == Op.ImportReg && PathX.Same(s.Target, x.Backup)); if (import == null || r.Changed.Contains(x.Display ?? x.Target)) continue;
                var step = new PlanStep { Op = Op.RecreateService, Target = del.Target, Backup = x.Backup, Sha = x.Sha, Admin = true, Display = del.Display ?? del.Target, Kind = del.Kind };
                ServiceSpec spec; var why = ServiceBackup.Can(step, r.Plan, l, out spec);
                if (why != null) { r.Later.Add(step.Display + " (" + why + ")"); continue; }
                r.Plan.Steps.Insert(r.Now.Count, step); r.Now.Add(step.Display);
            }
            return r;
        }
        public string Text()
        {
            var p = new List<string> { "The registry keys and startup entries removed here come back." };
            if (Now.Count > 0) p.Add("Back at once, without a restart (made again, not started):\n- " + string.Join("\n- ", Now));
            if (Later.Count > 0) p.Add("Back after a restart:\n- " + string.Join("\n- ", Later));
            if (Changed.Count > 0) p.Add("Not put back, because the backup file was changed since Hallow made it:\n- " + string.Join("\n- ", Changed));
            p.Add("Files and folders come back with Restore files."); return string.Join("\n\n", p);
        }
        // after it ran: ok = everything that could be put back is (or returns with a restart)
        public string Result(string problem, out bool ok)
        {
            var bad = Plan.Steps.Where(s => s.Op == Op.ImportReg && !s.Ok).ToList(); ok = problem == null && bad.Count == 0;
            if (problem != null) return problem;
            var made = Plan.Steps.Where(s => s.Op == Op.RecreateService && s.Ok).Select(s => s.Display).ToList(); var not = Plan.Steps.Where(s => s.Op == Op.RecreateService && !s.Ok).ToList();
            var t = new List<string>(); if (bad.Count < Plan.Steps.Count(s => s.Op == Op.ImportReg)) t.Add("Registry backup restored.");
            if (made.Count > 0) t.Add(string.Join(", ", made) + (made.Count == 1 ? " is there again (not started)." : " are there again (not started)."));
            foreach (var s in not) t.Add(bad.Any(b => PathX.Same(b.Target, s.Backup)) ? s.Display + " wasn't put back: " + Crash.NoPaths(s.Error ?? "failed") + "." : s.Display + " comes back after a restart (Windows didn't make it at once: " + Crash.NoPaths(s.Error ?? "failed") + ").");
            var others = bad.Count(b => !not.Any(s => PathX.Same(b.Target, s.Backup))); if (others > 0) t.Add(others + " backup file(s) couldn't be restored" + (Changed.Count > 0 ? " (changed since Hallow made them: " + string.Join(", ", Changed) + ")" : "") + ".");
            if (Later.Count > 0 && others == 0) t.Add("Restart Windows to bring back " + string.Join(", ", Later) + ".");
            return string.Join(" ", t);
        }
    }
}
