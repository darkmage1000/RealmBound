# Architecture

```
Assets/RealmBound/
  Core/            RealmBound.Core.asmdef — pure C#, noEngineReferences. The authoritative simulation.
    Content/       ContentDefs (data types), ContentDb (load/merge/validate, item "families", routes, activity registry)
    Model/         Adventurer, Items/Inventory/Equipment, Skills/XpTable, WorldState (everything persistent)
    Sim/           Simulation (tick loop + scheduler), ActionRunner (execution), GameRules (the single rulebook),
                   QuestSystem, HumanInterface (the player's API), WorldFactory (new realms + simulated history)
    AI/            Brain (schedule, goals, utility), Planner (backward chaining), PopulationDirector, PopulationFactory
    Economy/       Exchange (Tradehall order book), Shops, Merchant
    Social/        ChatSystem (+Conversations: ambient talk, intents, trade offers), ChatStyler, RelationshipSystem, NewsSystem
    Persistence/   SaveSystem (envelope, checksum, backups, migrations, import/export)
    Diagnostics/   WorldReport (health report + adventurer inspection), Prof (profiler)
  Game/            RealmBound.Game.asmdef — Unity presentation and input
    App/           GameApp (lifecycle, sim loop, profiles, save/load/catch-up), LauncherUI, GameSettings, DevCapture
    World/         WorldLayout (deterministic placement + height grid), WorldBuilder, Props, NodeView, DayNight, Interactable
    Characters/    CharacterRig, CreatureRig, PopulationPresenter (tiers, AdventurerView, MonsterView, hit splats)
    Player/        PlayerController, CameraRig, NavBaker
    UI/            UiKit, Icons, Hud (+Chat, Windows, DevTools)
    Render/        MeshKit (vertex-coloured procedural meshes)
    Audio/         Sfx (synthesised effects + original score)
  Shaders/         RealmBound/VertexLit (toon-lit, shadows, fog), RealmBound/Water
  Resources/       Content/*.json, Materials/, PatchNotes.txt
  Tests/Editor/    RealmBound.Tests (NUnit EditMode)
Tools/HeadlessSim/ .NET 9 console app compiling the Core sources directly
```

## Key decisions
- **One simulation, two front ends.** The human and every AI adventurer act through `GameRules`, `ActionRunner`, `QuestSystem`, `Shops` and `Exchange`. The client changes game state only through `HumanInterface`.
- **Event-driven scheduler.** Each adventurer has a next-wake tick in a min-heap. Abstract adventurers resolve whole units (one ore via a geometric draw of attempts; one kill per wake). Materialised ones step per swing so animation matches. Same odds, costs and rewards either way.
- **Simulation tiers.** Tier 1 = the `Materialized` set (rendered near the player, per-swing stepping). Tiers 2/3 = abstract units on the heap. Tier 4 = offline adventurers sleeping until their next scheduled session. Positions of abstract adventurers are *derived* from their action (route progress, node index, monster index), so materialisation never teleports anyone or invents state.
- **Tick = 0.6 s**, 100 ticks per minute. One realm day of lighting = 6000 ticks (one real hour).
- **Persistence: a JSON envelope, not SQLite.** SQLite on Android needs native plugins per ABI. A single checksummed, versioned file is trivially portable between PC and Android, easy to back up and export, and fast enough (500 adventurers is about 1.4 MB, written in under a second). If saves grow past ~50 MB, revisit with SQLite or chunked files.
- **Data-driven content.** JSON packs merge at load. `Families` generate whole metal tiers. The activity registry is generated from content, so new nodes, recipes, monsters and quests are automatically tracked by the director and plannable by the AI.
- **No external services.** No accounts and no online play. Chat intents are parsed locally and every answer is computed from simulation state. The one network use is optional: switching on Smarter chat in Settings downloads a small language model (Qwen3.5 2B, 1.2 GB, Apache-2.0) once. It then runs on the device through LLMUnity and only rewords lines the simulation already wrote. `ChatRewriteCheck` (Core) rejects any wording that changes a number, adds or drops a name (item, place, monster, quest, skill, NPC, adventurer, everyday place such as the bank), turns a question into a claim, or drifts off topic. Reworded text is display-only and never enters the simulation or the save.
- **Procedural art and audio** (vertex-coloured meshes, code-animated rigs, synthesised sound) keep the project free of third-party assets for now. The rig API (`SetWeapon`, `SetHelm`, `ApplyGear`) is where authored models can plug in later.

## Performance (measured)
| Scenario | Result |
|---|---|
| Headless, 100 adventurers | ~23,000x real time |
| Headless, 200 adventurers | ~50,000x real time (3 days in 5 s) |
| Headless, 500 adventurers, 14 days | 72 s (~16,800x real time) |
| Save size, 500 adventurers after 14 days | 1.4 MB |

Client frame rate on target devices has **not** been measured yet.
