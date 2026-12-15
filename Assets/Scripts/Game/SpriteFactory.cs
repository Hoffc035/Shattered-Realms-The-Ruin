using System;
using UnityEngine;

namespace ShatteredRealms.Game
{
    /// <summary>
    /// Generates simple white grey-box sprites at runtime, so the prototype needs no art assets.
    /// Each sprite is 1 world unit across; tint and scale them with a SpriteRenderer.
    /// </summary>
    public static class SpriteFactory
    {
        const int Size = 64;
        static Sprite circle, ring, diamond, spike, castle, crown, square, dot, eye;

        public static Sprite Circle => circle ? circle : (circle = Make((x, y) => Disc(x, y, 0.46f)));
        public static Sprite Ring => ring ? ring : (ring = Make((x, y) => Mathf.Min(Disc(x, y, 0.48f), 1f - Disc(x, y, 0.38f))));
        public static Sprite Diamond => diamond ? diamond : (diamond = Make((x, y) => Edge(0.42f - (Mathf.Abs(x) + Mathf.Abs(y) * 0.7f))));
        public static Sprite Square => square ? square : (square = Make((x, y) => Edge(0.45f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)))));
        public static Sprite Dot => dot ? dot : (dot = Make((x, y) => Disc(x, y, 0.2f)));

        public static Sprite Spike => spike ? spike : (spike = Make((x, y) =>
        {
            float a = Mathf.Atan2(y, x);
            float r = 0.3f + 0.14f * Mathf.Abs(Mathf.Sin(a * 4f));
            return Disc(x, y, r);
        }));

        public static Sprite Eye => eye ? eye : (eye = Make((x, y) =>
        {
            float outer = Mathf.Min(Disc(x, y, 0.48f), 1f - Disc(x, y, 0.4f));
            float slit = Edge(0.12f - Mathf.Abs(x) - Mathf.Abs(y) * 0.25f);
            return Mathf.Max(outer, slit);
        }));

        public static Sprite Castle => castle ? castle : (castle = Make((x, y) =>
        {
            // body
            float body = Edge(0.36f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y + 0.08f) * 1.25f));
            // three crenels on top
            float cren = 0f;
            for (int i = -1; i <= 1; i++)
                cren = Mathf.Max(cren, Edge(0.09f - Mathf.Max(Mathf.Abs(x - i * 0.27f), Mathf.Abs(y - 0.3f))));
            // gate (cut out)
            float gate = Edge(0.09f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y + 0.28f)));
            return Mathf.Clamp01(Mathf.Max(body, cren) - gate);
        }));

        public static Sprite Crown => crown ? crown : (crown = Make((x, y) =>
        {
            float band = Edge(Mathf.Min(0.36f - Mathf.Abs(x), 0.09f - Mathf.Abs(y + 0.2f)));
            float points = 0f;
            for (int i = -1; i <= 1; i++)
            {
                float px = x - i * 0.27f;
                float halfWidth = 0.13f * (0.3f - y) / 0.42f;
                points = Mathf.Max(points, Edge(Mathf.Min(Mathf.Min(y + 0.15f, 0.3f - y), halfWidth - Mathf.Abs(px))));
            }
            return Mathf.Max(band, points);
        }));

        static float Disc(float x, float y, float r) => Edge(r - Mathf.Sqrt(x * x + y * y));
        static float Edge(float d) => Mathf.Clamp01(d * Size * 0.9f + 0.5f);

        static Sprite Make(Func<float, float, float> alpha)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[Size * Size];
            for (int j = 0; j < Size; j++)
                for (int i = 0; i < Size; i++)
                {
                    float x = (i + 0.5f) / Size - 0.5f, y = (j + 0.5f) / Size - 0.5f;
                    byte a = (byte)(Mathf.Clamp01(alpha(x, y)) * 255);
                    px[j * Size + i] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
        }
    }
}
