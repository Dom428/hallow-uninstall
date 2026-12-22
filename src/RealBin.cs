// Hallow Uninstall 1.4 - the real Recycle Bin, read and put back the way Hallow Files does it: the bin's own shell folder
// (shell:RecycleBinFolder -> IShellFolder.EnumObjects; where each item was and when it was deleted from its property store), and
// putting an item back = IFileOperation.MoveItem of the bin's OWN shell item (not the raw $R file) into its original folder, under
// its original name - what Explorer does when you drag something out of the Recycle Bin, so the bin drops its $I record itself.
// Hallow never writes, moves or deletes anything inside $Recycle.Bin directly, and never empties it. Made only by RealLayers
// (never in test mode or --snap); always on an STA thread of its own.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace HallowUninstall
{
    public class RealBin : IRecycleBin
    {
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public uint pid; public PROPERTYKEY(string g, uint p) { fmtid = new Guid(g); pid = p; } }
        [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellFolder
        {
            void ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, out uint eaten, out IntPtr pidl, ref uint attrs);
            void EnumObjects(IntPtr hwnd, int flags, out IntPtr ppenum);
            void BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        }
        [ComImport, Guid("000214F2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumIDList { [PreserveSig] int Next(uint celt, out IntPtr rgelt, out uint fetched); }
        [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem2
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdn, out IntPtr name);
            void GetAttributes(uint mask, out uint attrs);
            void Compare(IShellItem psi, uint hint, out int order);
            [PreserveSig] int GetPropertyStore(int flags, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetPropertyStoreWithCreateObject(int flags, IntPtr punk, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetPropertyStoreForKeys(IntPtr keys, uint count, int flags, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetPropertyDescriptionList(ref PROPERTYKEY key, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int Update(IntPtr pbc);
            [PreserveSig] int GetProperty(ref PROPERTYKEY key, IntPtr pv);
            [PreserveSig] int GetCLSID(ref PROPERTYKEY key, out Guid clsid);
            [PreserveSig] int GetFileTime(ref PROPERTYKEY key, out long ft);
            [PreserveSig] int GetInt32(ref PROPERTYKEY key, out int v);
            [PreserveSig] int GetString(ref PROPERTYKEY key, [MarshalAs(UnmanagedType.LPWStr)] out string v);
            [PreserveSig] int GetUInt32(ref PROPERTYKEY key, out uint v);
            [PreserveSig] int GetUInt64(ref PROPERTYKEY key, out ulong v);
        }
        [DllImport("shell32.dll")] static extern int SHCreateItemWithParent(IntPtr pidlParent, IShellFolder psfParent, IntPtr pidl, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object item);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr pbc, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("shell32.dll")] static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr pidlLast);
        [DllImport("shell32.dll")] static extern void ILFree(IntPtr pidl);
        [DllImport("ole32.dll")] static extern void CoTaskMemFree(IntPtr p);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        const string Folder = "::{645FF040-5081-101B-9F08-00AA002F954E}";   // the Recycle Bin's shell folder
        static readonly Guid IID_IShellFolder = new Guid("000214E6-0000-0000-C000-000000000046"), IID_IShellItem2 = new Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93");
        static readonly PROPERTYKEY DeletedFrom = new PROPERTYKEY("9B174B33-40FF-11D2-A27E-00C04FC30871", 2), DateDeleted = new PROPERTYKEY("9B174B33-40FF-11D2-A27E-00C04FC30871", 3),
            SizeKey = new PROPERTYKEY("B725F130-47EF-101A-A5F1-02608C9EEBAC", 12);
        const uint SIGDN_NORMALDISPLAY = 0, SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000, SFGAO_FOLDER = 0x20000000, SFGAO_STREAM = 0x00400000;

        static void Release(object o) { if (o != null && Marshal.IsComObject(o)) try { Marshal.ReleaseComObject(o); } catch { } }
        static IShellFolder BinFolder()
        {
            IntPtr pidl; uint o;
            if (SHParseDisplayName(Folder, IntPtr.Zero, out pidl, 0, out o) != 0) return null;
            try
            {
                IntPtr ppv, last; var g = IID_IShellFolder;
                if (SHBindToParent(pidl, ref g, out ppv, out last) != 0) return null;
                var parent = (IShellFolder)Marshal.GetObjectForIUnknown(ppv); Marshal.Release(ppv);
                try { IntPtr f; parent.BindToObject(last, IntPtr.Zero, ref g, out f); var sf = (IShellFolder)Marshal.GetObjectForIUnknown(f); Marshal.Release(f); return sf; }
                finally { Release(parent); }
            }
            finally { ILFree(pidl); }
        }
        static string Name(IShellItem2 it, uint sigdn)
        {
            try { IntPtr p; it.GetDisplayName(sigdn, out p); try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); } }
            catch { return null; }
        }
        // every item in the bin: each(the item's IShellItem2, what it is) - return true to keep the COM object (the caller releases it)
        static void Walk(Func<object, BinItem, bool> each)
        {
            var bin = BinFolder(); if (bin == null) throw new InvalidOperationException("Windows didn't open the Recycle Bin.");
            try
            {
                IntPtr pe; bin.EnumObjects(IntPtr.Zero, 0x20 | 0x40 | 0x80, out pe);   // folders, files, hidden
                if (pe == IntPtr.Zero) return;
                var en = (IEnumIDList)Marshal.GetObjectForIUnknown(pe); Marshal.Release(pe);
                try
                {
                    IntPtr child; uint got;
                    while (en.Next(1, out child, out got) == 0 && got == 1)
                    {
                        try
                        {
                            object o; var g = IID_IShellItem2;
                            if (SHCreateItemWithParent(IntPtr.Zero, bin, child, ref g, out o) != 0 || o == null) continue;
                            var it = (IShellItem2)o; bool keep = false;
                            try
                            {
                                string from; var k = DeletedFrom; if (it.GetString(ref k, out from) != 0) from = null;
                                long ft; k = DateDeleted; if (it.GetFileTime(ref k, out ft) != 0) ft = 0;
                                ulong size; k = SizeKey; if (it.GetUInt64(ref k, out size) != 0) size = 0;
                                uint attrs = 0; try { it.GetAttributes(SFGAO_FOLDER | SFGAO_STREAM, out attrs); } catch { }
                                var leaf = Name(it, SIGDN_NORMALDISPLAY);
                                // the original name: the parsing name's leaf is the $R file; the display name is the original's (with
                                // its extension when Explorer shows them) - the item's own "deleted from" folder + that name
                                var parse = Name(it, SIGDN_DESKTOPABSOLUTEPARSING);
                                var orig = OriginalName(it, leaf);
                                if (from == null || orig == null || ft == 0) continue;
                                keep = each(o, new BinItem { Original = PathX.Norm(Path.Combine(from, orig)), Deleted = DateTime.FromFileTimeUtc(ft), Tag = parse, IsDir = (attrs & SFGAO_FOLDER) != 0 && (attrs & SFGAO_STREAM) == 0, Size = (long)size });
                            }
                            finally { if (!keep) Release(it); }
                        }
                        finally { CoTaskMemFree(child); }
                    }
                }
                finally { Release(en); }
            }
            finally { Release(bin); }
        }
        // the item's original file name: SIGDN_PARENTRELATIVEEDITING gives it with its extension (the display name may hide it)
        static string OriginalName(IShellItem2 it, string display)
        {
            var n = Name(it, 0x80031001); if (!string.IsNullOrEmpty(n)) return n;
            return string.IsNullOrEmpty(display) ? null : display;
        }

        static T OnSta<T>(Func<T> f)
        {
            T r = default(T); Exception err = null;
            var t = new Thread(() => { try { r = f(); } catch (Exception e) { err = e; } });
            t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); t.Join();
            if (err != null) throw err;
            return r;
        }
        public List<BinItem> Items() { return OnSta(() => { var l = new List<BinItem>(); Walk((o, b) => { l.Add(b); return false; }); return l; }); }

        // the bin's own item with this parsing name AND this date deleted, moved back into its original folder under its original name
        public string Restore(BinItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.Original)) return "nothing to put back";
            return OnSta(() =>
            {
                object found = null;
                Walk((o, b) =>
                {
                    if (found != null || !string.Equals(b.Tag, item.Tag, StringComparison.OrdinalIgnoreCase) || Math.Abs((b.Deleted - item.Deleted).TotalSeconds) > 2 || !PathX.Same(b.Original, item.Original)) return false;
                    found = o; return true;
                });
                if (found == null) return "it isn't in the Recycle Bin any more";
                IFileOperation op = null; IShellItem dest = null;
                try
                {
                    if (Directory.Exists(item.Original) || File.Exists(item.Original)) return "something is at its place now";
                    var parent = Path.GetDirectoryName(item.Original);
                    if (string.IsNullOrEmpty(parent)) return "it has no folder to go back to";
                    Directory.CreateDirectory(parent);   // its folder may have gone with it (an empty vendor folder)
                    var g = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                    if (SHCreateItemFromParsingName(parent, IntPtr.Zero, ref g, out dest) != 0 || dest == null) return "its folder can't be opened";
                    op = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09")));
                    op.SetOperationFlags(0x40 | 0x200 | 0x8 | 0x4);   // ALLOWUNDO | NOCONFIRMMKDIR | RENAMEONCOLLISION (never overwrites) | SILENT
                    op.MoveItem((IShellItem)found, dest, Path.GetFileName(item.Original), IntPtr.Zero);
                    var hr = op.PerformOperations();
                    if (hr != 0) return "Windows said 0x" + hr.ToString("X8");
                    if (op.GetAnyOperationsAborted()) return "stopped before it was back";
                    return null;
                }
                catch (Exception e) { return e.Message; }
                finally { Release(op); Release(dest); Release(found); }
            });
        }
    }
}
