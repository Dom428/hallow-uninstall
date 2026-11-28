// Hallow Uninstall - names, paths and command lines: how a folder, key or service is matched to an app (conservatively), how an
// UninstallString / ImagePath / Run value becomes a file path, and the hard safety rules (Safety) every scan AND the removal
// step itself obey: never Windows, System32, a drive or profile root, the shared Program Files / ProgramData roots, Common Files,
// WindowsApps, or a shared vendor folder (Microsoft, Intel, NVIDIA ...) unless it is exactly the app's own install folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HallowUninstall
{
    public static class Names
    {
        static readonly Regex Version = new Regex(@"\bv?\d+(?:[.\-_]\d+)+[a-z]?\b|\b(?:x64|x86|amd64|arm64|64-bit|32-bit|64bit|32bit|win64|win32)\b|\((?:[^)]*)\)", RegexOptions.IgnoreCase);
        static readonly Regex Suffix = new Regex(@"\b(?:inc|incorporated|ltd|limited|llc|gmbh|corp|corporation|co|company|s\.?a|ag|ab|bv|b\.v|srl|s\.r\.l|oy|plc|pty|kg|sas|sarl|technologies|technology|software|games|studios|entertainment|interactive|international|group)\b\.?", RegexOptions.IgnoreCase);
        // "BlueStacks 5 (64-bit) v5.21" -> "bluestacks"
        public static string Core(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            var t = Version.Replace(s, " ");
            t = Regex.Replace(t, @"\s\d+\s*$", " ");                        // a trailing major version: "Foo 5"
            return Regex.Replace(t.ToLowerInvariant(), "[^a-z0-9]", "");
        }
        // every letter and digit, lower case: "BlueStacks_nxt" -> "bluestacksnxt"
        public static string Flat(string s) { return string.IsNullOrEmpty(s) ? "" : Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]", ""); }
        public static string PublisherCore(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            var t = Regex.Replace(s, @"^CN=([^,]+).*$", "$1");
            t = Suffix.Replace(Suffix.Replace(t, " "), " ");
            return Flat(t);
        }
        // a folder / key name against an app: Exact (same core name), Close (one starts with the other, both 5+ letters), or none
        public enum Fit { None, Close, Exact }
        public static Fit Compare(string folderName, string appName)
        {
            var f = Flat(folderName); var fc = Core(folderName); var a = Core(appName); var af = Flat(appName);
            if (f.Length < 2 || a.Length < 2) return Fit.None;
            if (f == a || fc == a || f == af) return Fit.Exact;
            if (Math.Min(fc.Length, a.Length) >= 5 && (fc.StartsWith(a) || a.StartsWith(fc))) return Fit.Close;
            return Fit.None;
        }
        public static string Pretty(string packageName)
        {
            // "Microsoft.WindowsCalculator" -> "Windows Calculator"
            var n = packageName ?? ""; var dot = n.IndexOf('.'); if (dot > 0 && dot < n.Length - 1) n = n.Substring(dot + 1);
            n = Regex.Replace(n, "([a-z])([A-Z])", "$1 $2").Replace('.', ' ');
            return n.Trim();
        }
    }

    public static class PathX
    {
        public static string Norm(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return null;
            var s = p.Trim().Trim('"').Replace('/', '\\');
            if (s.StartsWith(@"\??\")) s = s.Substring(4);
            if (s.StartsWith(@"\\?\")) s = s.Substring(4);
            while (s.Contains(@"\\") && !s.StartsWith(@"\\")) s = s.Replace(@"\\", @"\");
            if (s.Length > 3) s = s.TrimEnd('\\');
            return s;
        }
        public static bool Same(string a, string b) { a = Norm(a); b = Norm(b); return a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        // true when p is inside dir (not equal)
        public static bool Inside(string p, string dir)
        {
            p = Norm(p); dir = Norm(dir); if (p == null || dir == null) return false;
            return p.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }
        public static bool SameOrInside(string p, string dir) { return Same(p, dir) || Inside(p, dir); }
        public static string Parent(string p) { p = Norm(p); if (p == null) return null; var i = p.LastIndexOf('\\'); return i <= 2 ? (i == 2 ? p.Substring(0, 3) : null) : p.Substring(0, i); }
        public static string Leaf(string p) { p = Norm(p); if (p == null) return ""; var i = p.LastIndexOf('\\'); return i < 0 ? p : p.Substring(i + 1); }
        public static bool LooksAbsolute(string p) { p = Norm(p); return p != null && p.Length >= 3 && char.IsLetter(p[0]) && p[1] == ':' && p[2] == '\\'; }

        // a command line ("C:\Program Files\X\unins000.exe" /SILENT, C:\Program Files\X\u.exe -x, rundll32 C:\a.dll,Entry, MsiExec.exe /X{...})
        // -> the program and the rest. Unquoted paths with spaces: the shortest prefix ending in .exe / .com / .bat / .cmd.
        public static void SplitCommand(string cmd, out string exe, out string args)
        {
            exe = null; args = "";
            if (string.IsNullOrWhiteSpace(cmd)) return;
            var c = cmd.Trim();
            if (c.StartsWith("\""))
            {
                var end = c.IndexOf('"', 1);
                if (end < 0) { exe = c.Trim('"'); return; }
                exe = c.Substring(1, end - 1); args = c.Substring(end + 1).Trim(); return;
            }
            var m = Regex.Match(c, @"^(.+?\.(?:exe|com|bat|cmd|sys|dll|scr))(?=\s|$|,)", RegexOptions.IgnoreCase);
            if (m.Success) { exe = m.Groups[1].Value; args = c.Substring(m.Length).Trim(); return; }
            var sp = c.IndexOf(' ');
            if (sp < 0) { exe = c; return; }
            exe = c.Substring(0, sp); args = c.Substring(sp + 1).Trim();
        }

        // the file a command, ImagePath or Run value really points at (rundll32 / cmd / powershell: their first path argument)
        public static string TargetFile(string cmd, EnvPaths env)
        {
            string exe, args; SplitCommand(env.Expand(cmd), out exe, out args);
            exe = Norm(exe); if (exe == null) return null;
            var leaf = Leaf(exe).ToLowerInvariant();
            if (leaf == "rundll32.exe" || leaf == "rundll32" || leaf == "regsvr32.exe" || leaf == "wscript.exe" || leaf == "cscript.exe" || leaf == "mshta.exe")
            {
                var m = Regex.Match(args, "\"([^\"]+)\"|([A-Za-z]:\\\\[^,\"]+?\\.(?:dll|ocx|vbs|js|hta|cpl))", RegexOptions.IgnoreCase);
                if (m.Success) return Norm(env.Expand(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Split(',')[0]);
                return null;   // can't tell
            }
            return Resolve(exe, env);
        }
        // a driver / service ImagePath: \SystemRoot\..., System32\drivers\x.sys, \??\C:\..., "C:\...\x.exe" -args
        public static string ImageFile(string imagePath, EnvPaths env)
        {
            if (string.IsNullOrWhiteSpace(imagePath)) return null;
            var s = env.Expand(imagePath.Trim());
            if (s.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) s = env.Windows + s.Substring(11);
            else if (s.StartsWith(@"\??\")) s = s.Substring(4);
            else if (s.StartsWith(@"system32\", StringComparison.OrdinalIgnoreCase) || s.StartsWith(@"SysWOW64\", StringComparison.OrdinalIgnoreCase)) s = env.Windows + "\\" + s;
            string exe, args; SplitCommand(s, out exe, out args);
            return Resolve(exe, env);
        }
        static string Resolve(string exe, EnvPaths env)
        {
            exe = Norm(exe); if (exe == null) return null;
            if (LooksAbsolute(exe)) return exe;
            return null;   // a bare name (found on PATH by Windows) - nothing to judge
        }
    }

    // ---- the hard rules. Used while scanning, and again by the step that removes (the helper refuses anything they forbid).
    public static class Safety
    {
        // folders under Program Files / ProgramData / AppData that belong to Windows or are shared by many apps: never offered as
        // orphans, and never removed as a leftover unless the folder IS the app's InstallLocation exactly
        public static readonly HashSet<string> SharedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Common Files", "Microsoft", "Microsoft Shared", "Windows", "WindowsApps", "ModifiableWindowsApps", "Windows Defender", "Windows Defender Advanced Threat Protection",
            "Windows Mail", "Windows Media Player", "Windows NT", "Windows Photo Viewer", "Windows Portable Devices", "Windows Security", "Windows Sidebar",
            "WindowsPowerShell", "Internet Explorer", "Microsoft.NET", "dotnet", "Reference Assemblies", "MSBuild", "Uninstall Information", "Package Cache", "Packages",
            "Microsoft Update Health Tools", "PCHealthCheck", "Windows Kits", "Microsoft SDKs", "IIS", "IIS Express", "Embedded Lockdown Manager", "Windows Identity Foundation",
            "Application Data", "Desktop", "Documents", "Start Menu", "Templates", "Favorites", "regid.1991-06.com.microsoft", "ssh", "USOShared", "USOPrivate",
            "SoftwareDistribution", "Comms", "WindowsHolographicDevices", "Intel", "Intel Corporation", "NVIDIA", "NVIDIA Corporation", "AMD", "ATI", "ATI Technologies",
            "Realtek", "Google", "Mozilla", "Adobe", "Apple", "Apple Computer", "Oracle", "Java", "Steam", "Epic Games", "Origin Games", "EA Games", "Ubisoft", "Common",
            "Temp", "Programs", "Installer", "Downloaded Installations", "CrashDumps", "D3DSCache", "Package Cache", "PackageManagement", "NuGet", "VirtualStore",
            "PeerDistRepub", "Publishers", "ConnectedDevicesPlatform", "Diagnosis", "Speech", "Speech Engines", "DirectX", "Xbox", "XboxGames", "Logs",
        };
        public static bool IsSharedName(string leaf) { return leaf != null && (SharedFolders.Contains(leaf) || leaf.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) || leaf.StartsWith("Windows ", StringComparison.OrdinalIgnoreCase) || leaf.StartsWith("regid.", StringComparison.OrdinalIgnoreCase)); }

        // the roots themselves: never removed (and nothing at or above them)
        public static List<string> Roots(EnvPaths e)
        {
            var l = new List<string> { e.ProgramFiles, e.ProgramFilesX86, e.ProgramData, e.LocalAppData, e.AppData, e.LocalPrograms, e.LocalLow, e.UserProfile, e.Users, e.Public,
                e.UserStartMenu, e.CommonStartMenu, e.Desktop, e.PublicDesktop, e.Documents, e.Temp };
            foreach (var sm in new[] { e.UserStartMenu, e.CommonStartMenu }) if (sm != null) { l.Add(Path.Combine(sm, "Programs")); l.Add(Path.Combine(sm, "Programs", "Startup")); }
            foreach (var pf in new[] { e.ProgramFiles, e.ProgramFilesX86 }) if (pf != null) { l.Add(Path.Combine(pf, "Common Files")); l.Add(Path.Combine(pf, "WindowsApps")); }
            return l.Where(x => x != null).Select(PathX.Norm).ToList();
        }
        // null = allowed; else why not
        public static string CheckPath(string path, EnvPaths e)
        {
            var p = PathX.Norm(path);
            if (p == null || !PathX.LooksAbsolute(p)) return "not a full path";
            if (p.IndexOfAny(new[] { '*', '?', '<', '>', '|' }) >= 0 || p.Contains(@"\..\") || p.EndsWith(@"\..") || p.Contains(@"\.\")) return "not a plain path";
            if (p.Length <= 3) return "a drive";
            if (PathX.SameOrInside(p, e.Windows)) return "inside Windows";
            foreach (var r in Roots(e)) if (PathX.Same(p, r) || PathX.Inside(r, p)) return "a shared Windows folder";
            if (PathX.Inside(p, Path.Combine(e.ProgramFiles, "WindowsApps")) || PathX.Inside(p, Path.Combine(e.ProgramFiles, "Common Files")) || (e.ProgramFilesX86 != null && PathX.Inside(p, Path.Combine(e.ProgramFilesX86, "Common Files"))))
                return "a shared Windows folder";
            if (PathX.SameOrInside(p, Path.Combine(e.ProgramData, "Microsoft")) || PathX.SameOrInside(p, Path.Combine(e.LocalAppData, "Microsoft")) || PathX.SameOrInside(p, Path.Combine(e.AppData, "Microsoft")))
            {
                // Start menu shortcuts live under ...\Microsoft\Windows\Start Menu\Programs - those (and only those) may go
                var okStart = new[] { e.UserStartMenu, e.CommonStartMenu }.Any(sm => sm != null && PathX.Inside(p, Path.Combine(sm, "Programs")));
                if (!okStart) return "a Microsoft folder";
            }
            if (PathX.SameOrInside(p, Path.Combine(e.LocalAppData, "HallowUninstall")) || PathX.SameOrInside(p, Path.Combine(e.AppData, "HallowUninstall"))) return "Hallow Uninstall's own folder";
            // a shared vendor / Windows folder right under one of the roots (Program Files\Intel, AppData\Local\Packages ...)
            if (IsSharedName(PathX.Leaf(p)) && PlaceRoots(e).Any(r => PathX.Same(PathX.Parent(p), r))) return "a shared folder";
            return null;
        }
        // a folder an app may be said to own: a full path, not Windows, not a drive or one of the shared roots
        public static bool CheckOwned(string path, EnvPaths e)
        {
            var p = PathX.Norm(path);
            if (p == null || !PathX.LooksAbsolute(p) || p.Length <= 3 || PathX.SameOrInside(p, e.Windows)) return false;
            return !Roots(e).Any(r => PathX.Same(p, r) || PathX.Inside(r, p));
        }
        static List<string> PlaceRoots(EnvPaths e) { return new[] { e.ProgramFiles, e.ProgramFilesX86, e.ProgramData, e.LocalAppData, e.AppData, e.LocalPrograms, e.LocalLow, e.Documents }.Where(x => x != null).ToList(); }
        // true when a folder between the root it's in and itself has a shared name (Program Files\Intel\X -> true for X)
        public static bool UnderShared(string path, EnvPaths e)
        {
            var p = PathX.Norm(path); if (p == null) return false;
            var root = PlaceRoots(e).Where(r => PathX.Inside(p, r)).OrderByDescending(r => r.Length).FirstOrDefault();
            for (var x = PathX.Parent(p); x != null && root != null && PathX.Inside(x, root); x = PathX.Parent(x))
                if (IsSharedName(PathX.Leaf(x))) return true;
            return false;
        }

        static readonly string[] SoftwareShared = { "Microsoft", "Classes", "Policies", "WOW6432Node", "Wow6432Node", "Windows", "RegisteredApplications", "Clients", "Intel", "Khronos", "ODBC", "Google", "Mozilla", "Wow6432", "Partner", "Description", "DefaultUserEnvironment" };
        public const string UninstallKey64 = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", UninstallKey32 = @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", UninstallKeyCU = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall";
        public static readonly string[] RunKeys = {
            @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", @"HKCU\Software\Microsoft\Windows\CurrentVersion\RunOnce",
            @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce",
            @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce" };
        // a key that may be deleted: Software\<Vendor-or-App>[\...] (not a shared one), or one Uninstall entry
        public static string CheckKey(string key)
        {
            var k = (key ?? "").TrimEnd('\\');
            if (k.IndexOfAny(new[] { '*', '?' }) >= 0) return "not a plain key";
            foreach (var u in new[] { UninstallKey64, UninstallKey32, UninstallKeyCU })
                if (k.StartsWith(u + "\\", StringComparison.OrdinalIgnoreCase) && k.IndexOf('\\', u.Length + 1) < 0 && k.Length > u.Length + 1) return null;
            string rest = null;
            if (k.StartsWith(@"HKLM\SOFTWARE\WOW6432Node\", StringComparison.OrdinalIgnoreCase)) rest = k.Substring(26);
            else if (k.StartsWith(@"HKLM\SOFTWARE\", StringComparison.OrdinalIgnoreCase)) rest = k.Substring(14);
            else if (k.StartsWith(@"HKCU\Software\", StringComparison.OrdinalIgnoreCase)) rest = k.Substring(14);
            if (rest == null || rest.Length == 0) return "outside Software";
            var first = rest.Split('\\')[0];
            if (SoftwareShared.Any(s => s.Equals(first, StringComparison.OrdinalIgnoreCase))) return "a shared Windows key";
            return null;
        }
        public static string CheckValue(string key, string name)
        {
            if (!RunKeys.Any(r => r.Equals((key ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return "only startup (Run / RunOnce) values are removed";
            if (string.IsNullOrEmpty(name)) return "not a named value";
            return null;
        }
        // a service or driver may go only when its file is outside Windows, or missing
        public static string CheckService(ServiceInfo s, EnvPaths e, IFileSystem fs)
        {
            if (s == null) return "no such service";
            var img = PathX.ImageFile(string.IsNullOrEmpty(s.ServiceDll) ? s.ImagePath : s.ServiceDll, e);
            if (img == null) return "its file can't be told";
            if (PathX.SameOrInside(img, e.Windows) && fs.FileExists(img)) return "part of Windows";
            return null;
        }
        public static string CheckTask(string path)
        {
            var p = path ?? "";
            if (!p.StartsWith("\\") || p.Length < 2) return "not a task path";
            if (p.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)) return "a Windows task";
            return null;
        }
    }

    // ---- anti-cheat drivers: never offered as orphans while their game (or a game launcher) is installed; when it's gone they
    // appear only under "Advanced", never ticked, clearly labelled.
    public class AntiCheatRule { public string Name; public string[] Services; public string[] Folders; public string GameHints; public bool Shared; }
    public static class AntiCheat
    {
        public static readonly AntiCheatRule[] Rules = {
            new AntiCheatRule { Name = "EasyAntiCheat", Services = new[] { "EasyAntiCheat", "EasyAntiCheat_EOS", "EasyAntiCheatSys" }, Folders = new[] { "EasyAntiCheat", "EasyAntiCheat_EOS" }, Shared = true },
            new AntiCheatRule { Name = "BattlEye", Services = new[] { "BEService", "BEDaisy", "BEService_*" }, Folders = new[] { "BattlEye" }, Shared = true },
            new AntiCheatRule { Name = "Riot Vanguard", Services = new[] { "vgk", "vgc" }, Folders = new[] { "Riot Vanguard" }, GameHints = @"riot|valorant|league of legends" },
            new AntiCheatRule { Name = "ACE (Anti-Cheat Expert)", Services = new[] { "ACE-BASE", "ACE-GAME", "ACE-CORE*", "AntiCheatExpert*", "ACE-SSC*" }, Folders = new[] { "AntiCheatExpert", "ACE" }, GameHints = @"delta force|arena breakout|honor of kings|naraka|wuthering|tencent|pubg|valorant", Shared = true },
            new AntiCheatRule { Name = "Denuvo Anti-Cheat", Services = new[] { "denuvo-anti-cheat", "Denuvo Anti-Cheat*" }, Folders = new[] { "Denuvo Anti-Cheat", "Denuvo" }, Shared = true },
            new AntiCheatRule { Name = "EA AntiCheat", Services = new[] { "EAAntiCheatService", "EAAntiCheat*" }, Folders = new[] { "EA AntiCheat", "EAAntiCheat" }, GameHints = @"\bea\b|electronic arts|battlefield|apex|fifa|ea sports", Shared = true },
            new AntiCheatRule { Name = "FACEIT", Services = new[] { "FACEIT", "FACEITService" }, Folders = new[] { "FACEIT AC", "FACEIT" }, GameHints = @"faceit" },
            new AntiCheatRule { Name = "PunkBuster", Services = new[] { "PnkBstrA", "PnkBstrB", "PnkBstrK" }, Folders = new[] { "PunkBuster" }, Shared = true },
            new AntiCheatRule { Name = "nProtect GameGuard", Services = new[] { "npggsvc", "GameGuard*" }, Folders = new[] { "GameGuard" }, Shared = true },
            new AntiCheatRule { Name = "XIGNCODE3", Services = new[] { "xhunter1", "xhunters*" }, Folders = new[] { "XIGNCODE", "XIGNCODE3" }, Shared = true },
            new AntiCheatRule { Name = "mhyprot (HoYoverse)", Services = new[] { "mhyprot", "mhyprot2", "mhyprot3", "HoYoKProtect" }, Folders = new string[0], GameHints = @"genshin|honkai|zenless|hoyoplay|mihoyo|hoyoverse" },
            new AntiCheatRule { Name = "ESEA", Services = new[] { "ESEADriver2", "ESEADriver3" }, Folders = new[] { "ESEA" }, GameHints = @"esea" },
            new AntiCheatRule { Name = "Javelin / Ricochet", Services = new[] { "atvi-*", "Ricochet*" }, Folders = new[] { "Ricochet" }, GameHints = @"call of duty|activision|battle\.net", Shared = true },
            new AntiCheatRule { Name = "EQU8", Services = new[] { "EQU8_HELPER*", "equ8*" }, Folders = new[] { "EQU8" }, Shared = true },
        };
        // the launchers that install games without an Uninstall entry of their own (Epic, EA app ...): while one is there, a shared
        // anti-cheat counts as "its game may still be installed"
        public const string Launchers = @"\bsteam\b|epic games launcher|\bea app\b|\borigin\b|ubisoft connect|uplay|battle\.net|gog galaxy|riot client|rockstar games launcher|xbox|amazon games|itch";

        static bool Wild(string pattern, string s) { return Regex.IsMatch(s ?? "", "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase); }
        public static AntiCheatRule ForService(string name, string display, string image)
        {
            foreach (var r in Rules)
            {
                if (r.Services.Any(p => Wild(p, name) || (display != null && Wild(p, display)))) return r;
                if (image != null && r.Folders.Any(f => f.Length >= 4 && Regex.IsMatch(image, @"\\" + Regex.Escape(f) + @"\\", RegexOptions.IgnoreCase))) return r;
            }
            return null;
        }
        public static AntiCheatRule ForFolder(string path)
        {
            var leaf = PathX.Leaf(path);
            foreach (var r in Rules) if (r.Folders.Any(f => f.Equals(leaf, StringComparison.OrdinalIgnoreCase))) return r;
            foreach (var r in Rules) if (r.Folders.Any(f => f.Length >= 4 && (path ?? "").IndexOf("\\" + f + "\\", StringComparison.OrdinalIgnoreCase) >= 0)) return r;
            return null;
        }
        // is the game (or what could hold it) still here? true = protected, never offered
        public static bool GamePresent(AntiCheatRule r, IList<InstalledApp> apps, IFileSystem fs)
        {
            if (r.GameHints != null && apps.Any(a => Regex.IsMatch(a.Name + " " + a.Publisher, r.GameHints, RegexOptions.IgnoreCase))) return true;
            if (r.Shared && apps.Any(a => Regex.IsMatch(a.Name ?? "", Launchers, RegexOptions.IgnoreCase))) return true;
            // a game folder that carries this anti-cheat (EasyAntiCheat\, BattlEye\ next to the game)
            foreach (var a in apps)
            {
                if (string.IsNullOrEmpty(a.InstallLocation)) continue;
                foreach (var f in r.Folders) if (fs.DirExists(Path.Combine(a.InstallLocation, f))) return true;
            }
            return false;
        }
    }
}
