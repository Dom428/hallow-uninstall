// Hallow Uninstall 1.4 - the startup manager: what starts when you sign in, and switching it on or off. NEVER deleted.
//   Registry   Run values: HKCU (Windows shares one Run key for 32- and 64-bit apps there), HKLM, HKLM 32-bit (WOW6432Node)
//   Folders    your Startup folder and the one for all users (shortcuts and files in them)
//   Tasks      scheduled tasks with an "at log on" trigger
// Switching off works the way Task Manager and Settings > Apps > Startup do it, so all three agree: the Run value or the file
// stays exactly as it is, and Explorer's StartupApproved value for it says "off" (binary: first byte 03 = off, 02 = on, then the
// time it was switched off). Tasks are switched off through Task Scheduler itself (the task's Enabled) - the task and its XML
// stay. Entries for all users (HKLM, the all-users folder, tasks) need admin: one admin prompt for the whole set of changes,
// through the same helper as removals, which re-reads every entry and refuses anything protected.
// Protected (shown, never switchable): anti-cheat, security software, and Windows' own (files in Windows, \Microsoft\ tasks,
// signed "Microsoft Windows").
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowUninstall
{
    public class StartupEntry
    {
        public string Kind;            // "run", "folder", "task"
        public string Name;            // what Task Manager calls it: the value name, the file's name, the task's name
        public string Where;           // "Registry - you", "Startup folder - all users", "Task Scheduler" ...
        public string Key;             // the Run key, the Startup folder, or the task's path
        public string ValueName;       // the Run value's name, or the file's name in the folder (null for tasks)
        public string ApprovedKey;     // its StartupApproved key (null for tasks)
        public string Command;         // what it runs (the command line / the shortcut's target)
        public string File;            // the program that command starts (null = can't tell)
        public string Publisher, Signer;   // the file's CompanyName; who signed it (a verified, embedded signature - null = none)
        public bool Enabled, Admin, Missing;
        public string Protected;       // null = can be switched; else why not (anti-cheat, security software, part of Windows)
        public string Id { get { return Kind + "|" + Key + "|" + (ValueName ?? ""); } }
        public string KindLabel { get { return Kind == "task" ? "Scheduled task" : Kind == "folder" ? "Startup folder" : "Startup entry"; } }
    }

    public static class StartupList
    {
        public const string RunCU = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", RunLM = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
            RunLM32 = @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        public const string ApprovedRunCU = @"HKCU\Software" + Approved + "Run", ApprovedRunLM = @"HKLM\SOFTWARE" + Approved + "Run", ApprovedRunLM32 = @"HKLM\SOFTWARE" + Approved + "Run32",
            ApprovedFolderCU = @"HKCU\Software" + Approved + "StartupFolder", ApprovedFolderLM = @"HKLM\SOFTWARE" + Approved + "StartupFolder";
        // the only keys the startup manager ever writes to (and only values in them)
        public static readonly string[] ApprovedKeys = { ApprovedRunCU, ApprovedRunLM, ApprovedRunLM32, ApprovedFolderCU, ApprovedFolderLM };

        public static string UserFolder(EnvPaths e) { return e.UserStartMenu == null ? null : Path.Combine(e.UserStartMenu, "Programs", "Startup"); }
        public static string CommonFolder(EnvPaths e) { return e.CommonStartMenu == null ? null : Path.Combine(e.CommonStartMenu, "Programs", "Startup"); }

        // StartupApproved: no value = on (Windows writes one only once it's been switched); an odd first byte = off
        public static bool IsOn(RegValue v) { return v == null || v.Bin == null || v.Bin.Length == 0 || (v.Bin[0] & 1) == 0; }
        // what Task Manager writes: 12 bytes - 02 (on) or 03 (off), three 0s, then the time it was switched off (0 when on)
        public static byte[] Value(bool on, DateTime nowUtc)
        {
            var b = new byte[12]; b[0] = (byte)(on ? 2 : 3);
            if (!on) BitConverter.GetBytes(nowUtc.ToFileTimeUtc()).CopyTo(b, 4);
            return b;
        }

        // ================================================================ reading (read only)
        public static List<StartupEntry> Read(Layers l)
        {
            var env = l.Env; var r = new List<StartupEntry>();
            var who = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);   // a file -> { publisher, signer } (each file looked at once)
            Action<StartupEntry> finish = e =>
            {
                if (e.File != null)
                {
                    e.Missing = !l.Fs.FileExists(e.File);
                    string[] ps;
                    if (!who.TryGetValue(e.File, out ps))
                    {
                        string pub = null, sig = null;
                        if (!e.Missing) { try { pub = l.Fs.Company(e.File); } catch { } try { sig = l.Fs.Signer(e.File); } catch { } }
                        ps = new[] { pub, sig }; who[e.File] = ps;
                    }
                    e.Publisher = ps[0]; e.Signer = ps[1];
                }
                e.Protected = Protect(e, env, l.Fs);
                r.Add(e);
            };
            // Run values
            foreach (var place in new[] { new[] { RunCU, ApprovedRunCU, "Registry - you" }, new[] { RunLM, ApprovedRunLM, "Registry - all users" }, new[] { RunLM32, ApprovedRunLM32, "Registry - all users, 32-bit" } })
            {
                foreach (var n in l.Reg.ValueNames(place[0]))
                {
                    if (string.IsNullOrEmpty(n)) continue;
                    var v = l.Reg.Get(place[0], n); if (v == null || string.IsNullOrWhiteSpace(v.Text)) continue;
                    finish(new StartupEntry { Kind = "run", Name = n, Where = place[2], Key = place[0], ValueName = n, ApprovedKey = place[1], Command = v.Text,
                        File = PathX.TargetFile(v.Text, env), Enabled = IsOn(l.Reg.Get(place[1], n)), Admin = place[0].StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) });
                }
            }
            // the Startup folders
            foreach (var place in new[] { new[] { UserFolder(env), ApprovedFolderCU, "Startup folder - you" }, new[] { CommonFolder(env), ApprovedFolderLM, "Startup folder - all users" } })
            {
                if (place[0] == null || !l.Fs.DirExists(place[0])) continue;
                foreach (var f in l.Fs.Files(place[0]).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var leaf = PathX.Leaf(f);
                    if (leaf.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || leaf.StartsWith("~")) continue;
                    var lnk = leaf.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
                    var target = lnk ? PathX.Norm(l.Fs.ShortcutTarget(f)) : f;
                    finish(new StartupEntry { Kind = "folder", Name = lnk ? Path.GetFileNameWithoutExtension(leaf) : leaf, Where = place[2], Key = place[0], ValueName = leaf, ApprovedKey = place[1],
                        Command = target ?? "(a shortcut Hallow can't read)", File = target == null ? null : PathX.TargetFile("\"" + target + "\"", env) ?? target,
                        Enabled = IsOn(l.Reg.Get(place[1], leaf)), Admin = place[1] == ApprovedFolderLM });
                }
            }
            // tasks that start when someone signs in
            List<TaskInfo> tasks; try { tasks = l.Tasks.All(); } catch { tasks = new List<TaskInfo>(); }
            foreach (var t in tasks.Where(x => x.AtLogon))
            {
                var cmd = (t.Command ?? "").Contains(" ") && !(t.Command ?? "").StartsWith("\"") ? "\"" + t.Command + "\" " + t.Arguments : (t.Command + " " + t.Arguments).Trim();
                finish(new StartupEntry { Kind = "task", Name = PathX.Leaf(t.Path), Where = "Task Scheduler", Key = t.Path, Command = string.IsNullOrWhiteSpace(cmd) ? "(not a program - a COM or e-mail action)" : cmd,
                    File = string.IsNullOrWhiteSpace(t.Command) ? null : PathX.TargetFile(cmd, env), Enabled = t.Enabled, Admin = true });
            }
            return r.OrderBy(e => e.Protected != null ? 1 : 0).ThenBy(e => e.Kind == "run" ? 0 : e.Kind == "folder" ? 1 : 2).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // ================================================================ what's never switched (shown as protected)
        static readonly Regex Security = new Regex(@"windows security|windows defender|securityhealth|msmpeng|\bdefender\b|\bavast|\bavg\b|avira|bitdefender|\beset\b|kaspersky|malwarebytes|mcafee|norton|symantec|gen digital|sophos|trend ?micro|webroot|f-secure|panda security|comodo|emsisoft|crowdstrike|sentinel ?one|zonealarm|hallow ?shield|\bg ?data\b|cylance|carbon black|\bwatchguard\b|\bavira\b|windows firewall|glasswire|\bnod32\b|totalav|surfshark antivirus|\bbullguard\b|\bk7 ?security\b|\bquick ?heal\b|\b360 ?total ?security\b|\bhuorong\b|\bclamav\b|\bclamwin\b", RegexOptions.IgnoreCase);
        public static string Protect(StartupEntry e, EnvPaths env, IFileSystem fs)
        {
            var file = e.File;
            var ac = AntiCheat.ForService(e.ValueName ?? e.Name, e.Name, file) ?? (file != null ? AntiCheat.ForFolder(PathX.Parent(file)) : null) ?? (file != null ? AntiCheat.ForFolder(file) : null);
            if (ac != null) return "anti-cheat (" + ac.Name + ") - games need it, so Hallow never switches it off";
            var hay = string.Join(" | ", new[] { e.Name, e.ValueName, e.Command, file, e.Publisher, e.Signer, e.Kind == "task" ? e.Key : null }.Where(x => !string.IsNullOrEmpty(x)));
            if (Security.IsMatch(hay)) return "security software - Hallow never switches it off";
            if (e.Kind == "task" && Safety.CheckTask(e.Key) != null) return "part of Windows";
            if (file != null && PathX.SameOrInside(file, env.Windows)) return "part of Windows";
            if (e.Signer != null && e.Signer.StartsWith("Microsoft Windows", StringComparison.OrdinalIgnoreCase) && e.Signer.IndexOf("Hardware Compatibility", StringComparison.OrdinalIgnoreCase) < 0) return "part of Windows";
            if (file == null && e.Command != null && env.Windows != null)
            {
                // a bare program name Windows finds on its own path (ctfmon, rundll32 ...): Windows' own when it's in System32
                string exe, args; PathX.SplitCommand(env.Expand(e.Command), out exe, out args);
                var leaf = PathX.Leaf(exe ?? ""); if (leaf.Length > 0 && !leaf.Contains(".")) leaf += ".exe";
                if (leaf.Length > 0 && (fs.FileExists(Path.Combine(env.Windows, "System32", leaf)) || fs.FileExists(Path.Combine(env.Windows, leaf)))) return "part of Windows";
            }
            return null;
        }

        // ================================================================ switching (one plan, one admin prompt for the machine-wide ones)
        public static RemovalPlan Plan(IEnumerable<KeyValuePair<StartupEntry, bool>> changes, string backupRoot)
        {
            var id = "startup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            var p = new RemovalPlan { Id = id, App = "Startup", Created = DateTime.Now.ToString("s"), BackupDir = Path.Combine(backupRoot, id) };
            foreach (var kv in changes)
            {
                var e = kv.Key; if (e == null || e.Protected != null || e.Enabled == kv.Value) continue;
                if (e.Kind == "task") p.Steps.Add(new PlanStep { Op = Op.TaskOnOff, Target = e.Key, On = kv.Value, Admin = true, Display = e.Name, Kind = e.KindLabel });
                else p.Steps.Add(new PlanStep { Op = Op.StartupOnOff, Target = e.ApprovedKey, Name = e.ValueName, On = kv.Value, Admin = e.Admin, Display = e.Name, Kind = e.KindLabel });
            }
            return p;
        }
        // the helper and the app check every step again against what's there now
        public static string CheckApproved(string key, string name)
        {
            if (!ApprovedKeys.Any(k => k.Equals((key ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return "only StartupApproved values are written";
            if (string.IsNullOrEmpty(name) || name.IndexOf('\\') >= 0) return "not a startup entry's name";
            return null;
        }
        public static string Summary(int on, int off)
        {
            var parts = new List<string>();
            if (off > 0) parts.Add(Fmt.Count(off, "entry") .Replace("entrys", "entries") + " switched off");
            if (on > 0) parts.Add(Fmt.Count(on, "entry").Replace("entrys", "entries") + " switched on");
            return parts.Count == 0 ? "Nothing changed." : string.Join(", ", parts) + ". Nothing was deleted - switch " + (on + off == 1 ? "it" : "them") + " back any time, here or in Task Manager.";
        }
    }
}
