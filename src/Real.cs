// Hallow Uninstall - the real layers (this PC). Made only outside test mode and --snap (Make() refuses otherwise). Reading is
// done here by the app as you; every change (delete / disable / recycle) is only called by the Executor for a step you ticked.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace HallowUninstall
{
    public static class RealLayers
    {
        public static Layers Make()
        {
            if (Paths.TestMode || Snap.On) throw new InvalidOperationException("Real layers are never used in test mode or --snap.");
            return new Layers { Reg = new RealRegistry(), Fs = new RealFs(), Svc = new RealServices(), Tasks = new RealTasks(), Pkgs = new RealPackages(), Proc = new RealProcesses(), Env = EnvPaths.Real(), Bin = new RealBin(), Adb = new RealAdb() };
        }
    }

    public class RealRegistry : IRegistry
    {
        static RegistryKey Open(string key, bool write)
        {
            var k = (key ?? "").TrimEnd('\\'); RegistryHive h; string rest;
            if (k.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) || k.Equals("HKLM", StringComparison.OrdinalIgnoreCase)) h = RegistryHive.LocalMachine;
            else if (k.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase) || k.Equals("HKCU", StringComparison.OrdinalIgnoreCase)) h = RegistryHive.CurrentUser;
            else return null;
            rest = k.Length > 5 ? k.Substring(5) : "";
            var b = RegistryKey.OpenBaseKey(h, RegistryView.Registry64);
            if (rest.Length == 0) return b;
            try { return b.OpenSubKey(rest, write); } finally { b.Dispose(); }
        }
        public bool KeyExists(string key) { try { using (var k = Open(key, false)) return k != null; } catch { return false; } }
        public List<string> SubKeys(string key) { try { using (var k = Open(key, false)) return k == null ? new List<string>() : k.GetSubKeyNames().ToList(); } catch { return new List<string>(); } }
        public List<string> ValueNames(string key) { try { using (var k = Open(key, false)) return k == null ? new List<string>() : k.GetValueNames().ToList(); } catch { return new List<string>(); } }
        public RegValue Get(string key, string name)
        {
            try
            {
                using (var k = Open(key, false))
                {
                    if (k == null) return null;
                    var o = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); if (o == null) return null;
                    switch (k.GetValueKind(name))
                    {
                        case RegistryValueKind.String: return RegValue.S((string)o);
                        case RegistryValueKind.ExpandString: return RegValue.X((string)o);
                        case RegistryValueKind.DWord: return RegValue.D((uint)(int)o);
                        case RegistryValueKind.QWord: return RegValue.Q((long)o);
                        case RegistryValueKind.MultiString: return RegValue.M((string[])o);
                        case RegistryValueKind.Binary: return RegValue.B((byte[])o);
                        default: return new RegValue { Kind = RegKind.None, Bin = o as byte[] ?? new byte[0] };
                    }
                }
            }
            catch { return null; }
        }
        public void DeleteKey(string key)
        {
            var k = key.TrimEnd('\\'); var parent = k.Substring(0, k.LastIndexOf('\\')); var leaf = k.Substring(k.LastIndexOf('\\') + 1);
            using (var p = Open(parent, true)) { if (p == null) throw new InvalidOperationException("parent key missing"); p.DeleteSubKeyTree(leaf, false); }
        }
        public void DeleteValue(string key, string name) { using (var k = Open(key, true)) { if (k == null) throw new InvalidOperationException("key missing"); k.DeleteValue(name, false); } }
        public void Import(string regFile)
        {
            string err; var code = new RealProcesses().Run(new ProcSpec { Exe = "reg.exe", Args = "import \"" + regFile + "\"", Hidden = true, TimeoutMs = 60000 }, null, out err);
            if (code != 0) throw new InvalidOperationException(err ?? "reg import failed");
        }
        // v1.4: the startup manager's StartupApproved values (the key is made if Windows hasn't yet)
        public void Set(string key, string name, RegValue v)
        {
            var k = (key ?? "").TrimEnd('\\'); RegistryHive h;
            if (k.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase)) h = RegistryHive.LocalMachine;
            else if (k.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase)) h = RegistryHive.CurrentUser;
            else throw new InvalidOperationException("not HKLM or HKCU");
            using (var b = RegistryKey.OpenBaseKey(h, RegistryView.Registry64))
            using (var sub = b.CreateSubKey(k.Substring(5), true))
            {
                if (sub == null) throw new InvalidOperationException("the key can't be opened");
                switch (v.Kind)
                {
                    case RegKind.Binary: sub.SetValue(name, v.Bin ?? new byte[0], RegistryValueKind.Binary); break;
                    case RegKind.DWord: sub.SetValue(name, unchecked((int)v.Num), RegistryValueKind.DWord); break;
                    case RegKind.Expand: sub.SetValue(name, v.Str ?? "", RegistryValueKind.ExpandString); break;
                    default: sub.SetValue(name, v.Str ?? "", RegistryValueKind.String); break;
                }
            }
        }
    }

    public class RealFs : IFileSystem
    {
        public bool DirExists(string path) { return Directory.Exists(path); }
        public bool FileExists(string path) { return File.Exists(path); }
        public List<string> Dirs(string path)
        {
            var l = new List<string>();
            try { foreach (var d in new DirectoryInfo(path).EnumerateDirectories()) { try { if ((d.Attributes & FileAttributes.ReparsePoint) == 0) l.Add(d.FullName); } catch { } } } catch { }
            return l;
        }
        public List<string> Files(string path) { try { return Directory.EnumerateFiles(path).ToList(); } catch { return new List<string>(); } }
        public List<string> FilesDeep(string path, string ext, int max)
        {
            var l = new List<string>(); var stack = new Stack<string>(); stack.Push(path);
            while (stack.Count > 0 && l.Count < max)
            {
                var d = stack.Pop();
                try { l.AddRange(Directory.EnumerateFiles(d, "*" + ext)); } catch { }
                foreach (var s in Dirs(d)) stack.Push(s);
            }
            return l.Take(max).ToList();
        }
        public long Size(string path, int maxFiles)
        {
            try
            {
                if (File.Exists(path)) return new FileInfo(path).Length;
                long total = 0; int n = 0; var stack = new Stack<DirectoryInfo>(); stack.Push(new DirectoryInfo(path));
                while (stack.Count > 0)
                {
                    var d = stack.Pop();
                    try { foreach (var f in d.EnumerateFiles()) { total += f.Length; if (++n > maxFiles) return -1; } } catch { }
                    try { foreach (var s in d.EnumerateDirectories()) if ((s.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(s); } catch { }
                }
                return total;
            }
            catch { return -1; }
        }
        // v1.3: a folder's size for apps that don't say theirs. Never follows a junction / symlink / other reparse point (not even when
        // the folder itself is one), leaves out the skip folders (another app living inside), asks stop() every few files.
        public long Walk(string path, IList<string> skip, Func<bool> stop)
        {
            try
            {
                var root = new DirectoryInfo(path);
                if (!root.Exists || (root.Attributes & FileAttributes.ReparsePoint) != 0) return -1;
                try { root.EnumerateFileSystemInfos().Any(); } catch { return -1; }   // can't look inside: unknown, not 0
                long total = 0; int n = 0; var stack = new Stack<DirectoryInfo>(); stack.Push(root);
                while (stack.Count > 0)
                {
                    if (stop != null && stop()) return -1;
                    var d = stack.Pop();
                    try
                    {
                        foreach (var f in d.EnumerateFiles())
                        {
                            if ((++n & 255) == 0 && stop != null && stop()) return -1;
                            if (n > 3000000) return -1;   // not a folder an app owns
                            try { if ((f.Attributes & FileAttributes.ReparsePoint) == 0) total += f.Length; } catch { }
                        }
                    }
                    catch { }
                    try
                    {
                        foreach (var s in d.EnumerateDirectories())
                        {
                            try
                            {
                                if ((s.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                                if (skip != null && skip.Any(x => PathX.Same(s.FullName, x))) continue;
                                stack.Push(s);
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                return total;
            }
            catch { return -1; }
        }
        public string ReadText(string path, int maxBytes)
        {
            try { var f = new FileInfo(path); if (!f.Exists || f.Length > maxBytes) return null; using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s, true)) return r.ReadToEnd(); }
            catch { return null; }
        }
        // v1.3: the signer of a file's own (embedded) Authenticode signature, after Windows verified it - offline (cached revocation
        // data only, no download), no UI. Catalog-signed or unsigned files: null (Hallow then doesn't claim anything).
        public string Signer(string file)
        {
            try
            {
                if (!File.Exists(file) || Trust.Verify(file) != 0) return null;
                var c = new System.Security.Cryptography.X509Certificates.X509Certificate2(System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(file));
                var cn = c.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false);
                if (cn != null && cn.IndexOf("Hardware Compatibility", StringComparison.OrdinalIgnoreCase) >= 0) return cn;   // Microsoft signed it for its maker
                return Trust.Org(c.Subject) ?? cn;
            }
            catch { return null; }
        }
        // v1.5: a file with no signature of its own (most drivers): the Windows catalog (.cat) whose hash list holds it, the catalog verified
        // by Windows (offline, no UI), then its signer - as Signer() names one. Read only. null when no catalog vouches for it.
        readonly Dictionary<string, string> catSigners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string CatalogSigner(string file)
        {
            try
            {
                if (!File.Exists(file)) return null;
                var cat = Catalog.Of(file); if (cat == null || !File.Exists(cat)) return null;
                string s; lock (catSigners) if (catSigners.TryGetValue(cat, out s)) return s;
                s = null;
                if (Trust.Verify(cat) == 0)
                {
                    var cms = new System.Security.Cryptography.Pkcs.SignedCms(); cms.Decode(File.ReadAllBytes(cat));
                    var c = cms.SignerInfos.Count > 0 ? cms.SignerInfos[0].Certificate : null;
                    if (c != null)
                    {
                        var cn = c.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false);
                        s = cn != null && cn.IndexOf("Hardware Compatibility", StringComparison.OrdinalIgnoreCase) >= 0 ? cn : Trust.Org(c.Subject) ?? cn;
                    }
                }
                lock (catSigners) catSigners[cat] = s;
                return s;
            }
            catch { return null; }
        }
        public string Company(string file)
        {
            try { var v = FileVersionInfo.GetVersionInfo(file).CompanyName; return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); } catch { return null; }
        }
        public DateTime? Created(string path) { try { return Directory.Exists(path) ? Directory.GetCreationTime(path) : File.Exists(path) ? File.GetCreationTime(path) : (DateTime?)null; } catch { return null; } }
        public string ShortcutTarget(string lnk)
        {
            object sh = null, sc = null;
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell"); sh = Activator.CreateInstance(t);
                sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnk });   // reads only (nothing is saved)
                var target = sc.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                return string.IsNullOrEmpty(target) ? null : target;
            }
            catch { return null; }
            finally { if (sc != null) Marshal.ReleaseComObject(sc); if (sh != null) Marshal.ReleaseComObject(sh); }
        }
        // IFileOperation delete with "recycle" + "warn before anything would be destroyed for good" (on an STA thread)
        public string Recycle(IList<string> paths)
        {
            string err = null;
            var t = new Thread(() =>
            {
                IFileOperation op = null; var held = new List<object>();
                try
                {
                    op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09")));
                    op.SetOperationFlags(0x40 | 0x10 | 0x4000 | 0x200 | 0x80000);   // ALLOWUNDO | NOCONFIRMATION | WANTNUKEWARNING | NOCONFIRMMKDIR | FOFX_RECYCLEONDELETE
                    foreach (var p in paths)
                    {
                        IShellItem it; var g = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                        if (SHCreateItemFromParsingName(p, IntPtr.Zero, ref g, out it) != 0 || it == null) continue;
                        held.Add(it); op.DeleteItem(it, IntPtr.Zero);
                    }
                    var hr = op.PerformOperations();
                    if (hr != 0) err = "Windows said 0x" + hr.ToString("X8");
                    else if (op.GetAnyOperationsAborted()) err = "Stopped before everything went to the Recycle Bin.";
                }
                catch (Exception e) { err = e.Message; }
                finally { foreach (var h in held) Marshal.ReleaseComObject(h); if (op != null) Marshal.ReleaseComObject(op); }
            });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); t.Join();
            return err;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
    }

    // v1.3: WinVerifyTrust for one file's embedded signature (read only: no UI, no revocation download)
    // v1.5: which Windows catalog vouches for a file (CryptCATAdmin: the file's hash looked up in the system's catalog database). Read only.
    public static class Catalog
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct CatalogInfo { public uint cbStruct; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string wszCatalogFile; }
        [DllImport("wintrust.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CryptCATAdminAcquireContext2(out IntPtr admin, IntPtr subsystem, string hashAlgorithm, IntPtr strongHashPolicy, uint flags);
        [DllImport("wintrust.dll", SetLastError = true)] static extern bool CryptCATAdminAcquireContext(out IntPtr admin, IntPtr subsystem, uint flags);
        [DllImport("wintrust.dll", SetLastError = true)] static extern bool CryptCATAdminCalcHashFromFileHandle2(IntPtr admin, IntPtr file, ref uint cbHash, byte[] hash, uint flags);
        [DllImport("wintrust.dll", SetLastError = true)] static extern IntPtr CryptCATAdminEnumCatalogFromHash(IntPtr admin, byte[] hash, uint cbHash, uint flags, IntPtr prevCatInfo);
        [DllImport("wintrust.dll", SetLastError = true)] static extern bool CryptCATCatalogInfoFromContext(IntPtr catInfo, ref CatalogInfo info, uint flags);
        [DllImport("wintrust.dll")] static extern bool CryptCATAdminReleaseCatalogContext(IntPtr admin, IntPtr catInfo, uint flags);
        [DllImport("wintrust.dll")] static extern bool CryptCATAdminReleaseContext(IntPtr admin, uint flags);
        public static string Of(string file)
        {
            foreach (var alg in new[] { "SHA256", null })   // Windows 8+ catalogs use SHA-256; older ones SHA-1
            {
                IntPtr admin;
                bool ok; try { ok = alg != null ? CryptCATAdminAcquireContext2(out admin, IntPtr.Zero, alg, IntPtr.Zero, 0) : CryptCATAdminAcquireContext(out admin, IntPtr.Zero, 0); } catch { continue; }
                if (!ok) continue;
                try
                {
                    using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        var h = fs.SafeFileHandle.DangerousGetHandle(); uint n = 0;
                        CryptCATAdminCalcHashFromFileHandle2(admin, h, ref n, null, 0);
                        if (n == 0 || n > 512) continue;
                        var hash = new byte[n];
                        if (!CryptCATAdminCalcHashFromFileHandle2(admin, h, ref n, hash, 0)) continue;
                        var ci = CryptCATAdminEnumCatalogFromHash(admin, hash, n, 0, IntPtr.Zero);
                        if (ci == IntPtr.Zero) continue;
                        try { var info = new CatalogInfo { cbStruct = (uint)Marshal.SizeOf(typeof(CatalogInfo)) }; if (CryptCATCatalogInfoFromContext(ci, ref info, 0) && !string.IsNullOrEmpty(info.wszCatalogFile)) return info.wszCatalogFile; }
                        finally { CryptCATAdminReleaseCatalogContext(admin, ci, 0); }
                    }
                }
                catch { }
                finally { CryptCATAdminReleaseContext(admin, 0); }
            }
            return null;
        }
    }

    public static class Trust
    {
        [StructLayout(LayoutKind.Sequential)]
        struct FileInfo { public uint cbStruct; public IntPtr pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }
        [StructLayout(LayoutKind.Sequential)]
        struct Data
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData, pSIPClientData; public uint dwUIChoice, fdwRevocationChecks, dwUnionChoice;
            public IntPtr pFile; public uint dwStateAction; public IntPtr hWVTStateData, pwszURLReference; public uint dwProvFlags, dwUIContext; public IntPtr pSignatureSettings;
        }
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)] static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref Data data);
        // 0 = signed and trusted
        public static int Verify(string file)
        {
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");   // WINTRUST_ACTION_GENERIC_VERIFY_V2
            var path = Marshal.StringToHGlobalUni(file); var fi = IntPtr.Zero;
            try
            {
                var info = new FileInfo { cbStruct = (uint)Marshal.SizeOf(typeof(FileInfo)), pcwszFilePath = path };
                fi = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo))); Marshal.StructureToPtr(info, fi, false);
                // WTD_UI_NONE, WTD_REVOKE_NONE, WTD_CHOICE_FILE, WTD_STATEACTION_IGNORE, WTD_CACHE_ONLY_URL_RETRIEVAL
                var d = new Data { cbStruct = (uint)Marshal.SizeOf(typeof(Data)), dwUIChoice = 2, fdwRevocationChecks = 0, dwUnionChoice = 1, pFile = fi, dwStateAction = 0, dwProvFlags = 0x1000 };
                return WinVerifyTrust(new IntPtr(-1), ref action, ref d);   // INVALID_HANDLE_VALUE: no UI at all
            }
            finally { Marshal.FreeHGlobal(path); if (fi != IntPtr.Zero) Marshal.FreeHGlobal(fi); }
        }
        // "CN=X, O="Vendor, Inc.", L=..." -> Vendor, Inc.
        public static string Org(string subject)
        {
            var m = Regex.Match(subject ?? "", "(?:^|,\\s*)O=(\"(?:[^\"]|\"\")*\"|[^,]+)");
            if (!m.Success) return null;
            var v = m.Groups[1].Value.Trim(); if (v.StartsWith("\"")) v = v.Substring(1, v.Length - 2).Replace("\"\"", "\"");
            return v.Length == 0 ? null : v;
        }
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
        void GetParent(out IShellItem ppsi);
        void GetDisplayName(uint sigdn, out IntPtr name);
        void GetAttributes(uint mask, out uint attrs);
        void Compare(IShellItem psi, uint hint, out int order);
    }
    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFileOperation
    {
        uint Advise(IntPtr sink);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string msg);
        void SetProgressDialog(IntPtr dlg);
        void SetProperties(IntPtr props);
        void SetOwnerWindow(IntPtr hwnd);
        void ApplyPropertiesToItem(IShellItem item);
        void ApplyPropertiesToItems(IntPtr items);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IntPtr sink);
        void RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        void MoveItem(IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string newName, IntPtr sink);
        void MoveItems(IntPtr items, IShellItem dest);
        void CopyItem(IShellItem item, IShellItem dest, [MarshalAs(UnmanagedType.LPWStr)] string copyName, IntPtr sink);
        void CopyItems(IntPtr items, IShellItem dest);
        void DeleteItem(IShellItem item, IntPtr sink);
        void DeleteItems(IntPtr items);
        void NewItem(IShellItem destFolder, uint attrs, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IntPtr sink);
        [PreserveSig] int PerformOperations();
        [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
    }

    public class RealServices : IServices
    {
        const string Root = @"HKLM\SYSTEM\CurrentControlSet\Services";
        public List<ServiceInfo> All()
        {
            var reg = new RealRegistry(); var l = new List<ServiceInfo>();
            foreach (var n in reg.SubKeys(Root))
            {
                var k = Root + "\\" + n; var type = reg.Get(k, "Type"); if (type == null || type.Kind != RegKind.DWord) continue;
                var start = reg.Get(k, "Start"); var img = reg.Get(k, "ImagePath"); var dn = reg.Get(k, "DisplayName"); var dll = reg.Get(k + @"\Parameters", "ServiceDll");
                l.Add(new ServiceInfo { Name = n, Type = (int)type.Num, Start = start == null ? 3 : (int)start.Num, ImagePath = img == null ? null : img.Text,
                    DisplayName = dn == null || (dn.Text ?? "").StartsWith("@") ? null : dn.Text, ServiceDll = dll == null ? null : dll.Text });
            }
            return l;
        }
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManager(string machine, string db, uint access);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenService(IntPtr scm, string name, uint access);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool ChangeServiceConfig(IntPtr svc, uint type, uint start, uint error, string path, string group, IntPtr tag, string deps, string user, string pwd, string display);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool DeleteService(IntPtr svc);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
        static void With(string name, uint access, Func<IntPtr, bool> f)
        {
            var scm = OpenSCManager(null, null, 0x1); if (scm == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                var s = OpenService(scm, name, access); if (s == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                try { if (!f(s)) throw new System.ComponentModel.Win32Exception(); } finally { CloseServiceHandle(s); }
            }
            finally { CloseServiceHandle(scm); }
        }
        const uint NoChange = 0xFFFFFFFF;
        public void Disable(string name) { With(name, 0x2, s => ChangeServiceConfig(s, NoChange, 4, NoChange, null, null, IntPtr.Zero, null, null, null, null)); }
        public void Delete(string name) { With(name, 0x10000, s => DeleteService(s)); }
        // v1.7: a deleted service made again from its backup. Asks for no right on it (so it couldn't even start it) and starts nothing.
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr CreateService(IntPtr scm, string name, string display, uint access, uint type, uint start, uint error, string path, string group, IntPtr tag, byte[] deps, string account, string pwd);
        public void Create(ServiceSpec s)
        {
            var deps = s.DependsOn.Length == 0 ? null : Encoding.Unicode.GetBytes(string.Join("\0", s.DependsOn) + "\0\0");
            var scm = OpenSCManager(null, null, 0x3); if (scm == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();   // SC_MANAGER_CONNECT | SC_MANAGER_CREATE_SERVICE
            try
            {
                var h = CreateService(scm, s.Name, s.DisplayName, 0, (uint)s.Type, (uint)s.Start, (uint)s.ErrorControl, s.ImagePath, s.Group, IntPtr.Zero, deps, s.Account, null);
                if (h == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(); CloseServiceHandle(h);
            }
            finally { CloseServiceHandle(scm); }
        }
    }

    public class RealTasks : ITasks
    {
        static dynamic Service() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")); s.Connect(); return s; }
        public List<TaskInfo> All()
        {
            var l = new List<TaskInfo>();
            try { dynamic s = Service(); Walk(s.GetFolder("\\"), l, 0); } catch { }
            return l;
        }
        static void Walk(dynamic folder, List<TaskInfo> l, int depth)
        {
            if (depth > 12) return;
            try
            {
                foreach (dynamic t in folder.GetTasks(1))
                {
                    try
                    {
                        string cmd = null, args = null; bool logon = false;
                        dynamic def = t.Definition;
                        foreach (dynamic a in def.Actions) { if ((int)a.Type == 0) { cmd = a.Path; args = a.Arguments; break; } }
                        try { foreach (dynamic tr in def.Triggers) { if ((int)tr.Type == 9) { logon = true; break; } } } catch { }   // TASK_TRIGGER_LOGON (v1.4)
                        l.Add(new TaskInfo { Path = t.Path, Command = cmd, Arguments = args, Enabled = t.Enabled, AtLogon = logon });
                    }
                    catch { }
                }
            }
            catch { }
            try { foreach (dynamic f in folder.GetFolders(0)) Walk(f, l, depth + 1); } catch { }
        }
        static void Split(string path, out string folder, out string name) { var i = path.LastIndexOf('\\'); folder = i <= 0 ? "\\" : path.Substring(0, i); name = path.Substring(i + 1); }
        public string Xml(string path) { try { string f, n; Split(path, out f, out n); dynamic s = Service(); return s.GetFolder(f).GetTask(n).Xml; } catch { return null; } }
        public void Delete(string path) { string f, n; Split(path, out f, out n); dynamic s = Service(); s.GetFolder(f).DeleteTask(n, 0); }
        // v1.4: IRegisteredTask.Enabled - what Task Scheduler's own Enable / Disable does (the task and its XML stay)
        public void SetEnabled(string path, bool on) { string f, n; Split(path, out f, out n); dynamic s = Service(); dynamic t = s.GetFolder(f).GetTask(n); t.Enabled = on; }
    }

    public class RealPackages : IPackages
    {
        static string Ps(string script, int timeoutMs)
        {
            var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding=[Text.Encoding]::UTF8; " + script));
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + enc) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            using (var p = Process.Start(psi))
            {
                var outTask = p.StandardOutput.ReadToEndAsync(); p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return null; }
                return outTask.Result;
            }
        }
        public List<PackageInfo> All()
        {
            var json = Ps("Get-AppxPackage | Select-Object Name,PackageFullName,PackageFamilyName,Publisher,@{n='Ver';e={\"$($_.Version)\"}},InstallLocation,IsFramework,IsResourcePackage,NonRemovable,@{n='Sig';e={\"$($_.SignatureKind)\"}} | ConvertTo-Json -Compress -Depth 2", 60000);
            return Parse(json);
        }
        public static List<PackageInfo> Parse(string json)
        {
            var l = new List<PackageInfo>();
            if (string.IsNullOrWhiteSpace(json)) return l;
            var o = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 }.DeserializeObject(json.Trim());
            var arr = o as object[]; if (arr == null && o is Dictionary<string, object>) arr = new[] { o };
            if (arr == null) return l;
            foreach (var x in arr.OfType<Dictionary<string, object>>())
            {
                Func<string, string> s = k => { object v; return x.TryGetValue(k, out v) && v != null ? v.ToString() : null; };
                Func<string, bool> b = k => { object v; return x.TryGetValue(k, out v) && v is bool && (bool)v; };
                l.Add(new PackageInfo { Name = s("Name"), FullName = s("PackageFullName"), FamilyName = s("PackageFamilyName"), Publisher = s("Publisher"), Version = s("Ver") ?? s("Version"),
                    InstallLocation = s("InstallLocation"), IsFramework = b("IsFramework"), IsResource = b("IsResourcePackage"), NonRemovable = b("NonRemovable"), SignatureKind = s("Sig") });
            }
            return l;
        }
        public string Remove(string fullName)
        {
            if (string.IsNullOrEmpty(fullName) || !Regex.IsMatch(fullName, @"^[A-Za-z0-9._~\-]+$")) return "not a package name";
            var r = Ps("try { Remove-AppxPackage -Package '" + fullName + "' -ErrorAction Stop; 'ok' } catch { 'error ' + $_.Exception.Message }", 10 * 60000);
            if (r == null) return "it took too long";
            r = r.Trim(); return r == "ok" ? null : r.StartsWith("error ") ? r.Substring(6) : r;
        }
        // v1.3: a manifest's "ms-resource:" name -> the text Windows shows (SHLoadIndirectString; reads the package's resources only)
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, StringBuilder buf, int size, IntPtr reserved);
        public string Indirect(string resource)
        {
            try { var sb = new StringBuilder(1024); return SHLoadIndirectString(resource, sb, sb.Capacity, IntPtr.Zero) == 0 && sb.Length > 0 ? sb.ToString() : null; }
            catch { return null; }
        }
    }

    public class RealProcesses : IProcesses
    {
        public bool IsAdmin { get { try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { return false; } } }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder buf, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static string ImageOf(int pid)
        {
            var h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;   // PROCESS_QUERY_LIMITED_INFORMATION (works on elevated ones too)
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; } finally { CloseHandle(h); }
        }
        public int Run(ProcSpec spec, Func<bool> stop, out string error)
        {
            error = null; Process p;
            var started = DateTime.Now.AddSeconds(-2);
            try
            {
                var psi = new ProcessStartInfo(spec.Exe, spec.Args ?? "") { UseShellExecute = spec.ShellExecute };
                if (spec.Hidden) { psi.CreateNoWindow = true; psi.WindowStyle = ProcessWindowStyle.Hidden; }
                try { psi.WorkingDirectory = Path.GetDirectoryName(spec.Exe) ?? ""; if (!Directory.Exists(psi.WorkingDirectory)) psi.WorkingDirectory = ""; } catch { }
                p = Process.Start(psi);
                if (p == null) { error = "it didn't start"; return -1; }
            }
            catch (System.ComponentModel.Win32Exception e) { error = e.NativeErrorCode == 1223 ? "the admin prompt was cancelled" : e.Message; return -1; }
            catch (Exception e) { error = e.Message; return -1; }
            var until = DateTime.Now.AddMilliseconds(spec.TimeoutMs);
            while (!p.WaitForExit(250)) { if ((stop != null && stop()) || DateTime.Now > until) { error = "stopped waiting"; return -2; } }
            int code = p.ExitCode;
            // NSIS / Inno uninstallers copy themselves to %TEMP% and exit at once: wait for anything started since from those folders
            if (spec.WaitDirs != null && spec.WaitDirs.Count > 0)
            {
                Thread.Sleep(600);
                while (DateTime.Now < until && !(stop != null && stop()))
                {
                    bool any = false;
                    foreach (var x in Process.GetProcesses())
                    {
                        try
                        {
                            if (x.Id == Process.GetCurrentProcess().Id) continue;
                            DateTime st; try { st = x.StartTime; } catch { st = DateTime.Now; }
                            if (st < started) continue;
                            var img = ImageOf(x.Id); if (img == null) continue;
                            if (spec.WaitDirs.Any(d => PathX.Inside(img, d))) { any = true; break; }
                        }
                        catch { }
                        finally { x.Dispose(); }
                    }
                    if (!any) break;
                    Thread.Sleep(700);
                }
            }
            return code;
        }
        // v1.2: Windows' own "is the user busy" state - a full-screen D3D game, another full-screen app, or presentation mode
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        public bool FullScreenGame
        {
            get { try { int s; return SHQueryUserNotificationState(out s) == 0 && (s == 2 || s == 3 || s == 4); } catch { return false; } }   // QUNS_BUSY, QUNS_RUNNING_D3D_FULL_SCREEN, QUNS_PRESENTATION_MODE
        }
        // v1.2: running programs whose exe is in one of these folders (names only)
        public List<string> RunningIn(IList<string> folders)
        {
            var l = new List<string>();
            if (folders == null || folders.Count == 0) return l;
            foreach (var x in Process.GetProcesses())
            {
                try
                {
                    var img = ImageOf(x.Id); if (img == null) continue;
                    if (folders.Any(d => PathX.Inside(img, d)) && !l.Contains(Path.GetFileName(img), StringComparer.OrdinalIgnoreCase)) l.Add(Path.GetFileName(img));
                }
                catch { }
                finally { x.Dispose(); }
            }
            return l;
        }
        // v1.5: a browser opened at its own extensions page (started, not waited for)
        public string Open(string exe, string args)
        {
            try { var p = Process.Start(new ProcessStartInfo(exe, args ?? "") { UseShellExecute = true }); if (p != null) p.Dispose(); return null; }
            catch (Exception e) { return e.Message; }
        }
        public string RestorePoint(string description)
        {
            var d = Regex.Replace(description ?? "Hallow Uninstall", "[^A-Za-z0-9 ._:()-]", "");
            string err;
            var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes("Checkpoint-Computer -Description '" + d + "' -RestorePointType APPLICATION_UNINSTALL -ErrorAction Stop"));
            var code = Run(new ProcSpec { Exe = "powershell.exe", Args = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + enc, Hidden = true, TimeoutMs = 5 * 60000 }, null, out err);
            return code == 0 ? null : (err ?? "Windows didn't make a restore point (System Protection may be off, or one was made in the last 24 hours).");
        }
    }

    // ---- running an app's own uninstaller (or msiexec / Remove-AppxPackage)
    public static class AppUninstaller
    {
        public static ProcSpec Spec(InstalledApp a, bool silent, EnvPaths env)
        {
            if (a.IsMsi && a.ProductCode != null)
                return new ProcSpec { Exe = Path.Combine(env.Windows, "System32", "msiexec.exe"), Args = "/x " + a.ProductCode + (silent ? " /qb /norestart" : ""), ShellExecute = true };
            var cmd = silent && !string.IsNullOrWhiteSpace(a.QuietUninstallString) ? a.QuietUninstallString : a.UninstallString;
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            string exe, args; PathX.SplitCommand(env.Expand(cmd), out exe, out args);
            if (exe == null) return null;
            var s = new ProcSpec { Exe = exe, Args = args, ShellExecute = true };
            if (env.Temp != null) s.WaitDirs.Add(env.Temp);
            s.WaitDirs.AddRange(a.Folders(env));
            return s;
        }
        // null = the uninstaller ran (whether it removed everything is checked after)
        public static string Run(Layers l, InstalledApp a, bool silent, Func<bool> stop) { int code; return Run(l, a, silent, stop, out code); }
        // v1.2: also its exit code (-1 = didn't start, -2 = you stopped waiting; 3010 / 1641 = restart needed) for bulk's explanations
        public static string Run(Layers l, InstalledApp a, bool silent, Func<bool> stop, out int code)
        {
            code = 0;
            if (a.IsStore) { var e = l.Pkgs.Remove(a.PackageFullName); code = e == null ? 0 : 1; return e; }
            var spec = Spec(a, silent, l.Env); if (spec == null) { code = -1; return "It has no uninstaller."; }
            string err; code = l.Proc.Run(spec, stop, out err);
            if (code == -1) return "The uninstaller didn't start: " + err;
            if (code == -2) return null;   // you stopped waiting
            if (code == 1602) return "The uninstall was cancelled.";
            return null;
        }
        public static bool StillInstalled(Layers l, InstalledApp a)
        {
            if (a.IsStore) return l.Pkgs.All().Any(p => p.FullName == a.PackageFullName);
            if (!l.Reg.KeyExists(a.Id)) return false;
            var root = a.Id.Substring(0, a.Id.LastIndexOf('\\'));
            return Inventory.Read(l.Reg, a.Id, a.Id.Substring(root.Length + 1), a.Source) != null;
        }
    }
}
