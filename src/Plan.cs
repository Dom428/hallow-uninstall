// Hallow Uninstall - removing what you ticked, safely and in a fixed order:
//   1. a restore point (when you ticked it; needs admin, so it runs in the helper - if Windows refuses, the rest still runs)
//   2. services / drivers: their registry key exported to a .reg backup, then ALL set to Disabled, then deleted (SCM)
//   3. scheduled tasks: their XML saved next to the backups, then deleted
//   4. startup entries (Run / RunOnce values) and registry keys: exported to the .reg backup, then deleted
//   5. shortcuts, files and folders: to the Recycle Bin (IFileOperation) - never deleted for good
// Steps that need admin (HKLM, services, tasks, Program Files / ProgramData) go to the elevated helper as ONE explicit list
// (one admin prompt per batch); the helper re-checks every step against the Safety rules and runs only what the list says.
// HKCU and your own folders are done by the app itself, as you, after the helper.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    public static class Op
    {
        public const string RestorePoint = "restore-point", ExportKey = "export-key", ExportValue = "export-value", ExportTask = "export-task",
            DisableService = "disable-service", DeleteService = "delete-service", DeleteTask = "delete-task", DeleteValue = "delete-value",
            DeleteKey = "delete-key", Recycle = "recycle", ImportReg = "import-reg",
            StartupOnOff = "startup-on-off", TaskOnOff = "task-on-off", RestoreBin = "restore-bin",   // v1.4: the startup manager; files back from the Recycle Bin
            RecreateService = "recreate-service",                                                  // v1.7: a deleted service made again from its backup (ServiceBackup.cs)
            PhoneRemove = "phone-remove", PhoneOff = "phone-off";                                  // v1.7: History only (a phone's apps) - never a step of a plan
        public static readonly string[] Order = { RestorePoint, ExportKey, ExportValue, ExportTask, DisableService, DeleteService, DeleteTask, DeleteValue, DeleteKey, Recycle, RecreateService, ImportReg, StartupOnOff, TaskOnOff, RestoreBin };
    }
    public class PlanStep
    {
        public string Op, Target, Name, Image, Backup, Display, Kind;   // Image: a service's ImagePath when the plan was made (the helper refuses if it changed)
        public bool Admin;
        public bool On;        // v1.4 startup-on-off / task-on-off: switch it on (true) or off
        public string When;    // v1.4 recycle: when it went to the Recycle Bin (UTC, filled in when it ran); restore-bin: the bin item's date deleted
        public string Sha;     // v1.7: the SHA-256 of the .reg backup - export-key: filled in when it was written; recreate-service / import-reg: what it must still be
        public bool Ok; public string Error;                           // filled in when it ran
    }
    public class RemovalPlan
    {
        public string Id, App, Created, BackupDir;
        public List<PlanStep> Steps = new List<PlanStep>();
        public IEnumerable<PlanStep> AdminSteps { get { return Steps.Where(s => s.Admin); } }
        public IEnumerable<PlanStep> UserSteps { get { return Steps.Where(s => !s.Admin); } }
        public bool NeedsAdmin { get { return Steps.Any(s => s.Admin); } }
        public string Json() { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Serialize(this); }
        public static RemovalPlan FromJson(string s) { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<RemovalPlan>(s); }
    }

    public static class Planner
    {
        public static bool PathNeedsAdmin(string p, EnvPaths e)
        {
            if (e.UserProfile != null && PathX.SameOrInside(p, e.UserProfile)) return false;
            return true;   // Program Files, ProgramData, Public, other drives: admin to be sure
        }
        static bool KeyNeedsAdmin(string k) { return !k.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase); }

        public static RemovalPlan Build(string app, IEnumerable<Finding> chosen, bool restorePoint, EnvPaths env, string backupRoot)
        {
            var id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            var p = new RemovalPlan { Id = id, App = app, Created = DateTime.Now.ToString("s"), BackupDir = Path.Combine(backupRoot, id) };
            var items = chosen.Where(f => f != null).GroupBy(f => f.Id).Select(g => g.First()).ToList();
            var svc = items.Where(f => f.Kind == FindKind.Service || f.Kind == FindKind.Driver).ToList();
            var tasks = items.Where(f => f.Kind == FindKind.Task).ToList();
            var vals = items.Where(f => f.Kind == FindKind.Startup).ToList();
            var keys = items.Where(f => f.Kind == FindKind.Key || f.Kind == FindKind.ShellExt).ToList();   // v1.5: a dead shell extension is a key too (backed up, then deleted)
            var files = items.Where(f => f.Kind == FindKind.Folder || f.Kind == FindKind.File || f.Kind == FindKind.Shortcut).ToList();
            // a key inside another chosen key goes with its parent
            keys = keys.Where(k => !keys.Any(o => o != k && k.Target.StartsWith(o.Target.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))).ToList();
            files = files.Where(f => !files.Any(o => o != f && PathX.Inside(f.Target, o.Target))).ToList();
            if (restorePoint && items.Count > 0) p.Steps.Add(new PlanStep { Op = Op.RestorePoint, Target = "Hallow Uninstall: " + app, Admin = true, Display = "Restore point" });
            int n = 0;
            Func<string, string> bk = ext => Path.Combine(p.BackupDir, (++n).ToString("D3") + ext);
            foreach (var s in svc) p.Steps.Add(new PlanStep { Op = Op.ExportKey, Target = @"HKLM\SYSTEM\CurrentControlSet\Services\" + s.Target, Backup = bk(".reg"), Admin = true, Display = s.Title, Kind = s.KindLabel });
            foreach (var s in svc) p.Steps.Add(new PlanStep { Op = Op.DisableService, Target = s.Target, Image = s.Image, Admin = true, Display = s.Title, Kind = s.KindLabel });
            foreach (var s in svc) p.Steps.Add(new PlanStep { Op = Op.DeleteService, Target = s.Target, Image = s.Image, Admin = true, Display = s.Title, Kind = s.KindLabel });
            foreach (var t in tasks) p.Steps.Add(new PlanStep { Op = Op.ExportTask, Target = t.Target, Backup = bk(".xml"), Admin = true, Display = t.Title, Kind = t.KindLabel });
            foreach (var t in tasks) p.Steps.Add(new PlanStep { Op = Op.DeleteTask, Target = t.Target, Admin = true, Display = t.Title, Kind = t.KindLabel });
            foreach (var v in vals) p.Steps.Add(new PlanStep { Op = Op.ExportValue, Target = v.Target, Name = v.ValueName, Backup = bk(".reg"), Admin = KeyNeedsAdmin(v.Target), Display = v.Title, Kind = v.KindLabel });
            foreach (var v in vals) p.Steps.Add(new PlanStep { Op = Op.DeleteValue, Target = v.Target, Name = v.ValueName, Admin = KeyNeedsAdmin(v.Target), Display = v.Title, Kind = v.KindLabel });
            foreach (var k in keys) p.Steps.Add(new PlanStep { Op = Op.ExportKey, Target = k.Target, Backup = bk(".reg"), Admin = KeyNeedsAdmin(k.Target), Display = k.Title, Kind = k.KindLabel });
            foreach (var k in keys) p.Steps.Add(new PlanStep { Op = Op.DeleteKey, Target = k.Target, Admin = KeyNeedsAdmin(k.Target), Display = k.Title, Kind = k.KindLabel });
            foreach (var f in files) p.Steps.Add(new PlanStep { Op = Op.Recycle, Target = f.Target, Admin = PathNeedsAdmin(f.Target, env), Display = f.Title, Kind = f.KindLabel });
            return p;
        }
        // putting registry backups back (HKLM ones need the helper)
        public static RemovalPlan Restore(string app, IEnumerable<string> regFiles, string backupRoot)
        {
            var p = new RemovalPlan { Id = "restore-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), App = app, Created = DateTime.Now.ToString("s"), BackupDir = backupRoot };
            foreach (var f in regFiles)
            {
                string text; try { text = File.ReadAllText(f); } catch { continue; }
                var hklm = text.IndexOf("[HKEY_LOCAL_MACHINE", StringComparison.OrdinalIgnoreCase) >= 0;
                p.Steps.Add(new PlanStep { Op = Op.ImportReg, Target = f, Admin = hklm, Display = Path.GetFileName(f) });
            }
            return p;
        }
    }

    // runs steps - in the helper (admin part) or in the app (user part). It never adds a step; it may refuse one (Safety).
    public static class Executor
    {
        public static void Run(IEnumerable<PlanStep> steps, RemovalPlan plan, Layers l, Action<string> progress)
        {
            var list = steps.ToList();
            // the fixed order, whatever order the list came in
            list = list.OrderBy(s => Array.IndexOf(Op.Order, s.Op)).ToList();
            var exported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var bin = new List<PlanStep>();
            List<StartupEntry> startup = null;   // v1.4: read once, when a startup step needs it (what's there NOW, not what the app saw)
            Func<List<StartupEntry>> now = () => startup ?? (startup = StartupList.Read(l));
            foreach (var s in list)
            {
                if (s.Op == Op.Recycle) { bin.Add(s); continue; }
                if (progress != null) progress(s.Op + " " + (s.Display ?? s.Target));
                try { s.Error = One(s, plan, l, exported, disabled, now); s.Ok = s.Error == null; }
                catch (Exception e) { s.Ok = false; s.Error = e.Message; }
            }
            if (bin.Count > 0)
            {
                var go = new List<PlanStep>();
                foreach (var s in bin)
                {
                    var why = Safety.CheckPath(s.Target, l.Env);
                    if (why != null) { s.Error = "refused: " + why; continue; }
                    if (!l.Fs.DirExists(s.Target) && !l.Fs.FileExists(s.Target)) { s.Ok = true; s.Error = null; continue; }   // already gone
                    go.Add(s);
                }
                if (go.Count > 0)
                {
                    if (progress != null) progress("recycle " + go.Count);
                    string err; try { err = l.Fs.Recycle(go.Select(s => PathX.Norm(s.Target)).ToList()); } catch (Exception e) { err = e.Message; }
                    var when = DateTime.UtcNow.ToString("o");   // v1.4: so Restore from History finds exactly these items in the bin
                    foreach (var s in go)
                    {
                        var still = l.Fs.DirExists(s.Target) || l.Fs.FileExists(s.Target);
                        s.Ok = err == null && !still; s.Error = s.Ok ? null : (err ?? "it's still there (in use?)");
                        if (s.Ok) s.When = when;
                    }
                }
            }
        }
        static void Write(string file, string text, Encoding enc) { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, text, enc); }
        static string One(PlanStep s, RemovalPlan plan, Layers l, HashSet<string> exported, HashSet<string> disabled, Func<List<StartupEntry>> startupNow)
        {
            switch (s.Op)
            {
                // ---- v1.4 the startup manager: on / off only. The Run value, the file or the task itself is never changed or deleted.
                case Op.StartupOnOff:
                {
                    var bad = StartupList.CheckApproved(s.Target, s.Name); if (bad != null) return "refused: " + bad;
                    var e = startupNow().FirstOrDefault(x => x.Kind != "task" && string.Equals(x.ApprovedKey, s.Target, StringComparison.OrdinalIgnoreCase) && string.Equals(x.ValueName, s.Name, StringComparison.OrdinalIgnoreCase));
                    if (e == null) return "refused: it isn't a startup entry (any more)";
                    if (e.Protected != null) return "refused: " + e.Protected;
                    l.Reg.Set(e.ApprovedKey, e.ValueName, RegValue.B(StartupList.Value(s.On, DateTime.UtcNow)));
                    return null;
                }
                case Op.TaskOnOff:
                {
                    var bad = Safety.CheckTask(s.Target); if (bad != null) return "refused: " + bad;
                    var e = startupNow().FirstOrDefault(x => x.Kind == "task" && string.Equals(x.Key, s.Target, StringComparison.OrdinalIgnoreCase));
                    if (e == null) return "refused: it isn't a task that starts at sign-in (any more)";
                    if (e.Protected != null) return "refused: " + e.Protected;
                    l.Tasks.SetEnabled(e.Key, s.On);
                    return null;
                }
                // ---- v1.4 back from the Recycle Bin: only the bin item that went there from this path at that time, never over something
                case Op.RestoreBin:
                {
                    var bad = Safety.CheckPath(s.Target, l.Env); if (bad != null) return "refused: " + bad;
                    if (l.Bin == null) return "no Recycle Bin";
                    DateTime when; if (!DateTime.TryParse(s.When ?? "", null, System.Globalization.DateTimeStyles.RoundtripKind, out when)) return "refused: no date deleted";
                    when = when.ToUniversalTime();
                    if (l.Fs.DirExists(s.Target) || l.Fs.FileExists(s.Target)) return "something is at its place now - it stays in the Recycle Bin";
                    var it = l.Bin.Items().Where(b => PathX.Same(b.Original, s.Target) && Math.Abs((b.Deleted - when).TotalSeconds) <= 2).OrderBy(b => Math.Abs((b.Deleted - when).TotalSeconds)).FirstOrDefault();
                    if (it == null) return "it isn't in the Recycle Bin any more";
                    var err = l.Bin.Restore(it); if (err != null) return err;
                    return l.Fs.DirExists(s.Target) || l.Fs.FileExists(s.Target) ? null : "it isn't back (Windows didn't say why)";
                }
                case Op.RestorePoint: return l.Proc.RestorePoint(s.Target);
                case Op.ExportKey:
                {
                    if (!s.Target.StartsWith(@"HKLM\SYSTEM\CurrentControlSet\Services\", StringComparison.OrdinalIgnoreCase) && Safety.CheckKey(s.Target) != null && ShellExts.CheckKey(s.Target) != null) return "refused: " + Safety.CheckKey(s.Target);
                    if (!InBackups(s.Backup, plan)) return "refused: the backup isn't in the backup folder";
                    if (!l.Reg.KeyExists(s.Target)) { exported.Add(s.Target); return null; }   // nothing to back up
                    var sb = new StringBuilder(); RegFile.ExportKey(l.Reg, s.Target, sb, 0);
                    Write(s.Backup, RegFile.Document(sb.ToString()), Encoding.Unicode); s.Sha = ServiceBackup.HashFile(s.Backup);
                    exported.Add(s.Target); return null;
                }
                case Op.ExportValue:
                {
                    var bad = Safety.CheckValue(s.Target, s.Name); if (bad != null) return "refused: " + bad;
                    if (!InBackups(s.Backup, plan)) return "refused: the backup isn't in the backup folder";
                    var sb = new StringBuilder(); RegFile.ExportValue(l.Reg, s.Target, s.Name, sb);
                    if (sb.Length > 0) Write(s.Backup, RegFile.Document(sb.ToString()), Encoding.Unicode);
                    exported.Add(s.Target + "|" + s.Name); return null;
                }
                case Op.ExportTask:
                {
                    var bad = Safety.CheckTask(s.Target); if (bad != null) return "refused: " + bad;
                    if (!InBackups(s.Backup, plan)) return "refused: the backup isn't in the backup folder";
                    var x = l.Tasks.Xml(s.Target); if (x != null) Write(s.Backup, x, Encoding.Unicode);
                    exported.Add("task|" + s.Target); return null;
                }
                case Op.DisableService:
                {
                    var bad = ServiceCheck(s, l); if (bad != null) return bad;
                    if (!exported.Contains(@"HKLM\SYSTEM\CurrentControlSet\Services\" + s.Target)) return "refused: not backed up first";
                    l.Svc.Disable(s.Target); disabled.Add(s.Target); return null;
                }
                case Op.DeleteService:
                {
                    var bad = ServiceCheck(s, l); if (bad != null) return bad;
                    if (!disabled.Contains(s.Target)) return "refused: not disabled first";
                    l.Svc.Delete(s.Target); return null;
                }
                case Op.DeleteTask:
                {
                    var bad = Safety.CheckTask(s.Target); if (bad != null) return "refused: " + bad;
                    if (!exported.Contains("task|" + s.Target)) return "refused: not backed up first";
                    if (!l.Tasks.All().Any(t => t.Path.Equals(s.Target, StringComparison.OrdinalIgnoreCase))) return null;
                    l.Tasks.Delete(s.Target); return null;
                }
                case Op.DeleteValue:
                {
                    var bad = Safety.CheckValue(s.Target, s.Name); if (bad != null) return "refused: " + bad;
                    if (!exported.Contains(s.Target + "|" + s.Name)) return "refused: not backed up first";
                    if (l.Reg.Get(s.Target, s.Name) == null) return null;
                    l.Reg.DeleteValue(s.Target, s.Name); return null;
                }
                case Op.DeleteKey:
                {
                    var bad = Safety.CheckKey(s.Target);
                    // v1.5: a shell extension's key - only while its DLL is still gone (or going to the Recycle Bin in this removal)
                    if (bad != null && ShellExts.CheckKey(s.Target) == null) bad = ShellExts.Recheck(l, s.Target, plan);
                    if (bad != null) return "refused: " + bad;
                    if (!exported.Contains(s.Target)) return "refused: not backed up first";
                    if (!l.Reg.KeyExists(s.Target)) return null;
                    l.Reg.DeleteKey(s.Target); return null;
                }
                // ---- v1.7 a deleted service made again (never started) - everything is checked again here
                case Op.RecreateService: return ServiceBackup.Recreate(s, plan, l);
                case Op.ImportReg:
                {
                    if (!InBackups(s.Target, plan) || !s.Target.EndsWith(".reg", StringComparison.OrdinalIgnoreCase) || !File.Exists(s.Target)) return "refused: not one of Hallow Uninstall's backups";
                    if (s.Sha != null && !string.Equals(ServiceBackup.HashFile(s.Target), s.Sha, StringComparison.OrdinalIgnoreCase)) return "refused: the backup was changed since Hallow made it";
                    // v1.7: its service couldn't be made because one with that name is there (or still being deleted): that one isn't written over
                    var made = plan == null ? null : plan.Steps.FirstOrDefault(x => x.Op == Op.RecreateService && PathX.Same(x.Backup, s.Target));
                    if (made != null && !made.Ok && l.Reg.KeyExists(ServiceBackup.Root + made.Target)) return "not done: " + (made.Error ?? "its service is there already");
                    // only keys Hallow is allowed to remove may be written back (a tampered file can't write anywhere else)
                    foreach (var k in RegFile.Parse(File.ReadAllText(s.Target)))
                        if (Safety.CheckKey(k.Key) != null && !ShellExts.Within(k.Key) && !k.Key.StartsWith(@"HKLM\SYSTEM\CurrentControlSet\Services\", StringComparison.OrdinalIgnoreCase) && !Safety.RunKeys.Any(r => r.Equals(k.Key, StringComparison.OrdinalIgnoreCase)))
                            return "refused: the backup writes outside the keys Hallow removes";
                    string err; int code = l.Proc.Run(new ProcSpec { Exe = "reg.exe", Args = "import \"" + s.Target + "\"", Hidden = true, TimeoutMs = 60000 }, null, out err);
                    return code == 0 ? null : (err ?? "reg import failed (" + code + ")");
                }
            }
            return "unknown step";
        }
        static string ServiceCheck(PlanStep s, Layers l)
        {
            var cur = l.Svc.All().FirstOrDefault(x => x.Name.Equals(s.Target, StringComparison.OrdinalIgnoreCase));
            if (cur == null) return s.Op == Op.DeleteService ? null : "refused: no such service";
            if (!string.Equals(cur.ImagePath ?? "", s.Image ?? "", StringComparison.OrdinalIgnoreCase)) return "refused: the service changed since the scan";
            var bad = Safety.CheckService(cur, l.Env, l.Fs); return bad == null ? null : "refused: " + bad;
        }
        public static bool InBackups(string file, RemovalPlan plan)
        {
            if (string.IsNullOrEmpty(file)) return false;
            var root = Paths.Backups;
            return PathX.Inside(file, root) || (plan != null && plan.BackupDir != null && PathX.Inside(plan.BackupDir, root) && PathX.Inside(file, plan.BackupDir));
        }
    }

    // ---- the elevated helper: "HallowUninstall.exe --helper <plan.json> <sha256>" (one admin prompt). It reads ONLY that list,
    // checks the file is unchanged (the hash on its command line), runs the admin steps and writes <plan>.result.json.
    public static class Helper
    {
        public static string Hash(string file) { using (var f = File.OpenRead(file)) using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); }
        public static string ResultFile(string planFile) { return Path.ChangeExtension(planFile, ".result.json"); }

        // the helper process itself
        public static int Main(string planFile, string sha, Func<Layers> layers)
        {
            try
            {
                planFile = Path.GetFullPath(planFile);
                if (!PathX.Inside(planFile, Paths.Plans)) return 3;                   // only Hallow's own plans folder
                if (Hash(planFile) != (sha ?? "").ToLowerInvariant()) return 4;       // changed since the app wrote it
                var plan = RemovalPlan.FromJson(File.ReadAllText(planFile));
                var l = layers();
                Executor.Run(plan.AdminSteps, plan, l, null);
                var fw = FakeLayers.WorldOf(l); if (fw != null && Paths.FakeWorld != null) fw.Save(Paths.FakeWorld);
                File.WriteAllText(ResultFile(planFile), plan.Json(), new UTF8Encoding(false));
                return 0;
            }
            catch (Exception e) { Crash.Write(e, "helper"); return 1; }
        }
    }

    // Run: the removal helper (--helper); RunBatch (v1.3): a bulk uninstall's machine-wide uninstallers (--helper-batch, BulkHelper.cs)
    public interface IHelperLauncher { int Run(string exe, string planFile, string sha); int RunBatch(string exe, string planFile, string sha); }
    // the real one: "runas" = Windows' admin prompt. Never used in test mode or --snap.
    public class ElevatedLauncher : IHelperLauncher
    {
        public int Run(string exe, string planFile, string sha) { return Go(exe, "--helper", planFile, sha); }
        public int RunBatch(string exe, string planFile, string sha) { return Go(exe, "--helper-batch", planFile, sha); }
        static int Go(string exe, string verb, string planFile, string sha)
        {
            if (Paths.TestMode || Snap.On) throw new InvalidOperationException("no admin prompt in test mode");
            var p = Process.Start(new ProcessStartInfo(exe, verb + " \"" + planFile + "\" " + sha) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
            p.WaitForExit(); return p.ExitCode;
        }
    }
    // test mode: the same exe and protocol, started WITHOUT runas, on the fake world
    public class TestLauncher : IHelperLauncher
    {
        public int Run(string exe, string planFile, string sha) { return Go(exe, "--helper", planFile, sha); }
        public int RunBatch(string exe, string planFile, string sha) { return Go(exe, "--helper-batch", planFile, sha); }
        static int Go(string exe, string verb, string planFile, string sha)
        {
            if (!Paths.TestMode) throw new InvalidOperationException("test launcher outside test mode");
            var psi = new ProcessStartInfo(exe, verb + " \"" + planFile + "\" " + sha) { UseShellExecute = false, CreateNoWindow = true };
            psi.EnvironmentVariables["HALLOW_UNINSTALL_TESTDIR"] = Paths.TestDir;
            var p = Process.Start(psi);
            if (!p.WaitForExit(120000)) { try { p.Kill(); } catch { } return -2; }
            return p.ExitCode;
        }
    }

    // runs a whole plan: admin part through the helper (one prompt), then the user part here
    public static class Remover
    {
        public static string Run(RemovalPlan plan, Layers l, IHelperLauncher launcher, string exe, Action<string> progress, Func<FakeWorld> reloadFake)
        {
            string problem = null;
            if (plan.NeedsAdmin)
            {
                if (l.Proc.IsAdmin && !l.IsFake) Executor.Run(plan.AdminSteps, plan, l, progress);   // already elevated: no helper needed
                else
                {
                    Directory.CreateDirectory(Paths.Plans);
                    var file = Path.Combine(Paths.Plans, plan.Id + ".json");
                    File.WriteAllText(file, plan.Json(), new UTF8Encoding(false));
                    if (l.IsFake && Paths.FakeWorld != null) FakeLayers.WorldOf(l).Save(Paths.FakeWorld);
                    if (progress != null) progress("waiting for the admin prompt");
                    int code;
                    try { code = launcher.Run(exe, file, Helper.Hash(file)); }
                    catch (System.ComponentModel.Win32Exception e) { code = e.NativeErrorCode == 1223 ? -1223 : -1; }
                    var res = Helper.ResultFile(file);
                    if (code == 0 && File.Exists(res))
                    {
                        var done = RemovalPlan.FromJson(File.ReadAllText(res));
                        foreach (var s in plan.AdminSteps.ToList())
                        {
                            var d = done.Steps.FirstOrDefault(x => x.Op == s.Op && x.Target == s.Target && x.Name == s.Name);
                            if (d != null) { s.Ok = d.Ok; s.Error = d.Error; s.When = d.When; s.Sha = d.Sha ?? s.Sha; }
                        }
                    }
                    else
                    {
                        problem = code == -1223 ? "The admin prompt was cancelled - nothing that needs admin was removed." : "The admin helper didn't finish (code " + code + ").";
                        foreach (var s in plan.AdminSteps) { s.Ok = false; s.Error = "not run"; }
                    }
                    try { File.Delete(file); if (File.Exists(res)) File.Delete(res); } catch { }
                    if (reloadFake != null) { var w = reloadFake(); if (w != null) Rebind(l, w); }
                }
            }
            Executor.Run(plan.UserSteps, plan, l, progress);
            return problem;
        }
        public static void Rebind(Layers l, FakeWorld w)
        {
            var n = FakeLayers.Make(w); l.Reg = n.Reg; l.Fs = n.Fs; l.Svc = n.Svc; l.Tasks = n.Tasks; l.Pkgs = n.Pkgs; l.Proc = n.Proc; l.Bin = n.Bin;
        }
    }
}
