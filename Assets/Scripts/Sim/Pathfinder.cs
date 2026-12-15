using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    /// <summary>
    /// Dijkstra over the tile grid with 8-way movement. Tile costs come from the
    /// world (cracks block, fallen land is slow, water depends on the Age).
    /// </summary>
    public class Pathfinder
    {
        readonly WorldMap map;
        readonly float[] dist;
        readonly int[] prev;
        readonly MinHeap heap = new MinHeap();
        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        public Pathfinder(WorldMap map)
        {
            this.map = map;
            dist = new float[map.W * map.H];
            prev = new int[map.W * map.H];
        }

        /// <summary>Returns tiles from start (exclusive) to goal (inclusive), or null if unreachable.</summary>
        public List<int> Find(int start, int goal, Func<int, float> cost, out float totalCost)
        {
            totalCost = 0;
            if (start < 0 || goal < 0) return null;
            if (start == goal) return new List<int> { goal };
            for (int i = 0; i < dist.Length; i++) { dist[i] = float.MaxValue; prev[i] = -1; }
            heap.Clear();
            dist[start] = 0;
            heap.Push(start, 0);
            while (heap.Count > 0)
            {
                heap.Pop(out int cur, out float d);
                if (d > dist[cur]) continue;
                if (cur == goal) break;
                int cx = map.X(cur), cy = map.Y(cur);
                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + DX[k], ny = cy + DY[k];
                    if (!map.InBounds(nx, ny)) continue;
                    int ni = map.Idx(nx, ny);
                    float c = ni == goal ? Math.Min(cost(ni), 6f) : cost(ni);
                    if (float.IsInfinity(c)) continue;
                    if (k >= 4)
                    {
                        // no squeezing diagonally between two blocked tiles
                        if (float.IsInfinity(cost(map.Idx(cx + DX[k], cy))) || float.IsInfinity(cost(map.Idx(cx, cy + DY[k])))) continue;
                        c *= 1.414f;
                    }
                    float nd = d + c;
                    if (nd < dist[ni]) { dist[ni] = nd; prev[ni] = cur; heap.Push(ni, nd); }
                }
            }
            if (prev[goal] < 0) return null;
            totalCost = dist[goal];
            var path = new List<int>();
            for (int t = goal; t != start; t = prev[t]) path.Add(t);
            path.Reverse();
            return path;
        }

        class MinHeap
        {
            readonly List<int> items = new List<int>();
            readonly List<float> keys = new List<float>();
            public int Count => items.Count;
            public void Clear() { items.Clear(); keys.Clear(); }

            public void Push(int item, float key)
            {
                items.Add(item); keys.Add(key);
                int i = items.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) / 2;
                    if (keys[p] <= keys[i]) break;
                    Swap(i, p); i = p;
                }
            }

            public void Pop(out int item, out float key)
            {
                item = items[0]; key = keys[0];
                int last = items.Count - 1;
                items[0] = items[last]; keys[0] = keys[last];
                items.RemoveAt(last); keys.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < items.Count && keys[l] < keys[m]) m = l;
                    if (r < items.Count && keys[r] < keys[m]) m = r;
                    if (m == i) break;
                    Swap(i, m); i = m;
                }
            }

            void Swap(int a, int b)
            {
                int t = items[a]; items[a] = items[b]; items[b] = t;
                float k = keys[a]; keys[a] = keys[b]; keys[b] = k;
            }
        }
    }
}
