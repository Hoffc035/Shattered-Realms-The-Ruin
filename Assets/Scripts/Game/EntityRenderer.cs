using System.Collections.Generic;
using UnityEngine;

namespace ShatteredRealms.Game
{
    /// <summary>
    /// Immediate-mode sprite drawing over a pool of SpriteRenderers.
    /// Call Begin, then Draw for every visible thing, then End.
    /// </summary>
    public class EntityRenderer : MonoBehaviour
    {
        readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
        int used;

        public void Begin() { used = 0; }

        public void Draw(Sprite sprite, Vector2 pos, float size, Color color, int order, float rotation = 0f)
        {
            SpriteRenderer r;
            if (used < pool.Count) r = pool[used];
            else
            {
                var go = new GameObject("e");
                go.transform.SetParent(transform, false);
                r = go.AddComponent<SpriteRenderer>();
                pool.Add(r);
            }
            used++;
            if (!r.enabled) r.enabled = true;
            r.sprite = sprite;
            r.color = color;
            r.sortingOrder = order;
            var t = r.transform;
            t.localPosition = new Vector3(pos.x, pos.y, 0f);
            t.localScale = new Vector3(size, size, 1f);
            t.localRotation = Quaternion.Euler(0, 0, rotation);
        }

        /// <summary>A dotted line, used for march routes and drag orders.</summary>
        public void DrawDots(Vector2 a, Vector2 b, float spacing, float size, Color color, int order, float phase = 0f)
        {
            float d = Vector2.Distance(a, b);
            if (d < 0.01f) return;
            int n = Mathf.Min(200, Mathf.FloorToInt(d / spacing));
            float offset = Mathf.Repeat(phase, spacing);
            for (int i = 0; i <= n; i++)
            {
                float t = (i * spacing + offset) / d;
                if (t > 1f) break;
                Draw(SpriteFactory.Dot, Vector2.Lerp(a, b, t), size, color, order);
            }
        }

        public void End()
        {
            for (int i = used; i < pool.Count; i++)
                if (pool[i].enabled) pool[i].enabled = false;
        }
    }
}
