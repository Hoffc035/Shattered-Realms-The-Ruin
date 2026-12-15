using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    /// <summary>
    /// Bot kingdoms standing in for other players. Each has a personality that weighs
    /// fighting The Ruin against fighting its neighbours, and some will break pacts
    /// late in the season when the Capital is in reach.
    /// </summary>
    public partial class World
    {
        void UpdateRivals(float dt)
        {
            foreach (var k in Kingdoms)
            {
                if (k.IsPlayer) continue;
                k.ThinkTimer -= dt;
                if (k.ThinkTimer > 0) continue;
                k.ThinkTimer = Rng.Range(3f, 4.5f);
                if (ActiveMarches(k) >= k.MarchSlots()) continue;
                Think(k);
            }
        }

        struct Option
        {
            public float Score;
            public MissionType Mission;
            public object Target;
            public int Tile;
            public float Troops;
        }

        void Think(Kingdom k)
        {
            var ai = k.Ai;
            float sendable = k.Troops * 0.8f;
            if (sendable < 15) return;
            float pow = k.PowerMult();
            var options = new List<Option>();

            // 1. Blight Hosts threatening us or our pact partners
            foreach (var h in Hosts)
            {
                if (h.Dead) continue;
                float d = Dist(h.X, h.Y, k.City.X, k.City.Y);
                bool nearFriend = false;
                foreach (int p in k.Pacts) if (Dist(h.X, h.Y, Kingdoms[p].City.X, Kingdoms[p].City.Y) < 10) nearFriend = true;
                if (d > 12 && !nearFriend) continue;
                if (sendable * pow < h.Str * 1.2f) continue;
                options.Add(new Option { Score = 30 + 60 * ai.Coop - d, Mission = MissionType.Hunt, Target = h, Tile = Map.TileAt(h.X, h.Y), Troops = Math.Min(sendable, h.Str * 1.7f / pow) });
            }

            // 2. Rifts nearby
            foreach (var r in Rifts)
            {
                if (r.Dead) continue;
                float d = Dist(r.X, r.Y, k.City.X, k.City.Y);
                if (d > 15) continue;
                if (sendable * pow < r.Hp * 0.4f) continue;
                options.Add(new Option { Score = 20 + 50 * ai.Coop - d * 0.5f, Mission = MissionType.SealRift, Target = r, Tile = Map.TileAt(r.X, r.Y), Troops = sendable });
            }

            // 3. The Core
            if (Core.Revealed && !Core.Sealed && sendable > 80)
                options.Add(new Option { Score = 40 * ai.Coop + (Phase == Phase.Reckoning ? 40 : 0), Mission = MissionType.Core, Target = Core, Tile = Core.Tile, Troops = sendable * 0.8f });

            // 4. The Capital
            if (Capital.Open && !Capital.Lost && Capital.Owner != k.Id)
            {
                bool ownerIsFriend = Capital.Owner >= 0 && k.Pacts.Contains(Capital.Owner);
                bool willBetray = ownerIsFriend && Rng.Chance(ai.Treachery * 0.3f);
                if ((!ownerIsFriend || willBetray) && sendable * pow > Capital.Garrison * 1.3f)
                    options.Add(new Option { Score = 30 + 50 * ai.Aggression, Mission = MissionType.Capital, Target = Capital, Tile = Capital.Tile, Troops = Math.Min(sendable, Capital.Garrison * 1.8f + 20) });
            }
            else if (Capital.Open && Capital.Owner == k.Id && Capital.Garrison < 120 && sendable > 40)
            {
                options.Add(new Option { Score = 35, Mission = MissionType.Capital, Target = Capital, Tile = Capital.Tile, Troops = sendable * 0.5f });
            }

            // 5. Attack another kingdom
            foreach (var o in Kingdoms)
            {
                if (o == k) continue;
                bool pact = k.Pacts.Contains(o.Id);
                bool grudge = k.Grudge.TryGetValue(o.Id, out float until) && until > Time;
                if (pact)
                {
                    if (Phase < Phase.Converge || !Rng.Chance(ai.Treachery * 0.05f)) continue;
                }
                float d = Dist(o.City.X, o.City.Y, k.City.X, k.City.Y);
                if (d > 24) continue;
                float defP = o.Troops * Config.CityDefenceMult * o.PowerMult();
                if (sendable * pow * 0.85f < defP) continue;
                float score = ai.Aggression * 45 + (grudge ? 30 : 0) + (o.IsPlayer && o.Oath < 30 ? 15 : 0) - d * 0.5f + Rng.Range(-10f, 10f);
                if (Phase == Phase.Settle) score -= 30;
                options.Add(new Option { Score = score, Mission = MissionType.AttackCity, Target = o.City, Tile = o.City.Tile, Troops = sendable });
            }

            // 6. Gather
            ResourceNode best = null; float bd = float.MaxValue;
            foreach (var n in Nodes)
            {
                if (n.Occupant != null && n.Occupant.State != MarchState.Done) continue;
                float d = Dist(n.X, n.Y, k.City.X, k.City.Y);
                if (d < bd) { bd = d; best = n; }
            }
            if (best != null) options.Add(new Option { Score = 12, Mission = MissionType.Gather, Target = best, Tile = best.Tile, Troops = Math.Min(sendable, 30) });

            if (options.Count == 0) return;
            Option pick = options[0];
            foreach (var o in options) if (o.Score + Rng.Range(0f, 8f) > pick.Score) pick = o;
            if (pick.Tile < 0) return;
            var m = Launch(k, null, pick.Troops, pick.Mission, pick.Target, pick.Tile, out string _);
            if (m != null && pick.Mission == MissionType.AttackCity)
            {
                var target = ((City)pick.Target).Owner;
                if (target.IsPlayer) Log(k.Name + " is marching on your city!", EventKind.Danger, k.City.X, k.City.Y, true);
            }
        }

        // ---------------- Pacts ----------------

        void UpdatePacts()
        {
            foreach (var k in Kingdoms)
            {
                if (k.PactNotice.Count == 0) continue;
                var done = new List<int>();
                foreach (var kv in k.PactNotice) if (Time >= kv.Value) done.Add(kv.Key);
                foreach (int id in done)
                {
                    k.PactNotice.Remove(id);
                    Kingdoms[id].PactNotice.Remove(k.Id);
                    k.Pacts.Remove(id);
                    Kingdoms[id].Pacts.Remove(k.Id);
                    Log("The pact between " + k.Name + " and " + Kingdoms[id].Name + " has ended honourably.", EventKind.Info, 0, 0, k.IsPlayer || Kingdoms[id].IsPlayer, false);
                }
            }
        }

        void BreakPact(Kingdom betrayer, Kingdom victim)
        {
            betrayer.Pacts.Remove(victim.Id);
            victim.Pacts.Remove(betrayer.Id);
            betrayer.PactNotice.Remove(victim.Id);
            victim.PactNotice.Remove(betrayer.Id);
            betrayer.Oath = Math.Max(0, betrayer.Oath - Config.OathBreakPenalty);
            betrayer.Stats.PactsBroken++;
            victim.Grudge[betrayer.Id] = Time + 300f;
            Betrayals++;
            Map.Regions[betrayer.City.Region].PressureUntil = Time + Config.BetrayalPressureSeconds;
            Map.Regions[victim.City.Region].PressureUntil = Time + Config.BetrayalPressureSeconds;
            Log("OATHBREAKER: " + (betrayer.IsPlayer ? "You" : betrayer.Name) + " broke " + (betrayer.IsPlayer ? "your" : "their") + " pact with " + (victim.IsPlayer ? "you" : victim.Name) + ". The Ruin takes notice of both lands.", EventKind.War, betrayer.City.X, betrayer.City.Y, true);
        }
    }
}
