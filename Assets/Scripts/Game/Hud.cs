using System;
using System.Collections.Generic;
using ShatteredRealms.Sim;
using UnityEngine;

namespace ShatteredRealms.Game
{
    /// <summary>
    /// Grey-box mobile HUD drawn with IMGUI. Layout is in a 720-wide virtual portrait
    /// space and scaled to the screen; fonts are sized per frame so text stays crisp.
    /// It also forwards pointer events that land on the map to the GameController.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        public enum Tab { None, City, Armies, Realm, Chronicle }

        GameController gc;
        World W => gc.World;

        Tab tab = Tab.None;
        Pick selection;
        bool selectionOpen, composerOpen, endOpen, helpOpen;
        Order compose;
        Commander composeCmd;
        float composeTroops;
        bool confirmReset;

        // sheet scrolling
        float scroll, contentHeight;
        bool sheetPointer, sheetDragging;
        Vector2 sheetDownPos;
        bool sliderDrag;

        class ToastItem { public string Text; public Color Color; public float Until; public bool HasPos; public Vector2 Pos; }
        readonly List<ToastItem> toasts = new List<ToastItem>();
        int seenEvents;

        readonly List<Rect> uiRects = new List<Rect>();
        float s = 1f, VW = 720f, VH = 1280f;
        const float TOP = 150f, BOT = 112f;
        Texture2D white;
        GUIStyle textStyle, clickStyle;

        public void Init(GameController controller)
        {
            gc = controller;
            white = Texture2D.whiteTexture;
            helpOpen = PlayerPrefs.GetInt("sr_help_seen", 0) == 0;
        }

        public void OnNewSeason()
        {
            endOpen = false; composerOpen = false; selectionOpen = false; tab = Tab.None;
            toasts.Clear();
            seenEvents = 0;
        }

        public void ShowEndScreen() { endOpen = true; composerOpen = selectionOpen = false; tab = Tab.None; }

        public void OpenTab(Tab t)
        {
            tab = tab == t ? Tab.None : t;
            selectionOpen = composerOpen = false;
            scroll = 0;
        }

        public void OpenSelection(Pick p)
        {
            selection = p;
            selectionOpen = p != null;
            composerOpen = false;
            tab = Tab.None;
            scroll = 0;
        }

        public void OpenComposer(Order o)
        {
            compose = o;
            composerOpen = true;
            selectionOpen = false;
            tab = Tab.None;
            scroll = 0;
            var p = W.Player;
            CmdRole want = o.Mission == MissionType.Hunt ? CmdRole.Vanguard
                : o.Mission == MissionType.Gather ? CmdRole.Pathfinder
                : o.Mission == MissionType.Move || o.Mission == MissionType.BuildPylon ? CmdRole.Warden
                : CmdRole.Breaker;
            composeCmd = null;
            foreach (var c in p.Commanders) if (!c.Busy && c.Role == want) composeCmd = c;
            if (composeCmd == null) foreach (var c in p.Commanders) if (!c.Busy) { composeCmd = c; break; }
            float avail = Mathf.Floor(p.Troops);
            switch (o.Mission)
            {
                case MissionType.Hunt: composeTroops = Mathf.Ceil(((BlightHost)o.Target).Str * 1.6f / p.PowerMult()); break;
                case MissionType.Gather: composeTroops = 40; break;
                case MissionType.BuildPylon: composeTroops = 10; break;
                case MissionType.Move: composeTroops = avail * 0.5f; break;
                default: composeTroops = avail * 0.8f; break;
            }
            composeTroops = Mathf.Clamp(Mathf.Round(composeTroops), Mathf.Min(5, avail), avail);
        }

        public void Toast(string text, Color color)
        {
            toasts.Insert(0, new ToastItem { Text = text, Color = color, Until = Time.unscaledTime + 4f });
            if (toasts.Count > 3) toasts.RemoveAt(toasts.Count - 1);
        }

        void Update()
        {
            if (W == null) return;
            int newCount = W.EventCounter - seenEvents;
            if (newCount <= 0) return;
            int start = Mathf.Max(0, W.Events.Count - newCount);
            for (int i = start; i < W.Events.Count; i++)
            {
                var e = W.Events[i];
                if (!e.Important) continue;
                toasts.Insert(0, new ToastItem { Text = e.Text, Color = Palette.Event(e.Kind), Until = Time.unscaledTime + 6f, HasPos = e.HasPos, Pos = new Vector2(e.X, e.Y) });
            }
            while (toasts.Count > 3) toasts.RemoveAt(toasts.Count - 1);
            seenEvents = W.EventCounter;
        }

        // ---------------- IMGUI helpers ----------------

        Rect R(float x, float y, float w, float h) => new Rect(x * s, y * s, w * s, h * s);

        void Fill(float x, float y, float w, float h, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(R(x, y, w, h), white);
            GUI.color = old;
        }

        void Block(float x, float y, float w, float h) => uiRects.Add(R(x, y, w, h));

        void Text(float x, float y, float w, float h, string text, int size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft, bool bold = false, bool wrap = false)
        {
            textStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * s));
            textStyle.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            textStyle.alignment = anchor;
            textStyle.wordWrap = wrap;
            textStyle.normal.textColor = c;
            GUI.Label(R(x, y, w, h), text, textStyle);
        }

        float TextHeight(string text, int size, float w)
        {
            textStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * s));
            textStyle.wordWrap = true;
            textStyle.fontStyle = FontStyle.Normal;
            return textStyle.CalcHeight(new GUIContent(text), w * s) / s;
        }

        bool Button(float x, float y, float w, float h, string text, bool enabled = true, Color? bg = null, int size = 24)
        {
            Color b = bg ?? Palette.Button;
            if (!enabled) b = Color.Lerp(b, Palette.Ink, 0.55f);
            Fill(x, y, w, h, b);
            Text(x + 6, y, w - 12, h, text, size, enabled ? Palette.Text : Palette.TextDim, TextAnchor.MiddleCenter, true, true);
            bool clicked = GUI.Button(R(x, y, w, h), GUIContent.none, clickStyle);
            return clicked && enabled;
        }

        static string Clock(float seconds)
        {
            int t = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (t / 60) + ":" + (t % 60).ToString("00");
        }

        static string Num(float v) => v >= 10000 ? (v / 1000f).ToString("0.#") + "k" : ((int)v).ToString();

        bool OverUI(Vector2 guiPos)
        {
            foreach (var r in uiRects) if (r.Contains(guiPos)) return true;
            return false;
        }

        // ---------------- Main ----------------

        void OnGUI()
        {
            if (gc == null || W == null) return;
            if (textStyle == null)
            {
                textStyle = new GUIStyle(GUI.skin.label) { richText = false, clipping = TextClipping.Clip };
                textStyle.padding = new RectOffset(0, 0, 0, 0);
                clickStyle = new GUIStyle();
            }
            s = Mathf.Min(Screen.width / 720f, Screen.height / 1280f);
            if (s <= 0) return;
            VW = Screen.width / s; VH = Screen.height / s;
            uiRects.Clear();

            if (Event.current.type == EventType.Repaint) DrawWorldLabels();
            DrawTopBar();
            DrawToasts();
            DrawMapButtons();
            DrawBottomBar();

            if (endOpen) DrawEndScreen();
            else if (helpOpen) DrawHelp();
            else if (composerOpen) DrawComposer();
            else if (selectionOpen && selection != null) DrawSelection();
            else if (tab != Tab.None) DrawTab();

            DrawDragLabel();
            ForwardMapEvents();
        }

        void ForwardMapEvents()
        {
            var e = Event.current;
            Vector2 screen = new Vector2(e.mousePosition.x, Screen.height - e.mousePosition.y);
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button != 0 || OverUI(e.mousePosition) || endOpen || helpOpen) return;
                    gc.PointerDown(screen);
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (!gc.PointerActive) return;
                    gc.PointerMove(screen);
                    e.Use();
                    break;
                case EventType.MouseUp:
                    if (!gc.PointerActive) return;
                    gc.PointerUp(screen);
                    e.Use();
                    break;
                case EventType.ScrollWheel:
                    if (OverUI(e.mousePosition)) return;
                    gc.Scroll(e.delta.y);
                    e.Use();
                    break;
            }
        }

        // ---------------- Top bar, toasts, bottom bar ----------------

        void DrawTopBar()
        {
            Block(0, 0, VW, TOP + 52);
            Fill(0, 0, VW, TOP, Palette.Panel);
            var w = W;
            Text(18, 8, VW - 360, 26, "Season " + w.SeasonNumber + " · " + Names.Age(w.Age), 19, Palette.TextDim);
            string phase = w.Phase == Phase.Ended ? "Season over" : Names.Phase(w.Phase) + " · " + Clock(w.PhaseTimeLeft);
            Text(18, 32, VW - 360, 34, phase, 27, w.Phase >= Phase.Converge ? Palette.Gold : Palette.Text, TextAnchor.MiddleLeft, true);

            float bx = VW - 16 - 4 * 62 - 58;
            if (Button(bx, 12, 50, 52, "?")) helpOpen = true;
            float[] speeds = { 0f, 1f, 2f, 4f };
            string[] labels = { "II", "1x", "2x", "4x" };
            for (int i = 0; i < 4; i++)
            {
                bool on = Mathf.Approximately(gc.Speed, speeds[i]);
                if (Button(bx + 58 + i * 62, 12, 56, 52, labels[i], true, on ? Palette.ButtonHot : Palette.Button, 22)) gc.Speed = speeds[i];
            }

            var p = w.Player;
            float cw = (VW - 24) / 6f;
            for (int i = 0; i < 6; i++)
            {
                var r = (Res)i;
                float x = 12 + i * cw;
                Fill(x + 4, 80, 10, 10, Palette.Resource(r));
                Text(x + 20, 72, cw - 20, 24, Names.Res(r), 17, Palette.TextDim);
                Text(x + 4, 98, cw - 6, 34, Num(p.Res[r]), 25, Palette.Text, TextAnchor.MiddleLeft, true);
            }

            Fill(0, TOP, VW, 52, new Color(0, 0, 0, 0.45f));
            string obj = w.Phase == Phase.Ended ? "The season is over." : w.Objective;
            Text(18, TOP, VW - 36, 52, obj, 18, Palette.Text, TextAnchor.MiddleLeft, false, true);
        }

        void DrawToasts()
        {
            float y = TOP + 60;
            for (int i = 0; i < toasts.Count; i++)
            {
                var t = toasts[i];
                if (Time.unscaledTime > t.Until) { toasts.RemoveAt(i); i--; continue; }
                float h = Mathf.Max(50, TextHeight(t.Text, 19, VW - 60) + 14);
                Block(12, y, VW - 24, h);
                Fill(12, y, VW - 24, h, Palette.Panel);
                Fill(12, y, 7, h, t.Color);
                Text(28, y, VW - 52, h, t.Text, 19, Palette.Text, TextAnchor.MiddleLeft, false, true);
                if (GUI.Button(R(12, y, VW - 24, h), GUIContent.none, clickStyle))
                {
                    if (t.HasPos) gc.FrameOn(t.Pos.x, t.Pos.y, 18f);
                    toasts.RemoveAt(i);
                    return;
                }
                y += h + 6;
            }
        }

        void DrawMapButtons()
        {
            float x = VW - 92, y = VH - BOT - 236;
            Block(x, y, 80, 224);
            if (Button(x, y, 80, 68, "+", true, Palette.Panel, 34)) gc.Zoom(1f / 1.3f);
            if (Button(x, y + 76, 80, 68, "-", true, Palette.Panel, 34)) gc.Zoom(1.3f);
            if (Button(x, y + 152, 80, 68, "Home", true, Palette.Panel, 20)) gc.FrameOn(W.Player.City.X, W.Player.City.Y, 16f);
        }

        void DrawBottomBar()
        {
            float y = VH - BOT;
            Block(0, y, VW, BOT);
            Fill(0, y, VW, BOT, Palette.Panel);
            string[] names = { "City", "Armies", "Realm", "Chronicle" };
            Tab[] tabs = { Tab.City, Tab.Armies, Tab.Realm, Tab.Chronicle };
            float w = (VW - 16) / 4f;
            for (int i = 0; i < 4; i++)
            {
                bool on = tab == tabs[i] && !selectionOpen && !composerOpen;
                string label = names[i];
                if (tabs[i] == Tab.Armies) label += " " + W.ActiveMarches(W.Player) + "/" + W.Player.MarchSlots();
                if (Button(8 + i * w + 4, y + 12, w - 8, BOT - 24, label, true, on ? Palette.ButtonHot : Palette.Button, 23))
                    OpenTab(tabs[i]);
            }
        }

        // ---------------- World labels ----------------

        void WorldLabel(Vector2 world, float dyWorld, string text, int size, Color c, bool bold = false)
        {
            var sp = gc.WorldToScreen(new Vector2(world.x, world.y + dyWorld));
            float gx = sp.x / s, gy = (Screen.height - sp.y) / s;
            if (gy < TOP + 40 || gy > VH - BOT) return;
            float w = 260;
            Text(gx - w / 2 + 1.5f, gy - 15 + 1.5f, w, 30, text, size, new Color(0, 0, 0, 0.85f), TextAnchor.MiddleCenter, bold);
            Text(gx - w / 2, gy - 15, w, 30, text, size, c, TextAnchor.MiddleCenter, bold);
        }

        void DrawWorldLabels()
        {
            var w = W;
            float zoom = gc.Cam.orthographicSize;
            bool close = zoom < 16f;

            foreach (var r in w.Map.Regions)
            {
                if (r.IsBreach) continue;
                var c = new Vector2(r.Cx, r.Cy);
                if (r.State == RegionState.Falling)
                    WorldLabel(c, 0, r.Name + " falls in " + Mathf.CeilToInt(r.FallTimer) + "s", 22, Palette.Danger, true);
                else if (r.IsFallen)
                {
                    if (close) WorldLabel(c, 0, r.Name + " (fallen)" + (r.RiseTimer > 0 ? " rises in " + Mathf.CeilToInt(r.RiseTimer) + "s" : ""), 17, Palette.Ruin);
                }
                else if (r.State != RegionState.Stable)
                    WorldLabel(c, 0, r.Name + " " + Mathf.RoundToInt(r.Stability) + "%", 18, r.State == RegionState.Fractured ? Palette.Hex(0xff9f43) : Palette.Hex(0xd9c8ff), true);
                else if (close)
                    WorldLabel(c, 0, r.Name, 16, Palette.Text.WithAlpha(0.7f));
            }

            foreach (var k in w.Kingdoms)
                WorldLabel(new Vector2(k.City.X, k.City.Y), -1.3f, k.IsPlayer ? "You · " + Mathf.FloorToInt(k.Troops) : k.Name, 18, Palette.Kingdom(k.Id), true);

            if (!w.Capital.Lost)
            {
                string cap = !w.Capital.Open ? "Capital (opens in Converge)" : w.Capital.Owner < 0 ? "Capital · guards " + (int)w.Capital.Garrison : "Capital · " + (w.Capital.Owner == 0 ? "yours" : w.Kingdoms[w.Capital.Owner].Name) + " " + (int)w.Capital.Garrison;
                WorldLabel(new Vector2(w.Capital.X, w.Capital.Y), -1.4f, cap, 17, Palette.Gold, true);
            }
            if (w.Core.Revealed)
                WorldLabel(new Vector2(w.Core.X, w.Core.Y), -2.0f, w.Core.Sealed ? "Core sealed" : "Core " + (int)w.Core.Hp + "/" + (int)w.Core.MaxHp, 19, w.Core.Sealed ? Palette.Gold : Palette.Hex(0xff4df0), true);

            foreach (var rf in w.Rifts)
                if (!rf.Dead) WorldLabel(new Vector2(rf.X, rf.Y), -1.1f, "Rift " + (int)rf.Hp, 16, Palette.Hex(0xff4df0), true);
            foreach (var h in w.Hosts)
                if (!h.Dead && (close || h.IsHerald)) WorldLabel(new Vector2(h.X, h.Y), 0.9f, (h.IsHerald ? "Herald " : "") + (int)h.Str, 15, Palette.Hex(0xe2c2ff), true);
            if (close)
                foreach (var m in w.Marches)
                    if (m.Owner.IsPlayer && m.State != MarchState.Done)
                        WorldLabel(new Vector2(m.X, m.Y), 0.9f, ((int)m.Troops).ToString(), 15, Palette.Text, true);
        }

        void DrawDragLabel()
        {
            if (!(gc.Drag == GameController.DragKind.March || gc.Drag == GameController.DragKind.City) || !gc.DragMoved) return;
            var o = gc.DragOrder;
            var sp = gc.WorldToScreen(gc.DragWorld);
            float gx = sp.x / s, gy = (Screen.height - sp.y) / s - 110;
            float w = 360;
            gx = Mathf.Clamp(gx - w / 2, 8, VW - w - 8);
            Fill(gx, gy, w, 56, Palette.Panel);
            Fill(gx, gy, 7, 56, o.Valid ? Palette.Gold : Palette.TextDim);
            Text(gx + 16, gy, w - 24, 56, o.Label ?? "", 20, o.Valid ? Palette.Text : Palette.TextDim, TextAnchor.MiddleLeft, true, true);
        }

        // ---------------- Sheets ----------------

        /// <summary>Draws a bottom sheet frame and handles drag scrolling. Returns the content rect (virtual).</summary>
        Rect BeginSheet(string title, float height, out bool closed)
        {
            closed = false;
            height = Mathf.Min(height, VH - BOT - TOP - 60);
            float y = VH - BOT - height;
            Block(0, y, VW, height);
            Fill(0, y, VW, height, Palette.Panel);
            Fill(0, y, VW, 3, Palette.Ruin.WithAlpha(0.7f));
            Text(20, y + 8, VW - 120, 52, title, 26, Palette.Text, TextAnchor.MiddleLeft, true);
            if (Button(VW - 88, y + 10, 72, 48, "Close", true, Palette.Button, 19)) closed = true;
            var content = new Rect(0, y + 66, VW, height - 70);
            HandleSheetScroll(content);
            GUI.BeginGroup(R(content.x, content.y, content.width, content.height));
            return content;
        }

        void EndSheet(Rect content, float usedHeight)
        {
            GUI.EndGroup();
            contentHeight = usedHeight;
            scroll = Mathf.Clamp(scroll, 0, Mathf.Max(0, contentHeight - content.height));
        }

        void HandleSheetScroll(Rect content)
        {
            var e = Event.current;
            var rect = R(content.x, content.y, content.width, content.height);
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (rect.Contains(e.mousePosition)) { sheetPointer = true; sheetDragging = false; sheetDownPos = e.mousePosition; }
                    break;
                case EventType.MouseDrag:
                    if (!sheetPointer || sliderDrag) break;
                    if (!sheetDragging && Vector2.Distance(e.mousePosition, sheetDownPos) > 12 * s) { sheetDragging = true; GUIUtility.hotControl = 0; }
                    if (sheetDragging) { scroll -= e.delta.y / s; e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (sheetPointer) { sheetPointer = false; if (sheetDragging) { sheetDragging = false; e.Use(); } }
                    break;
                case EventType.ScrollWheel:
                    if (rect.Contains(e.mousePosition)) { scroll += e.delta.y * 12f; e.Use(); }
                    break;
            }
        }

        // ---------------- Selection ----------------

        void DrawSelection()
        {
            var p = selection;
            var w = W;
            string title; var lines = new List<string>(); var actions = new List<KeyValuePair<string, Action>>();
            Region reg = p.Tile >= 0 && w.Map.RegionOf[p.Tile] >= 0 ? w.Map.Regions[w.Map.RegionOf[p.Tile]] : null;
            string where = reg != null ? reg.Name + " (" + (reg.IsBreach ? "Ruinland" : Names.State(reg.State) + (reg.IsLand ? " " + Mathf.RoundToInt(reg.Stability) + "%" : "")) + ")" : "the sea";

            switch (p.Kind)
            {
                case PickKind.Host:
                    {
                        var h = (BlightHost)p.Obj;
                        if (h.Dead) { selectionOpen = false; return; }
                        title = h.IsHerald ? "Herald of the Ruin" : "Blight Host";
                        lines.Add("Strength " + (int)h.Str + " · in " + where);
                        lines.Add(h.Lurking ? "Lurking: drains Stability here and will plant a Rift if left alone." : h.TargetCity != null ? "Marching on " + (h.TargetCity.Owner.IsPlayer ? "your city!" : h.TargetCity.Owner.Name + ".") : "On the move.");
                        actions.Add(Act("Hunt it", MissionType.Hunt, h, p.Tile, "Hunt " + title));
                        break;
                    }
                case PickKind.Rift:
                    {
                        var r = (Rift)p.Obj;
                        if (r.Dead) { selectionOpen = false; return; }
                        title = "Rift";
                        lines.Add((int)r.Hp + " / " + (int)r.MaxHp + " · in " + where);
                        lines.Add("Drains its region and neighbours, and spawns Blight. Sealing it restores Stability and can raise fallen land next to it.");
                        actions.Add(Act("Strike the Rift", MissionType.SealRift, r, p.Tile, "Strike the Rift"));
                        break;
                    }
                case PickKind.Core:
                    title = "The Ruin's Core";
                    lines.Add(w.Core.Sealed ? "Sealed. The Ruin is still." : (int)w.Core.Hp + " / " + (int)w.Core.MaxHp + " · regenerates over time");
                    lines.Add("Every open Rift shields it by 15% (max 75%). Seal it before the season ends, or the world Falls.");
                    if (!w.Core.Sealed) actions.Add(Act("Assault the Core", MissionType.Core, w.Core, w.Core.Tile, "Assault the Core"));
                    break;
                case PickKind.Capital:
                    title = "The Capital";
                    if (!w.Capital.Open) lines.Add("Its gates open when the Converge phase begins.");
                    else lines.Add((w.Capital.Owner < 0 ? "Held by its old guards" : w.Capital.Owner == 0 ? "Held by you" : "Held by " + w.Kingdoms[w.Capital.Owner].Name) + " · garrison " + (int)w.Capital.Garrison);
                    lines.Add("Whoever holds it at season end is crowned Sovereign.");
                    if (w.Capital.Open)
                    {
                        actions.Add(Act(w.Capital.Owner == 0 ? "Reinforce" : "Storm it", MissionType.Capital, w.Capital, w.Capital.Tile, w.Capital.Owner == 0 ? "Reinforce the Capital" : "Storm the Capital"));
                        if (w.Capital.Owner == 0) actions.Add(new KeyValuePair<string, Action>("Bring half home", () => { if (!w.RecallGarrison(out string err)) Toast(err, Palette.Danger); }));
                    }
                    break;
                case PickKind.City:
                    {
                        var c = (City)p.Obj;
                        var k = c.Owner;
                        title = k.Name;
                        bool pact = w.Player.Pacts.Contains(k.Id);
                        lines.Add("About " + (int)k.Troops + " troops at home · Oath " + (int)k.Oath + (k.Infected ? " · infected" : ""));
                        lines.Add(pact ? (w.Player.PactNotice.ContainsKey(k.Id) ? "Pact ending soon (notice given)." : "You have a pact. Attacking them breaks it publicly and draws The Ruin to both lands.") : "No pact. " + (k.Grudge.TryGetValue(0, out float g) && g > w.Time ? "They hold a grudge against you." : ""));
                        actions.Add(Act(pact ? "Break pact & attack" : "Attack", MissionType.AttackCity, c, c.Tile, (pact ? "BREAK PACT and attack " : "Attack ") + k.Name));
                        if (!pact) actions.Add(new KeyValuePair<string, Action>("Propose pact", () => { bool ok = w.ProposePact(k, out string msg); Toast(msg, ok ? Palette.Good : Palette.Danger); }));
                        else if (!w.Player.PactNotice.ContainsKey(k.Id)) actions.Add(new KeyValuePair<string, Action>("End pact (30s)", () => w.DissolvePact(k)));
                        break;
                    }
                case PickKind.Node:
                    {
                        var n = (ResourceNode)p.Obj;
                        title = Names.Res(n.Type) + (n.Type == Res.Aether ? " vein" : " field");
                        lines.Add((int)n.Amount + " left · in " + where);
                        if (n.Type == Res.Aether) lines.Add("Aether only seeps up near the front. Spend it on high Keep levels and to finish builds instantly.");
                        actions.Add(Act("Gather", MissionType.Gather, n, n.Tile, "Gather " + Names.Res(n.Type)));
                        break;
                    }
                case PickKind.March:
                    {
                        var m = (March)p.Obj;
                        if (m.State == MarchState.Done) { selectionOpen = false; return; }
                        title = (m.Commander != null ? m.Commander.Name : "Returning garrison");
                        lines.Add((int)m.Troops + " troops · " + MissionText(m));
                        lines.Add("Drag this army on the map to give it new orders.");
                        if (m.State != MarchState.Returning) actions.Add(new KeyValuePair<string, Action>("Recall home", () => { w.Recall(m); selectionOpen = false; }));
                        break;
                    }
                case PickKind.Pylon:
                    title = "Anchor Pylon";
                    lines.Add("Restores Stability in " + where + ". Blight Hosts lurking here will wear it down.");
                    break;
                case PickKind.Breach:
                    title = "Breach";
                    lines.Add("The Ruin pours into the world here. Breaches can't be destroyed.");
                    lines.Add("The Ruin's Core is revealed at one of them when the Converge phase begins.");
                    break;
                default:
                    {
                        title = reg != null ? reg.Name : "Open sea";
                        if (reg == null) { lines.Add(W.Age == Age.Sail ? "Ships can cross, slowly." : W.Age == Age.Ice ? "Freezes into land bridges in winter." : "Impassable."); break; }
                        if (reg.IsBreach) { lines.Add("Ruinland around a Breach. Slow to cross."); break; }
                        lines.Add(reg.Biome + " · " + Names.State(reg.State) + (reg.IsLand ? " · Stability " + Mathf.RoundToInt(reg.Stability) + "%" : ""));
                        if (reg.IsFallen) lines.Add("Fallen land: armies can cross the abyss, slowly and with losses." + (reg.RiseTimer > 0 ? " Rises again in " + Mathf.CeilToInt(reg.RiseTimer) + "s." : ""));
                        else lines.Add("Below 70% it cracks, below 40% it fractures, and at 0 it falls after a 20s warning.");
                        bool open = !float.IsInfinity(w.TileCost(p.Tile));
                        if (open) actions.Add(Act("Hold here", MissionType.Move, null, p.Tile, "Move and hold in " + reg.Name));
                        if (open && reg.IsLand) actions.Add(Act("Raise Pylon", MissionType.BuildPylon, null, p.Tile, "Raise an Anchor Pylon in " + reg.Name));
                        break;
                    }
            }

            float sheetH = 70 + 16;
            foreach (var l in lines) sheetH += TextHeight(l, 21, VW - 40) + 8;
            if (actions.Count > 0) sheetH += 84;
            var content = BeginSheet(title, sheetH + 10, out bool closed);
            float y = 6 - scroll;
            foreach (var l in lines)
            {
                float lh = TextHeight(l, 21, VW - 40);
                Text(20, y, VW - 40, lh, l, 21, Palette.Text, TextAnchor.UpperLeft, false, true);
                y += lh + 8;
            }
            y += 6;
            if (actions.Count > 0)
            {
                float bw = (VW - 40 - (actions.Count - 1) * 10) / actions.Count;
                for (int i = 0; i < actions.Count; i++)
                    if (Button(20 + i * (bw + 10), y, bw, 66, actions[i].Key, true, Palette.ButtonHot, 22)) actions[i].Value();
                y += 76;
            }
            EndSheet(content, y + scroll);
            if (closed) { selectionOpen = false; gc.Selected = null; }
        }

        KeyValuePair<string, Action> Act(string label, MissionType mission, object target, int tile, string orderLabel)
        {
            return new KeyValuePair<string, Action>(label, () =>
            {
                var w = W;
                Vector2 pos = tile >= 0 ? new Vector2(w.Map.X(tile) + 0.5f, w.Map.Y(tile) + 0.5f) : Vector2.zero;
                OpenComposer(new Order { Valid = true, Mission = mission, Target = target, Tile = tile, Label = orderLabel, Pos = pos });
            });
        }

        string MissionText(March m)
        {
            string what;
            switch (m.Mission)
            {
                case MissionType.Gather: what = "gathering"; break;
                case MissionType.Hunt: what = "hunting Blight"; break;
                case MissionType.SealRift: what = "striking a Rift"; break;
                case MissionType.AttackCity: what = "attacking " + ((City)m.Target).Owner.Name; break;
                case MissionType.Capital: what = "marching on the Capital"; break;
                case MissionType.Core: what = "assaulting the Core"; break;
                case MissionType.BuildPylon: what = "raising a Pylon"; break;
                default: what = "moving"; break;
            }
            switch (m.State)
            {
                case MarchState.Returning: return "heading home" + (m.Carry.Total() > 0.5f ? " with " + m.Carry : "");
                case MarchState.Working: return "gathering (" + (int)m.Carry.Total() + " carried)";
                case MarchState.Stationed: return "holding position, guarding against Blight";
                default: return what;
            }
        }

        // ---------------- Composer ----------------

        void DrawComposer()
        {
            var w = W; var p = w.Player;
            var o = compose;
            var content = BeginSheet(o.Label, 610, out bool closed);
            float y = 4 - scroll;
            float avail = Mathf.Floor(p.Troops);
            composeTroops = Mathf.Clamp(composeTroops, 0, avail);

            string odds = o.Target != null || o.Mission == MissionType.Capital ? w.Odds(o.Mission, o.Target, composeTroops, composeCmd) : "";
            float tt = w.TravelTime(p.City.Tile, o.Tile, composeCmd);
            string info = (odds != "" ? odds + " · " : "") + (tt < 0 ? "No route!" : "Arrives in about " + Mathf.CeilToInt(tt) + "s");
            if (o.Mission == MissionType.BuildPylon) info = "Costs " + w.PylonCost() + " · " + info;
            if (o.Mission == MissionType.Move) info = "The army holds there and fights any Blight that comes close. " + info;
            float ih = TextHeight(info, 21, VW - 40);
            Text(20, y, VW - 40, ih, info, 21, tt < 0 ? Palette.Danger : Palette.Gold, TextAnchor.UpperLeft, true, true);
            y += ih + 12;

            Text(20, y, VW - 40, 30, "Commander", 20, Palette.TextDim);
            y += 34;
            float cw = (VW - 50) / 2f;
            for (int i = 0; i < p.Commanders.Count; i++)
            {
                var c = p.Commanders[i];
                float cx = 20 + (i % 2) * (cw + 10), cy = y + (i / 2) * 84;
                bool on = composeCmd == c;
                string label = c.Name + " · Lv" + c.Level + "\n" + (c.Busy ? "on a march" : Names.Role(c.Role));
                if (Button(cx, cy, cw, 76, label, !c.Busy, on ? Palette.ButtonHot : Palette.Button, 18)) composeCmd = on ? null : c;
                if (on) Fill(cx, cy + 72, cw, 4, Palette.Gold);
            }
            y += 2 * 84 + 8;

            Text(20, y, VW - 40, 34, "Troops: " + (int)composeTroops + " of " + (int)avail + " in your city", 22, Palette.Text, TextAnchor.MiddleLeft, true);
            y += 40;
            composeTroops = Slider(20, y, VW - 40, 56, composeTroops, 0, Mathf.Max(1, avail));
            y += 66;
            float qb = (VW - 70) / 4f;
            if (Button(20, y, qb, 52, "-10", true, Palette.Button, 20)) composeTroops = Mathf.Max(0, composeTroops - 10);
            if (Button(30 + qb, y, qb, 52, "+10", true, Palette.Button, 20)) composeTroops = Mathf.Min(avail, composeTroops + 10);
            if (Button(40 + 2 * qb, y, qb, 52, "Half", true, Palette.Button, 20)) composeTroops = Mathf.Floor(avail / 2);
            if (Button(50 + 3 * qb, y, qb, 52, "All", true, Palette.Button, 20)) composeTroops = avail;
            y += 64;

            bool canSend = composeTroops >= 5 && tt >= 0;
            if (Button(20, y, VW - 40, 74, "Send army", canSend, Palette.Hex(0x2f7a55), 26))
            {
                var m = w.PlayerSend(composeCmd, composeTroops, o.Mission, o.Target, o.Tile, out string err);
                if (m == null) Toast(err, Palette.Danger);
                else { Toast("Army sent: " + o.Label, Palette.Good); composerOpen = false; gc.Selected = null; }
            }
            y += 84;
            EndSheet(content, y + scroll);
            if (closed) composerOpen = false;
        }

        float Slider(float x, float y, float w, float h, float value, float min, float max)
        {
            Fill(x, y + h / 2 - 6, w, 12, Palette.Button);
            float t = Mathf.InverseLerp(min, max, value);
            Fill(x, y + h / 2 - 6, w * t, 12, Palette.Gold);
            Fill(x + w * t - 16, y, 32, h, Palette.Text);
            var e = Event.current;
            var rect = R(x - 10, y, w + 20, h);
            if (e.type == EventType.MouseDown && rect.Contains(e.mousePosition)) { sliderDrag = true; e.Use(); }
            if (sliderDrag && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            {
                float nt = Mathf.Clamp01((e.mousePosition.x - x * s) / (w * s));
                value = Mathf.Round(Mathf.Lerp(min, max, nt));
                e.Use();
            }
            if (sliderDrag && e.type == EventType.MouseUp) { sliderDrag = false; e.Use(); }
            return value;
        }

        // ---------------- Tabs ----------------

        void DrawTab()
        {
            switch (tab)
            {
                case Tab.City: DrawCityTab(); break;
                case Tab.Armies: DrawArmiesTab(); break;
                case Tab.Realm: DrawRealmTab(); break;
                case Tab.Chronicle: DrawChronicleTab(); break;
            }
        }

        void DrawCityTab()
        {
            var w = W; var p = w.Player;
            var reg = w.Map.Regions[p.City.Region];
            var content = BeginSheet("Your city · " + reg.Name, VH * 0.62f, out bool closed);
            float y = 4 - scroll;
            float x = 20, cw = VW - 40;

            Text(x, y, cw, 30, "Home region: " + Names.State(reg.State) + " " + Mathf.RoundToInt(reg.Stability) + "% · Ward " + (p.WardActive(w.Time) ? "up" : "DOWN for " + Mathf.CeilToInt(p.WarUntil - w.Time) + "s (you attacked a player)"), 19, p.WardActive(w.Time) ? Palette.TextDim : Palette.Danger);
            y += 36;

            Text(x, y, cw * 0.55f, 60, "Troops " + (int)p.Troops + " / " + (int)p.TroopCap(), 24, Palette.Text, TextAnchor.MiddleLeft, true);
            if (p.TrainAmount > 0)
                Text(x + cw * 0.5f, y, cw * 0.5f, 60, "Training " + p.TrainAmount + " · " + Mathf.CeilToInt(p.TrainRemaining) + "s", 20, Palette.Gold, TextAnchor.MiddleRight);
            else
            {
                bool ok = w.CanTrain(out string why);
                if (Button(x + cw * 0.45f, y, cw * 0.55f, 60, ok ? "Train " + Config.TrainBatch + " (" + w.TrainCost() + ")" : "Train: " + why, ok, Palette.ButtonHot, 18)) w.StartTrain();
            }
            y += 70;

            if (p.Infected)
            {
                if (Button(x, y, cw, 56, "Cleanse the Plague (" + World.CleanseCost + " Shards)", p.Res[Res.Shards] >= World.CleanseCost, Palette.Hex(0x4f6b2a), 20)) w.Cleanse();
                y += 64;
            }

            if (p.BuildingInProgress.HasValue)
            {
                var b = p.BuildingInProgress.Value;
                Fill(x, y, cw, 60, Palette.PanelLight);
                Fill(x, y + 54, cw * (1f - p.BuildRemaining / Mathf.Max(0.01f, p.BuildTotal)), 6, Palette.Gold);
                Text(x + 12, y, cw * 0.55f, 54, "Upgrading " + Names.Building(b) + " · " + Mathf.CeilToInt(p.BuildRemaining) + "s", 20, Palette.Text, TextAnchor.MiddleLeft, true);
                int ae = w.AetherToFinish();
                if (Button(x + cw * 0.58f, y + 6, cw * 0.42f - 6, 42, "Finish (" + ae + " Aether)", p.Res[Res.Aether] >= ae, Palette.Hex(0x1f6f7a), 18)) w.FinishBuildWithAether();
                y += 70;
            }

            foreach (Building b in Enum.GetValues(typeof(Building)))
            {
                float rh = 104;
                Fill(x, y, cw, rh - 8, Palette.PanelLight);
                Text(x + 12, y + 4, cw * 0.55f, 34, Names.Building(b) + " · Lv " + p.Lvl(b), 22, Palette.Text, TextAnchor.MiddleLeft, true);
                Text(x + 12, y + 36, cw * 0.55f, 56, Names.BuildingInfo(b), 16, Palette.TextDim, TextAnchor.UpperLeft, false, true);
                bool ok = w.CanUpgrade(b, out string why);
                string label = ok ? "Upgrade\n" + w.UpgradeCost(b) : why + "\n" + w.UpgradeCost(b);
                if (Button(x + cw * 0.58f, y + 6, cw * 0.42f - 6, rh - 20, label, ok, Palette.ButtonHot, 16)) w.StartUpgrade(b);
                y += rh;
            }

            y += 8;
            Text(x, y, cw, 34, "Commanders", 22, Palette.Text, TextAnchor.MiddleLeft, true);
            y += 38;
            foreach (var c in p.Commanders)
            {
                Text(x, y, cw, 30, c.Name + " (" + c.Faction + ") · Lv " + c.Level + (c.Busy ? " · on a march" : ""), 19, Palette.Text);
                Text(x, y + 28, cw, 28, Names.Role(c.Role), 17, Palette.TextDim);
                y += 62;
            }

            bool any = false;
            for (int i = 0; i < 3; i++) if (gc.Legacy.Equipped[i]) any = true;
            if (any)
            {
                y += 6;
                Text(x, y, cw, 30, "Heirlooms equipped", 20, Palette.Gold, TextAnchor.MiddleLeft, true);
                y += 32;
                for (int i = 0; i < 3; i++)
                    if (gc.Legacy.Equipped[i]) { Text(x, y, cw, 28, HeirloomInfo.Name[i] + ": " + HeirloomInfo.Effect[i], 17, Palette.TextDim); y += 30; }
            }
            EndSheet(content, y + scroll + 10);
            if (closed) tab = Tab.None;
        }

        void DrawArmiesTab()
        {
            var w = W; var p = w.Player;
            var content = BeginSheet("Armies · " + w.ActiveMarches(p) + "/" + p.MarchSlots() + " slots", VH * 0.5f, out bool closed);
            float y = 4 - scroll, x = 20, cw = VW - 40;
            string hint = "Drag from your city to any target to send an army. Drag an army in the field to redirect it; drop it on open land to hold there, or on your city to bring it home.";
            float hh = TextHeight(hint, 19, cw);
            Text(x, y, cw, hh, hint, 19, Palette.TextDim, TextAnchor.UpperLeft, false, true);
            y += hh + 12;
            bool any = false;
            foreach (var m in w.Marches)
            {
                if (!m.Owner.IsPlayer || m.State == MarchState.Done) continue;
                any = true;
                Fill(x, y, cw, 92, Palette.PanelLight);
                Text(x + 12, y + 4, cw * 0.6f, 34, (m.Commander != null ? m.Commander.Name : "Garrison") + " · " + (int)m.Troops, 21, Palette.Text, TextAnchor.MiddleLeft, true);
                Text(x + 12, y + 38, cw * 0.6f, 50, MissionText(m), 17, Palette.TextDim, TextAnchor.UpperLeft, false, true);
                if (Button(x + cw * 0.62f, y + 10, cw * 0.18f - 6, 72, "Find", true, Palette.Button, 18)) { gc.FrameOn(m.X, m.Y, 16f); tab = Tab.None; }
                if (m.State != MarchState.Returning && Button(x + cw * 0.8f, y + 10, cw * 0.2f - 6, 72, "Recall", true, Palette.ButtonHot, 18)) w.Recall(m);
                y += 100;
            }
            if (!any) { Text(x, y, cw, 40, "No armies in the field.", 20, Palette.Text); y += 44; }
            if (w.Capital.Owner == 0)
            {
                Text(x, y, cw, 40, "Capital garrison: " + (int)w.Capital.Garrison + " troops", 20, Palette.Gold, TextAnchor.MiddleLeft, true);
                y += 44;
            }
            EndSheet(content, y + scroll + 10);
            if (closed) tab = Tab.None;
        }

        void DrawRealmTab()
        {
            var w = W;
            var content = BeginSheet("The realm", VH * 0.62f, out bool closed);
            float y = 4 - scroll, x = 20, cw = VW - 40;

            // Season timeline
            float[] ends = { Config.SettleEnd, Config.HoldEnd, Config.ConvergeEnd, Config.SeasonLength };
            string[] names = { "Settle", "Hold", "Converge", "Reckoning" };
            float start = 0;
            for (int i = 0; i < 4; i++)
            {
                float sx = x + cw * start / Config.SeasonLength, sw = cw * (ends[i] - start) / Config.SeasonLength;
                bool cur = (int)w.Phase == i;
                Fill(sx + 1, y, sw - 2, 40, cur ? Palette.ButtonHot : Palette.PanelLight);
                Text(sx + 4, y, sw - 8, 40, names[i], 16, cur ? Palette.Text : Palette.TextDim, TextAnchor.MiddleCenter, cur);
                start = ends[i];
            }
            Fill(x + cw * Mathf.Clamp01(w.Time / Config.SeasonLength) - 2, y - 4, 4, 48, Palette.Gold);
            y += 54;

            string[] info =
            {
                Names.Age(w.Age) + ": " + Names.AgeRule(w.Age),
                "The Ruin this season. " + Names.Personality(w.Personality),
                "Core: " + (!w.Core.Revealed ? "hidden until Converge" : w.Core.Sealed ? "SEALED" : (int)w.Core.Hp + " / " + (int)w.Core.MaxHp + ", shielded " + (int)(Mathf.Min(0.75f, 0.15f * w.ActiveRifts()) * 100) + "% by " + w.ActiveRifts() + " Rifts"),
                "Capital: " + (w.Capital.Lost ? "fallen" : !w.Capital.Open ? "closed until Converge" : w.Capital.Owner < 0 ? "held by its guards" : "held by " + (w.Capital.Owner == 0 ? "you" : w.Kingdoms[w.Capital.Owner].Name)),
                "Regions collapsed so far: " + w.RegionsFallen + (w.RegionsRisen > 0 ? " (" + w.RegionsRisen + " rose again)" : "") + " · betrayals: " + w.Betrayals,
            };
            foreach (var line in info)
            {
                float lh = TextHeight(line, 19, cw);
                Text(x, y, cw, lh, line, 19, Palette.Text, TextAnchor.UpperLeft, false, true);
                y += lh + 8;
            }

            y += 8;
            Text(x, y, cw, 34, "Kingdoms", 22, Palette.Text, TextAnchor.MiddleLeft, true);
            y += 40;
            foreach (var k in w.Kingdoms)
            {
                Fill(x, y, cw, 96, Palette.PanelLight);
                Fill(x, y, 8, 96, Palette.Kingdom(k.Id));
                string rel = k.IsPlayer ? "You" : w.Player.Pacts.Contains(k.Id) ? (w.Player.PactNotice.ContainsKey(k.Id) ? "Pact (ending)" : "Pact") : "No pact";
                Text(x + 18, y + 4, cw * 0.6f, 34, k.Name + " · " + rel, 21, Palette.Text, TextAnchor.MiddleLeft, true);
                string pacts = "";
                foreach (int pid in k.Pacts) if (pid != 0 && !k.IsPlayer) pacts += (pacts == "" ? " · pact with " : ", ") + w.Kingdoms[pid].Name;
                Text(x + 18, y + 38, cw * 0.6f, 54, (int)k.Troops + " troops · Oath " + (int)k.Oath + " · " + k.Stats.RuinKills + " Ruin kills" + pacts, 16, Palette.TextDim, TextAnchor.UpperLeft, false, true);
                if (Button(x + cw * 0.62f, y + 12, cw * 0.18f - 6, 72, "Find", true, Palette.Button, 18)) { gc.FrameOn(k.City.X, k.City.Y, 16f); tab = Tab.None; }
                if (!k.IsPlayer)
                {
                    if (!w.Player.Pacts.Contains(k.Id))
                    {
                        if (Button(x + cw * 0.8f, y + 12, cw * 0.2f - 6, 72, "Pact", true, Palette.ButtonHot, 18)) { bool ok = w.ProposePact(k, out string msg); Toast(msg, ok ? Palette.Good : Palette.Danger); }
                    }
                    else if (!w.Player.PactNotice.ContainsKey(k.Id))
                    {
                        if (Button(x + cw * 0.8f, y + 12, cw * 0.2f - 6, 72, "End", true, Palette.Button, 18)) w.DissolvePact(k);
                    }
                }
                y += 104;
            }
            EndSheet(content, y + scroll + 10);
            if (closed) tab = Tab.None;
        }

        void DrawChronicleTab()
        {
            var w = W; var lg = gc.Legacy;
            var content = BeginSheet("Chronicle", VH * 0.62f, out bool closed);
            float y = 4 - scroll, x = 20, cw = VW - 40;
            Text(x, y, cw, 34, "Legacy Marks: " + lg.Marks + " · lifetime " + lg.LifetimeMarks, 21, Palette.Gold, TextAnchor.MiddleLeft, true);
            y += 42;
            Text(x, y, cw, 30, "This season", 20, Palette.Text, TextAnchor.MiddleLeft, true);
            y += 34;
            int shown = 0;
            for (int i = w.Events.Count - 1; i >= 0 && shown < 40; i--, shown++)
            {
                var e = w.Events[i];
                string line = Clock(e.Time) + "  " + e.Text;
                float lh = TextHeight(line, 17, cw);
                Text(x, y, cw, lh, line, 17, Palette.Event(e.Kind), TextAnchor.UpperLeft, false, true);
                y += lh + 4;
            }
            if (lg.Chronicle.Count > 0)
            {
                y += 10;
                Text(x, y, cw, 30, "Past seasons", 20, Palette.Text, TextAnchor.MiddleLeft, true);
                y += 34;
                foreach (var c in lg.Chronicle)
                {
                    float lh = TextHeight(c, 17, cw);
                    Text(x, y, cw, lh, c, 17, Palette.TextDim, TextAnchor.UpperLeft, false, true);
                    y += lh + 8;
                }
            }
            y += 10;
            if (Button(x, y, cw, 52, confirmReset ? "Tap again to wipe all Legacy progress" : "Reset Legacy (testing)", true, confirmReset ? Palette.Danger : Palette.Button, 18))
            {
                if (confirmReset) { confirmReset = false; gc.ResetLegacy(); }
                else confirmReset = true;
            }
            y += 60;
            EndSheet(content, y + scroll + 10);
            if (closed) { tab = Tab.None; confirmReset = false; }
        }

        // ---------------- Overlays ----------------

        void DrawEndScreen()
        {
            var rep = W.Report;
            if (rep == null) return;
            var lg = gc.Legacy;
            Block(0, 0, VW, VH);
            Fill(0, 0, VW, VH, new Color(0.05f, 0.03f, 0.08f, 0.96f));
            float x = 32, cw = VW - 64, y = 70;
            bool good = rep.Outcome == SeasonOutcome.Sealed || rep.Outcome == SeasonOutcome.SealedAndHeld;
            Text(x, y, cw, 34, "Season " + rep.Season + " · " + Names.Age(rep.Age), 22, Palette.TextDim, TextAnchor.MiddleCenter);
            y += 40;
            Text(x, y, cw, 110, rep.Headline, 40, good ? Palette.Gold : Palette.Danger, TextAnchor.MiddleCenter, true, true);
            y += 120;
            float ch = TextHeight(rep.Chronicle, 20, cw);
            Text(x, y, cw, ch, rep.Chronicle, 20, Palette.Text, TextAnchor.UpperCenter, false, true);
            y += ch + 24;

            string[] names = { "Defender", "Conqueror", "Builder", "Diplomat" };
            int[] vals = { rep.Defender, rep.Conqueror, rep.Builder, rep.Diplomat };
            int max = 1; foreach (int v in vals) max = Mathf.Max(max, v);
            for (int i = 0; i < 4; i++)
            {
                Text(x, y, 160, 40, names[i], 21, Palette.Text, TextAnchor.MiddleLeft, true);
                Fill(x + 170, y + 10, (cw - 260) * vals[i] / max, 20, Palette.Gold);
                Text(x + cw - 80, y, 80, 40, vals[i].ToString(), 21, Palette.Text, TextAnchor.MiddleRight, true);
                y += 46;
            }
            Text(x, y, cw, 40, "x" + rep.Multiplier.ToString("0.0") + (good ? " for sealing the Core" : " because the world Fell") + " = " + rep.Total + " Legacy Marks", 21, Palette.Gold, TextAnchor.MiddleCenter, true);
            y += 60;

            Text(x, y, cw, 34, "Heirlooms (you have " + lg.Marks + " Marks)", 22, Palette.Text, TextAnchor.MiddleLeft, true);
            y += 40;
            for (int i = 0; i < 3; i++)
            {
                Fill(x, y, cw, 78, Palette.PanelLight);
                Text(x + 12, y + 2, cw * 0.62f, 36, HeirloomInfo.Name[i], 20, Palette.Text, TextAnchor.MiddleLeft, true);
                Text(x + 12, y + 36, cw * 0.62f, 38, HeirloomInfo.Effect[i], 16, Palette.TextDim, TextAnchor.UpperLeft, false, true);
                var h = (Heirlooms)i;
                if (!lg.Owned[i])
                {
                    if (Button(x + cw * 0.66f, y + 10, cw * 0.34f - 10, 58, "Buy " + HeirloomInfo.Cost[i], lg.Marks >= HeirloomInfo.Cost[i], Palette.ButtonHot, 19)) { lg.Buy(h); gc.SaveLegacy(); }
                }
                else if (Button(x + cw * 0.66f, y + 10, cw * 0.34f - 10, 58, lg.Equipped[i] ? "Equipped" : "Equip", true, lg.Equipped[i] ? Palette.Hex(0x2f7a55) : Palette.Button, 19)) { lg.Toggle(h); gc.SaveLegacy(); }
                y += 86;
            }
            y += 14;
            if (Button(x, Mathf.Max(y, VH - 130), cw, 84, "Begin Season " + lg.Season, true, Palette.Hex(0x2f7a55), 28)) gc.StartSeason();
        }

        void DrawHelp()
        {
            Block(0, 0, VW, VH);
            Fill(0, 0, VW, VH, new Color(0.05f, 0.03f, 0.08f, 0.95f));
            float x = 36, cw = VW - 72, y = 90;
            Text(x, y, cw, 60, "Shattered Realms: The Ruin", 34, Palette.Gold, TextAnchor.MiddleCenter, true);
            y += 64;
            Text(x, y, cw, 34, "Prototype · one season is about 12 minutes", 19, Palette.TextDim, TextAnchor.MiddleCenter);
            y += 54;
            string[] tips =
            {
                "Your city is the blue castle. Tap it to upgrade buildings and train troops.",
                "Drag from your city onto anything to send an army. Drag an army in the field to give it new orders, or drop it on open land to hold there and guard.",
                "The Ruin pours out of the purple Breaches. Hunt its Blight Hosts and seal Rifts before regions crack, fracture and fall into the abyss.",
                "Tap open land to raise an Anchor Pylon, which keeps a region stable.",
                "In Converge the Capital opens and the Core appears. Seal the Core and hold the Capital to win the season.",
                "Pacts keep rivals off your back. Breaking one is announced to everyone, and The Ruin targets both lands.",
                "Pinch or use + and - to zoom, drag empty map to pan, and use the speed buttons up top.",
            };
            foreach (var t in tips)
            {
                float h = TextHeight(t, 21, cw - 30);
                Fill(x, y + 8, 10, 10, Palette.Ruin);
                Text(x + 26, y, cw - 30, h, t, 21, Palette.Text, TextAnchor.UpperLeft, false, true);
                y += h + 16;
            }
            if (Button(x, Mathf.Max(y + 20, VH - 160), cw, 84, "Play", true, Palette.Hex(0x2f7a55), 28))
            {
                helpOpen = false;
                PlayerPrefs.SetInt("sr_help_seen", 1);
                PlayerPrefs.Save();
            }
        }
    }
}
