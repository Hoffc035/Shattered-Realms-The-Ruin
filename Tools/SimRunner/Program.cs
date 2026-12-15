using System;
using System.Linq;
using ShatteredRealms.Sim;

// Headless season runner: plays full seasons with a simple scripted player and
// prints what happened. Use it to check balance without opening Unity:
//   dotnet run --project Tools/SimRunner -- [seasons] [seed]
public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "selftest") return SelfTest();
        int seasons = args.Length > 0 ? int.Parse(args[0]) : 4;
        int seed = args.Length > 1 ? int.Parse(args[1]) : 1234;
        var legacy = new LegacyProfile();
        for (int s = 0; s < seasons; s++)
        {
            var w = new World(seed + s * 7919, legacy);
            var bot = new PlayerBot(w);
            int samples = 0;
            while (w.Phase != Phase.Ended)
            {
                w.Tick(0.1f);
                bot.Tick(0.1f);
                if (w.Time >= samples * 60f)
                {
                    samples++;
                    int fallen = w.Map.Regions.Count(r => r.IsFallen);
                    int cracked = w.Map.Regions.Count(r => r.State == RegionState.Cracked || r.State == RegionState.Fractured);
                    Console.WriteLine($"  t={w.Time,5:0} {Names.Phase(w.Phase),-13} troops={w.Player.Troops,4:0} keep={w.Player.Lvl(Building.Keep)} hosts={w.Hosts.Count,2} rifts={w.Rifts.Count} cracked={cracked,2} fallen={fallen,2}/{w.LandRegionCount()} core={w.Core.Hp:0} minStab={w.Map.Regions.Where(r=>r.IsLand).Min(r=>r.Stability):0} avgStab={w.Map.Regions.Where(r=>r.IsLand).Average(r=>r.Stability):0} capital={(w.Capital.Owner >= 0 ? w.Kingdoms[w.Capital.Owner].Name : "guards")}");
                }
            }
            Console.WriteLine(w.Report.Chronicle);
            Console.WriteLine($"  tracks: defender {w.Report.Defender} conqueror {w.Report.Conqueror} builder {w.Report.Builder} diplomat {w.Report.Diplomat} x{w.Report.Multiplier}");
            foreach (var k in w.Kingdoms)
                Console.WriteLine($"  {k.Name,-15} troops {k.Troops,4:0} oath {k.Oath,3:0} kills {k.Stats.RuinKills,3} rifts {k.Stats.RiftsSealed} won {k.Stats.BattlesWon} lost {k.Stats.BattlesLost} core {k.Stats.CoreDamage:0}");
            legacy.Apply(w.Report);
            Console.WriteLine();
        }
        return 0;
    }

    /// <summary>Exercises the drag-to-move order flow: send, hold, redirect, recall.</summary>
    static int SelfTest()
    {
        var w = new World(42, new LegacyProfile());
        var p = w.Player;
        var cmd = p.Commanders[0];
        // pick an open tile in a neighbouring region
        var home = w.Map.Regions[p.City.Region];
        int target = -1;
        foreach (int nb in home.Neighbors) { var r = w.Map.Regions[nb]; if (r.IsLand) { target = r.CenterTile; break; } }
        if (target < 0) { Console.WriteLine("FAIL: no neighbour"); return 1; }
        var m = w.PlayerSend(cmd, 40, MissionType.Move, null, target, out string err);
        if (m == null) { Console.WriteLine("FAIL: send " + err); return 1; }
        for (int i = 0; i < 400 && m.State != MarchState.Stationed; i++) w.Tick(0.1f);
        if (m.State != MarchState.Stationed) { Console.WriteLine("FAIL: never stationed, state " + m.State); return 1; }
        Console.WriteLine("ok: army stationed at " + w.RegionName(w.Map.RegionOf[w.Map.TileAt(m.X, m.Y)]));
        var node = w.Nodes.OrderBy(n => World.Dist(n.X, n.Y, m.X, m.Y)).First();
        if (!w.Redirect(m, MissionType.Gather, node, node.Tile, out err)) { Console.WriteLine("FAIL: redirect " + err); return 1; }
        for (int i = 0; i < 600 && m.State != MarchState.Working; i++) w.Tick(0.1f);
        if (m.State != MarchState.Working) { Console.WriteLine("FAIL: redirect never arrived, state " + m.State); return 1; }
        Console.WriteLine("ok: redirected army is gathering " + node.Type);
        w.Recall(m);
        for (int i = 0; i < 600 && m.State != MarchState.Done; i++) w.Tick(0.1f);
        if (m.State != MarchState.Done || cmd.Busy) { Console.WriteLine("FAIL: recall, state " + m.State); return 1; }
        Console.WriteLine("ok: recalled army is home, commander free, carried " + m.Carry);
        Console.WriteLine("selftest passed");
        return 0;
    }
}

/// <summary>A rough stand-in for a human: builds, trains, hunts and pushes the Core late.</summary>
public class PlayerBot
{
    readonly World w;
    float think;
    public PlayerBot(World w) { this.w = w; }

    public void Tick(float dt)
    {
        think -= dt;
        if (think > 0) return;
        think = 2f;
        var p = w.Player;
        foreach (Building b in new[] { Building.Keep, Building.Farm, Building.Mill, Building.Quarry, Building.Mine, Building.Barracks, Building.Wardstone, Building.Forge })
            if (w.StartUpgrade(b)) break;
        w.StartTrain();
        var cmd = p.Commanders.FirstOrDefault(c => !c.Busy);
        if (cmd == null || w.ActiveMarches(p) >= p.MarchSlots()) return;
        float send = p.Troops * 0.8f;
        if (send < 20) return;
        string err;
        if (w.Core.Revealed && (w.Phase == Phase.Reckoning || w.Time > 500)) { w.PlayerSend(cmd, send, MissionType.Core, w.Core, w.Core.Tile, out err); return; }
        var rift = w.Rifts.OrderBy(r => World.Dist(r.X, r.Y, p.City.X, p.City.Y)).FirstOrDefault();
        if (rift != null && World.Dist(rift.X, rift.Y, p.City.X, p.City.Y) < 18) { w.PlayerSend(cmd, send, MissionType.SealRift, rift, w.Map.TileAt(rift.X, rift.Y), out err); return; }
        var host = w.Hosts.Where(h => !h.Dead && h.Str < send * p.PowerMult()).OrderBy(h => World.Dist(h.X, h.Y, p.City.X, p.City.Y)).FirstOrDefault();
        if (host != null && World.Dist(host.X, host.Y, p.City.X, p.City.Y) < 16) { w.PlayerSend(cmd, send, MissionType.Hunt, host, w.Map.TileAt(host.X, host.Y), out err); return; }
        if (w.Capital.Open && w.Capital.Owner != 0 && send * p.PowerMult() > w.Capital.Garrison * 1.5f) { w.PlayerSend(cmd, send, MissionType.Capital, w.Capital, w.Capital.Tile, out err); return; }
        var node = w.Nodes.Where(n => n.Occupant == null).OrderBy(n => World.Dist(n.X, n.Y, p.City.X, p.City.Y)).FirstOrDefault();
        if (node != null) w.PlayerSend(cmd, Math.Min(send, 40), MissionType.Gather, node, node.Tile, out err);
    }
}
