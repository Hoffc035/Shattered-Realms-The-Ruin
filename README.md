# Shattered Realms: The Ruin

A live-service mobile 4X strategy game where an AI invasion, The Ruin, breaks the map apart. Every season is a new world that players and The Ruin reshape together.

This repository holds the **first playable prototype**. It sets out to prove the design doc's riskiest idea: that watching and fighting a moving front line on a breaking map is fun on a phone. Everything is grey-box. One season is compressed from 8 weeks to about 12 minutes, and bot kingdoms stand in for other players.

## Running it

1. Install **Unity 6** (6000.0 LTS or newer) with Android and/or iOS build support.
2. In Unity Hub choose **Add → Add project from disk** and pick this folder. Unity creates the missing project settings on first open.
3. Press **Play** in any scene. A bootstrap script builds the game at runtime, so no scene setup is needed.
4. In the Game view, choose a portrait resolution (for example 1080×2340) to see the mobile layout.

To put it on a phone, save the open scene (for example as `Assets/Scenes/Main.unity`), add it under **File → Build Profiles**, set **Player → Resolution and Presentation → Default Orientation** to Portrait, then build for Android or iOS.

Input works with either input backend. If **Active Input Handling** is set to "Input System Package (New)" only, pinch-zoom is off, but the + and - buttons still work.

## How to play

| Action | How |
|---|---|
| Build and train | Tap your blue castle, or use the **City** tab |
| Send an army | **Drag from your city** onto a target: Blight Host, Rift, resource node, rival city, Capital, Core, or open land |
| Re-order an army in the field | **Drag the army** to a new target. Drop it on open land to hold there, or on your city to bring it home |
| Inspect anything | Tap it. Tap open land to raise an Anchor Pylon or station an army |
| Pan, zoom and speed | Drag the map to pan. Pinch or use + and - to zoom. Use II, 1x, 2x and 4x for game speed |

Live marches show their route as moving dots. Stationed armies (shown as squares) guard their spot and fight any Blight that comes close.

## What's in the prototype

- **Procedural map.** A seeded continent split into about 20 to 30 named regions in rings, with the Capital at the centre and three Breaches on the edge. The Age of Sail generates an archipelago instead.
- **Stability and fracturing.** Each region runs from 0 to 100. Below 70 it cracks: fissures block paths and Aether veins appear. Below 40 it fractures with more fissures. At 0 it gets a 20 second warning, then falls into the abyss. Fallen land is slow and costly to cross, and cities inside it are forced to relocate. Pushing a region back to 85 heals its cracks.
- **The Ruin's director AI.** It scores frontier regions and pushes where defences are thin, where players are at war, where a betrayal just happened, and where the strongest kingdom lives. It sends Blight Hosts, plants Rifts, raises Heralds, and reveals its Core in Converge. Each season rolls a Ruin personality: Swarm, Siege or Tide.
- **Season arc.** Settle, then Hold the Line, then Converge (the Capital opens and the Core is revealed), then Reckoning. The season ends with two victory paths: seal the Core (co-op) and hold the Capital (PvP).
- **Ages** rotate every season: Fire (fallen land erupts back as Aether-rich ground), Ice (winters freeze the sea into land bridges), Plague (Blight infects cities) and Sail.
- **City and economy.** Eight buildings (Keep, Farm, Lumber Mill, Quarry, Mine, Barracks, Wardstone, Rift Forge), four base resources, plus Ruin Shards and Aether.
- **Commanders.** Four original commanders with Vanguard, Breaker, Warden and Pathfinder roles that change how a march fights, moves and restores land.
- **Rivals and diplomacy.** Three bot kingdoms (Ember Clans, Drowned Courts, Sky Pilgrims) with different aggression, treachery and co-op levels. Pacts, a 30 second honourable exit, public oathbreaking, Oath score, grudges, and Ward shutdown after attacking a player.
- **Legacy.** Four reward tracks (Defender, Conqueror, Builder, Diplomat), multiplied by the season outcome. Legacy Marks buy capped Heirlooms, and a Chronicle records each season. Progress is saved in PlayerPrefs.

## Project layout

```
Assets/Scripts/Sim/    Pure C# simulation (no Unity dependency): map, pathfinding, Ruin, rivals, economy, legacy
Assets/Scripts/Game/   Unity layer: bootstrap, camera and input, map texture, sprites, IMGUI HUD
Tools/SimRunner/       .NET console app that plays whole seasons headless, for balancing and tests
```

All tuning numbers live in `Assets/Scripts/Sim/Config.cs`.

### Headless simulation

Needs the .NET 8 SDK.

```
dotnet run --project Tools/SimRunner -- 10 7        # play 10 seasons from seed 7 with a scripted player
dotnet run --project Tools/SimRunner -- selftest    # check the send / hold / redirect / recall order flow
```

With the scripted player, about half of seasons end with the Core sealed. The rest end in a Fall, mostly in Tide seasons. Human players who use Pylons and stationed armies should do better.

## Assumptions made for this slice

Where the design doc's open questions blocked a choice, the prototype follows the doc's own recommendation:

- The Ruin **can** win a season (a "Fall"). The Capital is protected until Reckoning, and losing it doesn't end the season.
- Heirlooms are the only cross-season power, capped at three small bonuses.
- Medieval-fantasy setting, with the factions named in the doc.
- A single troop type stands in for the four troop types.
- No multiplayer backend, monetisation or live-ops. Bots replace other players.
- The UI is IMGUI grey-box built for speed of iteration. Production would move to UI Toolkit or uGUI with real art.

## Next steps

1. Play-test on a phone and tune `Config.cs`: pace of the front, Rift strength and Core HP.
2. Decide the open questions in the design doc, especially season length and how hard The Ruin can win.
3. Start the Alpha: an authoritative server simulation (the Sim assembly is engine-independent so it can move server-side), real multiplayer, and the alliance systems.
