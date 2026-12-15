using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    /// <summary>Everything the player can ask the simulation to do.</summary>
    public partial class World
    {
        static readonly ResBag[] BaseCost =
        {
            new ResBag(0, 150, 150, 60),        // Keep
            new ResBag(0, 60, 30, 0),           // Farm
            new ResBag(40, 0, 40, 0),           // Mill
            new ResBag(40, 70, 0, 0),           // Quarry
            new ResBag(40, 60, 40, 0),          // Mine
            new ResBag(60, 100, 60, 20),        // Barracks
            new ResBag(0, 40, 120, 60, 8),      // Wardstone
            new ResBag(0, 40, 80, 80, 15),      // Forge
        };

        public const int MaxKeep = 10;

        public ResBag UpgradeCost(Building b)
        {
            int lvl = Player.Lvl(b);
            var c = BaseCost[(int)b].Scaled((float)Math.Pow(Config.CostGrowth, lvl));
            if (b == Building.Keep && lvl >= 4) c[Res.Aether] = 8 * (lvl - 3);
            if (b == Building.Wardstone || b == Building.Forge) c[Res.Shards] = BaseCost[(int)b][Res.Shards] * (lvl + 1);
            return c;
        }

        public float UpgradeTime(Building b) => 5f + Player.Lvl(b) * 3f;

        public bool CanUpgrade(Building b, out string reason)
        {
            var p = Player;
            reason = null;
            if (p.BuildingInProgress.HasValue) { reason = "Builders are busy"; return false; }
            if (b == Building.Keep && p.Lvl(b) >= MaxKeep) { reason = "Max level"; return false; }
            if (b != Building.Keep && p.Lvl(b) >= p.Lvl(Building.Keep)) { reason = "Upgrade the Keep first"; return false; }
            if (!p.Res.CanAfford(UpgradeCost(b))) { reason = "Not enough resources"; return false; }
            return true;
        }

        public bool StartUpgrade(Building b)
        {
            if (!CanUpgrade(b, out string _)) return false;
            var p = Player;
            p.Res.Sub(UpgradeCost(b));
            p.BuildingInProgress = b;
            p.BuildTotal = p.BuildRemaining = UpgradeTime(b);
            return true;
        }

        public int AetherToFinish() => Player.BuildingInProgress.HasValue ? (int)Math.Ceiling(Player.BuildRemaining * Config.AetherPerSecondSkip) : 0;

        public bool FinishBuildWithAether()
        {
            int cost = AetherToFinish();
            if (cost <= 0 || Player.Res[Res.Aether] < cost) return false;
            Player.Res[Res.Aether] -= cost;
            Player.BuildRemaining = 0.001f;
            return true;
        }

        public ResBag TrainCost() => new ResBag(50, 15, 0, 15);
        public float TrainTime() => Math.Max(2f, 5f - 0.3f * Player.Lvl(Building.Barracks));

        public bool CanTrain(out string reason)
        {
            reason = null;
            var p = Player;
            if (p.TrainAmount > 0) { reason = "Already training"; return false; }
            if (p.Troops + Config.TrainBatch > p.TroopCap()) { reason = "Troop cap reached"; return false; }
            if (!p.Res.CanAfford(TrainCost())) { reason = "Not enough resources"; return false; }
            return true;
        }

        public bool StartTrain()
        {
            if (!CanTrain(out string _)) return false;
            Player.Res.Sub(TrainCost());
            Player.TrainAmount = Config.TrainBatch;
            Player.TrainTotal = Player.TrainRemaining = TrainTime();
            return true;
        }

        public const int CleanseCost = 40;

        public bool Cleanse()
        {
            if (!Player.Infected || Player.Res[Res.Shards] < CleanseCost) return false;
            Player.Res[Res.Shards] -= CleanseCost;
            Player.Infected = false;
            Log("Your city is cleansed of the Plague.", EventKind.Good, Player.City.X, Player.City.Y, false);
            return true;
        }

        public ResBag PylonCost() => new ResBag(0, 0, 120, 60, 15);

        /// <summary>Send a march from the player's city. Pays the pylon cost for BuildPylon.</summary>
        public March PlayerSend(Commander cmd, float troops, MissionType mission, object target, int tile, out string error)
        {
            if (mission == MissionType.BuildPylon && !Player.Res.CanAfford(PylonCost())) { error = "Not enough resources for a Pylon (" + PylonCost() + ")."; return null; }
            var m = Launch(Player, cmd, troops, mission, target, tile, out error);
            if (m != null && mission == MissionType.BuildPylon) Player.Res.Sub(PylonCost());
            return m;
        }

        /// <summary>Estimated travel time in seconds from a point to a tile, or -1 if unreachable.</summary>
        public float TravelTime(int fromTile, int toTile, Commander cmd)
        {
            var p = FindPath(fromTile, toTile, out float cost);
            if (p == null) return -1;
            return cost / (Config.MarchSpeed * (cmd != null && cmd.Role == CmdRole.Pathfinder ? 1.6f : 1f));
        }

        /// <summary>Rough odds text for the march composer.</summary>
        public string Odds(MissionType mission, object target, float troops, Commander cmd)
        {
            float p = troops * Player.PowerMult() * (cmd != null ? 1f + 0.04f * (cmd.Level - 1) : 1f);
            bool breaker = cmd != null && cmd.Role == CmdRole.Breaker;
            float enemy;
            switch (mission)
            {
                case MissionType.Hunt: enemy = ((BlightHost)target).Str; break;
                case MissionType.AttackCity: { var c = (City)target; enemy = c.Owner.Troops * Config.CityDefenceMult * c.Owner.PowerMult(); p *= breaker ? 1.4f : 1f; break; }
                case MissionType.Capital: enemy = Capital.Owner == 0 ? 0 : Capital.Garrison * 1.15f; break;
                case MissionType.SealRift: { var r = (Rift)target; float dmg = p * (breaker ? 1.4f : 1f); return dmg >= r.Hp ? "Should seal it in one strike" : "About " + Math.Ceiling(r.Hp / Math.Max(1f, dmg)) + " strikes to seal"; }
                case MissionType.Core: { float red = Math.Min(0.75f, 0.15f * ActiveRifts()); float dmg = p * (breaker ? 1.4f : 1f) * (1 - red); return "Deals about " + (int)dmg + " damage" + (red > 0 ? " (Rifts shield it " + (int)(red * 100) + "%)" : ""); }
                case MissionType.Gather: return "Carries up to " + (int)(troops * Config.CarryPerTroop);
                default: return "";
            }
            if (enemy <= 0) return "Reinforces your garrison";
            float ratio = p / enemy;
            return ratio >= 1.5f ? "Likely victory" : ratio >= 1f ? "Risky, but should win" : ratio >= 0.7f ? "Likely defeat" : "Hopeless";
        }

        // ---------------- Garrison ----------------

        public bool RecallGarrison(out string error)
        {
            error = null;
            if (Capital.Owner != 0 || Capital.Garrison < 1) { error = "You hold no garrison."; return false; }
            if (Capital.Garrison < 10) { error = "Too few troops to march."; return false; }
            var path = FindPath(Capital.Tile, Player.City.Tile, out float _);
            if (path == null) { error = "No route home."; return false; }
            var m = new March
            {
                Id = NewId(), Owner = Player, Troops = (float)Math.Floor(Capital.Garrison * 0.5f), Mission = MissionType.Move,
                X = Capital.X, Y = Capital.Y, Path = path, State = MarchState.Returning
            };
            Capital.Garrison -= m.Troops;
            Marches.Add(m);
            return true;
        }

        // ---------------- Diplomacy ----------------

        public bool ProposePact(Kingdom k, out string message)
        {
            if (k.IsPlayer || Player.Pacts.Contains(k.Id)) { message = "You already have a pact."; return false; }
            if (k.Grudge.TryGetValue(0, out float until) && until > Time) { message = k.Name + " refuses. They remember your attack."; return false; }
            if (Player.Oath < k.Ai.PactOathNeeded) { message = k.Name + " refuses. Your Oath (" + (int)Player.Oath + ") is too low; they want " + (int)k.Ai.PactOathNeeded + "."; return false; }
            Player.Pacts.Add(k.Id); k.Pacts.Add(0);
            message = k.Name + " agrees to a pact. Neither of you will attack the other, and they will help hunt Ruin near your city.";
            Log("You formed a pact with " + k.Name + ".", EventKind.Good, k.City.X, k.City.Y, false);
            return true;
        }

        public void DissolvePact(Kingdom k)
        {
            if (!Player.Pacts.Contains(k.Id) || Player.PactNotice.ContainsKey(k.Id)) return;
            float at = Time + 30f;
            Player.PactNotice[k.Id] = at;
            k.PactNotice[0] = at;
            Log("You gave notice to end your pact with " + k.Name + ". It ends in 30s, with honour.", EventKind.Info, k.City.X, k.City.Y, false);
        }

        // ---------------- Season end ----------------

        void EndSeason()
        {
            Phase = Phase.Ended;
            bool sealedCore = Core.Sealed;
            bool held = !Capital.Lost && Capital.Owner == 0;
            Outcome = sealedCore && held ? SeasonOutcome.SealedAndHeld
                : sealedCore ? SeasonOutcome.Sealed
                : held ? SeasonOutcome.HeldButFell
                : SeasonOutcome.Fell;

            var p = Player;
            var rep = new SeasonReport { Season = SeasonNumber, Age = Age, Personality = Personality, Outcome = Outcome };
            rep.Defender = (int)(p.Stats.RuinKills * 2 + p.Stats.RiftsSealed * 20 + p.Stats.StabRestored * 0.15f + p.Stats.CoreDamage * 0.02f);
            int levels = 0; foreach (int l in p.Buildings) levels += l;
            rep.Builder = levels * 4;
            rep.Conqueror = p.Stats.BattlesWon * 12 + (held ? 120 : 0);
            int kept = p.Pacts.Count;
            rep.Diplomat = Math.Max(0, (int)(kept * 25 + p.Oath * 0.6f - p.Stats.PactsBroken * 20));
            rep.Multiplier = sealedCore ? 1.5f : Outcome == SeasonOutcome.Fell || Outcome == SeasonOutcome.HeldButFell ? 0.7f : 1f;
            rep.Total = (int)Math.Round((rep.Defender + rep.Builder + rep.Conqueror + rep.Diplomat) * rep.Multiplier);

            string sovereign = Capital.Lost ? "no one (the Capital fell)" : Capital.Owner >= 0 ? (Capital.Owner == 0 ? "you" : Kingdoms[Capital.Owner].Name) : "no one";
            rep.Headline = OutcomeTitle(Outcome);
            rep.Chronicle = "Season " + SeasonNumber + ", " + Names.Age(Age) + " (" + Personality + " Ruin): " + rep.Headline + ". "
                + RegionsFallen + (RegionsFallen == 1 ? " region" : " regions") + " collapsed" + (RegionsRisen > 0 ? " and " + RegionsRisen + " rose again" : "") + ". "
                + Betrayals + (Betrayals == 1 ? " betrayal" : " betrayals") + ". Capital held by " + sovereign + ". You earned " + rep.Total + " Legacy Marks.";
            Report = rep;
            Log("The season is over: " + rep.Headline + ".", sealedCore ? EventKind.Good : EventKind.Danger, 0, 0, true, false);
        }

        public static string OutcomeTitle(SeasonOutcome o)
        {
            switch (o)
            {
                case SeasonOutcome.SealedAndHeld: return "Sovereign of a saved world";
                case SeasonOutcome.Sealed: return "The Core is sealed, the world endures";
                case SeasonOutcome.HeldButFell: return "Sovereign of a fallen world";
                default: return "The world Fell to the Ruin";
            }
        }
    }
}
