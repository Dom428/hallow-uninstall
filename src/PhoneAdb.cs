// Hallow Uninstall 1.6 - the real adb (Google's phone tool): starts an adb.exe that is already on this PC with one of AdbCmd's commands,
// and nothing else. Never downloads it, never stops or restarts adb's server. Refuses to exist in test mode and --snap.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace HallowUninstall
{
    public class RealAdb : IAdb
    {
        public RealAdb() { if (Paths.TestMode || Snap.On) throw new InvalidOperationException("The real adb is never used in test mode or --snap."); }
        public string Find(string chosen)
        {
            return AdbFinder.Pick(AdbFinder.Candidates(chosen, Environment.GetEnvironmentVariable("PATH"), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), File.Exists);
        }
        // An adb.exe that finds another version's server running stops that server by itself. So the two versions are compared first:
        // "adb version" doesn't touch the server, and the server is asked its version directly.
        public string Clash(string exe)
        {
            int server = ServerVersion(); if (server <= 0) return null;   // none running
            var r = Start(exe, "version", 15000); var m = Regex.Match(r.Out ?? "", @"version 1\.0\.([0-9]+)"); int mine;
            if (!m.Success || !int.TryParse(m.Groups[1].Value, out mine)) return "Hallow couldn't tell which version this adb.exe is, and another program is using adb right now.";
            return mine == server ? null : "Another program on this PC is using a different version of adb (1.0." + server + "; this one is 1.0." + mine + "). Starting this one would cut that program off, so Hallow doesn't. Close that program, or choose its adb.exe.";
        }
        static int ServerVersion()
        {
            int port; if (!int.TryParse(Environment.GetEnvironmentVariable("ANDROID_ADB_SERVER_PORT"), out port) || port <= 0 || port > 65535) port = 5037;
            try
            {
                using (var c = new TcpClient())
                {
                    var w = c.BeginConnect("127.0.0.1", port, null, null); if (!w.AsyncWaitHandle.WaitOne(1500)) return 0; c.EndConnect(w);
                    c.ReceiveTimeout = c.SendTimeout = 2000;
                    using (var s = c.GetStream())
                    {
                        var q = Encoding.ASCII.GetBytes("000Chost:version"); s.Write(q, 0, q.Length);
                        var b = new byte[12]; int n = 0; while (n < b.Length) { int k = s.Read(b, n, b.Length - n); if (k <= 0) break; n += k; }   // OKAY 0004 0029
                        var t = Encoding.ASCII.GetString(b, 0, n); return t.Length == 12 && t.StartsWith("OKAY0004", StringComparison.Ordinal) ? Convert.ToInt32(t.Substring(8), 16) : 0;
                    }
                }
            }
            catch { return 0; }
        }
        public AdbResult Run(string exe, AdbCmd cmd) { return Start(exe, cmd.CommandLine, cmd.TimeoutMs); }

        static AdbResult Start(string exe, string line, int timeoutMs)
        {
            var r = new AdbResult(); if (!AdbFinder.Usable(exe)) { r.StartError = "that isn't an adb.exe"; return r; }
            var so = new StringBuilder(); var se = new StringBuilder(); var oEnd = new ManualResetEvent(false); var eEnd = new ManualResetEvent(false);   // not disposed: a late line may still come in
            try
            {
                using (var p = new Process())
                {
                    p.StartInfo = new ProcessStartInfo(exe, line) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(exe) };
                    p.OutputDataReceived += (s, e) => { if (e.Data == null) oEnd.Set(); else lock (so) so.Append(e.Data).Append('\n'); };
                    p.ErrorDataReceived += (s, e) => { if (e.Data == null) eEnd.Set(); else lock (se) se.Append(e.Data).Append('\n'); };
                    p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs)) { r.TimedOut = true; try { p.Kill(); } catch { } }   // only this one adb.exe that Hallow started - never adb's server
                    else
                    {
                        r.Code = p.ExitCode;
                        // the first adb.exe leaves its server running, which can hold on to the output: wait for the end, but not for ever
                        r.Complete = oEnd.WaitOne(5000); eEnd.WaitOne(500);
                    }
                }
            }
            catch (Exception e) { r.StartError = e.Message; }
            lock (so) r.Out = so.ToString(); lock (se) r.Err = se.ToString();
            return r;
        }
    }
}
