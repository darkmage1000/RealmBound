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
  `--bands` lists open-world monsters per combat band (each band needs 2+ places, 8+ monsters; a test checks it). `--banks` lists every work site's route distance to a bank (common sites must be within `ContentDb.BankReach`; rare ones are `Remote`).
  `--pacing` prints hours to 50/70/99 per skill vs RuneScape-like targets; tune `XpRates` in `core.json` with it whenever training content changes.
  `--econ-days 7,30,90` prints an economy report at each checkpoint (ore/bar/bone/equipment made vs used up, Tradehall orders and waits, watched prices, AI spending by goal, price index, realm XP by skill, AI listings held at the seller's lowest price, what artisans and each archetype bought); compare against a build without the change to judge it, over two or more seeds (one seed is noisy).
- Scene: `Assets/Scenes/RealmBound.unity` (GameApp also self-boots in any scene).

## Rules of the road
- Never let AI bypass rules or fabricate items/coins/xp/news/player counts.
- New content must be plannable by the AI and registered by the director automatically (it is, if it goes through ContentDb). Check new quests with `--quests` (AI planning only follows quest prerequisite chains about three deep). Every new item needs a use (EveryItemHasAUse test).
- After Core changes: build HeadlessSim and run a multi-day sim; check "Top failure reasons", "Stuck repeating", coverage and market lines.
- Editor play mode only advances while Unity has focus; via MCP use `EditorApplication.isPaused = true; EditorApplication.Step()` loops and `RealmBound.Game.App.DevCapture.Shot(path)` for screenshots including UI.
- Owner's calls: a low population in a world the player isn't in is fine (don't fake crowds; matches/raids may simply not form there). The walk from Brackenford to a city (~15 s) is short enough; no need to shorten travel.
- Smarter chat (`Game/App/ChatVoice.cs`, LLMUnity): optional on-device model that only rewords sim-written lines; `Core/Social/ChatRewriteCheck.cs` decides what may be shown. The model downloads from Settings to `persistentDataPath/models` (in the editor it reuses `%APPDATA%/LLMUnity/models`). `ChatVoice.I.Try(sim, style, text)` tests one line in play mode.
- Banner Clash (`Core/Sim/BannerClash.cs`) keeps its own match life points; HeadlessSim prints a "Banner Clash:" line (matches, endings, herald calls, who left mid-match and why).
- Save files: `%USERPROFILE%/AppData/LocalLow/RealmBound/RealmBound/Realms/*.rbworld`.
