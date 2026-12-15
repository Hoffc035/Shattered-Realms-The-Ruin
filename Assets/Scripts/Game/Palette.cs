using ShatteredRealms.Sim;
using UnityEngine;

namespace ShatteredRealms.Game
{
    /// <summary>Grey-box colours. Swap these for real art later.</summary>
    public static class Palette
    {
        public static readonly Color Ink = Hex(0x15111c);
        public static readonly Color Panel = new Color(0.08f, 0.065f, 0.11f, 0.94f);
        public static readonly Color PanelLight = new Color(0.16f, 0.13f, 0.21f, 0.96f);
        public static readonly Color Text = Hex(0xf1ebff);
        public static readonly Color TextDim = Hex(0xa99cc2);
        public static readonly Color Ruin = Hex(0xa64dff);
        public static readonly Color RuinDeep = Hex(0x2a1438);
        public static readonly Color Gold = Hex(0xf2c14e);
        public static readonly Color Good = Hex(0x6fdc8c);
        public static readonly Color Danger = Hex(0xff5a5f);
        public static readonly Color Aether = Hex(0x5ff3ff);
        public static readonly Color Button = Hex(0x3a2e52);
        public static readonly Color ButtonHot = Hex(0x55447a);
        public static readonly Color Accent = Hex(0x3fa7ff);

        static readonly Color[] KingdomColors = { Hex(0x3fa7ff), Hex(0xff6a3d), Hex(0x2ec4a6), Hex(0xf2e6b8) };

        public static Color Kingdom(int id) => id >= 0 && id < KingdomColors.Length ? KingdomColors[id] : Color.grey;

        public static Color Biome(Biome b)
        {
            switch (b)
            {
                case Sim.Biome.Plains: return Hex(0x9cb85a);
                case Sim.Biome.Forest: return Hex(0x4c7f3e);
                case Sim.Biome.Highland: return Hex(0xa39a86);
                case Sim.Biome.Hills: return Hex(0x8c6f55);
                case Sim.Biome.Heartland: return Hex(0xc9b46a);
                default: return RuinDeep;
            }
        }

        public static Color Resource(Res r)
        {
            switch (r)
            {
                case Res.Food: return Hex(0xf0d264);
                case Res.Wood: return Hex(0x2f7a3a);
                case Res.Stone: return Hex(0xd6d0c4);
                case Res.Ore: return Hex(0x7d6a99);
                case Res.Shards: return Ruin;
                default: return Aether;
            }
        }

        public static Color Event(EventKind k)
        {
            switch (k)
            {
                case EventKind.Good: return Good;
                case EventKind.Ruin: return Ruin;
                case EventKind.War: return Hex(0xff9f43);
                case EventKind.Danger: return Danger;
                default: return Text;
            }
        }

        public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        public static Color WithAlpha(this Color c, float a) { c.a = a; return c; }
    }
}
