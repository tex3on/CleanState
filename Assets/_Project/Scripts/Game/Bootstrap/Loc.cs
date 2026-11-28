using System.Collections.Generic;

namespace GS.Game
{
    /// <summary>Localization lookup: key = def id or ui_* key, value from Data/localization/&lt;lang&gt;.json. Falls back to the key.</summary>
    public static class Loc
    {
        static Dictionary<string, string> table = new Dictionary<string, string>();
        public static string Language = "ru";

        public static void Set(Dictionary<string, string> t, string lang) { table = t ?? new Dictionary<string, string>(); Language = lang; }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            string v;
            return table.TryGetValue(key, out v) ? v : key;
        }
    }
}
