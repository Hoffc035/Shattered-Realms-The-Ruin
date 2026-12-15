using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    public class Region
    {
        public int Id;
        public string Name;
        public Biome Biome;
        public int Ring;               // 0 = capital, 1 inner, 2 middle, 3 outer
        public float Cx, Cy;           // centroid
        public int CenterTile;         // a land tile near the centroid
        public List<int> Tiles = new List<int>();
        public HashSet<int> Neighbors = new HashSet<int>();
        public bool IsBreach;
        public bool IsCapital;

        public float Stability = 100f;
        public RegionState State = RegionState.Stable;
        public float FallTimer;
        public float RiseTimer = -1f;
        public float WarUntil;         // a player war happened here recently
        public float PressureUntil;    // a betrayal happened here recently
        public bool Risen;             // came back from the deep (Age of Fire or a sealed Rift)

        public bool IsFallen => State == RegionState.Fallen;
        public bool IsLand => !IsBreach && !IsFallen;
    }

    /// <summary>
    /// The tile grid and its regions. Generation is seeded and template-like:
    /// a continent shaped by noise, cut into named regions in concentric rings,
    /// with Breaches on the outer edge and the Capital at the centre.
    /// </summary>
    public class WorldMap
    {
        public readonly int W, H;
        public bool[] Land;
        public int[] RegionOf;     // -1 for water
        public bool[] Crack;
        public List<Region> Regions = new List<Region>();
        public int Version;        // bumps whenever terrain changes, so the view can redraw
        public int CapitalRegion;
        public List<int> BreachRegions = new List<int>();
        public List<int> BreachTiles = new List<int>();

        public WorldMap(int w, int h)
        {
            W = w; H = h;
            Land = new bool[w * h];
            RegionOf = new int[w * h];
            Crack = new bool[w * h];
        }

        public int Idx(int x, int y) => y * W + x;
        public int X(int i) => i % W;
        public int Y(int i) => i / W;
        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;

        public int TileAt(float x, float y)
        {
            int tx = (int)Math.Floor(x), ty = (int)Math.Floor(y);
            if (!InBounds(tx, ty)) return -1;
            return Idx(tx, ty);
        }

        public Region RegionAt(float x, float y)
        {
            int t = TileAt(x, y);
            if (t < 0 || RegionOf[t] < 0) return null;
            return Regions[RegionOf[t]];
        }

        // ---------- Generation ----------

        public static WorldMap Generate(int seed, Age age)
        {
            var rng = new Rng(seed);
            var m = new WorldMap(Config.MapW, Config.MapH);
            var noiseA = new ValueNoise(rng, 6);
            var noiseB = new ValueNoise(rng, 3);
            bool sail = age == Age.Sail;

            for (int y = 0; y < m.H; y++)
                for (int x = 0; x < m.W; x++)
                {
                    float nx = (x + 0.5f - m.W / 2f) / (m.W / 2f);
                    float ny = (y + 0.5f - m.H / 2f) / (m.H / 2f);
                    float d = (float)Math.Sqrt(nx * nx + ny * ny);
                    float n = noiseA.Sample(x / 7f, y / 7f) * 0.65f + noiseB.Sample(x / 3.5f, y / 3.5f) * 0.35f;
                    float threshold = (sail ? 0.8f : 0.86f) + (n - 0.5f) * 0.5f;
                    bool land = d < threshold;
                    if (sail && land && noiseB.Sample(x / 4f + 9f, y / 4f + 9f) < 0.33f && d > 0.18f) land = false;
                    if (x == 0 || y == 0 || x == m.W - 1 || y == m.H - 1) land = false;
                    m.Land[m.Idx(x, y)] = land;
                }

            m.KeepLandComponents(sail ? 18 : int.MaxValue);
            m.BuildRegions(rng);
            m.AssignRings(rng);
            m.PickBreaches(rng);
            return m;
        }

        void KeepLandComponents(int minSizeToKeep)
        {
            int n = W * H;
            var comp = new int[n];
            for (int i = 0; i < n; i++) comp[i] = -1;
            var sizes = new List<int>();
            var stack = new Stack<int>();
            for (int i = 0; i < n; i++)
            {
                if (!Land[i] || comp[i] >= 0) continue;
                int id = sizes.Count, size = 0;
                stack.Push(i); comp[i] = id;
                while (stack.Count > 0)
                {
                    int c = stack.Pop(); size++;
                    foreach (int nb in Neighbours4(c))
                        if (Land[nb] && comp[nb] < 0) { comp[nb] = id; stack.Push(nb); }
                }
                sizes.Add(size);
            }
            int largest = 0;
            for (int i = 1; i < sizes.Count; i++) if (sizes[i] > sizes[largest]) largest = i;
            for (int i = 0; i < n; i++)
            {
                if (!Land[i]) continue;
                int c = comp[i];
                bool keep = c == largest || sizes[c] >= minSizeToKeep;
                if (!keep) Land[i] = false;
            }
        }

        void BuildRegions(Rng rng)
        {
            var landTiles = new List<int>();
            for (int i = 0; i < Land.Length; i++) { RegionOf[i] = -1; if (Land[i]) landTiles.Add(i); }

            // Seed the centre first so the Capital region sits in the middle.
            var seeds = new List<int>();
            int centre = NearestLand(W / 2, H / 2);
            seeds.Add(centre);
            rng.Shuffle(landTiles);
            foreach (int t in landTiles)
            {
                if (seeds.Count >= Config.MaxRegions) break;
                bool ok = true;
                foreach (int s in seeds)
                    if (Dist(t, s) < Config.RegionSpacing) { ok = false; break; }
                if (ok) seeds.Add(t);
            }

            var jitter = new ValueNoise(rng, 4);
            foreach (int t in landTiles)
            {
                float best = float.MaxValue; int bi = 0;
                float jx = (jitter.Sample(X(t) / 3f, Y(t) / 3f) - 0.5f) * 3f;
                for (int s = 0; s < seeds.Count; s++)
                {
                    float d = Dist(t, seeds[s]) + jx * (s % 2 == 0 ? 1 : -1);
                    if (d < best) { best = d; bi = s; }
                }
                RegionOf[t] = bi;
            }

            var used = new HashSet<string>();
            for (int s = 0; s < seeds.Count; s++)
                Regions.Add(new Region { Id = s, Name = Names.RegionName(rng, used) });
            for (int i = 0; i < RegionOf.Length; i++)
                if (RegionOf[i] >= 0) Regions[RegionOf[i]].Tiles.Add(i);

            // Drop empty regions (can happen with jitter) and re-index.
            var kept = new List<Region>();
            foreach (var r in Regions) if (r.Tiles.Count > 0) kept.Add(r);
            for (int k = 0; k < kept.Count; k++)
            {
                kept[k].Id = k;
                foreach (int t in kept[k].Tiles) RegionOf[t] = k;
            }
            Regions = kept;

            foreach (var r in Regions)
            {
                float sx = 0, sy = 0;
                foreach (int t in r.Tiles) { sx += X(t) + 0.5f; sy += Y(t) + 0.5f; }
                r.Cx = sx / r.Tiles.Count; r.Cy = sy / r.Tiles.Count;
                float best = float.MaxValue;
                foreach (int t in r.Tiles)
                {
                    float dx = X(t) + 0.5f - r.Cx, dy = Y(t) + 0.5f - r.Cy;
                    float d = dx * dx + dy * dy;
                    if (d < best) { best = d; r.CenterTile = t; }
                }
                foreach (int t in r.Tiles)
                    foreach (int nb in Neighbours4(t))
                        if (RegionOf[nb] >= 0 && RegionOf[nb] != r.Id) r.Neighbors.Add(RegionOf[nb]);
            }
            CapitalRegion = RegionOf[centre];
        }

        void AssignRings(Rng rng)
        {
            float maxD = 0;
            foreach (var r in Regions) maxD = Math.Max(maxD, CentreDist(r));
            Biome[] biomes = { Biome.Plains, Biome.Forest, Biome.Highland, Biome.Hills };
            foreach (var r in Regions)
            {
                float d = CentreDist(r) / Math.Max(1f, maxD);
                r.Ring = d < 0.36f ? 1 : d < 0.68f ? 2 : 3;
                r.Biome = biomes[rng.Next(biomes.Length)];
            }
            var cap = Regions[CapitalRegion];
            cap.IsCapital = true; cap.Ring = 0; cap.Biome = Biome.Heartland;
        }

        void PickBreaches(Rng rng)
        {
            float a0 = rng.Range(0f, (float)Math.PI * 2f);
            for (int k = 0; k < Config.BreachCount; k++)
            {
                float target = a0 + k * (float)Math.PI * 2f / Config.BreachCount;
                Region best = null; float bestScore = float.MaxValue;
                foreach (var r in Regions)
                {
                    if (r.IsBreach || r.IsCapital || r.Ring < 3) continue;
                    bool nearOther = false;
                    foreach (int b in BreachRegions) if (r.Neighbors.Contains(b)) nearOther = true;
                    if (nearOther) continue;
                    float ang = (float)Math.Atan2(r.Cy - H / 2f, r.Cx - W / 2f);
                    float diff = Math.Abs(AngleDiff(ang, target));
                    float score = diff - CentreDist(r) * 0.01f;
                    if (score < bestScore) { bestScore = score; best = r; }
                }
                if (best == null) continue;
                best.IsBreach = true;
                best.Biome = Biome.Ruinland;
                best.Stability = 0;
                BreachRegions.Add(best.Id);
                int far = best.CenterTile; float fd = -1;
                foreach (int t in best.Tiles)
                {
                    float dx = X(t) - W / 2f, dy = Y(t) - H / 2f;
                    float d = dx * dx + dy * dy;
                    if (d > fd) { fd = d; far = t; }
                }
                // pull slightly inward so it is never on the very last coastal tile
                int bx = X(far), by = Y(far);
                int mid = Idx((bx + X(best.CenterTile)) / 2, (by + Y(best.CenterTile)) / 2);
                BreachTiles.Add(Land[mid] && RegionOf[mid] == best.Id ? mid : far);
            }
        }

        // ---------- Helpers ----------

        float CentreDist(Region r)
        {
            float dx = r.Cx - W / 2f, dy = (r.Cy - H / 2f) * (W / (float)H) * 1.2f;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        static float AngleDiff(float a, float b)
        {
            float d = a - b;
            while (d > Math.PI) d -= (float)Math.PI * 2f;
            while (d < -Math.PI) d += (float)Math.PI * 2f;
            return d;
        }

        public float Dist(int a, int b)
        {
            float dx = X(a) - X(b), dy = Y(a) - Y(b);
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public int NearestLand(int x, int y)
        {
            int best = -1; float bd = float.MaxValue;
            for (int i = 0; i < Land.Length; i++)
            {
                if (!Land[i]) continue;
                float dx = X(i) - x, dy = Y(i) - y, d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        public IEnumerable<int> Neighbours4(int i)
        {
            int x = X(i), y = Y(i);
            if (x > 0) yield return i - 1;
            if (x < W - 1) yield return i + 1;
            if (y > 0) yield return i - W;
            if (y < H - 1) yield return i + W;
        }

        /// <summary>A random passable tile of a region (not cracked). Returns -1 if none.</summary>
        public int RandomOpenTile(Region r, Rng rng)
        {
            for (int tries = 0; tries < 40; tries++)
            {
                int t = r.Tiles[rng.Next(r.Tiles.Count)];
                if (!Crack[t]) return t;
            }
            foreach (int t in r.Tiles) if (!Crack[t]) return t;
            return -1;
        }

        /// <summary>Draw fissures through a region as short random walks.</summary>
        public void AddCracks(Region r, Rng rng, int walks, int minLen, int maxLen)
        {
            var inRegion = new HashSet<int>(r.Tiles);
            for (int w = 0; w < walks; w++)
            {
                int t = r.Tiles[rng.Next(r.Tiles.Count)];
                int len = rng.Range(minLen, maxLen + 1);
                int dx = rng.Chance(0.5f) ? 1 : -1, dy = rng.Chance(0.5f) ? 1 : -1;
                bool horizontal = rng.Chance(0.5f);
                for (int s = 0; s < len; s++)
                {
                    if (t != r.CenterTile) Crack[t] = true;
                    int x = X(t), y = Y(t);
                    if (horizontal) { x += dx; if (rng.Chance(0.4f)) y += dy; }
                    else { y += dy; if (rng.Chance(0.4f)) x += dx; }
                    if (!InBounds(x, y)) break;
                    int nt = Idx(x, y);
                    if (!inRegion.Contains(nt)) break;
                    t = nt;
                }
            }
            Version++;
        }

        public void HealCracks(Region r)
        {
            foreach (int t in r.Tiles) Crack[t] = false;
            Version++;
        }
    }

    /// <summary>Small seeded value noise, good enough for coastlines.</summary>
    public class ValueNoise
    {
        readonly float[] grid;
        const int N = 64;

        public ValueNoise(Rng rng, int unused)
        {
            grid = new float[N * N];
            for (int i = 0; i < grid.Length; i++) grid[i] = rng.Value;
        }

        float G(int x, int y) => grid[(((y % N) + N) % N) * N + (((x % N) + N) % N)];

        public float Sample(float x, float y)
        {
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = G(x0, y0), b = G(x0 + 1, y0), c = G(x0, y0 + 1), d = G(x0 + 1, y0 + 1);
            return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy;
        }
    }
}
