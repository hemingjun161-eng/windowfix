using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WindowFix
{
    /// <summary>One saved window.</summary>
    public class LayoutEntry
    {
        public string Process = "";
        public string Class = "";
        public string Title = "";
        public RECT Rect;                 // normal (restored) rectangle in physical pixels
        public bool Maximized;
        public string MonitorDevice = "";
        public RECT SavedWork;            // work area of that monitor when saved
        public bool Full;                 // window was (almost) filling the work area -> snap on restore

        public string Key
        {
            get { return Process + "|" + Class + "|" + Title; }
        }

        public string Describe()
        {
            return Process + ".exe  " + L.T("\"", "「") + Title + L.T("\"", "」") + "  " + Rect.ToString()
                + (Maximized ? L.T("  [maximized]", "  [最大化]") : "");
        }
    }

    /// <summary>
    /// Layout file format (text, one entry per line, base64 for free-text fields):
    ///   WFL1
    ///   e=&lt;proc_b64&gt;|&lt;class_b64&gt;|&lt;title_b64&gt;|left|top|right|bottom|max|&lt;mon_b64&gt;|wl|wt|wr|wb|full
    /// </summary>
    public static class LayoutStore
    {
        public static string LayoutDir
        {
            get { return Path.Combine(AppConfig.ExeDir, "layouts"); }
        }

        public static string PathFor(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "default";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < name.Length && i < 60; i++)
            {
                char c = name[i];
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == ' ') sb.Append(c);
            }
            string safe = sb.ToString().Trim();
            if (safe.Length == 0) safe = "default";
            return Path.Combine(LayoutDir, safe + ".wfl");
        }

        public static bool Exists(string name)
        {
            try { return File.Exists(PathFor(name)); }
            catch (Exception) { return false; }
        }

        public static void Save(string name, List<LayoutEntry> entries)
        {
            string path = PathFor(name);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, Serialize(entries), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                throw new IOException(L.T("Cannot write layout file: ", "无法写入布局文件: ") + path + "  (" + ex.Message + ")", ex);
            }
        }

        public static List<LayoutEntry> Load(string name)
        {
            string path = PathFor(name);
            if (!File.Exists(path)) return null;
            try
            {
                return Deserialize(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string Serialize(List<LayoutEntry> entries)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("WFL1");
            sb.AppendLine("# saved " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    LayoutEntry e = entries[i];
                    sb.Append("e=");
                    sb.Append(B64(e.Process)).Append('|');
                    sb.Append(B64(e.Class)).Append('|');
                    sb.Append(B64(e.Title)).Append('|');
                    sb.Append(e.Rect.Left).Append('|');
                    sb.Append(e.Rect.Top).Append('|');
                    sb.Append(e.Rect.Right).Append('|');
                    sb.Append(e.Rect.Bottom).Append('|');
                    sb.Append(e.Maximized ? "1" : "0").Append('|');
                    sb.Append(B64(e.MonitorDevice)).Append('|');
                    sb.Append(e.SavedWork.Left).Append('|');
                    sb.Append(e.SavedWork.Top).Append('|');
                    sb.Append(e.SavedWork.Right).Append('|');
                    sb.Append(e.SavedWork.Bottom).Append('|');
                    sb.Append(e.Full ? "1" : "0");
                    sb.AppendLine();
                }
            }
            return sb.ToString();
        }

        public static List<LayoutEntry> Deserialize(string text)
        {
            List<LayoutEntry> list = new List<LayoutEntry>();
            if (string.IsNullOrEmpty(text)) return list;
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line == "WFL1") continue;
                if (!line.StartsWith("e=", StringComparison.Ordinal)) continue;
                string[] f = line.Substring(2).Split('|');
                if (f.Length < 14) continue;
                try
                {
                    LayoutEntry e = new LayoutEntry();
                    e.Process = UnB64(f[0]);
                    e.Class = UnB64(f[1]);
                    e.Title = UnB64(f[2]);
                    e.Rect = new RECT(Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6]));
                    e.Maximized = f[7] == "1";
                    e.MonitorDevice = UnB64(f[8]);
                    e.SavedWork = new RECT(Int(f[9]), Int(f[10]), Int(f[11]), Int(f[12]));
                    e.Full = f[13] == "1";
                    if (e.Rect.Width >= 20 && e.Rect.Height >= 20) list.Add(e);
                }
                catch (Exception) { }
            }
            return list;
        }

        private static string B64(string s)
        {
            if (s == null) s = "";
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        }

        private static string UnB64(string s)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch (Exception) { return ""; }
        }

        private static int Int(string s)
        {
            int n;
            if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
            return 0;
        }
    }
}
