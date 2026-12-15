namespace ShatteredRealms.Sim
{
    /// <summary>
    /// All tuning numbers in one place. The prototype compresses an 8-week season into
    /// about 12 minutes of real time at 1x speed.
    /// </summary>
    public static class Config
    {
        // Map
        public const int MapW = 40;
        public const int MapH = 60;
        public const float RegionSpacing = 6.5f;
        public const int MaxRegions = 30;
        public const int BreachCount = 3;

        // Season timeline (seconds of game time)
        public const float SettleEnd = 120f;
        public const float HoldEnd = 420f;
        public const float ConvergeEnd = 600f;
        public const float SeasonLength = 720f;

        // Stability thresholds (from the design doc)
        public const float CrackedBelow = 70f;
        public const float FracturedBelow = 40f;
        public const float HealAbove = 85f;
        public const float FallWarning = 20f;     // seconds of warning before a region falls
        public const float FallSaveAbove = 8f;    // pushing stability above this during the warning saves it
        public const float FireRiseDelay = 60f;

        // Movement
        public const float MarchSpeed = 2.4f;     // tiles per second on open ground
        public const float HostSpeed = 1.3f;
        public const float AbyssCost = 6f;        // crossing fallen land: slow and costly
        public const float AbyssAttritionPerTile = 0.01f;
        public const float SailWaterCost = 3f;
        public const float IceWaterCost = 1.5f;
        public const float RuinlandCost = 1.5f;

        // Ruin drains (stability per second, before phase multipliers)
        public const float FrontDrain = 0.07f;
        public const float HostDrain = 0.3f;
        public const float RiftDrain = 0.7f;
        public const float RiftNeighbourDrain = 0.15f;

        // Player and rival restoration
        public const float NaturalRegen = 0.03f;   // land slowly settles when nothing is draining it
        public const float CapitalRegen = 0.8f;   // the Capital's old wards
        public const float WardBase = 0.1f;
        public const float WardPerLevel = 0.12f;
        public const float PylonRegen = 0.35f;
        public const float HostKillStab = 6f;
        public const float RiftSealStab = 35f;
        public const float RiftSealNeighbourStab = 12f;
        public const float WarWardDownSeconds = 90f;
        public const float BetrayalPressureSeconds = 120f;

        // Economy
        public const float CostGrowth = 1.6f;
        public const int TrainBatch = 25;
        public const float GatherRate = 5f;
        public const float CarryPerTroop = 6f;
        public const float AetherPerSecondSkip = 0.2f;  // 1 Aether skips 5 seconds of building

        // Ruin
        public const float CoreMaxHp = 2000f;
        public const float CoreRegen = 2f;
        public const float CapitalGarrison = 220f;

        // Combat
        public const float ForgeBonus = 0.08f;
        public const float CityDefenceMult = 1.25f;

        // Oath
        public const float OathBreakPenalty = 35f;
        public const float StartOath = 50f;
    }
}
