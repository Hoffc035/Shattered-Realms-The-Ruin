using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    /// <summary>
    /// The Ruin's director AI and the Stability / fracturing rules.
    /// The director scores frontier regions and pushes where the defence is weakest,
    /// where players are at war, and where betrayals happened.
    /// </summary>
    public partial class World
    {
        float directorTimer = 8f;
        float heraldTimer = 60f;

        float PhaseMult
        {
            get
            {
                switch (Phase)
                {
                    case Phase.HoldTheLine: return 1f;
                    case Phase.Converge: return 1.25f;
                    case Phase.Reckoning: return 1.6f;
                    default: return 0f;
                }
            }
        }

        float HostStrength()
        {
            float phase = Phase == Phase.Reckoning ? 1.5f : Phase == Phase.Converge ? 1.25f : 1f;
            float pers = Personality == RuinPersonality.Swarm ? 0.75f : 1f;
            return (25f + Time * 0.22f) * phase * pers;
        }

        void UpdateRuin(float dt)
        {
            if (Core.Sealed) return;

            directorTimer -= dt;
            if (directorTimer <= 0)
            {
                float interval = Phase == Phase.Settle ? 22f : Phase == Phase.HoldTheLine ? 12f : Phase == Phase.Converge ? 9f : 7f;
                if (Personality == RuinPersonality.Swarm) interval /= 1.5f;
                directorTimer = interval * Rng.Range(0.8f, 1.2f);
                DirectorDecide();
            }

            if (Phase >= Phase.Converge)
            {
                heraldTimer -= dt;
                if (heraldTimer <= 0) { heraldTimer = 110f; SpawnHerald(); }
                Core.Hp = Math.Min(Core.MaxHp, Core.Hp + Config.CoreRegen * dt);
            }

            for (int i = Rifts.Count - 1; i >= 0; i--)
            {
                var r = Rifts[i];
                if (r.Dead) { Rifts.RemoveAt(i); continue; }
                if (Phase == Phase.Settle) continue;
                r.SpawnTimer -= dt * Math.Max(1f, PhaseMult);
                if (r.SpawnTimer <= 0)
                {
                    r.SpawnTimer = 35f;
                    var reg = Map.Regions[r.Region];
                    var options = new List<int>();
                    foreach (int nb in reg.Neighbors) if (Map.Regions[nb].IsLand) options.Add(nb);
                    if (options.Count > 0) SpawnHost(r.X, r.Y, Rng.Pick(options), HostStrength() * 0.6f, false, null);
                }
            }

            for (int i = Hosts.Count - 1; i >= 0; i--)
            {
                var h = Hosts[i];
                if (h.Dead) { Hosts.RemoveAt(i); continue; }
                UpdateHost(h, dt);
            }
        }

        void DirectorDecide()
        {
            int alive = 0;
            foreach (var h in Hosts) if (!h.Dead) alive++;
            if (alive >= 10 + 4 * (int)Phase) return;

            if (Phase == Phase.Settle)
            {
                // Stirring: only scouts that teach players how The Ruin works.
                if (Map.BreachRegions.Count == 0) return;
                int bi = Rng.Next(Map.BreachRegions.Count);
                var breach = Map.Regions[Map.BreachRegions[bi]];
                var opts = new List<int>();
                foreach (int nb in breach.Neighbors) if (Map.Regions[nb].IsLand && !Map.Regions[nb].IsCapital) opts.Add(nb);
                if (opts.Count == 0) return;
                int bt = Map.BreachTiles[bi];
                SpawnHost(Map.X(bt) + 0.5f, Map.Y(bt) + 0.5f, Rng.Pick(opts), Rng.Range(12f, 22f), false, null);
                return;
            }

            var top = TopPowerKingdom();
            Region best = null; float bestScore = float.MinValue;
            foreach (var r in Map.Regions)
            {
                if (!r.IsLand) continue;
                bool frontier = false;
                foreach (int nb in r.Neighbors)
                {
                    var n = Map.Regions[nb];
                    if (n.IsBreach || n.IsFallen) frontier = true;
                    foreach (var rf in Rifts) if (rf.Region == nb) frontier = true;
                }
                foreach (var rf in Rifts) if (rf.Region == r.Id) frontier = true;
                if (!frontier) continue;

                bool defended = false, hasWard = false, hasTop = false;
                foreach (var k in Kingdoms)
                    if (k.City.Region == r.Id) { defended = true; if (k.WardActive(Time)) hasWard = true; if (k == top) hasTop = true; }
                foreach (var p in Pylons) if (!p.Dead && p.Region == r.Id) defended = true;
                foreach (var m in Marches) if (m.State != MarchState.Done && Map.RegionAt(m.X, m.Y) == r) defended = true;

                float score = (100f - r.Stability) * 0.4f
                    + (defended ? 0f : 20f)
                    + (r.WarUntil > Time ? 30f : 0f)
                    + (r.PressureUntil > Time ? 35f : 0f)
                    + (hasTop ? 15f : 0f)
                    - (hasWard ? 10f : 0f)
                    + Rng.Range(0f, 25f);
                if (score > bestScore) { bestScore = score; best = r; }
            }
            if (best == null) return;

            // Spawn from the nearest Breach or Rift.
            float sx = 0, sy = 0, sd = float.MaxValue;
            foreach (int bt in Map.BreachTiles)
            {
                float d = Dist(Map.X(bt), Map.Y(bt), best.Cx, best.Cy);
                if (d < sd) { sd = d; sx = Map.X(bt) + 0.5f; sy = Map.Y(bt) + 0.5f; }
            }
            foreach (var rf in Rifts)
            {
                float d = Dist(rf.X, rf.Y, best.Cx, best.Cy);
                if (d < sd) { sd = d; sx = rf.X; sy = rf.Y; }
            }

            City targetCity = null;
            if (Rng.Chance(0.35f))
                foreach (var k in Kingdoms) if (k.City.Region == best.Id) targetCity = k.City;

            SpawnHost(sx, sy, best.Id, HostStrength() * Rng.Range(0.8f, 1.2f), false, targetCity);
        }

        void SpawnHerald()
        {
            if (Map.BreachTiles.Count == 0) return;
            int bt = Rng.Pick(Map.BreachTiles);
            Region target = null; float best = float.MaxValue;
            foreach (var r in Map.Regions)
            {
                if (!r.IsLand) continue;
                float d = Dist(r.Cx, r.Cy, Map.X(bt), Map.Y(bt)) + Rng.Range(0f, 8f);
                if (d < best) { best = d; target = r; }
            }
            if (target == null) return;
            var h = SpawnHost(Map.X(bt) + 0.5f, Map.Y(bt) + 0.5f, target.Id, HostStrength() * 3.5f, true, null);
            Log("A Herald of the Ruin marches on " + target.Name + ".", EventKind.Danger, h.X, h.Y, true);
        }

        BlightHost SpawnHost(float x, float y, int regionId, float str, bool herald, City targetCity)
        {
            var r = Map.Regions[regionId];
            int t = Map.RandomOpenTile(r, Rng);
            if (t < 0) t = r.CenterTile;
            var h = new BlightHost
            {
                Id = NewId(), X = x, Y = y, Str = str, MaxStr = str, TargetRegion = regionId,
                TX = Map.X(t) + 0.5f, TY = Map.Y(t) + 0.5f, IsHerald = herald, TargetCity = targetCity
            };
            if (targetCity != null) { h.TX = targetCity.X; h.TY = targetCity.Y; }
            Hosts.Add(h);
            return h;
        }

        void UpdateHost(BlightHost h, float dt)
        {
            if (h.TargetCity != null) { h.TX = h.TargetCity.X; h.TY = h.TargetCity.Y; }
            if (!h.Lurking)
            {
                float d = Dist(h.X, h.Y, h.TX, h.TY);
                float step = Config.HostSpeed * (h.IsHerald ? 0.8f : 1f) * dt;
                if (d <= step)
                {
                    h.X = h.TX; h.Y = h.TY;
                    if (h.TargetCity != null) { HostAttacksCity(h, h.TargetCity); h.TargetCity = null; }
                    h.Lurking = true; h.LurkTime = 0;
                }
                else { h.X += (h.TX - h.X) / d * step; h.Y += (h.TY - h.Y) / d * step; }
                return;
            }

            h.LurkTime += dt;
            var reg = Map.RegionAt(h.X, h.Y);
            if (reg == null) return;
            foreach (var p in Pylons)
            {
                if (p.Dead || p.Region != reg.Id) continue;
                p.Hp -= h.Str * 0.02f * dt;
                if (p.Hp <= 0)
                {
                    p.Dead = true;
                    if (p.Owner == 0) Log("Your Anchor Pylon in " + reg.Name + " was destroyed.", EventKind.Danger, p.X, p.Y, true);
                }
            }
            Pylons.RemoveAll(p => p.Dead);

            if (Phase == Phase.Settle) { if (h.LurkTime > 30f) h.Dead = true; return; }

            float plantTime = Personality == RuinPersonality.Siege ? 10f : 18f;
            bool regionHasRift = false;
            foreach (var r in Rifts) if (r.Region == reg.Id) regionHasRift = true;
            int cap = 2 + (int)Phase;
            if (!h.IsHerald && h.LurkTime >= plantTime && reg.IsLand && !regionHasRift && ActiveRifts() < cap)
            {
                PlantRift(h, reg);
                return;
            }
            if (h.LurkTime > 25f)
            {
                // move on: toward a nearby city, or deeper into the land
                h.LurkTime = 0; h.Lurking = false;
                City near = null; float nd = 12f;
                foreach (var k in Kingdoms)
                {
                    float d = Dist(k.City.X, k.City.Y, h.X, h.Y);
                    if (d < nd) { nd = d; near = k.City; }
                }
                if (near != null && Rng.Chance(0.6f)) { h.TargetCity = near; return; }
                var opts = new List<int>();
                foreach (int nb in reg.Neighbors) if (Map.Regions[nb].IsLand) opts.Add(nb);
                if (opts.Count == 0) { h.Lurking = true; return; }
                var nr = Map.Regions[Rng.Pick(opts)];
                int t = Map.RandomOpenTile(nr, Rng);
                if (t < 0) t = nr.CenterTile;
                h.TX = Map.X(t) + 0.5f; h.TY = Map.Y(t) + 0.5f; h.TargetRegion = nr.Id;
            }
        }

        void PlantRift(BlightHost h, Region reg)
        {
            h.Dead = true;
            float hp = (120f + Time * 0.5f) * (Personality == RuinPersonality.Siege ? 1.4f : 1f);
            Rifts.Add(new Rift { Id = NewId(), X = h.X, Y = h.Y, Region = reg.Id, Hp = hp, MaxHp = hp, SpawnTimer = 30f });
            Log("A Rift tears open in " + reg.Name + ". It drains Stability until sealed.", EventKind.Ruin, h.X, h.Y, true);
        }

        void HostAttacksCity(BlightHost h, City c)
        {
            var def = c.Owner;
            float ward = def.WardActive(Time) ? (def.IsPlayer ? 15f * def.Lvl(Building.Wardstone) : 20f) : 0f;
            float defP = def.Troops * Config.CityDefenceMult * def.PowerMult() + ward;
            if (defP >= h.Str)
            {
                def.Troops -= Math.Min(def.Troops, def.Troops * 0.3f * h.Str / Math.Max(1f, defP));
                h.Dead = true;
                def.Stats.RuinKills++;
                if (def.IsPlayer)
                {
                    def.Res[Res.Shards] += 5;
                    Log("Your garrison destroyed a Blight Host at the gates.", EventKind.Good, c.X, c.Y, true);
                }
            }
            else
            {
                def.Troops *= 0.6f;
                h.Str -= defP * 0.5f;
                if (def.IsPlayer)
                {
                    for (int i = 0; i < 4; i++) def.Res.V[i] *= 0.9f;
                    Log("The Blight broke into your city! You lost troops and supplies.", EventKind.Danger, c.X, c.Y, true);
                }
                if (Age == Age.Plague && !def.Infected)
                {
                    def.Infected = true; def.InfectedSince = Time;
                    Log((def.IsPlayer ? "Your city" : def.Name) + " is infected by the Plague.", EventKind.Danger, c.X, c.Y, def.IsPlayer);
                }
            }
        }

        // ---------------- Stability ----------------

        void UpdateStability(float dt)
        {
            float mult = PhaseMult * (Personality == RuinPersonality.Tide ? 1.5f : 1f);
            var drain = new float[Map.Regions.Count];

            if (!Core.Sealed && mult > 0)
            {
                foreach (var r in Map.Regions)
                {
                    if (!r.IsLand) continue;
                    foreach (int nb in r.Neighbors)
                    {
                        var n = Map.Regions[nb];
                        if (n.IsBreach || n.IsFallen) { drain[r.Id] += Config.FrontDrain; break; }
                    }
                }
                foreach (var h in Hosts)
                {
                    if (!h.Lurking || h.Dead) continue;
                    var reg = Map.RegionAt(h.X, h.Y);
                    if (reg != null) drain[reg.Id] += Config.HostDrain * (h.IsHerald ? 3f : 1f);
                }
                foreach (var rf in Rifts)
                {
                    drain[rf.Region] += Config.RiftDrain;
                    foreach (int nb in Map.Regions[rf.Region].Neighbors) drain[nb] += Config.RiftNeighbourDrain;
                }
            }

            foreach (var r in Map.Regions)
            {
                if (!r.IsLand) continue;
                r.Stability = Math.Max(0f, r.Stability - drain[r.Id] * mult * dt);
                if (Core.Sealed) AddStab(r.Id, 0.4f * dt, null);
                else if (r.State != RegionState.Falling)
                    AddStab(r.Id, (Config.NaturalRegen + (r.IsCapital ? Config.CapitalRegen : 0f)) * dt, null);
            }

            foreach (var k in Kingdoms)
            {
                if (!k.WardActive(Time)) continue;
                float regen = k.IsPlayer ? Config.WardBase + Config.WardPerLevel * k.Lvl(Building.Wardstone) : Config.WardBase + 0.03f * k.Level;
                AddStab(k.City.Region, regen * dt, k);
            }
            foreach (var p in Pylons) if (!p.Dead) AddStab(p.Region, Config.PylonRegen * dt, Kingdoms[p.Owner]);

            foreach (var r in Map.Regions)
            {
                if (r.IsBreach) continue;
                UpdateRegionState(r, dt);
            }
        }

        void UpdateRegionState(Region r, float dt)
        {
            if (r.State == RegionState.Fallen)
            {
                if (r.RiseTimer > 0)
                {
                    r.RiseTimer -= dt;
                    if (r.RiseTimer <= 0) Rise(r, "erupts back out of the deep as new, Aether-rich land");
                }
                return;
            }
            if (r.State == RegionState.Falling)
            {
                r.FallTimer -= dt;
                if (r.FallTimer <= 0) Fall(r);
                return;
            }
            if (r.Stability >= Config.HealAbove && r.State != RegionState.Stable)
            {
                r.State = RegionState.Stable;
                Map.HealCracks(r);
                Log(r.Name + " is stable again. Its cracks close.", EventKind.Good, r.Cx, r.Cy, false);
                return;
            }
            if (r.IsCapital && Phase < Phase.Reckoning && r.Stability < 40f)
            {
                // The Capital's old wards hold until the Reckoning.
                r.Stability = 40f;
            }
            if (r.Stability < 0.5f)
            {
                r.State = RegionState.Falling;
                r.FallTimer = Config.FallWarning;
                bool home = Player.City.Region == r.Id;
                Log(r.Name + (home ? ", your home," : "") + " will fall in " + (int)Config.FallWarning + "s unless its Stability is raised!", EventKind.Danger, r.Cx, r.Cy, true);
                return;
            }
            if (r.Stability < Config.FracturedBelow && r.State != RegionState.Fractured)
            {
                if (r.State == RegionState.Stable) CrackRegion(r);
                r.State = RegionState.Fractured;
                Map.AddCracks(r, Rng, 2 + r.Tiles.Count / 30, 5, 10);
                Log(r.Name + " fractures. Fissures split its roads.", EventKind.Ruin, r.Cx, r.Cy, true);
                return;
            }
            if (r.Stability < Config.CrackedBelow && r.State == RegionState.Stable)
            {
                CrackRegion(r);
                r.State = RegionState.Cracked;
                Log(r.Name + " is cracking. Aether seeps up through the fissures.", EventKind.Ruin, r.Cx, r.Cy, false);
            }
        }

        void CrackRegion(Region r)
        {
            Map.AddCracks(r, Rng, 1 + r.Tiles.Count / 40, 3, 6);
            int veins = Rng.Range(1, 3);
            for (int i = 0; i < veins; i++) AddNode(r, Res.Aether, Rng.Range(60, 120));
        }

        void Fall(Region r)
        {
            r.State = RegionState.Fallen;
            r.Stability = 0;
            RegionsFallen++;
            Map.HealCracks(r);
            Nodes.RemoveAll(n => n.Region == r.Id);
            foreach (var p in Pylons) if (p.Region == r.Id) p.Dead = true;
            Pylons.RemoveAll(p => p.Dead);
            foreach (var rf in Rifts) if (rf.Region == r.Id) rf.Dead = true;
            Rifts.RemoveAll(rf => rf.Dead);
            if (Age == Age.Fire) r.RiseTimer = Config.FireRiseDelay;
            Log(r.Name + " has fallen into the abyss.", EventKind.Danger, r.Cx, r.Cy, true);

            foreach (var k in Kingdoms) if (k.City.Region == r.Id) Relocate(k);

            if (r.IsCapital)
            {
                Capital.Lost = true;
                Capital.Open = false;
                Capital.Owner = -1;
                Capital.Garrison = 0;
                Log("The Capital has fallen into the abyss. No one can be crowned Sovereign this season.", EventKind.Danger, r.Cx, r.Cy, true);
            }
        }

        void Rise(Region r, string how)
        {
            r.State = RegionState.Fractured;
            r.Stability = 35f;
            r.Risen = true;
            r.RiseTimer = -1f;
            RegionsRisen++;
            Map.HealCracks(r);
            Map.AddCracks(r, Rng, 1, 3, 6);
            AddNode(r, Res.Aether, 160);
            AddNode(r, Res.Aether, 160);
            AddNode(r, BiomeRes(r.Biome), 700);
            Log(r.Name + " " + how + ".", EventKind.Good, r.Cx, r.Cy, true);
        }

        void Relocate(Kingdom k)
        {
            Region best = null; float bestScore = float.MinValue;
            foreach (var r in Map.Regions)
            {
                if (!r.IsLand || r.IsCapital || r.State == RegionState.Falling) continue;
                bool taken = false;
                foreach (var o in Kingdoms) if (o != k && o.City.Region == r.Id) taken = true;
                if (taken) continue;
                float score = r.Stability + Rng.Range(0f, 10f);
                foreach (int nb in r.Neighbors) if (Map.Regions[nb].IsFallen || Map.Regions[nb].IsBreach) score -= 25f;
                if (score > bestScore) { bestScore = score; best = r; }
            }
            if (best == null) return;
            int t = best.CenterTile;
            if (Map.Crack[t]) { int o = Map.RandomOpenTile(best, Rng); if (o >= 0) t = o; }
            k.City.Tile = t; k.City.X = Map.X(t) + 0.5f; k.City.Y = Map.Y(t) + 0.5f; k.City.Region = best.Id;
            if (k.IsPlayer) for (int i = 0; i < 4; i++) k.Res.V[i] *= 0.9f;
            RerouteHome(k);
            Log((k.IsPlayer ? "Your city was" : k.Name + " was") + " forced to relocate to " + best.Name + ".", k.IsPlayer ? EventKind.Danger : EventKind.Info, k.City.X, k.City.Y, k.IsPlayer);
        }
    }
}
