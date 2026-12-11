using System.Collections.Generic;
using System.IO;
using GS.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// The one fixed country palette of the notebook map (Docs/UI_STYLE.md section 10): the scenario colours harmonised by
    /// Tools/ui/notebook_palette.py into StreamingAssets/Data/ui/notebook_palette.json. Map fills, the HUD flag, division
    /// counters, hub markers and the globe all take a country's colour from here. A tag missing from the file keeps its scenario colour.
    /// Pure view data: never read by the simulation.
    /// </summary>
    public static class NotebookPalette
    {
        static readonly Dictionary<string, Color> byTag = new Dictionary<string, Color>();

        // the notebook's own colours (section 10): paper, grid, ink, pencil, ocean
        public static readonly Color Paper = new Color32(243, 238, 223, 255);
        public static readonly Color Grid = new Color(0.624f, 0.698f, 0.769f, 0.22f);
        public static readonly Color32 Ink = new Color32(20, 20, 20, 255);
        public static readonly Color32 Pencil = new Color32(110, 110, 110, 115);
        public static readonly Color Ocean = new Color32(181, 208, 226, 255);
        public static readonly Color OceanStroke = new Color(0.369f, 0.525f, 0.651f, 0.45f);
        public static readonly Color32 NoSupplyInk = new Color32(150, 30, 25, 235);
        // notebook pages (week 2: the cycle summary and the legacy cards): ink text on the paper, contrast on Paper >= 4.5:1 each
        public const string HexInk = "#141414", HexPencilText = "#575757", HexPlus = "#2C6A34", HexMinus = "#961E19";   // 15.9, 6.2, 5.6, 7.3 : 1 on #F3EEDF
        public static readonly Color PageLine = new Color(0.08f, 0.08f, 0.08f, 1f);   // the page edge and card outlines (ink)
        // Supply mode (week 1 item 7a): calm flat fills instead of the old lime tint; the meaning stays (supplied / own without supply + hatch / not ours)
        public static readonly Color SupplyOk = new Color32(164, 199, 160, 255);      // sage
        public static readonly Color SupplyBad = new Color32(228, 174, 160, 255);     // muted brick (the dark red hatch goes on top)
        public static readonly Color SupplyOther = new Color32(214, 209, 196, 255);   // paper grey
        public static readonly Color32 RangeLine = new Color32(236, 246, 226, 255);   // range outline of a supply point (on the dark underlay)

        public static void Load(string dataRoot)
        {
            byTag.Clear();
            string path = Path.Combine(dataRoot, "ui", "notebook_palette.json");
            if (!File.Exists(path)) return;
            var colors = JObject.Parse(File.ReadAllText(path))["colors"] as JObject;
            if (colors == null) return;
            foreach (var kv in colors)
            {
                Color c;
                if (ColorUtility.TryParseHtmlString((string)kv.Value, out c)) byTag[kv.Key] = c;
            }
        }

        /// <summary>The notebook colour of a country (its scenario colour when the palette has no entry).</summary>
        public static Color Of(CountryState c)
        {
            if (c == null) return Color.gray;
            Color col;
            if (c.Tag != null && byTag.TryGetValue(c.Tag, out col)) return col;
            return !string.IsNullOrEmpty(c.Color) && ColorUtility.TryParseHtmlString(c.Color, out col) ? col : Color.gray;
        }

        public static Color Of(GameState s, int country) { return country >= 0 && country < s.Countries.Count ? Of(s.Countries[country]) : Color.gray; }

        /// <summary>The same colour as a darker pencil (hatch lines on a lighter fill).</summary>
        public static Color Darker(Color c, float k) { return new Color(c.r * (1f - k), c.g * (1f - k), c.b * (1f - k), 1f); }
    }
}
