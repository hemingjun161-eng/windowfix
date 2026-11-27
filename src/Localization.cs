using System;
using System.Globalization;

namespace WindowFix
{
    /// <summary>
    /// Tiny two-language dictionary. English is the default UI language,
    /// Simplified Chinese can be selected from the window (restart required).
    /// </summary>
    public static class L
    {
        /// <summary>"en" or "zh" (already resolved from auto detection).</summary>
        public static string Lang = "en";

        public static bool Chinese
        {
            get { return Lang == "zh"; }
        }

        public static string AppName
        {
            get { return T("WindowFix", "窗口还原助手"); }
        }

        /// <summary>Resolve "en" | "zh" | "auto" into Lang.</summary>
        public static void Set(string language)
        {
            string l = (language == null ? "" : language.Trim().ToLowerInvariant());
            if (l == "auto")
                l = IsChineseSystem() ? "zh" : "en";
            if (l != "zh") l = "en";
            Lang = l;
        }

        public static bool IsChineseSystem()
        {
            try
            {
                return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static string T(string english, string chinese)
        {
            return Lang == "zh" ? chinese : english;
        }
    }
}
