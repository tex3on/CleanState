using System.Collections.Generic;
using GS.Core;
using UnityEngine;

namespace GS.Game
{
    /// <summary>
    /// Unit tokens (HoI4-style counters): owner colour, dark frame, strength bar underneath,
    /// red frame while fighting, yellow frame when selected. Positions glide between hexes.
    /// </summary>
    public sealed class UnitLayer : MonoBehaviour
    {
        sealed class Token
        {
            public GameObject Root;
            public SpriteRenderer Body, Frame, Bar, BarBack, Category;
            public SpriteRenderer[] Pips = new SpriteRenderer[MaxPips], Trench = new SpriteRenderer[3];
            public Vector3 Target;
        }

        public const int MaxPips = 5;
        Simulation sim;
        static Sprite square;
        readonly Dictionary<int, Token> tokens = new Dictionary<int, Token>();
        readonly HashSet<int> alive = new HashSet<int>();
        LineRenderer pathLine;
        public readonly HashSet<int> Selected = new HashSet<int>();

        public void Init(Simulation simulation)
        {
            sim = simulation;
            foreach (var t in tokens.Values) Destroy(t.Root);
            tokens.Clear(); Selected.Clear();
            if (square == null)
            {
                var tex = new Texture2D(4, 4); var px = new Color[16];
                for (int i = 0; i < 16; i++) px[i] = Color.white;
                tex.SetPixels(px); tex.Apply(); tex.filterMode = FilterMode.Point;
                square = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            }
            if (pathLine == null)
            {
                var go = new GameObject("PathLine");
                go.transform.SetParent(transform, false);
                pathLine = go.AddComponent<LineRenderer>();
                pathLine.material = new Material(Shader.Find("Sprites/Default"));
                pathLine.widthMultiplier = 0.12f;
                pathLine.startColor = pathLine.endColor = new Color(1f, 0.9f, 0.4f, 0.9f);
                pathLine.sortingOrder = 9;
                pathLine.numCapVertices = 2;
            }
            Sync(true);
        }

        SpriteRenderer Part(Transform parent, string name, Vector2 pos, Vector2 scale, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(scale.x, scale.y, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = square; sr.sortingOrder = order;
            return sr;
        }

        Token Create(UnitState u)
        {
            var t = new Token { Root = new GameObject("Unit " + u.Id) };
            t.Root.transform.SetParent(transform, false);
            t.Frame = Part(t.Root.transform, "Frame", Vector2.zero, new Vector2(0.78f, 0.52f), 10);
            t.Body = Part(t.Root.transform, "Body", Vector2.zero, new Vector2(0.68f, 0.42f), 11);
            t.Category = Part(t.Root.transform, "Cat", Vector2.zero, new Vector2(0.28f, 0.14f), 12);
            t.BarBack = Part(t.Root.transform, "BarBack", new Vector2(0, -0.33f), new Vector2(0.7f, 0.08f), 11);
            t.Bar = Part(t.Root.transform, "Bar", new Vector2(0, -0.33f), new Vector2(0.7f, 0.08f), 12);
            t.BarBack.color = new Color(0.1f, 0.1f, 0.1f, 0.8f);
            // experience pips along the top edge (one per 20 experience, shape count not colour), trench bars on the right (1-3)
            for (int i = 0; i < MaxPips; i++) { t.Pips[i] = Part(t.Root.transform, "Pip" + i, new Vector2(-0.33f + i * 0.165f, 0.40f), new Vector2(0.15f, 0.15f), 13); t.Pips[i].color = new Color(1f, 0.82f, 0.25f); t.Pips[i].gameObject.SetActive(false); }
            for (int i = 0; i < 3; i++) { t.Trench[i] = Part(t.Root.transform, "Trench" + i, new Vector2(0.55f, -0.22f + i * 0.12f), new Vector2(0.26f, 0.085f), 13); t.Trench[i].color = new Color(0.62f, 0.42f, 0.22f); t.Trench[i].gameObject.SetActive(false); }
            t.Body.color = TileMapView.Hex(sim.State.Countries[u.Owner].Color);
            var cat = Divisions.StatsOf(sim, u).Category;
            t.Category.color = cat == "armor" ? new Color(0.15f, 0.15f, 0.15f) : (cat == "mobile" ? new Color(0.95f, 0.95f, 0.95f) : (cat == "ranged" ? new Color(0.9f, 0.3f, 0.2f) : new Color(0.2f, 0.25f, 0.6f)));
            var p = Position(u);
            t.Root.transform.position = p; t.Target = p;
            return t;
        }

        Vector3 Position(UnitState u)
        {
            var list = sim.Cache.UnitsAt(u.Tile);
            int idx = list.IndexOf(u);
            Vector2 c = MapSpace.Center(sim.Graph, u.Tile);
            return new Vector3(c.x, c.y + 0.25f - idx * 0.22f, -0.1f);
        }

        /// <summary>Call after ticks: creates/destroys tokens and updates targets.</summary>
        public void Sync(bool snap = false)
        {
            alive.Clear();
            foreach (var u in sim.State.Units)
            {
                alive.Add(u.Id);
                Token t;
                if (!tokens.TryGetValue(u.Id, out t)) { t = Create(u); tokens[u.Id] = t; }
                t.Target = Position(u);
                if (snap) t.Root.transform.position = t.Target;
                var ust = Divisions.StatsOf(sim, u);
                float str = Mathf.Clamp01((float)(u.Strength / (double)System.Math.Max(1, ust.MaxStrength)));
                float org = Mathf.Clamp01((float)(u.Organization / (double)System.Math.Max(1, ust.MaxOrganization)));
                t.Bar.transform.localScale = new Vector3(0.7f * str, 0.08f, 1f);
                t.Bar.transform.localPosition = new Vector3(-0.35f + 0.35f * str, -0.33f, 0f);
                t.Bar.color = Color.Lerp(new Color(0.9f, 0.25f, 0.2f), new Color(0.3f, 0.85f, 0.35f), org);
                int xl = ExperienceLevel(sim, u), tl = TrenchLevel(sim, u);
                for (int i = 0; i < MaxPips; i++) t.Pips[i].gameObject.SetActive(i < xl);
                for (int i = 0; i < 3; i++) t.Trench[i].gameObject.SetActive(i < tl);
                bool fighting = u.BattleId != 0 || CombatSystem.IsDefending(sim, u);
                t.Frame.color = Selected.Contains(u.Id) ? new Color(1f, 0.85f, 0.2f) : (fighting ? new Color(0.9f, 0.15f, 0.15f) : new Color(0.12f, 0.12f, 0.14f));
            }
            var dead = new List<int>();
            foreach (var kv in tokens) if (!alive.Contains(kv.Key)) dead.Add(kv.Key);
            foreach (int id in dead) { Destroy(tokens[id].Root); tokens.Remove(id); Selected.Remove(id); }
            UpdatePathLine();
        }

        /// <summary>Experience level 0..5: one pip per 20 experience (of 100).</summary>
        public static int ExperienceLevel(Simulation sim, UnitState u)
        {
            long max = Fx.FromDouble(sim.Db.Rules.ExperienceMax);
            return max <= 0 ? 0 : (int)System.Math.Min(MaxPips, u.Experience * MaxPips / max);
        }

        /// <summary>Trench level 0..3: 0 = none, then a third of the maximum per level (rounded up).</summary>
        public static int TrenchLevel(Simulation sim, UnitState u)
        {
            long max = Fx.FromDouble(sim.Db.Rules.TrenchMax);
            if (u.Trench <= 0 || max <= 0) return 0;
            return (int)System.Math.Min(3, (u.Trench * 3 + max - 1) / max);
        }

        void UpdatePathLine()
        {
            UnitState first = null;
            foreach (int id in Selected) { UnitState u; if (sim.Cache.UnitById.TryGetValue(id, out u) && u.Path.Count > 0) { first = u; break; } }
            if (first == null) { pathLine.positionCount = 0; return; }
            pathLine.positionCount = first.Path.Count + 1;
            Vector2 c0 = MapSpace.Center(sim.Graph, first.Tile);
            pathLine.SetPosition(0, new Vector3(c0.x, c0.y, -0.2f));
            for (int i = 0; i < first.Path.Count; i++)
            {
                Vector2 c = MapSpace.Center(sim.Graph, first.Path[i]);
                pathLine.SetPosition(i + 1, new Vector3(c.x, c.y, -0.2f));
            }
        }

        void Update()
        {
            float t = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
            foreach (var tk in tokens.Values) tk.Root.transform.position = Vector3.Lerp(tk.Root.transform.position, tk.Target, t);
        }

        /// <summary>Where the token of a division is drawn now (it glides between tiles); the tile centre when it has no token yet.</summary>
        public Vector2 TokenWorld(int unitId)
        {
            Token t; if (tokens.TryGetValue(unitId, out t)) return new Vector2(t.Root.transform.position.x, t.Root.transform.position.y);
            UnitState u; return sim.Cache.UnitById.TryGetValue(unitId, out u) ? MapSpace.Center(sim.Graph, u.Tile) : Vector2.zero;
        }

        /// <summary>Hide tokens when zoomed far out (the map stays readable).</summary>
        public void SetVisible(bool v) { foreach (var tk in tokens.Values) if (tk.Root.activeSelf != v) tk.Root.SetActive(v); }
    }
}
