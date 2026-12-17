# RealmBound — notes for future sessions

Offline single-player MMORPG (original IP) with a persistent autonomous AI population. Unity 6000.0.62f1, URP, Windows + Android.
Master brief: the "MASTER PROJECT DIRECTIVE" (living offline MMORPG). Honest status: `docs/DEVELOPMENT_ROADMAP.md`, `docs/KNOWN_ISSUES.md`.

The [Android build 11 handoff](docs/ANDROID_BUILD_11_HANDOFF.md) covers the rune map and offline chat changes installed on the owner's Galaxy, their tests, and the remaining phone playtest.

## Layout
- `Assets/RealmBound/Core` — pure C# simulation (no UnityEngine). All rules live here. Human and AI use the same code paths.
- `Assets/RealmBound/Game` — Unity client (procedural world, characters, UI, launcher). Changes state only via `Simulation.Player` (HumanInterface).
- `Assets/RealmBound/Resources/Content/*.json` — all game content (data-driven; see docs/CONTENT_PIPELINE.md).
- `Assets/RealmBound/Tests/Editor` — NUnit EditMode tests (keep green).
- `Tools/HeadlessSim` — `dotnet run -c Release -- --pop 500 --days 14 --prof --stuck` for accelerated validation (`--deaths` lists deaths by monster; `--prices id1,id2` shows guide, volume, listed/wanted and the biggest waiting buyers; `--raid-diag` counts why raid parties fail to gather).
  `--gear` lists every gear slot by combat style and level, with where each piece comes from (tests check each armour slot has a starter, mid and late piece per style); `--drops` lists every monster drop and its uses.
  `--contested` adds a line naming the spots where AI found every node taken that day, by place (`gem_rock @ kettlewick_mine`). `--bands` lists open-world monsters per combat band (each band needs 2+ places, 8+ monsters; a test checks it). `--banks` lists every work site's route distance to a bank (common sites must be within `ContentDb.BankReach`; rare ones are `Remote`).
  `--pacing` prints hours to 50/70/99 per skill vs RuneScape-like targets; tune `XpRates` in `core.json` with it whenever training content changes.
  `--play [--crowd 400]` logs a human in to World 1 after a day and reports, per day, how many are online there, activities covered there, Tradehall trades and what World 1's AI are doing (`--nobody` for the same realm with no one online; add `--time-use` for World 1 time by goal and action, how goals are picked, and every trip walked by goal and reason). `--trace-online --n 4` follows a few online AI for an hour, printing each change of action. `--load <copy.rbworld> [--hours 2]` loads a realm copy, runs it and checks it survives a save and reload (the owner plays only on the phone: pull a copy of their realm from `/storage/emulated/0/Android/data/com.realmbound.game/files/Realms/` with adb and test that, never the original).
  `--econ-days 7,30,90` prints an economy report at each checkpoint (ore/bar/bone/equipment made vs used up, Tradehall orders and waits, watched prices, AI spending by goal, price index, realm XP by skill, AI listings held at the seller's lowest price, what artisans and each archetype bought); compare against a build without the change to judge it, over two or more seeds (one seed is noisy).
- Scene: `Assets/Scenes/RealmBound.unity` (GameApp also self-boots in any scene).

## Realm population and Galaxy deployment

Population growth landed in `a227e60`. On the Galaxy, open **Launcher → Settings → Realm population** and select a target to grow an existing realm. Up to 10 beginners join per simulated minute until the target is reached. The target survives save and reload. **Stop new arrivals** keeps adventurers who have already joined. New realms support up to 3,000 adventurers and default to 600 on mobile or 1,500 on desktop.

**While you play** (default ~400 since build 45; up to Thronged ~800) draws from the realm’s existing population to start extra sessions in the player’s world. Drop-in sessions don't start multi-day breaks, and raids are capped to a share of the world (see the population doc). The F10 director dashboard reports which eligible activities have participants. In three fresh realms with 500, 1,500 and 3,000 AI, the first-day hourly samples averaged 27, 65 and 95 activities covered simultaneously, respectively (seed 7, 955 registered activities, no human online). All 64 Unity EditMode checks in the population validation run passed. [Population director and measurements](docs/POPULATION_DIRECTOR.md)

On December 6, 2026, **Android 0.5.0 (build 24)** updated the owner’s Galaxy S26+ (SM-S947U) from build 23 over wireless ADB. The APK includes the population changes and Tradehall buyer changes. The signing certificate matched build 23. Android accepted the in-place install, retained the original install date, and cold-launched the game. Unity logged a release IL2CPP ARM64 startup and Android reported the game activity in the foreground. The phone check covered installation and startup. The save/reload and population-growth checks ran in Unity EditMode.

APK: `Builds/Android/RealmBound-24.apk` (55,561,554 bytes). SHA-256: `3D044A01EAA256503E5355F4103D4F5A2A25F1FE3DD9C04D7135A29A35FB3570`.

**Signing (since build 49, December 11, 2026):** every APK is signed with the release keystore `C:/Users/akwil/OneDrive/RealmBound-Signing/realmbound-release.keystore` (alias `realmbound`; SHA-256 `6C:98:2C:E9:...:65:AA`; a copy is in `C:/Users/akwil/RealmBound-Backups/signing`). Unity doesn't keep keystore passwords between editor sessions: before an Android build, read the password from `README-signing.txt` in that folder and set `PlayerSettings.Android.keystorePass` and `keyaliasPass` through MCP `execute_code`. Never put the password in the repo. A build signed with any other key can't update the installed game without an uninstall, which deletes the owner's realm. The owner's phone realm from before the key change is backed up in `C:/Users/akwil/OneDrive/RealmBound-Backups/phone-2026-12-11` (SHA256SUMS.txt alongside). Don't `adb push` files bigger than about 100 MB in one go over Wi-Fi (the adb server crashes); split them and `cat` them together on the phone.

The owner uses **wireless debugging only**. Connect to the IP and port currently shown on the Galaxy’s main Wireless debugging screen. Use the pairing screen only if the PC needs pairing again. For updates, use `adb -s <device> install -r <apk>` to preserve the installed realm data.

## Tradehall buyer participation

The owner wants more **distinct adventurers buying**. In **Tradehall → Latest trades**, each AI counts once per game day after its first filled purchase. The open bidder count shows who currently has coins committed to buy offers.

In `116c58a`, AI can restock useful supplies at a bank in a Tradehall town once every six game hours. They use their own coins and recheck affordable listings when they arrive. Ironman restrictions still apply. When several sellers have more than a day of sales on the book, they discount overpriced surplus. Start with `Core/AI/MarketWatch.cs` and `Core/AI/Planner.cs` under `Assets/RealmBound` for buying decisions, and `Core/Economy/Exchange.cs` for seller quotes and filled trades.

| Population and checkpoint | Measure | Seed 7, before → after | Seed 23, before → after |
|---|---|---:|---:|
| 1,000 at day 30 | Distinct buyers that day | 554 → 561 | 559 → 578 |
| 600 at day 90 | Distinct buyers that day | 289 → 324 | 300 → 320 |
| 600 at day 90 | Top-40 price index (guide/base) | 6.65 → 6.16 | 6.48 → 4.21 |

Volume through day 30 at 1,000 adventurers rose from 2.21M to 2.42M items per realm on average. Late-game inflation remains open. All 58 Unity EditMode checks in the validation run passed. [Economy design](docs/ECONOMY_DESIGN.md) · [Known issues](docs/KNOWN_ISSUES.md)

**Long-term goal (owner, December 2026): a much busier Tradehall**, through more adventurers or more reasons to buy and sell. Shops buy only crafted goods, at a tenth of their value. Wheel prizes trade only between players. AI keep a savings reserve (`SavingsReserve`) and buy supplies by the stack (`TradeLot`). With `--xp-why`, HeadlessSim also prints XP by goal, why AI bid for single items, and AI shop spending by item. Every econ run prints savings, trade lot sizes and prize sales.

To repeat the comparison from the repository root, run both seeds with the same content. HeadlessSim resets its buyer ledger at each checkpoint, so the last two checkpoints must be consecutive to measure buyers on the final day.

```powershell
foreach ($seed in 7, 23) {
    dotnet run --project Tools/HeadlessSim -c Release -- --pop 1000 --seed $seed --econ-days 1,7,29,30
    dotnet run --project Tools/HeadlessSim -c Release -- --pop 600 --seed $seed --econ-days 1,7,30,89,90
}
```

## Public releases and players' saves
Other people play the GitHub release, so an update must never break or lose a realm (owner's condition for publishing, December 12, 2026).
- Never remove, rename or change the type of a saved field, enum value, item, place, quest (or quest step), recipe or other content ID that has shipped. If it has to change, add a migration in `SaveSystem.Migrations`, raise `SaveFormat.CurrentVersion`, and list the old name in `SaveSafetyTests.Migrated`.
- `Tests/Editor/Shipped` holds one realm and one list of names per public release. Never edit or delete them. Before each new public release, call `SaveSafetyTests.Record("buildNN")` through MCP `execute_code` and commit the pair.
- Every release: higher `bundleVersionCode`, same package name, release keystore. Never ask players to uninstall (it deletes their realms).

## Regions and lairs (build 57)
- Five cities. The Glasswaste (`zone_zarath.json`, region `zarath`, client in `WorldBuilderDesert.cs`, `DesertProps.cs`) is an island south of the mainland, reached only by the Stormbreak–Sandhaven ferry. Mainland lairs are in `zone_wilds.json` and dressed in `WorldBuilderWilds.cs`; quests from this build are in `quests_realm.json`.
- Monster `Model` picks the body: `CreatureShapes.cs` has scorpion, spider, crab, beetle, serpent, wyrm, golem, spirit and flyer.
- Content files merge in name order, and recipe activities anchor to the first place in that order with their station, so a new region's file must sort after the existing ones.
- Mining rocks and trees (since build 59) use `StockMin`/`StockMax` (ore or logs per node) instead of `DepleteChance`; the ore taken so far is saved in `WorldState.NodeTaken`. Ore supply per rock is stock divided by `RespawnTicks`, so change the two together. `Simulation.FindRock` decides which rock an AI picks.
- Give every quest a level or skill requirement that matches its reward: an ungated quest is done by the whole realm within days and floods it with coins. Check "quest rewards" in a 14-day run.

## Character models (build 63)
- Character parts are modelled by `Tools/Blender/characters.py` in a background Blender (`"C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --factory-startup --python Tools/Blender/characters.py -- --preview <dir>`; never through the owner's open Blender) and exported as `.bytes` to `Resources/Models/Characters`. Material names are colour zones (`cloth`, `cloth*0.8` = darker cloth); `ModelLib.Get` recolours them. Each part sits in the joint frame of the `CharacterRig` piece it replaces; a missing file falls back to the procedural piece.
- Weapons and tools (build 64) come from `Tools/Blender/weapons.py` into `Resources/Models/Weapons`: grip at the origin, length along Blender +Z, blade towards +X; the "tint" zone takes the item colour.
- Swings (build 65): `Editor/SwingPreview.Sheet(path)` renders each tool and weapon at wind-up, mid-swing and contact against a tree, rock, anvil or dummy. Where people stand to work or fight is in `ActivityAnim.WorkDistance`/`StationDistance`/`MeleeStand` (AI and player both); pose tunables are statics on `CharacterRig` (`ChopWrist`, `MeleeHitArm`, `SpearGrip`...). Check the sheet after changing either.
- Monsters (build 66): beasts and shapes come from `Tools/Blender/creatures.py` into `Resources/Models/Creatures` (with `rigs.txt`, each species' joint positions), built by `CreatureModels.cs`; `CreatureRig.SpeciesOf` picks a beast's species from its id. People-shaped foes get `CreatureRig.LookOf` (skeleton, troll, wraith...) and `CharacterRig.SetFoe` swaps in parts from `characters.py`. A new monster id should match a species or look word, or it keeps a plain body. `Editor/MonsterPreview.Sheet(path, filter)` renders them; re-running `characters.py` rewrites the old parts with tiny float changes, so `git checkout` those.
- Trees, rocks, fish and stations (build 67): `Tools/Blender/nature.py` into `Resources/Models/Nature`, appended into merged meshes by `ModelLib.Append` from `Props`/`GatherArt` (procedural fallback). Scenery is merged per 60 m chunk and the camera draws to 450 m (plus the minimap), so keep scenery models lean: check whole-map triangles by building the world in edit mode (see the build 67 changelog) and `NodePreview.Tris()`. `Editor/NodePreview.Sheet(path, filter)` renders every node and station.
- Crops, stalls, chests and traps (build 68): `Tools/Blender/farm.py` into `Resources/Models/Farm`, appended by `Props.Farm` from `GatherArt.CropModel`/`HuntModel` and `Props.ThiefStall`. Thin parts (leaves, petals, awnings) must be two-sided (farm.py `Sheet`): the game shader culls back faces.
- Wisps, dig sites, agility courses and delve entrances (build 68): `Tools/Blender/sites.py` into `Resources/Models/Sites`, appended by `Props.Site`. Node `Model: "course"` covers both agility courses and delve entrances; `Props.Course(b, def, col)` picks the part by `Skill` and id.
- Buildings and walls (build 69): `Tools/Blender/buildings.py` into `Resources/Models/Buildings`, appended by `Props.Building` (non-uniform scale is fine: `MeshBuilder.Append` fixes normals). Roofs and wall runs are stretched to fit; houses are assembled in `Props.HouseModel`. `Editor/TownPreview.Shots(path, "place_id:dist:yaw:pitch")` photographs towns in edit mode and prints the world's triangles per group.

## Sound and music (build 70)
- Music, effects and background beds are recorded clips in `Resources/Audio/{Music,Sfx,Beds}` made by local AI models on the PC (installs, caches and raw takes live in `D:/AI-Audio`; see `Tools/Audio/README.md`). Prompts are in `Tools/Audio/sounds.py`; `make_music.py` (ACE-Step) and `make_sfx.py` (MOSS, `--beds` for beds) make takes; `finish.py sfx|beds|music` trims, levels, loops and writes them into the game (`--preview` for listening copies, `--report` for scores). The owner picks music takes by ear in `Tools/Audio/picks.txt` (`bed:<id>` for beds). Run one model at a time (12 GB GPU).
- Effect takes are `<id>_<n>.ogg`; `Sfx.Play(id)` rotates them and falls back to the synth if there are none. `Sfx.World(id, pos)` is for sounds made by others; `SoundOf` maps nodes, recipes, combat style and monsters to ids.

## Rules of the road
- Never let AI bypass rules or fabricate items/coins/xp/news/player counts.
- New content must be plannable by the AI and registered by the director automatically (it is, if it goes through ContentDb). Check new quests with `--quests` (AI planning only follows quest prerequisite chains about three deep). Every new item needs a use (EveryItemHasAUse test).
- After Core changes: build HeadlessSim and run a multi-day sim; check "Top failure reasons", "Stuck repeating", coverage and market lines.
- Editor play mode only advances while Unity has focus; via MCP use `EditorApplication.isPaused = true; EditorApplication.Step()` loops and `RealmBound.Game.App.DevCapture.Shot(path)` for screenshots including UI.
- Owner's calls: a low population in a world the player isn't in is fine (don't fake crowds; matches/raids may simply not form there). The walk from Brackenford to a city (~15 s) is short enough; no need to shorten travel.
- Smarter chat (`Game/App/ChatVoice.cs`, LLMUnity): optional on-device model that only rewords sim-written lines; `Core/Social/ChatRewriteCheck.cs` decides what may be shown. The model downloads from Settings to `persistentDataPath/models` (in the editor it reuses `%APPDATA%/LLMUnity/models`). `ChatVoice.I.Try(sim, style, text)` tests one line in play mode.
- Realm events (`Core/Sim/RealmEvents.cs`, content in `Resources/Content/events.json`) start on the realm clock per world; the winner spins a prize wheel whose slot size sets odds and rarity (`ContentDb.SlotWeight`/`Rarity`). HeadlessSim prints a "Realm events:" line (held, won, prizes by rarity, AI entries).
- Banner Clash (`Core/Sim/BannerClash.cs`) keeps its own match life points; HeadlessSim prints a "Banner Clash:" line (matches, endings, herald calls, who left mid-match and why).
- Save files: `%USERPROFILE%/AppData/LocalLow/RealmBound/RealmBound/Realms/*.rbworld`.
