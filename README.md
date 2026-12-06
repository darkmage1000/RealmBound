# RealmBound

**An original, offline, single-player MMORPG for Windows and Android.** You play in a persistent realm shared with hundreds of autonomous AI adventurers. They log in and out on their own schedules, train skills, quest, fight, trade on the Tradehall, make friends and rivals, and chat. They follow exactly the same rules you do: no AI can make up items, coins, XP, news or player counts.

![The Tradehall at Highcrown, busy with AI adventurers](docs/images/tradehall.jpg)

| | |
|---|---|
| ![An AI adventurer](docs/images/adventurer.jpg) | ![A robed mage in Brackenford](docs/images/mage_npc.jpg) |
| AI adventurers walk the same roads and use the same stations as you | Townsfolk dress for their trade |

## What's in the game
- **A living population.**
  - New realms default to 1,500 AI adventurers on desktop and 600 on mobile. Create or grow a realm to 3,000 under the realm population settings. Each adventurer has a personality, goals, knowledge, schedules, friends and rivals.
  - While you're online, extra AI drop into your world so it feels busy (about 200 by default). You choose the crowd under **Settings › While you play**.
  - Gatherers, fighters, merchants who flip underpriced goods, and **artisans** who buy ore, bones and logs in bulk to train production skills. AI sellers each have a lowest price they'll take, so a glut doesn't sink prices for ever.
  - An **inspector** (F9) shows why any AI is doing what it's doing, and a **population dashboard** (F10) shows the whole realm.
- **30 skills.**
  - Combat: Attack, Strength, Defence, Constitution, Ranged, Magic and Prayer.
  - Gathering: Mining, Woodcutting, Fishing, Hunter, Farming, Divination and Archaeology.
  - Making: Smithing, Cooking, Crafting, Fletching, Firemaking, Herbalism, Runebinding, Construction, Summoning and Invention.
  - Others: Agility, Thieving, Slaying, Necromancy, Delving and Sailing.
  - XP rates are tuned against RuneScape-like hours to level 99.
- **A big hand-planned map.**
  - **Dawnmere**, a tutorial isle with tutors.
  - The market town of **Brackenford**.
  - The **Westmarch**, including the walled city of **Highcrown**.
  - The **Northreach**, with the three-floor **Azure Spire** wizards' tower and its quest-sealed boss.
  - The high-level **Emberreach**.
  - The **Sunfall Coast**, with the harbour city of **Corvane** (a second Tradehall on the same order book), three towns, a fen, a gem-rich mine and four enemy camps.
  - The snowy **Rimefell** in the north-east, with the hill city of **Rimehold** (a third Tradehall), three towns, Glimmer Tarn, a starmetal mine, four enemy camps and a raid vault.
  - Roads, bridges, a ferry and enemy camps connect the regions.
- **Quests and contracts.** 74 quests with storylines by region, plus repeatable contracts and smithing commissions.
- **A real economy.**
  - The Tradehall has escrow, order matching, tax and price history, and no price floor: supply and demand set prices.
  - Everything is made from gathered materials, and gold leaves the economy through shops, fees and deaths.
- **Things to own and explore.**
  - Player houses with furniture perks.
  - Familiars and thralls that fight beside you.
  - Generated Delving dungeons with bosses.
  - Steerable boats.
  - Walk-in banks, forges, inns and shops.
- **Playing together.**
  - Parties of up to five, with AI who accept your invites (or send you theirs) and follow your lead.
  - Clans with ranks, clan chat across worlds and clan XP.
  - Three raid bosses that need a party of three: the Hollow King (combat 38), the Drowned Tyrant (combat 55) and the Sleetcrown (combat 62). AI raid groups stay together until the raid is done.
  - Two lawless zones, the Reaving Grounds and the higher-level Cinderwastes, where adventurers can attack each other and the winner takes the loser's pack.
  - Two arenas: the Proving Pit (five waves) and the Ironhall Gauntlet (eight tougher waves, combat 40+). Their points buy potions, trophies and gear.
  - Ten worlds of nine types: Standard, Quiet, PvP, Roleplaying, Ironman, High-population, Fresh-start, Skill-training and Minigames. Their rules apply to the AI too.
  - Up to eight characters in one realm, sharing its AI population. You play one at a time.
- **Content is data.** Items, monsters, locations, quests and recipes all live in JSON under `Assets/RealmBound/Resources/Content`. The AI can plan with anything added there automatically.

Current content: 452 items, 453 recipes, 77 resource nodes, 64 monsters, 114 locations, 57 quests and 746 activities the AI can choose from.

![Clearing a Delving dungeon](docs/images/delving.jpg)

## Getting started
1. Open the project in **Unity 6000.0.62f1** (URP).
2. Open `Assets/Scenes/RealmBound.unity` and press **Play**. The game also boots itself in any scene.
3. In the launcher, go to **Realm & saves** to create a realm, then **Character**, then **Play**.

Builds target **Windows x64** and **Android** (IL2CPP ARM64, API 26+). Saves go to `%USERPROFILE%/AppData/LocalLow/RealmBound/RealmBound/Realms/*.rbworld`: versioned, checksummed, with 5 rotating backups.

### Controls
| Action | Desktop | Touch |
|---|---|---|
| Walk / interact | Left-click | Tap |
| Options menu | Right-click | Long-press |
| Move | WASD | Joystick |
| Rotate camera | Middle-drag, Q/E | Two fingers |
| Zoom | Mouse wheel | Pinch |
| Combat style and spells | C, or click **Combat** under your life points | Tap **Combat** |
| Chat | Enter | Chat box |
| Pack, Gear, Skills, Quests, Friends, Group | I, G, K, J, F, L | Tabs |
| Map, AI inspector, population dashboard | M, F9, F10 | Buttons |

## Project layout
| Path | What it is |
|---|---|
| `Assets/RealmBound/Core` | The whole simulation in pure C# with no UnityEngine dependency. Every rule lives here, and the player and the AI use the same code paths. |
| `Assets/RealmBound/Game` | The Unity client: procedural world, characters, UI and launcher. It changes game state only through `Simulation.Player`. |
| `Assets/RealmBound/Resources/Content` | All game content as JSON (see `docs/CONTENT_PIPELINE.md`). |
| `Assets/RealmBound/Tests/Editor` | NUnit EditMode tests (177, all passing). |
| `Tools/HeadlessSim` | Runs the Core simulation without Unity, for fast multi-day checks. |
| `docs/` | Design, architecture, roadmap, changelog and known issues. |

### Headless simulation
```
cd Tools/HeadlessSim
dotnet run -c Release -- --pop 1000 --days 14 --stuck --deaths
```
Useful flags:
- `--pacing`: hours to level 50/70/99 per skill against the targets.
- `--econ-days 7,30,90`: economy reports at each checkpoint.
- `--prices id1,id2`: guide price, volume and waiting buyers for chosen items.
- `--quests`: checks that a seasoned AI can finish every quest.

## Status
RealmBound is in active development and plays end to end on PC and Android. Parties, clans, three raid bosses, two PvP zones, two minigames, nine world types and several characters per realm are in. Not built yet: a standalone launcher executable and an installer.

Phone performance hasn't been measured yet. For the honest details, see:
- [docs/DEVELOPMENT_ROADMAP.md](docs/DEVELOPMENT_ROADMAP.md): what's done and what's next;
- [docs/KNOWN_ISSUES.md](docs/KNOWN_ISSUES.md): what's rough;
- [docs/CHANGELOG.md](docs/CHANGELOG.md): what changed.

RealmBound is original IP: its names, places, characters and art are all made for this project.
