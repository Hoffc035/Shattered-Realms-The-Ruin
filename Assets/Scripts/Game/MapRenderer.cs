using ShatteredRealms.Sim;
using UnityEngine;

namespace ShatteredRealms.Game
{
    /// <summary>
    /// Paints the tile map into one texture (8 px per tile) and redraws it whenever
    /// the terrain changes: cracks, falls, risings and Ice Age winters.
    /// World units equal tiles, with tile (0,0) at the origin.
    /// </summary>
    public class MapRenderer : MonoBehaviour
    {
        public const int PX = 8;
        World world;
        Texture2D tex;
        Color32[] pixels;
        SpriteRenderer sr;
        int drawnVersion = -1;

        public void Bind(World w)
        {
            world = w;
            int tw = w.Map.W * PX, th = w.Map.H * PX;
            if (tex == null || tex.width != tw || tex.height != th)
            {
                tex = new Texture2D(tw, th, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                pixels = new Color32[tw * th];
                if (sr == null) sr = gameObject.AddComponent<SpriteRenderer>();
                sr.sprite = Sprite.Create(tex, new Rect(0, 0, tw, th), Vector2.zero, PX);
                sr.sortingOrder = 0;
            }
            drawnVersion = -1;
        }

        void LateUpdate()
        {
            if (world == null) return;
            if (world.Map.Version != drawnVersion) Redraw();
        }

        void Redraw()
        {
            var m = world.Map;
            drawnVersion = m.Version;
            int tw = m.W * PX;
            Color water = Palette.Hex(0x1f4a63), shallow = Palette.Hex(0x2f6b85), ice = Palette.Hex(0xcfe3ec);
            Color abyss = Palette.Hex(0x0f0918), abyssGlow = Palette.Hex(0x3b1d5c);
            Color crackDark = Palette.Hex(0x1b0f24), crackGlow = Palette.Hex(0x8e3fd6);
            Color ruinVein = Palette.Hex(0x7a2fb0), risen = Palette.Hex(0xb5835a), sick = Palette.Hex(0x7b6a8a);

            for (int ty = 0; ty < m.H; ty++)
                for (int tx = 0; tx < m.W; tx++)
                {
                    int t = m.Idx(tx, ty);
                    int rid = m.RegionOf[t];
                    Region r = rid >= 0 ? m.Regions[rid] : null;
                    for (int py = 0; py < PX; py++)
                        for (int px = 0; px < PX; px++)
                        {
                            float n = Hash(tx * PX + px, ty * PX + py);
                            Color c;
                            if (r == null)
                            {
                                bool nearLand = NearLand(m, tx, ty);
                                c = world.IsWinter ? ice : nearLand ? shallow : water;
                                if (world.Age == Age.Sail && !world.IsWinter) c = Color.Lerp(c, shallow, 0.25f);
                                c = Shade(c, (n - 0.5f) * 0.06f);
                            }
                            else if (r.IsFallen)
                            {
                                c = n > 0.94f ? abyssGlow : abyss;
                            }
                            else if (r.IsBreach)
                            {
                                c = n > 0.82f ? ruinVein : Palette.RuinDeep;
                            }
                            else if (m.Crack[t])
                            {
                                float cx = Mathf.Abs(px - PX / 2f + 0.5f), cy = Mathf.Abs(py - PX / 2f + 0.5f);
                                c = (cx < 1.2f || cy < 1.2f) && n > 0.3f ? crackGlow : crackDark;
                            }
                            else
                            {
                                c = Palette.Biome(r.Biome);
                                if (r.State == RegionState.Cracked) c = Color.Lerp(c, sick, 0.2f);
                                else if (r.State == RegionState.Fractured || r.State == RegionState.Falling) c = Color.Lerp(c, sick, 0.4f);
                                if (r.Risen) c = Color.Lerp(c, risen, 0.3f);
                                c = Shade(c, (n - 0.5f) * 0.1f);
                                if (IsBorderPixel(m, tx, ty, px, py, rid)) c = Shade(c, -0.22f);
                            }
                            pixels[(ty * PX + py) * tw + tx * PX + px] = c;
                        }
                }
            tex.SetPixels32(pixels);
            tex.Apply(false);
        }

        static bool NearLand(WorldMap m, int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if (m.InBounds(x + dx, y + dy) && m.Land[m.Idx(x + dx, y + dy)]) return true;
            return false;
        }

        static bool IsBorderPixel(WorldMap m, int tx, int ty, int px, int py, int rid)
        {
            if (px == 0 && Other(m, tx - 1, ty, rid)) return true;
            if (px == PX - 1 && Other(m, tx + 1, ty, rid)) return true;
            if (py == 0 && Other(m, tx, ty - 1, rid)) return true;
            if (py == PX - 1 && Other(m, tx, ty + 1, rid)) return true;
            return false;
        }

        static bool Other(WorldMap m, int x, int y, int rid)
        {
            if (!m.InBounds(x, y)) return false;
            int o = m.RegionOf[m.Idx(x, y)];
            return o >= 0 && o != rid;
        }

        static Color Shade(Color c, float amt)
        {
            if (amt >= 0) return Color.Lerp(c, Color.white, amt);
            return Color.Lerp(c, Color.black, -amt);
        }

        static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }
    }
}
