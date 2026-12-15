using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    public partial class World
    {
        /// <summary>Launch a march. Returns null and an error message if it can't go.</summary>
        public March Launch(Kingdom k, Commander cmd, float troops, MissionType mission, object target, int targetTile, out string error)
        {
            error = null;
            troops = (float)Math.Floor(Math.Min(troops, k.Troops));
            if (troops < 5) { error = "Send at least 5 troops."; return null; }
            if (ActiveMarches(k) >= k.MarchSlots()) { error = "All march slots are in use. Upgrade your Keep for more."; return null; }
            if (cmd != null && cmd.Busy) { error = cmd.Name + " is already leading a march."; return null; }
            var path = FindPath(k.City.Tile, targetTile, out float _);
            if (path == null) { error = "No route there. Cracks or sea block the way."; return null; }

            k.Troops -= troops;
            if (cmd != null) cmd.Busy = true;
            var m = new March
            {
                Id = NewId(), Owner = k, Commander = cmd, Troops = troops, Mission = mission, Target = target,
                TargetTile = targetTile, Path = path, PathPos = 0, X = k.City.X, Y = k.City.Y, State = MarchState.Outbound
            };
            Marches.Add(m);
            return m;
        }

        public int ActiveMarches(Kingdom k)
        {
            int n = 0;
            foreach (var m in Marches) if (m.Owner == k && m.State != MarchState.Done) n++;
            return n;
        }

        public float MarchPower(March m)
        {
            float cmdBonus = m.Commander != null ? 1f + 0.04f * (m.Commander.Level - 1) : 1f;
            return m.Troops * m.Owner.PowerMult() * cmdBonus;
        }

        void UpdateMarches(float dt)
        {
            for (int i = Marches.Count - 1; i >= 0; i--)
            {
                var m = Marches[i];
                if (m.State == MarchState.Done) { Marches.RemoveAt(i); continue; }
                switch (m.State)
                {
                    case MarchState.Outbound:
                        TrackMovingTarget(m, dt);
                        if (Move(m, dt)) Arrive(m);
                        break;
                    case MarchState.Returning:
                        if (Move(m, dt)) ArriveHome(m);
                        break;
                    case MarchState.Working:
                        Work(m, dt);
                        break;
                    case MarchState.Stationed:
                        GuardPosition(m, dt);
                        break;
                }
                if (m.Troops < 1 && m.State != MarchState.Done)
                {
                    m.State = MarchState.Done;
                    if (m.Commander != null) m.Commander.Busy = false;
                    if (m.Owner.IsPlayer) Log("Your march was wiped out.", EventKind.Danger, m.X, m.Y, true);
                }
            }
        }

        void TrackMovingTarget(March m, float dt)
        {
            if (!(m.Target is BlightHost h) || h.Dead) return;
            m.RepathTimer -= dt;
            if (m.RepathTimer > 0) return;
            m.RepathTimer = 1f;
            int ht = Map.TileAt(h.X, h.Y);
            if (ht < 0 || ht == m.TargetTile) return;
            int cur = Map.TileAt(m.X, m.Y);
            var p = FindPath(cur, ht, out float _);
            if (p != null) { m.Path = p; m.PathPos = 0; m.TargetTile = ht; }
        }

        /// <summary>Moves along the path; returns true when the end is reached.</summary>
        bool Move(March m, float dt)
        {
            float budget = Config.MarchSpeed * m.SpeedMult * dt;
            int guard = 0;
            while (budget > 0 && m.PathPos < m.Path.Count && guard++ < 16)
            {
                int t = m.Path[m.PathPos];
                float c = TileCost(t);
                if (float.IsInfinity(c))
                {
                    if (t == m.Path[m.Path.Count - 1]) c = 6f; // destination tile itself cracked: allow stepping on
                    else if (!Repath(m)) return true;
                    else continue;
                }
                float tx = Map.X(t) + 0.5f, ty = Map.Y(t) + 0.5f;
                float d = Dist(m.X, m.Y, tx, ty);
                float step = budget / c;
                if (step >= d)
                {
                    m.X = tx; m.Y = ty;
                    budget -= d * c;
                    m.PathPos++;
                    var reg = Map.RegionOf[t] >= 0 ? Map.Regions[Map.RegionOf[t]] : null;
                    if (reg != null && reg.IsFallen) m.Troops *= 1f - Config.AbyssAttritionPerTile;
                }
                else
                {
                    m.X += (tx - m.X) / d * step;
                    m.Y += (ty - m.Y) / d * step;
                    budget = 0;
                }
            }
            return m.PathPos >= m.Path.Count;
        }

        bool Repath(March m)
        {
            int cur = Map.TileAt(m.X, m.Y);
            int goal = m.State == MarchState.Returning ? m.Owner.City.Tile : m.TargetTile;
            var p = FindPath(cur, goal, out float _);
            if (p == null)
            {
                if (m.State == MarchState.Returning)
                {
                    // Cut off from home: ferried back across the broken land.
                    m.X = m.Owner.City.X; m.Y = m.Owner.City.Y;
                    m.Path = new List<int>(); m.PathPos = 0;
                    return false;
                }
                m.Result = "turned back, the way was cut";
                StartReturn(m);
                return true;
            }
            m.Path = p; m.PathPos = 0;
            return true;
        }

        void StartReturn(March m)
        {
            m.State = MarchState.Returning;
            int cur = Map.TileAt(m.X, m.Y);
            var p = FindPath(cur, m.Owner.City.Tile, out float _);
            if (p == null)
            {
                m.X = m.Owner.City.X; m.Y = m.Owner.City.Y;
                p = new List<int>();
            }
            m.Path = p; m.PathPos = 0;
        }

        /// <summary>Make every returning march of a kingdom re-route (its city moved).</summary>
        void RerouteHome(Kingdom k)
        {
            foreach (var m in Marches)
                if (m.Owner == k && m.State == MarchState.Returning) StartReturn(m);
        }

        void ArriveHome(March m)
        {
            var k = m.Owner;
            k.Troops += m.Troops;
            k.Res.Add(m.Carry);
            k.Stats.Gathered += m.Carry[Res.Food] + m.Carry[Res.Wood] + m.Carry[Res.Stone] + m.Carry[Res.Ore];
            if (m.Commander != null) { m.Commander.Busy = false; m.Commander.GainXp(10 + m.Troops * 0.05f); }
            m.State = MarchState.Done;
            if (k.IsPlayer && m.Carry.Total() > 0.5f)
                Log("March home with " + m.Carry + ".", EventKind.Good, k.City.X, k.City.Y, false);
        }

        void Arrive(March m)
        {
            switch (m.Mission)
            {
                case MissionType.Gather:
                    {
                        var n = m.Target as ResourceNode;
                        if (n == null || n.Amount <= 0 || !Nodes.Contains(n)) { m.Result = "the node was gone"; StartReturn(m); return; }
                        if (n.Occupant != null && n.Occupant != m && n.Occupant.State == MarchState.Working) { m.Result = "the node was taken"; StartReturn(m); return; }
                        n.Occupant = m;
                        m.State = MarchState.Working;
                        return;
                    }
                case MissionType.Hunt:
                    {
                        var h = m.Target as BlightHost;
                        if (h == null || h.Dead) { m.Result = "the host was gone"; StartReturn(m); return; }
                        if (Dist(m.X, m.Y, h.X, h.Y) > 1.8f)
                        {
                            int ht = Map.TileAt(h.X, h.Y);
                            var p = FindPath(Map.TileAt(m.X, m.Y), ht, out float _);
                            if (p != null) { m.Path = p; m.PathPos = 0; m.TargetTile = ht; return; }
                            StartReturn(m); return;
                        }
                        FightHost(m, h);
                        StartReturn(m);
                        return;
                    }
                case MissionType.SealRift:
                    {
                        var r = m.Target as Rift;
                        if (r == null || r.Dead) { m.Result = "the Rift was already sealed"; StartReturn(m); return; }
                        FightRift(m, r);
                        StartReturn(m);
                        return;
                    }
                case MissionType.AttackCity:
                    {
                        var c = m.Target as City;
                        if (c == null) { StartReturn(m); return; }
                        if (Dist(m.X, m.Y, c.X, c.Y) > 1.5f)
                        {
                            // the city relocated
                            var p = FindPath(Map.TileAt(m.X, m.Y), c.Tile, out float _);
                            if (p != null) { m.Path = p; m.PathPos = 0; m.TargetTile = c.Tile; return; }
                            StartReturn(m); return;
                        }
                        FightCity(m, c);
                        if (m.State != MarchState.Done) StartReturn(m);
                        return;
                    }
                case MissionType.Move:
                    m.State = MarchState.Stationed;
                    if (m.Owner.IsPlayer) Log("Army holding position in " + RegionName(Map.RegionOf[Map.TileAt(m.X, m.Y)]) + ".", EventKind.Info, m.X, m.Y, false);
                    return;
                case MissionType.Capital:
                    FightCapital(m);
                    return;
                case MissionType.Core:
                    FightCore(m);
                    StartReturn(m);
                    return;
                case MissionType.BuildPylon:
                    {
                        var reg = Map.RegionAt(m.X, m.Y);
                        if (reg != null && reg.IsLand)
                        {
                            Pylons.Add(new Pylon { X = m.X, Y = m.Y, Region = reg.Id, Owner = m.Owner.Id });
                            if (m.Owner.IsPlayer) Log("Anchor Pylon raised in " + reg.Name + ".", EventKind.Good, m.X, m.Y, true);
                        }
                        StartReturn(m);
                        return;
                    }
            }
        }

        /// <summary>
        /// A stationed army guards its spot: it engages any Blight Host that comes close,
        /// and it counts as a defender for The Ruin's director.
        /// </summary>
        void GuardPosition(March m, float dt)
        {
            m.RepathTimer -= dt;
            if (m.RepathTimer > 0) return;
            m.RepathTimer = 0.5f;
            foreach (var h in Hosts)
            {
                if (h.Dead || Dist(m.X, m.Y, h.X, h.Y) > 2.5f) continue;
                FightHost(m, h);
                return;
            }
        }

        /// <summary>
        /// Give a march in the field a new order (drag-to-move on the map). Works while it is
        /// marching out, gathering, stationed or heading home.
        /// </summary>
        public bool Redirect(March m, MissionType mission, object target, int targetTile, out string error)
        {
            error = null;
            if (m.State == MarchState.Done) { error = "That march has ended."; return false; }
            int cur = Map.TileAt(m.X, m.Y);
            var path = FindPath(cur, targetTile, out float _);
            if (path == null) { error = "No route there. Cracks or sea block the way."; return false; }
            if (m.Target is ResourceNode n && n.Occupant == m) n.Occupant = null;
            m.Mission = mission;
            m.Target = target;
            m.TargetTile = targetTile;
            m.Path = path;
            m.PathPos = 0;
            m.State = MarchState.Outbound;
            m.Result = null;
            return true;
        }

        public void Recall(March m)
        {
            if (m.State == MarchState.Done || m.State == MarchState.Returning) return;
            if (m.Target is ResourceNode n && n.Occupant == m) n.Occupant = null;
            StartReturn(m);
        }

        void Work(March m, float dt)
        {
            var n = m.Target as ResourceNode;
            float cap = m.Troops * Config.CarryPerTroop;
            if (n == null || !Nodes.Contains(n) || n.Amount <= 0 || m.Carry.Total() >= cap)
            {
                if (n != null && n.Occupant == m) n.Occupant = null;
                if (n != null && n.Amount <= 0) Nodes.Remove(n);
                StartReturn(m);
                return;
            }
            float rate = Config.GatherRate * (m.Has(CmdRole.Pathfinder) ? 1.5f : 1f) * (1f + m.Troops / 120f);
            if (n.Type == Res.Aether) rate *= m.Has(CmdRole.Pathfinder) ? 0.5f : 0.25f;
            float amt = Math.Min(rate * dt, Math.Min(n.Amount, cap - m.Carry.Total()));
            n.Amount -= amt;
            m.Carry[n.Type] += amt;
        }

        // ---------------- Combat ----------------

        void FightHost(March m, BlightHost h)
        {
            float p = MarchPower(m);
            var k = m.Owner;
            var reg = Map.RegionAt(h.X, h.Y);
            if (p >= h.Str)
            {
                m.Troops -= m.Troops * 0.35f * (h.Str / p) * m.LossMult;
                h.Dead = true;
                m.Carry[Res.Shards] += (float)Math.Round((4 + h.Str / 10f) * (h.IsHerald ? 3 : 1));
                k.Stats.RuinKills++;
                if (reg != null) AddStab(reg.Id, Config.HostKillStab * (m.Has(CmdRole.Warden) ? 1.6f : 1f) * (h.IsHerald ? 3 : 1), k);
                if (reg != null && reg.Id != k.City.Region) k.Oath = Math.Min(100, k.Oath + 1f);
                if (m.Commander != null) m.Commander.GainXp(15);
                if (k.IsPlayer) Log((h.IsHerald ? "Herald" : "Blight Host") + " destroyed" + (reg != null ? " in " + reg.Name : "") + ".", EventKind.Good, h.X, h.Y, h.IsHerald);
                else if (h.IsHerald) Log(k.Name + " slew a Herald.", EventKind.Info, h.X, h.Y, true);
            }
            else
            {
                m.Troops -= m.Troops * 0.5f * m.LossMult;
                h.Str -= p * 0.6f;
                if (k.IsPlayer) Log("Your march was beaten back by a Blight Host (" + (int)h.Str + " left).", EventKind.Danger, h.X, h.Y, true);
            }
        }

        void FightRift(March m, Rift r)
        {
            float dmg = MarchPower(m) * (m.Has(CmdRole.Breaker) ? 1.4f : 1f);
            r.Hp -= dmg;
            m.Troops -= m.Troops * 0.18f * m.LossMult;
            if (m.Commander != null) m.Commander.GainXp(12);
            if (r.Hp <= 0) SealRift(r, m.Owner, m);
            else if (m.Owner.IsPlayer) Log("Rift in " + RegionName(r.Region) + " damaged (" + (int)r.Hp + " left).", EventKind.Info, r.X, r.Y, false);
        }

        void SealRift(Rift r, Kingdom k, March m)
        {
            r.Dead = true;
            Rifts.Remove(r);
            float mult = m != null && m.Has(CmdRole.Warden) ? 1.5f : 1f;
            AddStab(r.Region, Config.RiftSealStab * mult, k);
            var reg = Map.Regions[r.Region];
            foreach (int nb in reg.Neighbors)
            {
                AddStab(nb, Config.RiftSealNeighbourStab * mult, k);
                var nr = Map.Regions[nb];
                if (nr.IsFallen && Rng.Chance(0.5f)) Rise(nr, "rises again as the Rift is sealed");
            }
            k.Stats.RiftsSealed++;
            k.Oath = Math.Min(100, k.Oath + 3f);
            if (m != null) m.Carry[Res.Shards] += 25;
            Log((k.IsPlayer ? "You sealed" : k.Name + " sealed") + " the Rift in " + reg.Name + ".", EventKind.Good, r.X, r.Y, true);
        }

        void FightCity(March m, City c)
        {
            var atk = m.Owner;
            var def = c.Owner;
            if (atk == def) return;
            bool betrayal = atk.Pacts.Contains(def.Id);
            float atkP = MarchPower(m) * (m.Has(CmdRole.Breaker) ? 1.4f : 1f);
            float defP = def.Troops * Config.CityDefenceMult * def.PowerMult() * (def.IsPlayer ? 1f + 0.05f * def.Lvl(Building.Keep) : 1f);

            if (betrayal) BreakPact(atk, def);
            atk.WarUntil = Time + Config.WarWardDownSeconds;
            Map.Regions[c.Region].WarUntil = Time + 90f;
            Map.Regions[atk.City.Region].WarUntil = Time + 90f;
            def.Grudge[atk.Id] = Time + 200f;

            if (atkP > defP)
            {
                m.Troops -= m.Troops * 0.35f * (defP / Math.Max(1f, atkP)) * m.LossMult;
                def.Troops -= def.Troops * 0.5f;
                float cap = m.Troops * Config.CarryPerTroop;
                var loot = new ResBag();
                for (int i = 0; i < 4; i++)
                {
                    float avail = def.IsPlayer ? Math.Max(0, def.Res.V[i] - 150f) * 0.2f : 40f * def.Level;
                    loot.V[i] = avail;
                }
                float total = loot.Total();
                if (total > cap) loot = loot.Scaled(cap / total);
                if (def.IsPlayer) def.Res.Sub(loot);
                m.Carry.Add(loot);
                atk.Stats.BattlesWon++; def.Stats.BattlesLost++;
                if (m.Commander != null) m.Commander.GainXp(20);
                bool show = atk.IsPlayer || def.IsPlayer;
                Log(atk.Name + " sacked " + (def.IsPlayer ? "your city" : def.Name) + (def.IsPlayer ? " and carried off " + loot : "") + ".", def.IsPlayer ? EventKind.Danger : EventKind.War, c.X, c.Y, show);
            }
            else
            {
                m.Troops -= m.Troops * 0.6f * m.LossMult;
                def.Troops -= Math.Min(def.Troops, atkP * 0.3f / Config.CityDefenceMult);
                def.Stats.BattlesWon++; atk.Stats.BattlesLost++;
                bool show = atk.IsPlayer || def.IsPlayer;
                Log((def.IsPlayer ? "Your walls held against " + atk.Name : atk.Name + " was repelled by " + def.Name) + ".", def.IsPlayer ? EventKind.Good : EventKind.War, c.X, c.Y, show);
            }
        }

        void FightCapital(March m)
        {
            var k = m.Owner;
            if (Capital.Lost || !Capital.Open) { m.Result = "the Capital is closed"; StartReturn(m); return; }
            if (Capital.Owner == k.Id)
            {
                Capital.Garrison += m.Troops;
                FinishIntoGarrison(m);
                return;
            }
            if (Capital.Owner >= 0 && k.Pacts.Contains(Capital.Owner)) BreakPact(k, Kingdoms[Capital.Owner]);
            float atkP = MarchPower(m);
            float defMult = Capital.Owner >= 0 ? Kingdoms[Capital.Owner].PowerMult() : 1f;
            float defP = Capital.Garrison * 1.15f * defMult;
            if (Capital.Owner >= 0) k.WarUntil = Time + Config.WarWardDownSeconds;
            if (atkP > defP)
            {
                m.Troops -= m.Troops * 0.4f * (defP / Math.Max(1f, atkP)) * m.LossMult;
                string prev = Capital.Owner >= 0 ? Kingdoms[Capital.Owner].Name : "its guards";
                Capital.Owner = k.Id;
                Capital.Garrison = m.Troops;
                k.Stats.BattlesWon++;
                Log((k.IsPlayer ? "You took" : k.Name + " took") + " the Capital from " + prev + ".", k.IsPlayer ? EventKind.Good : EventKind.War, Capital.X, Capital.Y, true);
                FinishIntoGarrison(m);
            }
            else
            {
                m.Troops -= m.Troops * 0.6f * m.LossMult;
                Capital.Garrison -= Math.Min(Capital.Garrison, atkP * 0.5f / 1.15f);
                k.Stats.BattlesLost++;
                if (k.IsPlayer) Log("Your assault on the Capital failed (" + (int)Capital.Garrison + " defenders left).", EventKind.Danger, Capital.X, Capital.Y, true);
                StartReturn(m);
            }
        }

        void FinishIntoGarrison(March m)
        {
            m.State = MarchState.Done;
            if (m.Commander != null) { m.Commander.Busy = false; m.Commander.GainXp(25); }
        }

        void FightCore(March m)
        {
            if (!Core.Revealed || Core.Sealed) { m.Result = "the Core is not open"; return; }
            float reduction = Math.Min(0.75f, 0.15f * ActiveRifts());
            float dmg = MarchPower(m) * (m.Has(CmdRole.Breaker) ? 1.4f : 1f) * (1f - reduction);
            Core.Hp -= dmg;
            m.Owner.Stats.CoreDamage += dmg;
            m.Owner.Oath = Math.Min(100, m.Owner.Oath + 2f);
            m.Troops -= m.Troops * 0.2f * m.LossMult;
            m.Carry[Res.Shards] += 15;
            if (m.Commander != null) m.Commander.GainXp(20);
            if (m.Owner.IsPlayer) Log("You struck the Core for " + (int)dmg + (reduction > 0 ? " (Rifts shield it " + (int)(reduction * 100) + "%)" : "") + ".", EventKind.Good, Core.X, Core.Y, false);
            if (Core.Hp <= 0) SealCore(m.Owner);
        }

        void SealCore(Kingdom k)
        {
            Core.Hp = 0;
            Core.Sealed = true;
            foreach (var h in Hosts) h.Dead = true;
            Hosts.Clear();
            Rifts.Clear();
            foreach (var kk in Kingdoms) kk.Oath = Math.Min(100, kk.Oath + 10);
            Log("The Core is sealed" + (k.IsPlayer ? " by your final blow" : " by " + k.Name) + "! The Ruin goes still and the land begins to heal.", EventKind.Good, Core.X, Core.Y, true);
        }

        public void AddStab(int regionId, float amount, Kingdom k)
        {
            if (regionId < 0) return;
            var r = Map.Regions[regionId];
            if (r.IsBreach || r.IsFallen) return;
            float before = r.Stability;
            r.Stability = Math.Min(100f, r.Stability + amount);
            if (k != null) k.Stats.StabRestored += r.Stability - before;
            if (r.State == RegionState.Falling && r.Stability > Config.FallSaveAbove)
            {
                r.State = RegionState.Fractured;
                Log(r.Name + " was pulled back from the brink.", EventKind.Good, r.Cx, r.Cy, true);
            }
        }
    }
}
