// Hallow Uninstall - every outside thing it reads or changes goes through one of these small interfaces, so all the logic can be
// tested on a FAKE world (Fakes.cs) and the real layers (Real.cs) are only ever made outside test mode and --snap.
//   IRegistry    HKLM / HKCU keys (always the 64-bit view; 32-bit entries are read under SOFTWARE\WOW6432Node)
//   IFileSystem  folders, files, shortcuts - and the Recycle Bin (nothing is ever deleted for good)
//   IServices    services and kernel drivers (read from the registry; disable / delete / make again through the Service Control Manager)
//   ITasks       scheduled tasks (Task Scheduler COM)
//   IPackages    Store / MSIX apps (read: Get-AppxPackage, remove: Remove-AppxPackage = PackageManager.RemovePackageAsync)
//   IProcesses   the apps' own uninstallers, msiexec, reg import, a restore point; is a full-screen game running, is an app in use
//   IRecycleBin  v1.4: the Recycle Bin's own items (where they were, when they were deleted) - read, and put back; never emptied
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowUninstall
{
    public enum RegKind { String, Expand, DWord, QWord, Multi, Binary, None }
    public class RegValue
    {
        public RegKind Kind; public string Str; public long Num; public string[] Multi; public byte[] Bin;
        public static RegValue S(string s) { return new RegValue { Kind = RegKind.String, Str = s }; }
        public static RegValue X(string s) { return new RegValue { Kind = RegKind.Expand, Str = s }; }
        public static RegValue D(long n) { return new RegValue { Kind = RegKind.DWord, Num = n }; }
        public static RegValue Q(long n) { return new RegValue { Kind = RegKind.QWord, Num = n }; }
        public static RegValue M(params string[] m) { return new RegValue { Kind = RegKind.Multi, Multi = m }; }
        public static RegValue B(byte[] b) { return new RegValue { Kind = RegKind.Binary, Bin = b }; }
        public string Text
        {
            get
            {
                switch (Kind)
                {
                    case RegKind.String: case RegKind.Expand: return Str;
                    case RegKind.DWord: case RegKind.QWord: return Num.ToString();
                    case RegKind.Multi: return Multi == null ? null : string.Join(" ", Multi);
                }
                return null;
            }
        }
    }

    public interface IRegistry
    {
        bool KeyExists(string key);                // "HKLM\SOFTWARE\..." or "HKCU\Software\..."
        List<string> SubKeys(string key);          // names only; empty when missing
        List<string> ValueNames(string key);       // "" = the default value
        RegValue Get(string key, string name);     // null when missing
        void DeleteKey(string key);                // the whole tree
        void DeleteValue(string key, string name);
        void Import(string regFile);               // puts a .reg backup back
        void Set(string key, string name, RegValue v);   // v1.4: only ever a StartupApproved value (on / off at startup, as Task Manager does)
    }

    public interface IFileSystem
    {
        bool DirExists(string path);
        bool FileExists(string path);
        List<string> Dirs(string path);            // full paths; junctions and other reparse points are skipped
        List<string> Files(string path);           // full paths, this folder only
        List<string> FilesDeep(string path, string extension, int max);
        long Size(string path, int maxFiles);      // bytes, -1 = unknown
        DateTime? Created(string path);
        string ShortcutTarget(string lnk);         // null when it can't be read
        string Recycle(IList<string> paths);       // to the Recycle Bin; null = done, else what went wrong
        // v1.3: the bytes in a folder - never following a junction or other reparse point (the folder itself included), leaving out
        // the folders in skip; stop() is asked often (cancel). -1 = stopped, or it can't be told.
        long Walk(string path, IList<string> skip, Func<bool> stop);
        string ReadText(string path, int maxBytes);   // v1.3: a small text file (a Store app's manifest); null when missing or too big
        string Signer(string file);                   // v1.3: who signed it (an embedded, verified signature) - null when unsigned or can't tell
        string Company(string file);                  // v1.3: the maker its version info names (CompanyName) - null when none
        string CatalogSigner(string file);            // v1.5: who signed the Windows catalog (.cat) that vouches for it, after Windows verified it - null when none
    }

    public class ServiceInfo
    {
        public string Name, DisplayName, ImagePath, ServiceDll;
        public int Type, Start;                    // Type 1 = kernel driver, 2 = file system driver; Start 0 boot, 1 system, 2 auto, 3 manual, 4 disabled
        public bool IsDriver { get { return (Type & 0x3) != 0; } }
        public bool LoadsAtBoot { get { return Start <= 2; } }
    }
    public interface IServices
    {
        List<ServiceInfo> All();
        void Disable(string name);                 // ChangeServiceConfig(SERVICE_DISABLED)
        void Delete(string name);                  // DeleteService (gone at the next restart if it's running)
        void Create(ServiceSpec s);                // v1.7: CreateService - made, never started
    }

    public class TaskInfo { public string Path, Command, Arguments; public bool Enabled; public bool AtLogon; }   // AtLogon (v1.4): it has an "at log on" trigger
    public interface ITasks
    {
        List<TaskInfo> All();
        string Xml(string path);
        void Delete(string path);
        void SetEnabled(string path, bool on);     // v1.4: the startup manager (Task Scheduler's own Enabled - a task is never deleted there)
    }

    // v1.4: one item in the Recycle Bin, as the bin's own shell folder shows it
    public class BinItem
    {
        public string Original;                    // where it was (full path)
        public DateTime Deleted;                   // when it went to the bin (UTC)
        public string Tag;                         // the bin item's own parsing name (real: its $R path) - how it is found again
        public bool IsDir; public long Size;
    }
    public interface IRecycleBin
    {
        List<BinItem> Items();
        string Restore(BinItem item);              // back to its original path (IFileOperation move of the bin's own item); null = done
    }

    public class PackageInfo
    {
        public string Name, FullName, FamilyName, Publisher, Version, InstallLocation, SignatureKind, DisplayName;
        public bool IsFramework, IsResource, NonRemovable;
    }
    public interface IPackages
    {
        List<PackageInfo> All();
        string Remove(string fullName);            // null = done
        string Indirect(string resource);          // v1.3: "@{<package>?ms-resource://...}" -> its text (a manifest's display name); null when it can't
    }

    public class ProcSpec
    {
        public string Exe, Args;
        public bool ShellExecute;                  // the app's own uninstaller: Windows shows its own admin prompt if it needs one
        public bool Hidden;
        public int TimeoutMs = 30 * 60 * 1000;
        public List<string> WaitDirs = new List<string>();   // also wait for helpers it starts from these folders (NSIS / Inno copy themselves to %TEMP%)
    }
    public interface IProcesses
    {
        int Run(ProcSpec spec, Func<bool> stop, out string error);   // exit code; -1 + error when it didn't start
        string RestorePoint(string description);                    // null = made
        bool IsAdmin { get; }
        bool FullScreenGame { get; }                                // v1.2: a full-screen game (or anything full-screen) is running now
        List<string> RunningIn(IList<string> folders);              // v1.2: names of running programs started from these folders
        string Open(string exe, string args);                       // v1.5: start a program without waiting (a browser's own extensions page); null = started
    }

    // The folders that matter. Real: this PC's; fake: made-up but realistic strings (nothing is touched).
    public class EnvPaths
    {
        public string Windows, ProgramFiles, ProgramFilesX86, ProgramData, LocalAppData, AppData, UserProfile, Users, Public, Temp,
            UserStartMenu, CommonStartMenu, Desktop, PublicDesktop, Documents;
        public string LocalPrograms { get { return LocalAppData == null ? null : System.IO.Path.Combine(LocalAppData, "Programs"); } }
        public string LocalLow { get { return UserProfile == null ? null : System.IO.Path.Combine(UserProfile, "AppData", "LocalLow"); } }
        public static EnvPaths Real()
        {
            Func<Environment.SpecialFolder, string> f = Environment.GetFolderPath;
            var pf = Environment.GetEnvironmentVariable("ProgramW6432"); if (string.IsNullOrEmpty(pf)) pf = f(Environment.SpecialFolder.ProgramFiles);
            var up = f(Environment.SpecialFolder.UserProfile);
            return new EnvPaths
            {
                Windows = f(Environment.SpecialFolder.Windows), ProgramFiles = pf, ProgramFilesX86 = f(Environment.SpecialFolder.ProgramFilesX86),
                ProgramData = f(Environment.SpecialFolder.CommonApplicationData), LocalAppData = f(Environment.SpecialFolder.LocalApplicationData),
                AppData = f(Environment.SpecialFolder.ApplicationData), UserProfile = up, Users = System.IO.Path.GetDirectoryName(up),
                Public = Environment.GetEnvironmentVariable("PUBLIC"), Temp = System.IO.Path.GetTempPath().TrimEnd('\\'),
                UserStartMenu = f(Environment.SpecialFolder.StartMenu), CommonStartMenu = f(Environment.SpecialFolder.CommonStartMenu),
                Desktop = f(Environment.SpecialFolder.DesktopDirectory), PublicDesktop = f(Environment.SpecialFolder.CommonDesktopDirectory),
                Documents = f(Environment.SpecialFolder.MyDocuments),
            };
        }
        public static EnvPaths Fake()
        {
            return new EnvPaths
            {
                Windows = @"C:\Windows", ProgramFiles = @"C:\Program Files", ProgramFilesX86 = @"C:\Program Files (x86)", ProgramData = @"C:\ProgramData",
                LocalAppData = @"C:\Users\you\AppData\Local", AppData = @"C:\Users\you\AppData\Roaming", UserProfile = @"C:\Users\you", Users = @"C:\Users",
                Public = @"C:\Users\Public", Temp = @"C:\Users\you\AppData\Local\Temp",
                UserStartMenu = @"C:\Users\you\AppData\Roaming\Microsoft\Windows\Start Menu", CommonStartMenu = @"C:\ProgramData\Microsoft\Windows\Start Menu",
                Desktop = @"C:\Users\you\Desktop", PublicDesktop = @"C:\Users\Public\Desktop", Documents = @"C:\Users\you\Documents",
            };
        }
        // %VAR% expansion against these folders (so fakes expand to fake places)
        public string Expand(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('%') < 0) return s;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "SystemRoot", Windows }, { "windir", Windows }, { "ProgramFiles", ProgramFiles }, { "ProgramW6432", ProgramFiles }, { "ProgramFiles(x86)", ProgramFilesX86 },
                { "ProgramData", ProgramData }, { "ALLUSERSPROFILE", ProgramData }, { "LOCALAPPDATA", LocalAppData }, { "APPDATA", AppData }, { "USERPROFILE", UserProfile },
                { "PUBLIC", Public }, { "TEMP", Temp }, { "TMP", Temp }, { "CommonProgramFiles", ProgramFiles == null ? null : ProgramFiles + @"\Common Files" },
                { "CommonProgramFiles(x86)", ProgramFilesX86 == null ? null : ProgramFilesX86 + @"\Common Files" }, { "SystemDrive", Windows == null ? "C:" : Windows.Substring(0, 2) },
            };
            return System.Text.RegularExpressions.Regex.Replace(s, "%([^%]+)%", m => { string v; return map.TryGetValue(m.Groups[1].Value, out v) && v != null ? v : m.Value; });
        }
    }

    public class Layers
    {
        public IRegistry Reg; public IFileSystem Fs; public IServices Svc; public ITasks Tasks; public IPackages Pkgs; public IProcesses Proc; public EnvPaths Env;
        public IRecycleBin Bin;   // v1.4
        public IAdb Adb;          // v1.6: an Android phone over USB
        public System.Func<string, WatchRecord> Watched;   // v1.6: what a watched install noted for an app (its Uninstall key), or null
        public bool IsFake;
    }
}
