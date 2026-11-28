using System;
using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>
    /// Static map geometry as plain data (saved with the game so a save never depends on the map file).
    /// Coordinates are Fx-like ints: 1000 = the distance between two neighbouring hexes of the old grid ("standard unit").
    /// Area: 1000 = one standard tile (the area of an old hex). AdjEdge = length of the shared border, same unit.
    /// Adjacency is stored in CSR form: neighbours of tile i are AdjTo[AdjStart[i] .. AdjStart[i+1]).
    /// </summary>
    public sealed class MapGraph
    {
        public int Count;
        public int[] Cx, Cy, Area;
        public int[] AdjStart, AdjTo, AdjEdge;

        public static MapGraph FromMapData(MapData m)
        {
            if (m.Cx == null) return FromHex(m.Width, m.Height);
            return new MapGraph { Count = m.Cx.Length, Cx = m.Cx, Cy = m.Cy, Area = m.Area, AdjStart = m.AdjStart, AdjTo = m.AdjTo, AdjEdge = m.AdjEdge };
        }

        /// <summary>The old odd-r hex grid expressed as a graph (placeholder generator, small test maps).</summary>
        public static MapGraph FromHex(int width, int height)
        {
            var g = new HexGrid(width, height);
            var mg = new MapGraph { Count = g.Count, Cx = new int[g.Count], Cy = new int[g.Count], Area = new int[g.Count], AdjStart = new int[g.Count + 1] };
            var to = new List<int>();
            for (int i = 0; i < g.Count; i++)
            {
                mg.Cx[i] = g.Col(i) * 1000 + (g.Row(i) & 1) * 500;
                mg.Cy[i] = (int)(g.Row(i) * 866L);
                mg.Area[i] = 866;
                for (int d = 0; d < 6; d++) { int nb = g.Neighbor(i, d); if (nb >= 0) to.Add(nb); }
                mg.AdjStart[i + 1] = to.Count;
            }
            mg.AdjTo = to.ToArray();
            mg.AdjEdge = new int[to.Count];
            for (int i = 0; i < to.Count; i++) mg.AdjEdge[i] = 577;
            return mg;
        }
    }

    /// <summary>
    /// Irregular tile graph (Age-of-History-style provinces). Replaces the hex grid inside the simulation.
    /// A tile has up to MaxDegree neighbours (-1 = padding). All distances are integer / fixed-point, no floats.
    /// </summary>
    public sealed class TileGraph
    {
        public const int MaxDegree = 12;
        public readonly int Count;
        readonly int[] nbr, edge, dist, deg;
        public readonly int[] Cx, Cy, Area;
        public readonly int MinX, MinY, MaxX, MaxY;

        public TileGraph(MapGraph g)
        {
            Count = g.Count; Cx = g.Cx; Cy = g.Cy; Area = g.Area;
            nbr = new int[Count * MaxDegree]; edge = new int[Count * MaxDegree]; dist = new int[Count * MaxDegree]; deg = new int[Count];
            for (int i = 0; i < nbr.Length; i++) nbr[i] = -1;
            MinX = MinY = int.MaxValue; MaxX = MaxY = int.MinValue;
            for (int i = 0; i < Count; i++)
            {
                int n = 0;
                for (int k = g.AdjStart[i]; k < g.AdjStart[i + 1] && n < MaxDegree; k++, n++)
                {
                    nbr[i * MaxDegree + n] = g.AdjTo[k]; edge[i * MaxDegree + n] = g.AdjEdge[k];
                    dist[i * MaxDegree + n] = (int)DistFx(i, g.AdjTo[k]);
                }
                deg[i] = n;
                if (Cx[i] < MinX) MinX = Cx[i]; if (Cx[i] > MaxX) MaxX = Cx[i];
                if (Cy[i] < MinY) MinY = Cy[i]; if (Cy[i] > MaxY) MaxY = Cy[i];
            }
        }

        /// <summary>Neighbour in slot 0..MaxDegree-1, or -1. Loops are `for d &lt; MaxDegree` and skip negatives.</summary>
        public int Neighbor(int tile, int slot) { return nbr[tile * MaxDegree + slot]; }
        public int Degree(int tile) { return deg[tile]; }
        /// <summary>Length of the shared border with neighbour slot (standard unit x1000).</summary>
        public int EdgeLength(int tile, int slot) { return edge[tile * MaxDegree + slot]; }
        /// <summary>Centre-to-centre distance to neighbour slot (Fx, 1000 = standard spacing).</summary>
        public int StepDistance(int tile, int slot) { return dist[tile * MaxDegree + slot]; }

        public bool IsAdjacent(int a, int b)
        {
            for (int d = 0; d < deg[a]; d++) if (nbr[a * MaxDegree + d] == b) return true;
            return false;
        }

        /// <summary>Centre-to-centre distance (Fx, 1000 = standard spacing). Integer square root, deterministic.</summary>
        public long DistFx(int a, int b)
        {
            long dx = Cx[a] - Cx[b], dy = Cy[a] - Cy[b];
            return ISqrt(dx * dx + dy * dy);
        }

        /// <summary>Distance in whole "standard steps", rounded up; 1 for any two different tiles. Used for ranges (vision, nearest...).</summary>
        public int Distance(int a, int b)
        {
            if (a == b) return 0;
            long d = (DistFx(a, b) + 999) / 1000;
            return d < 1 ? 1 : (int)d;
        }

        /// <summary>Tile size in "standard tile equivalents" along one dimension: sqrt(area), Fx (1000 = standard tile).</summary>
        public int Frontage(int tile) { return (int)ISqrt((long)Area[tile] * 1000); }

        public static long ISqrt(long v)
        {
            if (v <= 0) return 0;
            long x = (long)Math.Sqrt((double)v);
            while (x * x > v) x--;
            while ((x + 1) * (x + 1) <= v) x++;
            return x;
        }
    }
}
