using System;
using System.Collections.Generic;

namespace ShatteredRealms.Sim
{
    public enum Heirlooms { AncestralGranary = 0, FoundersBanner = 1, WardensSeal = 2 }

    public static class HeirloomInfo
    {
        public static readonly string[] Name = { "Ancestral Granary", "Founder's Banner", "Warden's Seal" };
        public static readonly string[] Effect =
        {
            "+15% production for the first 3 minutes",
            "+60 troops at the start of a season",
            "Wardstone starts at level 3",
        };
        public static readonly int[] Cost = { 60, 80, 100 };
        public const int MaxEquipped = 3;
    }

    /// <summary>
    /// Everything that survives a season. Saved by the Unity layer as JSON
    /// (public fields so JsonUtility can serialise it).
    /// </summary>
    [Serializable]
    public class LegacyProfile
    {
        public int Season = 1;
        public int Marks;
        public int LifetimeMarks;
        public bool[] Owned = new bool[3];
        public bool[] Equipped = new bool[3];
        public List<string> Chronicle = new List<string>();

        public bool IsEquipped(Heirlooms h) => Equipped != null && Equipped.Length > (int)h && Equipped[(int)h];

        public bool Buy(Heirlooms h)
        {
            int i = (int)h;
            if (Owned[i] || Marks < HeirloomInfo.Cost[i]) return false;
            Marks -= HeirloomInfo.Cost[i];
            Owned[i] = true;
            Equipped[i] = true;
            return true;
        }

        public void Toggle(Heirlooms h)
        {
            int i = (int)h;
            if (Owned[i]) Equipped[i] = !Equipped[i];
        }

        public void Apply(SeasonReport r)
        {
            Marks += r.Total;
            LifetimeMarks += r.Total;
            Chronicle.Insert(0, r.Chronicle);
            if (Chronicle.Count > 20) Chronicle.RemoveAt(Chronicle.Count - 1);
            Season++;
        }
    }

    public class SeasonReport
    {
        public int Season;
        public Age Age;
        public RuinPersonality Personality;
        public SeasonOutcome Outcome;
        public int Defender, Conqueror, Builder, Diplomat;
        public float Multiplier = 1f;
        public int Total;
        public string Headline;
        public string Chronicle;
    }
}
