using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>A* on the tile graph. Cost = terrain MoveCost. Deterministic (ties broken by tile index).</summary>
    public sealed class Pathfinder
    {
        readonly Simulation sim;
        long[] gCost;
        int[] parent;
        int[] stamp;
        int currentStamp;
        readonly MinHeap open = new MinHeap();

        public Pathfinder(Simulation sim) { this.sim = sim; }

        void Ensure(int n)
        {
            if (gCost != null && gCost.Length == n) return;
            gCost = new long[n]; parent = new int[n]; stamp = new int[n]; currentStamp = 0;
        }

        /// <summary>Returns tiles from (excluding) start to (including) goal, or null. maxNodes guards against huge searches.</summary>
        public List<int> FindPath(int country, int start, int goal, int maxNodes = 20000)
        {
            var grid = sim.Graph;
            Ensure(grid.Count);
            if (start == goal) return new List<int>();
            if (!sim.CanEnter(country, goal)) return null;
            currentStamp++;
            open.Clear();
            gCost[start] = 0; parent[start] = -1; stamp[start] = currentStamp;
            open.Push(start, Heuristic(start, goal));
            int expanded = 0;

            while (open.Count > 0)
            {
                int cur = open.Pop();
                if (cur == goal) return Build(goal);
                if (++expanded > maxNodes) return null;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = grid.Neighbor(cur, d);
                    if (nb < 0 || !sim.CanEnter(country, nb)) continue;
                    long step = Logistics.StepCost(sim, cur, nb) * Logistics.StepLength(sim, cur, nb) / Fx.One;
                    long g = gCost[cur] + step;
                    if (stamp[nb] == currentStamp && g >= gCost[nb]) continue;
                    stamp[nb] = currentStamp; gCost[nb] = g; parent[nb] = cur;
                    open.Push(nb, g + Heuristic(nb, goal));
                }
            }
            return null;
        }

        /// <summary>
        /// Walks as far as `country` may go toward `goal`. Same A* and costs as FindPath, but tiles the country cannot enter
        /// (foreign land without war/alliance, water) are allowed in the search as "walls": the shortest path to the goal is found
        /// through them and then cut before the first closed tile. Returns tiles from (excluding) start to the last enterable tile,
        /// or null when even the first step is closed (or the goal is unreachable). Does not change CanEnter anywhere.
        /// </summary>
        public List<int> FindPathToward(int country, int start, int goal, int maxNodes = 20000)
        {
            var grid = sim.Graph;
            Ensure(grid.Count);
            if (start == goal) return new List<int>();
            currentStamp++;
            open.Clear();
            gCost[start] = 0; parent[start] = -1; stamp[start] = currentStamp;
            open.Push(start, Heuristic(start, goal));
            int expanded = 0;

            while (open.Count > 0)
            {
                int cur = open.Pop();
                if (cur == goal)
                {
                    var full = Build(goal);
                    int keep = 0;
                    while (keep < full.Count && sim.CanEnter(country, full[keep])) keep++;
                    if (keep == 0) return null;
                    full.RemoveRange(keep, full.Count - keep);
                    return full;
                }
                if (++expanded > maxNodes) return null;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = grid.Neighbor(cur, d);
                    if (nb < 0) continue;
                    long step = Logistics.StepCost(sim, cur, nb) * Logistics.StepLength(sim, cur, nb) / Fx.One;
                    long g = gCost[cur] + step;
                    if (stamp[nb] == currentStamp && g >= gCost[nb]) continue;
                    stamp[nb] = currentStamp; gCost[nb] = g; parent[nb] = cur;
                    open.Push(nb, g + Heuristic(nb, goal));
                }
            }
            return null;
        }

        long Heuristic(int a, int b) { return sim.Graph.DistFx(a, b) * 400L / 1000L; } // StepCost never goes below 0.4 per standard spacing

        List<int> Build(int goal)
        {
            var path = new List<int>();
            for (int t = goal; parent[t] >= 0; t = parent[t]) path.Add(t);
            path.Reverse();
            return path;
        }

        /// <summary>Breadth-first search for the nearest tile matching `match`, returns path or null.</summary>
        public List<int> FindNearest(int country, int start, System.Func<int, bool> match, int maxSteps)
        {
            var grid = sim.Graph;
            Ensure(grid.Count);
            currentStamp++;
            var queue = new Queue<int>();
            queue.Enqueue(start); stamp[start] = currentStamp; parent[start] = -1; gCost[start] = 0;
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                if (cur != start && match(cur)) return Build(cur);
                if (gCost[cur] >= maxSteps) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = grid.Neighbor(cur, d);
                    if (nb < 0 || stamp[nb] == currentStamp || !sim.CanEnter(country, nb)) continue;
                    stamp[nb] = currentStamp; parent[nb] = cur; gCost[nb] = gCost[cur] + 1;
                    queue.Enqueue(nb);
                }
            }
            return null;
        }

        /// <summary>Like FindNearest, but a tile is only walked over when `passable(tile)` holds or the tile itself matches (the goal may be a tile that is not passable otherwise).</summary>
        public List<int> FindNearestWhere(int country, int start, System.Func<int, bool> match, int maxSteps, System.Func<int, bool> passable)
        {
            var grid = sim.Graph;
            Ensure(grid.Count);
            currentStamp++;
            var queue = new Queue<int>();
            queue.Enqueue(start); stamp[start] = currentStamp; parent[start] = -1; gCost[start] = 0;
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                if (cur != start && match(cur)) return Build(cur);
                if (gCost[cur] >= maxSteps) continue;
                for (int d = 0; d < TileGraph.MaxDegree; d++)
                {
                    int nb = grid.Neighbor(cur, d);
                    if (nb < 0 || stamp[nb] == currentStamp || !sim.CanEnter(country, nb)) continue;
                    if (!passable(nb) && !match(nb)) continue;
                    stamp[nb] = currentStamp; parent[nb] = cur; gCost[nb] = gCost[cur] + 1;
                    queue.Enqueue(nb);
                }
            }
            return null;
        }

        sealed class MinHeap
        {
            readonly List<int> items = new List<int>();
            readonly List<long> keys = new List<long>();
            public int Count { get { return items.Count; } }
            public void Clear() { items.Clear(); keys.Clear(); }

            public void Push(int item, long key)
            {
                items.Add(item); keys.Add(key);
                int i = items.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) / 2;
                    if (Less(p, i)) break;
                    Swap(i, p); i = p;
                }
            }

            public int Pop()
            {
                int top = items[0];
                int last = items.Count - 1;
                items[0] = items[last]; keys[0] = keys[last];
                items.RemoveAt(last); keys.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < items.Count && Less(l, m)) m = l;
                    if (r < items.Count && Less(r, m)) m = r;
                    if (m == i) break;
                    Swap(i, m); i = m;
                }
                return top;
            }

            bool Less(int a, int b) { return keys[a] < keys[b] || (keys[a] == keys[b] && items[a] < items[b]); }
            void Swap(int a, int b)
            {
                int ti = items[a]; items[a] = items[b]; items[b] = ti;
                long tk = keys[a]; keys[a] = keys[b]; keys[b] = tk;
            }
        }
    }
}
