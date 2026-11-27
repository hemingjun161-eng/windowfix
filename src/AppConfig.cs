using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace WindowFix
{
    /// <summary>Settings stored next to the exe in settings.ini (UTF-8, "key=value").</summary>
    public class AppConfig
    {
        public bool AutoFitOnDisplayChange = true;
        public bool AutoRestoreOnDisplayChange = false;
        public bool AutoFixNewWindows = true;
        public bool SnapEnabled = true;
        public int SnapThreshold = 88;      // percent of the work area -> snap to full screen
        public bool SnapOnSave = true;
        public bool OnlyExplorer = false;
        public int DelayMs = 1600;          // wait after a display change before touching windows
        public bool Hotkeys = true;
        public string Exclude = "";         // process-name fragments, separated by ; , or |
        public string LastLayout = "default";
        public string Language = "en";      // en | zh | auto (English by default)

        public static string ExeDir
        {
            get
            {
                try
                {
                    string dir = Path.GetDirectoryName(Application.ExecutablePath);
                    if (!string.IsNullOrEmpty(dir)) return dir;
                }
                catch (Exception) { }
                return Environment.CurrentDirectory;
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(ExeDir, "settings.ini"); }
        }

        public string[] ExcludeList()
        {
            if (string.IsNullOrEmpty(Exclude)) return new string[0];
            char[] sep = new char[] { ';', ',', '|' };
            string[] raw = Exclude.Split(sep);
            List<string> list = new List<string>();
            for (int i = 0; i < raw.Length; i++)
            {
                string s = raw[i].Trim();
                if (s.Length > 0) list.Add(s);
            }
            return list.ToArray();
        }

        public static AppConfig Load()
        {
            return LoadFrom(SettingsPath);
        }

        public static AppConfig LoadFrom(string path)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(path))
                {
                    foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0) continue;
                        if (line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
                }
            }
            catch (Exception) { }

            AppConfig c = new AppConfig();
            c.AutoFitOnDisplayChange = GetBool(d, "AutoFitOnDisplayChange", c.AutoFitOnDisplayChange);
            c.AutoRestoreOnDisplayChange = GetBool(d, "AutoRestoreOnDisplayChange", c.AutoRestoreOnDisplayChange);
            c.AutoFixNewWindows = GetBool(d, "AutoFixNewWindows", c.AutoFixNewWindows);
            c.SnapEnabled = GetBool(d, "SnapEnabled", c.SnapEnabled);
            c.SnapOnSave = GetBool(d, "SnapOnSave", c.SnapOnSave);
            c.OnlyExplorer = GetBool(d, "OnlyExplorer", c.OnlyExplorer);
            c.Hotkeys = GetBool(d, "Hotkeys", c.Hotkeys);
            c.SnapThreshold = GetInt(d, "SnapThreshold", c.SnapThreshold);
            c.DelayMs = GetInt(d, "DelayMs", c.DelayMs);
            if (c.SnapThreshold < 50) c.SnapThreshold = 50;
            if (c.SnapThreshold > 100) c.SnapThreshold = 100;
            if (c.DelayMs < 200) c.DelayMs = 200;
            if (c.DelayMs > 15000) c.DelayMs = 15000;

            string ex, ll;
            if (d.TryGetValue("Exclude", out ex)) c.Exclude = ex;
            if (d.TryGetValue("LastLayout", out ll) && ll.Trim().Length > 0) c.LastLayout = ll.Trim();
            string lang;
            if (d.TryGetValue("Language", out lang))
            {
                lang = lang.Trim().ToLowerInvariant();
                c.Language = (lang == "zh" || lang == "auto") ? lang : "en";
            }
            return c;
        }

        public void Save()
        {
            SaveTo(SettingsPath);
        }

        public void SaveTo(string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# WindowFix 设置文件 / settings");
            sb.AppendLine("AutoFitOnDisplayChange=" + (AutoFitOnDisplayChange ? "1" : "0"));
            sb.AppendLine("AutoRestoreOnDisplayChange=" + (AutoRestoreOnDisplayChange ? "1" : "0"));
            sb.AppendLine("AutoFixNewWindows=" + (AutoFixNewWindows ? "1" : "0"));
            sb.AppendLine("SnapEnabled=" + (SnapEnabled ? "1" : "0"));
            sb.AppendLine("SnapOnSave=" + (SnapOnSave ? "1" : "0"));
            sb.AppendLine("OnlyExplorer=" + (OnlyExplorer ? "1" : "0"));
            sb.AppendLine("Hotkeys=" + (Hotkeys ? "1" : "0"));
            sb.AppendLine("SnapThreshold=" + SnapThreshold);
            sb.AppendLine("DelayMs=" + DelayMs);
            sb.AppendLine("Exclude=" + (Exclude == null ? "" : Exclude));
            sb.AppendLine("LastLayout=" + (LastLayout == null ? "default" : LastLayout));
            sb.AppendLine("Language=" + (Language == null ? "en" : Language));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        private static bool GetBool(Dictionary<string, string> d, string key, bool fallback)
        {
            string v;
            if (!d.TryGetValue(key, out v)) return fallback;
            v = v.Trim();
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)
                || v.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || v.Equals("on", StringComparison.OrdinalIgnoreCase);
        }

        private static int GetInt(Dictionary<string, string> d, string key, int fallback)
        {
            string v;
            if (!d.TryGetValue(key, out v)) return fallback;
            int n;
            if (int.TryParse(v.Trim(), out n)) return n;
            return fallback;
        }
    }
}
