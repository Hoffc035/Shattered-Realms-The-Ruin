using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    /// <summary>
    /// The whole season simulation. Pure C# with no Unity dependency, so it can be
    /// unit tested and run headless (see Tools/SimRunner).
    /// Split across partial files: World (setup, tick, economy), World.Marches,
    /// World.Ruin, World.Rivals, World.Commands.
    /// </summary>
    public partial class World
    {
        public readonly int Seed;
        public readonly int SeasonNumber;
        public readonly Age Age;
        public readonly RuinPersonality Personality;
        public readonly WorldMap Map;
        public readonly Rng Rng;
        readonly Pathfinder pathfinder;
        readonly LegacyProfile legacy;

        public float Time;
        public Phase Phase = Phase.Settle;
        public SeasonOutcome Outcome = SeasonOutcome.None;
        public SeasonReport Report;

        public readonly List<Kingdom> Kingdoms = new List<Kingdom>();
        public Kingdom Player => Kingdoms[0];
        public readonly List<ResourceNode> Nodes = new List<ResourceNode>();
        public readonly List<BlightHost> Hosts = new List<BlightHost>();
        public readonly List<Rift> Rifts = new List<Rift>();
        public readonly List<Pylon> Pylons = new List<Pylon>();
        public readonly List<March> Marches = new List<March>();
        public readonly List<GameEvent> Events = new List<GameEvent>();
        public readonly Capital Capital = new Capital();
        public readonly RuinCore Core = new RuinCore();

        public bool IsWinter;
        public int Betrayals;
        public int RegionsFallen;
        public int RegionsRisen;
        public int EventCounter;   // total events ever logged (Events is trimmed)
        int nextId = 1;

        public World(int seed, LegacyProfile legacy)
        {
            Seed = seed;
            this.legacy = legacy ?? new LegacyProfile();
            SeasonNumber = this.legacy.Season;
            Rng = new Rng(seed);
            Age = (Age)((SeasonNumber - 1) % 4);
            Personality = (RuinPersonality)(int)(((uint)seed * 2654435761u >> 16) % 3u);
            Map = WorldMap.Generate(seed, Age);
            pathfinder = new Pathfinder(Map);
            SetupKingdoms();
            SetupNodes();
            SetupCapitalAndCore();
            Log("Season " + SeasonNumber + " begins: " + Names.Age(Age) + ". Settle your city before The Ruin wakes.", EventKind.Info, Player.City.X, Player.City.Y, true);
        }

        public int NewId() => nextId++;

        // ---------------- Setup ----------------

        void SetupKingdoms()
        {
            var player = new Kingdom
            {
                Id = 0, IsPlayer = true, Name = "Your realm", Faction = "Wardens",
                Res = new ResBag(400, 400, 200, 120, 0, 0), Troops = 80
            };
            for (int i = 0; i < player.Buildings.Length; i++) player.Buildings[i] = 1;
            player.Buildings[(int)Building.Forge] = 0;
            if (legacy.IsEquipped(Heirlooms.FoundersBanner)) player.Troops += 60;
            if (legacy.IsEquipped(Heirlooms.WardensSeal)) player.Buildings[(int)Building.Wardstone] = 3;
            player.Commanders.Add(new Commander { Name = "Sera Vael", Faction = "Wardens", Role = CmdRole.Warden });
            player.Commanders.Add(new Commander { Name = "Brannoc Ember-Hand", Faction = "Ember Clans", Role = CmdRole.Breaker });
            player.Commanders.Add(new Commander { Name = "Ostra of the Deep", Faction = "Drowned Courts", Role = CmdRole.Vanguard });
            player.Commanders.Add(new Commander { Name = "Ilyr Skywise", Faction = "Sky Pilgrims", Role = CmdRole.Pathfinder });
            Kingdoms.Add(player);

            Kingdoms.Add(new Kingdom { Id = 1, Name = "Ember Clans", Faction = "Ember Clans", Troops = 90, Ai = new AiPersonality { Aggression = 0.65f, Treachery = 0.5f, Coop = 0.3f, PactOathNeeded = 65 } });
            Kingdoms.Add(new Kingdom { Id = 2, Name = "Drowned Courts", Faction = "Drowned Courts", Troops = 90, Ai = new AiPersonality { Aggression = 0.35f, Treachery = 0.25f, Coop = 0.55f, PactOathNeeded = 45 } });
            Kingdoms.Add(new Kingdom { Id = 3, Name = "Sky Pilgrims", Faction = "Sky Pilgrims", Troops = 90, Ai = new AiPersonality { Aggression = 0.1f, Treachery = 0f, Coop = 0.9f, PactOathNeeded = 25 } });

            // Pick home regions: outer or middle ring, away from Breaches and from each other.
            var chosen = new List<Region>();
            foreach (var k in Kingdoms)
            {
                Region best = null; float bestScore = float.MinValue;
                foreach (var r in Map.Regions)
                {
                    if (r.IsBreach || r.IsCapital || r.Ring < 2 || chosen.Contains(r)) continue;
                    bool touchesBreach = false;
                    foreach (int nb in r.Neighbors) if (Map.Regions[nb].IsBreach) touchesBreach = true;
                    if (touchesBreach) continue;
                    float dBreach = float.MaxValue;
                    foreach (int b in Map.BreachTiles) dBreach = Math.Min(dBreach, Dist(r.Cx, r.Cy, Map.X(b), Map.Y(b)));
                    float dOther = 40f;
                    foreach (var c in chosen) dOther = Math.Min(dOther, Dist(r.Cx, r.Cy, c.Cx, c.Cy));
                    float score = dOther * 1.5f + Math.Min(dBreach, 18f) + Rng.Range(0f, 3f);
                    if (score > bestScore) { bestScore = score; best = r; }
                }
                if (best == null) best = Map.Regions[Map.CapitalRegion == 0 ? 1 : 0];
                chosen.Add(best);
                k.City = new City { Owner = k, Tile = best.CenterTile, X = Map.X(best.CenterTile) + 0.5f, Y = Map.Y(best.CenterTile) + 0.5f, Region = best.Id };
            }

            // The Drowned Courts and Sky Pilgrims start the season with a pact.
            Kingdoms[2].Pacts.Add(3); Kingdoms[3].Pacts.Add(2);
        }

        void SetupNodes()
        {
            foreach (var r in Map.Regions)
            {
                if (r.IsBreach) continue;
                Res main = BiomeRes(r.Biome);
                if (r.IsCapital)
                {
                    AddNode(r, (Res)Rng.Next(4), 800);
                    AddNode(r, (Res)Rng.Next(4), 800);
                    continue;
                }
                AddNode(r, main, Rng.Range(350, 650));
                AddNode(r, main, Rng.Range(350, 650));
                AddNode(r, (Res)Rng.Next(4), Rng.Range(300, 500));
            }
        }

        public static Res BiomeRes(Biome b)
        {
            switch (b)
            {
                case Biome.Forest: return Res.Wood;
                case Biome.Highland: return Res.Stone;
                case Biome.Hills: return Res.Ore;
                default: return Res.Food;
            }
        }

        public ResourceNode AddNode(Region r, Res type, float amount)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                int t = Map.RandomOpenTile(r, Rng);
                if (t < 0) return null;
                bool taken = t == r.CenterTile;
                foreach (var n in Nodes) if (n.Tile == t) taken = true;
                foreach (var k in Kingdoms) if (k.City != null && k.City.Tile == t) taken = true;
                if (taken) continue;
                var node = new ResourceNode { Id = NewId(), Type = type, Amount = amount, Tile = t, X = Map.X(t) + 0.5f, Y = Map.Y(t) + 0.5f, Region = r.Id };
                Nodes.Add(node);
                return node;
            }
            return null;
        }

        void SetupCapitalAndCore()
        {
            var cap = Map.Regions[Map.CapitalRegion];
            Capital.Tile = cap.CenterTile;
            Capital.X = Map.X(cap.CenterTile) + 0.5f;
            Capital.Y = Map.Y(cap.CenterTile) + 0.5f;
            int coreTile = Map.BreachTiles.Count > 0 ? Map.BreachTiles[0] : cap.CenterTile;
            Core.Tile = coreTile;
            Core.X = Map.X(coreTile) + 0.5f;
            Core.Y = Map.Y(coreTile) + 0.5f;
        }

        // ---------------- Tick ----------------

        public void Tick(float dt)
        {
            if (Phase == Phase.Ended) return;
            Time += dt;
            UpdatePhase();
            if (Phase == Phase.Ended) return;
            UpdateWinter();
            UpdateEconomy(dt);
            UpdatePacts();
            UpdateRivals(dt);
            UpdateMarches(dt);
            UpdateRuin(dt);
            UpdateStability(dt);
        }

        void UpdatePhase()
        {
            Phase next = Time < Config.SettleEnd ? Phase.Settle
                : Time < Config.HoldEnd ? Phase.HoldTheLine
                : Time < Config.ConvergeEnd ? Phase.Converge
                : Time < Config.SeasonLength ? Phase.Reckoning
                : Phase.Ended;
            if (next == Phase) return;
            Phase = next;
            switch (Phase)
            {
                case Phase.HoldTheLine:
                    Log("The Ruin arrives. Breaches wake and the front line starts to move. Hold it.", EventKind.Ruin, 0, 0, true, false);
                    break;
                case Phase.Converge:
                    Capital.Open = !Capital.Lost;
                    Core.Revealed = true;
                    Log("Converge: the Capital opens and the Ruin's Core is revealed. Fight toward the centre.", EventKind.Ruin, Core.X, Core.Y, true);
                    break;
                case Phase.Reckoning:
                    Log("Reckoning: seal the Core before the season ends, or the world falls.", EventKind.Danger, Core.X, Core.Y, true);
                    break;
                case Phase.Ended:
                    EndSeason();
                    break;
            }
        }

        void UpdateWinter()
        {
            if (Age != Age.Ice) return;
            bool winter = (Time % 150f) > 90f;
            if (winter == IsWinter) return;
            IsWinter = winter;
            Map.Version++;
            Log(winter ? "Winter: the seas freeze into land bridges." : "The thaw: sea ice breaks up.", EventKind.Info, 0, 0, true, false);
        }

        void UpdateEconomy(float dt)
        {
            var p = Player;
            float mult = 1f;
            if (p.Infected) mult *= 0.6f;
            if (legacy.IsEquipped(Heirlooms.AncestralGranary) && Time < 180f) mult *= 1.15f;
            float foodMult = Age == Age.Ice ? 0.7f : 1f;
            p.Res[Res.Food] += (1.5f + 1.6f * p.Lvl(Building.Farm)) * mult * foodMult * dt;
            p.Res[Res.Wood] += (1.5f + 1.6f * p.Lvl(Building.Mill)) * mult * dt;
            p.Res[Res.Stone] += (0.8f + 1.2f * p.Lvl(Building.Quarry)) * mult * dt;
            p.Res[Res.Ore] += (0.5f + 1.0f * p.Lvl(Building.Mine)) * mult * dt;

            if (p.BuildingInProgress.HasValue)
            {
                p.BuildRemaining -= dt;
                if (p.BuildRemaining <= 0)
                {
                    var b = p.BuildingInProgress.Value;
                    p.Buildings[(int)b]++;
                    p.BuildingInProgress = null;
                    Log(Names.Building(b) + " reached level " + p.Lvl(b) + ".", EventKind.Good, p.City.X, p.City.Y, false);
                }
            }
            if (p.TrainAmount > 0)
            {
                p.TrainRemaining -= dt;
                if (p.TrainRemaining <= 0)
                {
                    p.Troops = Math.Min(p.TroopCap(), p.Troops + p.TrainAmount);
                    p.TrainAmount = 0;
                }
            }

            foreach (var k in Kingdoms)
            {
                if (k.IsPlayer) continue;
                k.LevelTimer += dt;
                if (k.LevelTimer >= 70f && k.Level < 14) { k.LevelTimer = 0; k.Level++; }
                if (k.Troops < k.TroopCap()) k.Troops += (0.5f + 0.1f * k.Level) * (k.Infected ? 0.6f : 1f) * dt;
                if (k.Infected && Time - k.InfectedSince > 60f) k.Infected = false;
            }
        }

        // ---------------- Helpers ----------------

        public float TileCost(int i)
        {
            if (!Map.Land[i])
            {
                if (Age == Age.Ice && IsWinter) return Config.IceWaterCost;
                if (Age == Age.Sail) return Config.SailWaterCost;
                return float.PositiveInfinity;
            }
            if (Map.Crack[i]) return float.PositiveInfinity;
            var r = Map.Regions[Map.RegionOf[i]];
            if (r.IsFallen) return Config.AbyssCost;
            if (r.IsBreach) return Config.RuinlandCost;
            return 1f;
        }

        public List<int> FindPath(int from, int to, out float cost)
        {
            return pathfinder.Find(from, to, TileCost, out cost);
        }

        public static float Dist(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx, dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public Kingdom TopPowerKingdom()
        {
            Kingdom best = null;
            foreach (var k in Kingdoms) if (best == null || k.Troops * k.PowerMult() > best.Troops * best.PowerMult()) best = k;
            return best;
        }

        public int ActiveRifts()
        {
            int n = 0;
            foreach (var r in Rifts) if (!r.Dead) n++;
            return n;
        }

        public int LandRegionCount()
        {
            int n = 0;
            foreach (var r in Map.Regions) if (!r.IsBreach) n++;
            return n;
        }

        public void Log(string text, EventKind kind, float x, float y, bool important, bool hasPos = true)
        {
            EventCounter++;
            Events.Add(new GameEvent { Time = Time, Text = text, Kind = kind, X = x, Y = y, HasPos = hasPos && (x != 0 || y != 0), Important = important });
            if (Events.Count > 300) Events.RemoveAt(0);
        }

        public string RegionName(int id) => id >= 0 && id < Map.Regions.Count ? Map.Regions[id].Name : "the wilds";

        public float TimeLeft => Math.Max(0, Config.SeasonLength - Time);

        public float PhaseTimeLeft
        {
            get
            {
                switch (Phase)
                {
                    case Phase.Settle: return Config.SettleEnd - Time;
                    case Phase.HoldTheLine: return Config.HoldEnd - Time;
                    case Phase.Converge: return Config.ConvergeEnd - Time;
                    case Phase.Reckoning: return Config.SeasonLength - Time;
                    default: return 0;
                }
            }
        }

        public string Objective
        {
            get
            {
                switch (Phase)
                {
                    case Phase.Settle: return "Upgrade your city, train troops and gather from nodes. The Ruin stirs at the map's edge.";
                    case Phase.HoldTheLine: return "Hunt Blight Hosts, seal Rifts and raise Anchor Pylons to keep regions from falling.";
                    case Phase.Converge: return "Take the Capital (tap the crown) and wear down the Ruin's Core.";
                    case Phase.Reckoning: return "Final push: seal the Core and hold the Capital before time runs out.";
                    default: return "The season is over.";
                }
            }
        }
    }
}
