using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    public enum Res { Food = 0, Wood = 1, Stone = 2, Ore = 3, Shards = 4, Aether = 5 }

    public enum Biome { Plains, Forest, Highland, Hills, Heartland, Ruinland }

    public enum RegionState { Stable, Cracked, Fractured, Falling, Fallen }

    public enum Phase { Settle, HoldTheLine, Converge, Reckoning, Ended }

    public enum Age { Fire, Ice, Plague, Sail }

    public enum RuinPersonality { Swarm, Siege, Tide }

    public enum CmdRole { Vanguard, Breaker, Warden, Pathfinder }

    public enum MissionType { Gather, Hunt, SealRift, AttackCity, Capital, Core, BuildPylon, Move }

    public enum MarchState { Outbound, Working, Returning, Stationed, Done }

    public enum EventKind { Info, Good, Ruin, War, Danger }

    public enum Building { Keep, Farm, Mill, Quarry, Mine, Barracks, Wardstone, Forge }

    public enum SeasonOutcome { None, SealedAndHeld, Sealed, HeldButFell, Fell }

    /// <summary>A bag of the six resource types.</summary>
    [Serializable]
    public class ResBag
    {
        public const int Count = 6;
        public float[] V = new float[Count];

        public float this[Res r] { get => V[(int)r]; set => V[(int)r] = value; }

        public ResBag() { }

        public ResBag(float food, float wood, float stone, float ore, float shards = 0, float aether = 0)
        {
            V[0] = food; V[1] = wood; V[2] = stone; V[3] = ore; V[4] = shards; V[5] = aether;
        }

        public bool CanAfford(ResBag cost)
        {
            for (int i = 0; i < Count; i++) if (V[i] + 0.0001f < cost.V[i]) return false;
            return true;
        }

        public void Add(ResBag o, float mult = 1f) { for (int i = 0; i < Count; i++) V[i] += o.V[i] * mult; }
        public void Sub(ResBag o) { for (int i = 0; i < Count; i++) V[i] = Math.Max(0, V[i] - o.V[i]); }
        public void Clear() { for (int i = 0; i < Count; i++) V[i] = 0; }
        public float Total() { float t = 0; for (int i = 0; i < Count; i++) t += V[i]; return t; }

        public ResBag Scaled(float m)
        {
            var b = new ResBag();
            for (int i = 0; i < Count; i++) b.V[i] = (float)Math.Round(V[i] * m);
            return b;
        }

        public override string ToString()
        {
            var parts = new List<string>();
            for (int i = 0; i < Count; i++)
                if (V[i] > 0) parts.Add(((int)Math.Ceiling(V[i])) + " " + Names.Res((Res)i));
            return parts.Count == 0 ? "free" : string.Join(", ", parts);
        }
    }

    public class GameEvent
    {
        public float Time;
        public string Text;
        public EventKind Kind;
        public float X, Y;
        public bool HasPos;
        public bool Important;
    }

    /// <summary>Thin wrapper around System.Random with game helpers.</summary>
    public class Rng
    {
        readonly Random r;
        public Rng(int seed) { r = new Random(seed); }
        public float Value => (float)r.NextDouble();
        public int Next(int max) => r.Next(max);
        public int Range(int min, int maxExclusive) => r.Next(min, maxExclusive);
        public float Range(float min, float max) => min + (max - min) * (float)r.NextDouble();
        public bool Chance(float p) => r.NextDouble() < p;
        public T Pick<T>(IList<T> list) => list[r.Next(list.Count)];

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = r.Next(i + 1);
                T t = list[i]; list[i] = list[j]; list[j] = t;
            }
        }
    }

    public static class Names
    {
        public static string Res(Res r)
        {
            switch (r)
            {
                case Sim.Res.Food: return "Food";
                case Sim.Res.Wood: return "Wood";
                case Sim.Res.Stone: return "Stone";
                case Sim.Res.Ore: return "Ore";
                case Sim.Res.Shards: return "Shards";
                default: return "Aether";
            }
        }

        public static string Phase(Phase p)
        {
            switch (p)
            {
                case Sim.Phase.Settle: return "Settle";
                case Sim.Phase.HoldTheLine: return "Hold the Line";
                case Sim.Phase.Converge: return "Converge";
                case Sim.Phase.Reckoning: return "Reckoning";
                default: return "Season over";
            }
        }

        public static string Age(Age a)
        {
            switch (a)
            {
                case Sim.Age.Fire: return "Age of Fire";
                case Sim.Age.Ice: return "Ice Age";
                case Sim.Age.Plague: return "Plague Age";
                default: return "Age of Sail";
            }
        }

        public static string AgeRule(Age a)
        {
            switch (a)
            {
                case Sim.Age.Fire: return "Fallen land erupts back after a while as Aether-rich ground.";
                case Sim.Age.Ice: return "Winters freeze the sea into land bridges. Food production is 30% lower.";
                case Sim.Age.Plague: return "Blight that breaks into a city infects it, cutting production until cleansed with Shards.";
                default: return "The map is an archipelago. Marches can sail across water, slowly.";
            }
        }

        public static string Personality(RuinPersonality p)
        {
            switch (p)
            {
                case RuinPersonality.Swarm: return "Swarm: many weaker Blight Hosts.";
                case RuinPersonality.Siege: return "Siege: plants Rifts quickly, and they are tougher.";
                default: return "Tide: the front line drains Stability faster.";
            }
        }

        public static string Building(Building b)
        {
            switch (b)
            {
                case Sim.Building.Keep: return "Keep";
                case Sim.Building.Farm: return "Farm";
                case Sim.Building.Mill: return "Lumber Mill";
                case Sim.Building.Quarry: return "Quarry";
                case Sim.Building.Mine: return "Mine";
                case Sim.Building.Barracks: return "Barracks";
                case Sim.Building.Wardstone: return "Wardstone";
                default: return "Rift Forge";
            }
        }

        public static string BuildingInfo(Building b)
        {
            switch (b)
            {
                case Sim.Building.Keep: return "Caps every other building. More march slots every 3 levels.";
                case Sim.Building.Farm: return "Produces Food.";
                case Sim.Building.Mill: return "Produces Wood.";
                case Sim.Building.Quarry: return "Produces Stone.";
                case Sim.Building.Mine: return "Produces Ore.";
                case Sim.Building.Barracks: return "Faster training and a higher troop cap.";
                case Sim.Building.Wardstone: return "Ward aura: restores Stability in your home region. Goes down for a while if you attack a player.";
                default: return "Turns Ruin Shards into +8% march power per level.";
            }
        }

        public static string Role(CmdRole r)
        {
            switch (r)
            {
                case CmdRole.Vanguard: return "Vanguard: 40% fewer losses";
                case CmdRole.Breaker: return "Breaker: +40% vs Rifts, cities and the Core";
                case CmdRole.Warden: return "Warden: +60% Stability restored";
                default: return "Pathfinder: +60% speed, +50% gathering";
            }
        }

        public static string State(RegionState s)
        {
            switch (s)
            {
                case RegionState.Stable: return "Stable";
                case RegionState.Cracked: return "Cracked";
                case RegionState.Fractured: return "Fractured";
                case RegionState.Falling: return "Falling";
                default: return "Fallen";
            }
        }

        static readonly string[] A = { "Ash", "Thorn", "Grey", "Hollow", "Ember", "Raven", "Mire", "Stone", "Frost", "Gold", "Wyrm", "Salt", "Iron", "Dusk", "Bright", "Elder", "Wolf", "Black", "Sun", "Moss", "Storm", "Glass", "Bone", "Willow", "High", "Red", "Crow", "Silver" };
        static readonly string[] B = { "vale", "mere", "watch", "fen", "march", "reach", "hold", "moor", "ford", "crest", "wood", "deep", "fall", "haven", "barrow", "field", "spire", "hollow", "gate", "shore", "dale", "rest" };

        public static string RegionName(Rng rng, HashSet<string> used)
        {
            for (int tries = 0; tries < 200; tries++)
            {
                string n = A[rng.Next(A.Length)] + B[rng.Next(B.Length)];
                if (used.Add(n)) return n;
            }
            string f = "Region " + used.Count;
            used.Add(f);
            return f;
        }
    }
}
