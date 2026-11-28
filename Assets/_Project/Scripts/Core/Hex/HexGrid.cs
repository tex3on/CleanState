using System;
using System.Collections.Generic;

namespace GS.Core
{
    /// <summary>Axial hex coordinate (pointy-top). See redblobgames.com/grids/hexagons for the math.</summary>
    public struct HexCoord : IEquatable<HexCoord>
    {
        public int Q;
        public int R;

        public HexCoord(int q, int r) { Q = q; R = r; }

        public int S { get { return -Q - R; } }

        public static readonly HexCoord[] Directions =
        {
            new HexCoord(1, 0), new HexCoord(1, -1), new HexCoord(0, -1),
            new HexCoord(-1, 0), new HexCoord(-1, 1), new HexCoord(0, 1)
        };

        public HexCoord Neighbor(int dir) { var d = Directions[dir]; return new HexCoord(Q + d.Q, R + d.R); }

        public static int Distance(HexCoord a, HexCoord b)
        {
            int dq = Math.Abs(a.Q - b.Q), dr = Math.Abs(a.R - b.R), ds = Math.Abs(a.S - b.S);
            return Math.Max(dq, Math.Max(dr, ds));
        }

        /// <summary>Odd-r offset (col,row) -> axial.</summary>
        public static HexCoord FromOffset(int col, int row) { return new HexCoord(col - (row - (row & 1)) / 2, row); }

        public void ToOffset(out int col, out int row) { row = R; col = Q + (R - (R & 1)) / 2; }

        public bool Equals(HexCoord o) { return Q == o.Q && R == o.R; }
        public override bool Equals(object obj) { return obj is HexCoord && Equals((HexCoord)obj); }
        public override int GetHashCode() { return Q * 73856093 ^ R * 19349663; }
        public override string ToString() { return "(" + Q + "," + R + ")"; }
    }

    /// <summary>
    /// Rectangular hex map stored row-major in odd-r offset layout. Tile index = row * Width + col.
    /// Precomputes neighbor indices so the simulation never allocates when walking the map.
    /// </summary>
    public sealed class HexGrid
    {
        public readonly int Width;
        public readonly int Height;
        public readonly int Count;
        readonly int[] neighbors; // Count * 6, -1 = off map

        public HexGrid(int width, int height)
        {
            Width = width; Height = height; Count = width * height;
            neighbors = new int[Count * 6];
            for (int i = 0; i < Count; i++)
            {
                var c = CoordOf(i);
                for (int d = 0; d < 6; d++) neighbors[i * 6 + d] = IndexOf(c.Neighbor(d));
            }
        }

        public bool InBounds(int col, int row) { return col >= 0 && row >= 0 && col < Width && row < Height; }

        public int IndexOf(int col, int row) { return InBounds(col, row) ? row * Width + col : -1; }

        public int IndexOf(HexCoord c) { int col, row; c.ToOffset(out col, out row); return IndexOf(col, row); }

        public HexCoord CoordOf(int index) { return HexCoord.FromOffset(index % Width, index / Width); }

        public int Col(int index) { return index % Width; }
        public int Row(int index) { return index / Width; }

        /// <summary>Neighbor tile index in direction 0..5, or -1.</summary>
        public int Neighbor(int index, int dir) { return neighbors[index * 6 + dir]; }

        public int Distance(int a, int b) { return HexCoord.Distance(CoordOf(a), CoordOf(b)); }

        public void GetNeighbors(int index, List<int> result)
        {
            result.Clear();
            for (int d = 0; d < 6; d++) { int n = neighbors[index * 6 + d]; if (n >= 0) result.Add(n); }
        }
    }
}
