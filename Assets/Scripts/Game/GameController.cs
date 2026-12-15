using System;
using ShatteredRealms.Sim;
using UnityEngine;

namespace ShatteredRealms.Game
{
    public enum PickKind { None, Tile, Node, Host, Rift, Core, Capital, City, March, Pylon, Breach }

    public class Pick
    {
        public PickKind Kind;
        public object Obj;
        public int Tile = -1;
        public Vector2 Pos;
    }

    /// <summary>An order resolved from where the player dropped a drag.</summary>
    public struct Order
    {
        public bool Valid;
        public bool ReturnHome;
        public MissionType Mission;
        public object Target;
        public int Tile;
        public string Label;
        public Vector2 Pos;
    }

    /// <summary>
    /// Owns the season, runs the simulation clock, handles map input (tap, pan, pinch,
    /// drag-to-order) and draws everything on the map each frame.
    /// </summary>
    public class GameController : MonoBehaviour
    {
        public World World { get; private set; }
        public LegacyProfile Legacy { get; private set; }
        public float Speed = 1f;
        public Camera Cam { get; private set; }
        public Pick Selected;

        // drag state
        public enum DragKind { None, Pan, March, City }
        public DragKind Drag;
        public March DragMarch;
        public Vector2 DragWorld;
        public Order DragOrder;

        MapRenderer map;
        EntityRenderer ents;
        Hud hud;
        float accumulator;
        bool reportApplied;
        bool pointerDown;
        Vector2 downScreen, lastScreen;
        bool moved;
        float pinchStartDist, pinchStartSize;
        const string LegacyKey = "sr_legacy_v1";

        public float DpiScale => Screen.dpi > 0 ? Mathf.Clamp(Screen.dpi / 160f, 1f, 4f) : 1f;

        void Awake()
        {
            Application.targetFrameRate = 60;
            Cam = Camera.main;
            if (Cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                Cam = camGo.AddComponent<Camera>();
            }
            Cam.orthographic = true;
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = Palette.Ink;
            Cam.transform.position = new Vector3(0, 0, -10);

            map = new GameObject("Map").AddComponent<MapRenderer>();
            ents = new GameObject("Entities").AddComponent<EntityRenderer>();
            hud = gameObject.AddComponent<Hud>();
            hud.Init(this);

            Legacy = LoadLegacy();
            StartSeason();
        }

        // ---------------- Season lifecycle ----------------

        public void StartSeason()
        {
            int seed = Environment.TickCount & 0x7fffffff;
            World = new World(seed, Legacy);
            map.Bind(World);
            reportApplied = false;
            Selected = null;
            Drag = DragKind.None;
            accumulator = 0;
            FrameOn(World.Player.City.X, World.Player.City.Y, 13f);
            hud.OnNewSeason();
        }

        LegacyProfile LoadLegacy()
        {
            try
            {
                string json = PlayerPrefs.GetString(LegacyKey, "");
                if (!string.IsNullOrEmpty(json))
                {
                    var p = JsonUtility.FromJson<LegacyProfile>(json);
                    if (p != null && p.Owned != null && p.Owned.Length == 3 && p.Equipped != null && p.Equipped.Length == 3) return p;
                }
            }
            catch (Exception e) { Debug.LogWarning("Could not load legacy: " + e.Message); }
            return new LegacyProfile();
        }

        public void SaveLegacy()
        {
            PlayerPrefs.SetString(LegacyKey, JsonUtility.ToJson(Legacy));
            PlayerPrefs.Save();
        }

        public void ResetLegacy()
        {
            Legacy = new LegacyProfile();
            SaveLegacy();
            StartSeason();
        }

        // ---------------- Frame ----------------

        void Update()
        {
            if (World == null) return;
            accumulator += Mathf.Min(Time.deltaTime, 0.25f) * Speed;
            int steps = 0;
            while (accumulator >= 0.1f && steps < 40)
            {
                World.Tick(0.1f);
                accumulator -= 0.1f;
                steps++;
            }
            if (World.Phase == Phase.Ended && !reportApplied && World.Report != null)
            {
                reportApplied = true;
                Legacy.Apply(World.Report);
                SaveLegacy();
                hud.ShowEndScreen();
            }
            HandlePinch();
            ClampCamera();
        }

        void LateUpdate()
        {
            if (World != null) DrawWorld();
        }

        // ---------------- Camera ----------------

        float FitSize()
        {
            float aspect = Mathf.Max(0.3f, Cam.aspect);
            return Mathf.Max(World.Map.H / 2f + 4f, (World.Map.W / 2f + 1f) / aspect);
        }

        public void FrameOn(float x, float y, float tilesAcross)
        {
            Cam.transform.position = new Vector3(x, y, -10);
            Cam.orthographicSize = Mathf.Clamp(tilesAcross / 2f / Mathf.Max(0.3f, Cam.aspect), 5f, FitSize());
        }

        public void Zoom(float factor)
        {
            Cam.orthographicSize = Mathf.Clamp(Cam.orthographicSize * factor, 5f, FitSize());
        }

        void ClampCamera()
        {
            var p = Cam.transform.position;
            p.x = Mathf.Clamp(p.x, 0, World.Map.W);
            p.y = Mathf.Clamp(p.y, -3, World.Map.H + 3);
            Cam.transform.position = p;
        }

        void HandlePinch()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount >= 2)
            {
                var a = Input.GetTouch(0); var b = Input.GetTouch(1);
                float d = Vector2.Distance(a.position, b.position);
                if (a.phase == TouchPhase.Began || b.phase == TouchPhase.Began || pinchStartDist <= 0)
                {
                    pinchStartDist = d; pinchStartSize = Cam.orthographicSize;
                    CancelPointer();
                }
                else if (d > 1f)
                {
                    Cam.orthographicSize = Mathf.Clamp(pinchStartSize * pinchStartDist / d, 5f, FitSize());
                }
                return;
            }
            pinchStartDist = 0;
#endif
        }

        public Vector2 ScreenToWorld(Vector2 screen)
        {
            var w = Cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, 10f));
            return new Vector2(w.x, w.y);
        }

        public Vector2 WorldToScreen(Vector2 world)
        {
            var s = Cam.WorldToScreenPoint(new Vector3(world.x, world.y, 0));
            return new Vector2(s.x, s.y);
        }

        float PickRadius => Mathf.Max(0.7f, 30f * DpiScale * (2f * Cam.orthographicSize / Screen.height));

        // ---------------- Pointer (fed by Hud from IMGUI events; screen coords, origin bottom-left) ----------------

        public void PointerDown(Vector2 screen)
        {
            if (World.Phase == Phase.Ended) return;
            pointerDown = true; moved = false;
            downScreen = lastScreen = screen;
            var w = ScreenToWorld(screen);
            DragMarch = null;
            Drag = DragKind.Pan;
            var m = NearestPlayerMarch(w, PickRadius * 1.2f);
            if (m != null) { Drag = DragKind.March; DragMarch = m; }
            else if (World.Dist(w.x, w.y, World.Player.City.X, World.Player.City.Y) < PickRadius * 1.3f) Drag = DragKind.City;
        }

        public void PointerMove(Vector2 screen)
        {
            if (!pointerDown) return;
            if (!moved && Vector2.Distance(screen, downScreen) > 10f * DpiScale) moved = true;
            if (Drag == DragKind.Pan && moved)
            {
                float unitsPerPixel = 2f * Cam.orthographicSize / Screen.height;
                var delta = (screen - lastScreen) * unitsPerPixel;
                Cam.transform.position -= new Vector3(delta.x, delta.y, 0);
            }
            else if ((Drag == DragKind.March || Drag == DragKind.City) && moved)
            {
                DragWorld = ScreenToWorld(screen);
                DragOrder = ResolveOrder(DragWorld, Drag == DragKind.March);
            }
            lastScreen = screen;
        }

        public void PointerUp(Vector2 screen)
        {
            if (!pointerDown) return;
            pointerDown = false;
            if (!moved)
            {
                Drag = DragKind.None;
                Tap(ScreenToWorld(screen));
                return;
            }
            if (Drag == DragKind.March && DragMarch != null) IssueDragOrder(DragMarch, ResolveOrder(ScreenToWorld(screen), true));
            else if (Drag == DragKind.City)
            {
                var o = ResolveOrder(ScreenToWorld(screen), false);
                if (o.Valid && !o.ReturnHome) hud.OpenComposer(o);
                else if (!o.Valid) hud.Toast(o.Label, Palette.Danger);
            }
            Drag = DragKind.None;
            DragMarch = null;
        }

        public void Scroll(float delta)
        {
            Zoom(delta > 0 ? 1.12f : 1f / 1.12f);
        }

        void CancelPointer()
        {
            pointerDown = false;
            Drag = DragKind.None;
            DragMarch = null;
        }

        void IssueDragOrder(March m, Order o)
        {
            if (!o.Valid) { hud.Toast(o.Label, Palette.Danger); return; }
            if (o.ReturnHome)
            {
                World.Recall(m);
                hud.Toast("Army heading home.", Palette.Text);
                return;
            }
            if (World.Redirect(m, o.Mission, o.Target, o.Tile, out string err)) hud.Toast("New orders: " + o.Label, Palette.Good);
            else hud.Toast(err, Palette.Danger);
        }

        void Tap(Vector2 w)
        {
            var p = PickAt(w, true);
            if (p.Kind == PickKind.City && ((City)p.Obj).Owner.IsPlayer)
            {
                Selected = p;
                hud.OpenTab(Hud.Tab.City);
                return;
            }
            Selected = p.Kind == PickKind.None ? null : p;
            hud.OpenSelection(Selected);
        }

        March NearestPlayerMarch(Vector2 w, float radius)
        {
            March best = null; float bd = radius;
            foreach (var m in World.Marches)
            {
                if (!m.Owner.IsPlayer || m.State == MarchState.Done) continue;
                float d = World.Dist(w.x, w.y, m.X, m.Y);
                if (d < bd) { bd = d; best = m; }
            }
            return best;
        }

        /// <summary>What is at this world point? Marches and pylons are only picked when includeOwn is set.</summary>
        public Pick PickAt(Vector2 w, bool includeOwn)
        {
            float r = PickRadius;
            var wd = World;
            if (includeOwn)
            {
                var m = NearestPlayerMarch(w, r);
                if (m != null) return new Pick { Kind = PickKind.March, Obj = m, Pos = new Vector2(m.X, m.Y) };
            }
            object best = null; PickKind kind = PickKind.None; float bd = float.MaxValue; Vector2 pos = default;
            void Consider(PickKind k, object o, float x, float y, float radius)
            {
                float d = World.Dist(w.x, w.y, x, y);
                if (d < radius && d < bd) { bd = d; best = o; kind = k; pos = new Vector2(x, y); }
            }
            foreach (var h in wd.Hosts) if (!h.Dead) Consider(PickKind.Host, h, h.X, h.Y, r * (h.IsHerald ? 1.5f : 1f));
            foreach (var rf in wd.Rifts) if (!rf.Dead) Consider(PickKind.Rift, rf, rf.X, rf.Y, r * 1.2f);
            if (wd.Core.Revealed) Consider(PickKind.Core, wd.Core, wd.Core.X, wd.Core.Y, r * 1.6f);
            if (!wd.Capital.Lost) Consider(PickKind.Capital, wd.Capital, wd.Capital.X, wd.Capital.Y, r * 1.4f);
            foreach (var k in wd.Kingdoms) Consider(PickKind.City, k.City, k.City.X, k.City.Y, r * 1.4f);
            if (includeOwn) foreach (var p in wd.Pylons) if (!p.Dead) Consider(PickKind.Pylon, p, p.X, p.Y, r);
            foreach (var n in wd.Nodes) Consider(PickKind.Node, n, n.X, n.Y, r);
            if (includeOwn && !wd.Core.Revealed)
                for (int i = 0; i < wd.Map.BreachTiles.Count; i++)
                {
                    int bt = wd.Map.BreachTiles[i];
                    Consider(PickKind.Breach, bt, wd.Map.X(bt) + 0.5f, wd.Map.Y(bt) + 0.5f, r * 1.5f);
                }
            if (best != null)
            {
                int tile = wd.Map.TileAt(pos.x, pos.y);
                return new Pick { Kind = kind, Obj = best, Pos = pos, Tile = tile };
            }
            int t = wd.Map.TileAt(w.x, w.y);
            if (t < 0) return new Pick { Kind = PickKind.None };
            return new Pick { Kind = PickKind.Tile, Tile = t, Pos = new Vector2(wd.Map.X(t) + 0.5f, wd.Map.Y(t) + 0.5f) };
        }

        public Order ResolveOrder(Vector2 w, bool existingMarch)
        {
            var p = PickAt(w, false);
            var o = new Order { Valid = true, Pos = p.Pos, Tile = p.Tile, Target = p.Obj };
            switch (p.Kind)
            {
                case PickKind.Host:
                    var h = (BlightHost)p.Obj;
                    o.Mission = MissionType.Hunt; o.Label = "Hunt " + (h.IsHerald ? "Herald" : "Blight Host") + " (" + (int)h.Str + ")"; break;
                case PickKind.Rift:
                    o.Mission = MissionType.SealRift; o.Label = "Strike the Rift (" + (int)((Rift)p.Obj).Hp + " left)"; break;
                case PickKind.Core:
                    if (World.Core.Sealed) goto default;
                    o.Mission = MissionType.Core; o.Tile = World.Core.Tile; o.Label = "Assault the Core"; break;
                case PickKind.Capital:
                    if (!World.Capital.Open) { o.Valid = false; o.Label = "The Capital opens in the Converge phase."; break; }
                    o.Mission = MissionType.Capital; o.Tile = World.Capital.Tile;
                    o.Label = World.Capital.Owner == 0 ? "Reinforce the Capital" : "Storm the Capital"; break;
                case PickKind.City:
                    var c = (City)p.Obj;
                    if (c.Owner.IsPlayer) { o.ReturnHome = true; o.Label = "Return home"; o.Valid = existingMarch; if (!existingMarch) o.Label = "Drag onto a target to send an army."; break; }
                    o.Mission = MissionType.AttackCity; o.Tile = c.Tile;
                    o.Label = (World.Player.Pacts.Contains(c.Owner.Id) ? "BREAK PACT and attack " : "Attack ") + c.Owner.Name; break;
                case PickKind.Node:
                    var n = (ResourceNode)p.Obj;
                    o.Mission = MissionType.Gather; o.Label = "Gather " + Names.Res(n.Type) + " (" + (int)n.Amount + ")"; break;
                case PickKind.Tile:
                default:
                    if (p.Tile < 0) { o.Valid = false; o.Label = "Off the map."; break; }
                    float cost = World.TileCost(p.Tile);
                    if (float.IsInfinity(cost)) { o.Valid = false; o.Label = World.Map.Land[p.Tile] ? "Armies can't stand in a fissure." : "Armies can't march onto the sea."; break; }
                    o.Mission = MissionType.Move; o.Target = null; o.Pos = new Vector2(World.Map.X(p.Tile) + 0.5f, World.Map.Y(p.Tile) + 0.5f);
                    var reg = World.Map.RegionAt(o.Pos.x, o.Pos.y);
                    o.Label = "Move and hold" + (reg != null ? " in " + reg.Name : ""); break;
            }
            return o;
        }

        // ---------------- Drawing ----------------

        void DrawWorld()
        {
            var w = World;
            float t = Time.time;
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 3f);
            ents.Begin();

            foreach (var r in w.Map.Regions)
                if (r.State == RegionState.Falling)
                    ents.Draw(SpriteFactory.Ring, new Vector2(r.Cx, r.Cy), 3.5f + pulse, Palette.Danger.WithAlpha(0.8f), 5);

            for (int i = 0; i < w.Map.BreachTiles.Count; i++)
            {
                int bt = w.Map.BreachTiles[i];
                var bp = new Vector2(w.Map.X(bt) + 0.5f, w.Map.Y(bt) + 0.5f);
                ents.Draw(SpriteFactory.Spike, bp, 2.6f, Palette.Ruin, 8, t * 25f);
                ents.Draw(SpriteFactory.Circle, bp, 1.1f, Palette.Ink, 9);
            }

            if (w.Core.Revealed)
            {
                var cp = new Vector2(w.Core.X, w.Core.Y);
                if (w.Core.Sealed) ents.Draw(SpriteFactory.Ring, cp, 3f, Palette.Gold, 9);
                else
                {
                    ents.Draw(SpriteFactory.Ring, cp, 3.2f + pulse * 0.6f, Palette.Ruin, 9);
                    ents.Draw(SpriteFactory.Spike, cp, 2.2f, Palette.Hex(0xff4df0), 10, -t * 40f);
                }
            }

            if (!w.Capital.Lost)
            {
                var cp = new Vector2(w.Capital.X, w.Capital.Y);
                if (w.Capital.Owner >= 0) ents.Draw(SpriteFactory.Ring, cp, 2.6f, Palette.Kingdom(w.Capital.Owner), 14);
                ents.Draw(SpriteFactory.Crown, cp, 1.9f, w.Capital.Open ? Palette.Gold : Palette.Gold.WithAlpha(0.55f), 15);
            }

            foreach (var n in w.Nodes)
            {
                var np = new Vector2(n.X, n.Y);
                if (n.Type == Res.Aether) ents.Draw(SpriteFactory.Circle, np, 1.0f + pulse * 0.2f, Palette.Aether.WithAlpha(0.3f), 10);
                ents.Draw(SpriteFactory.Circle, np, 0.55f, Palette.Resource(n.Type), 11);
            }

            foreach (var p in w.Pylons)
                if (!p.Dead) ents.Draw(SpriteFactory.Diamond, new Vector2(p.X, p.Y), 0.9f, Palette.Aether, 12);

            foreach (var k in w.Kingdoms)
            {
                var cp = new Vector2(k.City.X, k.City.Y);
                var col = Palette.Kingdom(k.Id);
                if (k.WardActive(w.Time)) ents.Draw(SpriteFactory.Circle, cp, 3.2f, col.WithAlpha(0.14f), 13);
                if (k.Infected) ents.Draw(SpriteFactory.Ring, cp, 2.4f, Palette.Hex(0x9be36a), 14);
                ents.Draw(SpriteFactory.Castle, cp, k.IsPlayer ? 1.9f : 1.6f, col, 16);
            }

            foreach (var rf in w.Rifts)
                if (!rf.Dead) ents.Draw(SpriteFactory.Eye, new Vector2(rf.X, rf.Y), 1.5f + pulse * 0.25f, Palette.Hex(0xff4df0), 18, t * 30f);

            foreach (var h in w.Hosts)
            {
                if (h.Dead) continue;
                float size = h.IsHerald ? 2.1f : Mathf.Clamp(0.6f + h.Str / 300f, 0.6f, 1.5f);
                ents.Draw(SpriteFactory.Spike, new Vector2(h.X, h.Y), size, h.Lurking ? Palette.Ruin : Palette.Ruin.WithAlpha(0.85f), 20, t * (h.Lurking ? 15f : 60f));
            }

            foreach (var m in w.Marches)
            {
                if (m.State == MarchState.Done) continue;
                var mp = new Vector2(m.X, m.Y);
                var col = Palette.Kingdom(m.Owner.Id);
                if (m.Owner.IsPlayer && (m.State == MarchState.Outbound || m.State == MarchState.Returning) && m.Path != null)
                {
                    var prev = mp;
                    int end = Mathf.Min(m.Path.Count, m.PathPos + 60);
                    for (int i = m.PathPos; i < end; i++)
                    {
                        var np = new Vector2(w.Map.X(m.Path[i]) + 0.5f, w.Map.Y(m.Path[i]) + 0.5f);
                        ents.DrawDots(prev, np, 0.5f, 0.32f, col.WithAlpha(m.State == MarchState.Returning ? 0.35f : 0.7f), 22, -t * 1.5f);
                        prev = np;
                    }
                }
                if (m.Owner.IsPlayer) ents.Draw(SpriteFactory.Ring, mp, 1.05f, Color.white, 24);
                ents.Draw(m.State == MarchState.Stationed ? SpriteFactory.Square : SpriteFactory.Circle, mp, m.Owner.IsPlayer ? 0.85f : 0.65f, col, 25);
            }

            if (Selected != null)
            {
                var sp = Selected.Pos;
                if (Selected.Obj is March sm) sp = new Vector2(sm.X, sm.Y);
                if (Selected.Obj is BlightHost sh) sp = new Vector2(sh.X, sh.Y);
                ents.Draw(SpriteFactory.Ring, sp, 2.2f + pulse * 0.2f, Color.white.WithAlpha(0.9f), 30);
            }

            if ((Drag == DragKind.March || Drag == DragKind.City) && moved)
            {
                Vector2 from = Drag == DragKind.March && DragMarch != null ? new Vector2(DragMarch.X, DragMarch.Y) : new Vector2(w.Player.City.X, w.Player.City.Y);
                var col = DragOrder.Valid ? (DragOrder.Mission == MissionType.AttackCity ? Palette.Danger : Palette.Gold) : Palette.TextDim;
                ents.DrawDots(from, DragWorld, 0.45f, 0.4f, col, 35, t * 2f);
                ents.Draw(SpriteFactory.Ring, DragOrder.Valid ? DragOrder.Pos : DragWorld, 1.8f, col, 36);
            }

            ents.End();
        }

        public bool PointerActive => pointerDown;
        public bool DragMoved => moved;
    }
}
