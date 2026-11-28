// Hallow Uninstall - .reg backups. Before any key or value is deleted it is written out in regedit's own format
// ("Windows Registry Editor Version 5.00", UTF-16), so "Restore registry backup" (reg import) - or a double-click on the file -
// puts it back exactly. Parse is used by the fake registry's import and by the tests' round trip.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HallowUninstall
{
    public class RegKeyDump { public string Key; public List<KeyValuePair<string, RegValue>> Values = new List<KeyValuePair<string, RegValue>>(); }

    public static class RegFile
    {
        public const string Header = "Windows Registry Editor Version 5.00";
        public static string LongRoot(string key)
        {
            if (key.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase)) return "HKEY_LOCAL_MACHINE" + key.Substring(4);
            if (key.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase)) return "HKEY_CURRENT_USER" + key.Substring(4);
            return key;
        }
        public static string ShortRoot(string key)
        {
            if (key.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.OrdinalIgnoreCase)) return "HKLM" + key.Substring(18);
            if (key.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase)) return "HKCU" + key.Substring(17);
            return key;
        }

        // a whole key (and everything under it) as .reg text, without the header
        public static void ExportKey(IRegistry reg, string key, StringBuilder sb, int depth)
        {
            if (depth > 64 || !reg.KeyExists(key)) return;
            sb.Append("[").Append(LongRoot(key)).Append("]\r\n");
            var names = reg.ValueNames(key);
            foreach (var n in names.OrderBy(n => n.Length == 0 ? 0 : 1).ThenBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                var v = reg.Get(key, n); if (v == null) continue;
                sb.Append(ValueLine(n, v)).Append("\r\n");
            }
            sb.Append("\r\n");
            foreach (var s in reg.SubKeys(key)) ExportKey(reg, key + "\\" + s, sb, depth + 1);
        }
        // just one value of a key (startup entries)
        public static void ExportValue(IRegistry reg, string key, string name, StringBuilder sb)
        {
            var v = reg.Get(key, name); if (v == null) return;
            sb.Append("[").Append(LongRoot(key)).Append("]\r\n").Append(ValueLine(name, v)).Append("\r\n\r\n");
        }
        public static string Document(string body) { return Header + "\r\n\r\n" + body; }

        static string Quote(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        static string Hex(byte[] b) { return string.Join(",", (b ?? new byte[0]).Select(x => x.ToString("x2"))); }
        public static string ValueLine(string name, RegValue v)
        {
            var n = string.IsNullOrEmpty(name) ? "@" : Quote(name);
            switch (v.Kind)
            {
                case RegKind.String:
                    if ((v.Str ?? "").IndexOfAny(new[] { '\r', '\n', '\0' }) < 0) return n + "=" + Quote(v.Str);
                    return n + "=hex(1):" + Hex(Encoding.Unicode.GetBytes((v.Str ?? "") + "\0"));
                case RegKind.Expand: return n + "=hex(2):" + Hex(Encoding.Unicode.GetBytes((v.Str ?? "") + "\0"));
                case RegKind.DWord: return n + "=dword:" + ((uint)v.Num).ToString("x8");
                case RegKind.QWord: return n + "=hex(b):" + Hex(BitConverter.GetBytes(v.Num));
                case RegKind.Multi: return n + "=hex(7):" + Hex(Encoding.Unicode.GetBytes(string.Join("\0", v.Multi ?? new string[0]) + "\0\0"));
                case RegKind.None: return n + "=hex(0):" + Hex(v.Bin);
                default: return n + "=hex:" + Hex(v.Bin);
            }
        }

        // .reg text -> keys and values ("-" deletions are not used by Hallow's backups and are ignored)
        public static List<RegKeyDump> Parse(string text)
        {
            var list = new List<RegKeyDump>(); RegKeyDump cur = null;
            var lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].TrimEnd();
                while (line.EndsWith("\\") && i + 1 < lines.Length) line = line.Substring(0, line.Length - 1) + lines[++i].Trim();
                if (line.Length == 0 || line.StartsWith(";") || line == Header) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    var k = line.Substring(1, line.Length - 2);
                    if (k.StartsWith("-")) { cur = null; continue; }
                    cur = new RegKeyDump { Key = ShortRoot(k) }; list.Add(cur); continue;
                }
                if (cur == null) continue;
                string name; int p;
                if (line.StartsWith("@=")) { name = ""; p = 2; }
                else if (line.StartsWith("\""))
                {
                    var sb = new StringBuilder(); int j = 1;
                    for (; j < line.Length; j++) { if (line[j] == '\\' && j + 1 < line.Length) { sb.Append(line[++j]); continue; } if (line[j] == '"') break; sb.Append(line[j]); }
                    name = sb.ToString(); p = j + 2;   // past the quote and '='
                    if (p > line.Length) continue;
                }
                else continue;
                var data = line.Substring(p);
                cur.Values.Add(new KeyValuePair<string, RegValue>(name, ParseData(data)));
            }
            return list;
        }
        static byte[] Bytes(string hex)
        {
            if (hex.Trim().Length == 0) return new byte[0];
            return hex.Split(',').Select(h => h.Trim()).Where(h => h.Length > 0).Select(h => byte.Parse(h, NumberStyles.HexNumber)).ToArray();
        }
        static string Utf16(byte[] b) { var s = Encoding.Unicode.GetString(b); return s; }
        static RegValue ParseData(string d)
        {
            if (d.StartsWith("\""))
            {
                var sb = new StringBuilder();
                for (int j = 1; j < d.Length; j++) { if (d[j] == '\\' && j + 1 < d.Length) { sb.Append(d[++j]); continue; } if (d[j] == '"') break; sb.Append(d[j]); }
                return RegValue.S(sb.ToString());
            }
            if (d.StartsWith("dword:")) return RegValue.D(Convert.ToUInt32(d.Substring(6), 16));
            if (d.StartsWith("hex(2):")) return RegValue.X(Utf16(Bytes(d.Substring(7))).TrimEnd('\0'));
            if (d.StartsWith("hex(1):")) return RegValue.S(Utf16(Bytes(d.Substring(7))).TrimEnd('\0'));
            if (d.StartsWith("hex(7):"))
            {
                var s = Utf16(Bytes(d.Substring(7)));
                if (s.EndsWith("\0\0")) s = s.Substring(0, s.Length - 2); else s = s.TrimEnd('\0');
                return RegValue.M(s.Length == 0 ? new string[0] : s.Split('\0'));
            }
            if (d.StartsWith("hex(b):")) { var b = Bytes(d.Substring(7)); var full = new byte[8]; Array.Copy(b, full, Math.Min(8, b.Length)); return RegValue.Q(BitConverter.ToInt64(full, 0)); }
            if (d.StartsWith("hex(0):")) return new RegValue { Kind = RegKind.None, Bin = Bytes(d.Substring(7)) };
            if (d.StartsWith("hex:")) return RegValue.B(Bytes(d.Substring(4)));
            return RegValue.S(d);
        }
    }
}
