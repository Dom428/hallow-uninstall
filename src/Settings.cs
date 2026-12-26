// Hallow Uninstall - where things live, and the few settings it keeps.
//   %APPDATA%\HallowUninstall        settings.json, status.json (counts only), crashes\
//   %LOCALAPPDATA%\HallowUninstall   backups\ (.reg exports made before anything is deleted), history.json, plans\ (the lists the
//                                    elevated helper is given), sizes.json (v1.3: measured folder sizes, this PC only)
// Test mode: HALLOW_UNINSTALL_TESTDIR = a folder; everything goes there and only FAKE layers are ever used (no registry, disk,
// services, tasks or packages of this PC are read or changed).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowUninstall
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { return Env("HALLOW_UNINSTALL_TESTDIR"); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowUninstall"); } }
        public static string LocalDir { get { return TestMode ? Path.Combine(TestDir, "local") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HallowUninstall"); } }
        public static string Backups { get { return Path.Combine(LocalDir, "backups"); } }
        public static string Plans { get { return Path.Combine(LocalDir, "plans"); } }
        public static string History { get { return Path.Combine(LocalDir, "history.json"); } }
        public static string SizeCache { get { return Path.Combine(LocalDir, "sizes.json"); } }   // v1.3
        public static string Watched { get { return Path.Combine(LocalDir, "watched.json"); } }   // v1.6
        public static string FakeWorld { get { return TestMode ? Path.Combine(TestDir, "fake-world.json") : null; } }
    }

    public class UninstallSettings
    {
        public string Look = "follow";
        public bool UseHallowAccent = true;
        public bool SilentByDefault;
        public bool RestorePointByDefault = true;
        public bool BulkPreferSilent = true;   // v1.2: a bulk uninstall uses each app's quiet uninstall where it has one
        public bool BulkOnePrompt = true;      // v1.3: a bulk uninstall's machine-wide uninstallers run through the helper - one admin prompt
        public bool MeasureSizes = true;       // v1.3: measure the folders of apps that don't say their size (in the background, cached)
        public string AdbPath;                 // v1.6: the adb.exe you chose for the Phone page (null = found automatically)
        public string LastUpdateCheck, LastCrashShown;

        public static bool Frozen;   // --snap: nothing is written
        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        public static UninstallSettings Load()
        {
            try { if (File.Exists(FilePath)) return new JavaScriptSerializer().Deserialize<UninstallSettings>(File.ReadAllText(FilePath)) ?? new UninstallSettings(); } catch { }
            return new UninstallSettings();
        }
        public void Save()
        {
            if (Frozen) return;
            try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false)); } catch { }
        }
    }
}
