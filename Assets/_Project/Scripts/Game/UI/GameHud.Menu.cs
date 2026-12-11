using GS.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GS.Game
{
    // Main menu and the country pick screen (unchanged content; sizes now follow the 900-unit canvas).
    public sealed partial class GameHud
    {
        // ------------------------------------------------------------------ main menu (placeholder for the stage-3 design)
        void DrawMainMenu(float W, float H)
        {
            var r = Area(new Rect(80, H / 2 - 290, 460, 580));   // tall enough for seven 56 px buttons with the new line heights
            GUILayout.BeginArea(new Rect(r.x + 30, r.y + 30, r.width - 60, r.height - 60));
            GUILayout.Label("Clean State", title);
            GUILayout.Label(Loc.T("ui_world_subtitle"), small);
            GUILayout.Space(30);
            if (LBtn(Root.Player != null ? Loc.T("ui_continue") : Loc.T("ui_singleplayer"), buttonBig))
                Root.Current = Root.Player != null ? GameRoot.Phase.Playing : GameRoot.Phase.PickCountry;
            if (Root.Player != null && LBtn(Loc.T("ui_new_game"), buttonBig)) Root.NewGame();
            GUI.enabled = false;
            LBtn(Loc.T("ui_online") + "  (Photon, " + Loc.T("ui_stage") + " 4)", buttonBig);
            GUI.enabled = true;
            if (LBtn(Loc.T("ui_load"), buttonBig)) Root.LoadGame();
            if (LBtn(Loc.T("ui_settings"), buttonBig)) { showSettings = !showSettings; showHelp = false; }
            if (LBtn(Loc.T("ui_help"), buttonBig)) { showHelp = !showHelp; showSettings = false; }
            if (LBtn(Loc.T("ui_quit"), buttonBig)) Application.Quit();
            GUILayout.EndArea();

            if (showSettings)
            {
                var s = Area(new Rect(580, H / 2 - 300, 420, 470));
                GUILayout.BeginArea(new Rect(s.x + 20, s.y + 16, s.width - 40, s.height - 30));
                DrawSettingsBody();
                GUILayout.EndArea();
            }
            if (showHelp)
            {
                var s = Area(new Rect(580, H / 2 - 300, 640, 300));
                GUILayout.BeginArea(new Rect(s.x + 20, s.y + 16, s.width - 40, s.height - 30));
                GUILayout.Label(Loc.T("ui_help"), title);
                GUILayout.Label(Loc.T("ui_hint"), wrap);
                GUILayout.EndArea();
            }
        }

        // ------------------------------------------------------------------ country pick with the lore card
        void DrawPickCountry(float W, float H)
        {
            Area(new Rect(W / 2 - 420, 16, 840, 50));
            GUI.Label(new Rect(W / 2 - 400, 28, 800, 30), Loc.T("ui_choose_country"), label);

            var s = Root.Sim.State;
            int c = Root.SelectedTile >= 0 ? s.Tiles[Root.SelectedTile].Owner : -1;
            if (c < 0) return;
            var cs = s.Countries[c];
            var r = Area(new Rect(W - 520, 90, 500, H - 180));
            GUILayout.BeginArea(new Rect(r.x + 20, r.y + 16, r.width - 40, r.height - 30));
            GUILayout.Label(Loc.T(cs.Tag), title);
            JObject lore;
            Root.LoreByTag.TryGetValue(cs.Tag, out lore);
            long pop = 0; int regions = 0;
            foreach (var reg in s.Regions) if (reg.Owner == c) { pop += reg.Population; regions++; }
            GUILayout.Label(Loc.T(cs.Ideology) + "  ·  " + Loc.T("ui_population") + ": " + pop.ToString("N0"), label);
            if (lore != null)
            {
                GUILayout.Label(Loc.T("ui_ranks") + ": " + Rank(lore, "eco", "ui_rank_eco") + "  " + Rank(lore, "army", "ui_rank_army") + "  " + Rank(lore, "tech", "ui_rank_tech") + "  " + Rank(lore, "area", "ui_rank_area") + "  " + Rank(lore, "living", "ui_rank_living"), small);
                GUILayout.Label("<i>" + (string)lore["flag"] + "</i>", wrap);
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(H - 520));
                GUILayout.Label((string)lore["text"], wrap);
                GUILayout.EndScrollView();
            }
            GUILayout.FlexibleSpace();
            if (cs.Alive && LBtn(Loc.T("ui_play_as") + " — " + Loc.T(cs.Tag), buttonBig)) Root.StartAs(c);
            GUILayout.EndArea();
        }

        /// <summary>Settings content (language, map animations); shared by the old menu and the map menu's Settings panel.</summary>
        void DrawSettingsBody(bool withTitle = true)
        {
            if (withTitle) GUILayout.Label(Loc.T("ui_settings"), title);
            GUILayout.Label(Loc.T("ui_language"), label);
            GUILayout.BeginHorizontal();
            if (LBtn("Русский", Loc.Language == "ru" ? buttonOn : button)) Root.SetLanguage("ru");
            if (LBtn("English", Loc.Language == "en" ? buttonOn : button)) Root.SetLanguage("en");
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            GUILayout.Label(Loc.T("ui_map_animations"), label);
            GUILayout.BeginHorizontal();
            bool anim = AnimClock.MapAnimations;
            if (LBtn(Loc.T("ui_on"), anim ? buttonOn : button)) AnimClock.MapAnimations = true;
            if (LBtn(Loc.T("ui_off"), !anim ? buttonOn : button)) AnimClock.MapAnimations = false;
            GUILayout.EndHorizontal();
            TipRoot(GUILayoutUtility.GetLastRect(), Loc.T("ui_tip_map_animations"));
            GUILayout.Space(10);
            GUILayout.Label(Loc.T("ui_skip_intro"), label);
            GUILayout.BeginHorizontal();
            bool skip = AnimClock.SkipIntro;
            if (LBtn(Loc.T("ui_on"), skip ? buttonOn : button)) AnimClock.SkipIntro = true;
            if (LBtn(Loc.T("ui_off"), !skip ? buttonOn : button)) AnimClock.SkipIntro = false;
            GUILayout.EndHorizontal();
            TipRoot(GUILayoutUtility.GetLastRect(), Loc.T("ui_tip_skip_intro"));
            GUILayout.Space(10);
            GUILayout.Label(Loc.T("ui_ghost_borders"), label);
            GUILayout.BeginHorizontal();
            bool ghost = AnimClock.GhostBorders;
            if (LBtn(Loc.T("ui_on"), ghost ? buttonOn : button)) { AnimClock.GhostBorders = true; Root.Map.RefreshGhost(); }
            if (LBtn(Loc.T("ui_off"), !ghost ? buttonOn : button)) { AnimClock.GhostBorders = false; Root.Map.RefreshGhost(); }
            GUILayout.EndHorizontal();
            TipRoot(GUILayoutUtility.GetLastRect(), Loc.T("ui_tip_ghost_borders"));
            GUILayout.Space(10);
            GUILayout.Label(Loc.T("ui_frame_rate"), label);
            GUILayout.BeginHorizontal();
            int fps = AnimClock.FrameRate;
            foreach (int f in AnimClock.FrameRates)
                if (LBtn(f == 0 ? Loc.T("ui_frame_rate_monitor") : f.ToString(), fps == f ? buttonOn : button)) AnimClock.FrameRate = f;
            GUILayout.EndHorizontal();
            TipRoot(GUILayoutUtility.GetLastRect(), Loc.T("ui_tip_frame_rate"));
        }

        static string Rank(JObject lore, string key, string locKey)
        {
            var v = lore[key];
            return Loc.T(locKey) + " " + (v == null || v.Type == JTokenType.Null ? "?" : "№" + (int)v);
        }
    }
}
