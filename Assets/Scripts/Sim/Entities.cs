using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    public class KingdomStats
    {
        public int RuinKills;
        public int RiftsSealed;
        public float StabRestored;
        public float CoreDamage;
        public int BattlesWon;
        public int BattlesLost;
        public int PactsBroken;
        public float Gathered;
    }

    public class AiPersonality
    {
        public float Aggression;   // how often it attacks other kingdoms
        public float Treachery;    // willingness to break pacts late in the season
        public float Coop;         // how much it fights The Ruin
        public float PactOathNeeded;
    }

    public class Kingdom
    {
        public int Id;
        public string Name;
        public string Faction;
        public bool IsPlayer;
        public ResBag Res = new ResBag();
        public float Troops;
        public float Oath = Config.StartOath;
        public HashSet<int> Pacts = new HashSet<int>();
        public Dictionary<int, float> PactNotice = new Dictionary<int, float>(); // pact id -> time it dissolves
        public Dictionary<int, float> Grudge = new Dictionary<int, float>();     // kingdom id -> until
        public float WarUntil;
        public City City;
        public KingdomStats Stats = new KingdomStats();
        public bool Infected;
        public float InfectedSince;

        // Player-only economy
        public int[] Buildings = new int[8];
        public Building? BuildingInProgress;
        public float BuildRemaining;
        public float BuildTotal;
        public float TrainRemaining;
        public float TrainTotal;
        public int TrainAmount;
        public List<Commander> Commanders = new List<Commander>();

        // AI-only
        public AiPersonality Ai;
        public int Level = 1;
        public float LevelTimer;
        public float ThinkTimer;

        public int Lvl(Building b) => Buildings[(int)b];

        public bool WardActive(float now) => now >= WarUntil;

        public float TroopCap()
        {
            if (IsPlayer) return 100 + 70 * Lvl(Building.Barracks) + 20 * Lvl(Building.Keep);
            return 80 + 40 * Level;
        }

        public float PowerMult()
        {
            if (IsPlayer) return 1f + Config.ForgeBonus * Lvl(Building.Forge);
            return 1f + 0.05f * Level;
        }

        public int MarchSlots()
        {
            if (IsPlayer) return Math.Min(4, 1 + Lvl(Building.Keep) / 3);
            return 1 + Level / 5;
        }
    }

    public class Commander
    {
        public string Name;
        public string Faction;
        public CmdRole Role;
        public int Level = 1;
        public float Xp;
        public bool Busy;

        public void GainXp(float xp)
        {
            Xp += xp;
            while (Xp >= 40 * Level && Level < 10) { Xp -= 40 * Level; Level++; }
        }
    }

    public class City
    {
        public Kingdom Owner;
        public int Tile;
        public float X, Y;
        public int Region;
    }

    public class ResourceNode
    {
        public int Id;
        public Res Type;
        public float Amount;
        public float X, Y;
        public int Tile;
        public int Region;
        public March Occupant;
    }

    public class BlightHost
    {
        public int Id;
        public float X, Y;
        public float Str;
        public float MaxStr;
        public int TargetRegion;
        public float TX, TY;
        public City TargetCity;
        public bool Lurking;
        public float LurkTime;
        public bool IsHerald;
        public bool Dead;
    }

    public class Rift
    {
        public int Id;
        public float X, Y;
        public int Region;
        public float Hp, MaxHp;
        public float SpawnTimer;
        public bool Dead;
    }

    public class Pylon
    {
        public float X, Y;
        public int Region;
        public int Owner;
        public float Hp = 100;
        public bool Dead;
    }

    public class Capital
    {
        public float X, Y;
        public int Tile;
        public int Owner = -1;   // -1 = neutral guards
        public float Garrison = Config.CapitalGarrison;
        public bool Open;
        public bool Lost;        // the capital region fell
    }

    public class RuinCore
    {
        public float X, Y;
        public int Tile;
        public float Hp = Config.CoreMaxHp, MaxHp = Config.CoreMaxHp;
        public bool Revealed;
        public bool Sealed;
    }

    public class March
    {
        public int Id;
        public Kingdom Owner;
        public Commander Commander;
        public float Troops;
        public MissionType Mission;
        public object Target;      // ResourceNode, BlightHost, Rift, City, Capital, RuinCore or null
        public int TargetTile;
        public List<int> Path;
        public int PathPos;
        public float X, Y;
        public MarchState State;
        public float WorkTimer;
        public ResBag Carry = new ResBag();
        public float RepathTimer;
        public string Result;      // short text shown when it comes home

        public bool Has(CmdRole r) => Commander != null && Commander.Role == r;
        public float SpeedMult => Has(CmdRole.Pathfinder) ? 1.6f : 1f;
        public float LossMult => Has(CmdRole.Vanguard) ? 0.6f : 1f;
    }
}
