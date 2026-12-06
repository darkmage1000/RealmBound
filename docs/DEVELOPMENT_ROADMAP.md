# RealmBound — Development Roadmap & Status

Status legend: **Planned** · **Partial** (some code, not playable end-to-end) · **Functional** (works through gameplay) · **Tested** (automated tests and/or headless validation) · **Polished** · **Complete**

_Last updated: 2026-12-04 (after 0.6: the Azure Spire, walk-in buildings, new character models)._

## Phase 1 — Technical foundation
| Item | Status | Notes |
|---|---|---|
| Project architecture (Core sim / Game client / Tests / Headless) | Tested | `RealmBound.Core` has no Unity dependency; same code runs in Unity and `Tools/HeadlessSim` |
| Windows build target | Tested | Standalone x64 build (103 MB) loads a realm, enters the world and renders correctly; smoke-tested with `-rbautoplay -rbshot` |
| Android build target | Functional | IL2CPP ARM64 APK (43 MB, min API 26) installed on a Galaxy S26+ (SM-S947U, Android 17): launcher, world entry and HUD work; a PC realm file loaded and re-saved on the phone. Measured with the built-in benchmark (Balanced, 1,000-adventurer realm): a steady 40 fps at nine busy spots, 0 of 3,604 frames over 50 ms, sim under 0.2 ms a frame, world entry about 1 s, peak 624 MB reserved. Heat not yet measured |
| Local persistence + shared save format | Tested | Versioned gzip JSON + SHA-256, atomic writes, 5 rotating backups, migrations hook. SQLite was not used — see ARCHITECTURE.md |
| Integrated launcher (also the mobile launcher) | Functional | Play, worlds, character, leaderboards, news, saves, settings, patch notes |
| Dedicated Windows launcher **executable** | Planned | The launcher currently runs inside the game executable |
| Character creation | Functional | Body, skin, hair, colours, Ironman flag, live 3D preview |
| Camera, desktop + touch movement, interaction framework | Functional | Click/tap to move (NavMesh), WASD/joystick, right-click/long-press menus |
| Inventory + equipment | Functional | 28 slots, stacking, 10 equipment slots, requirements |
| AI identities, goal framework, activity registry, headless sim | Tested | |

## Phase 2 — First complete gameplay loop (Thornvale)
| Item | Status |
|---|---|
| Town (bank, Tradehall, shops, forge, cookhouse, tannery, inn) | Functional |
| Mining, Woodcutting, Fishing, Smithing, Cooking, Crafting, Fletching | Functional + headless-tested |
| Melee, Ranged, Magic combat | Functional (ranged/magic adoption by AI is low — see KNOWN_ISSUES) |
| 8 monsters, loot tables, rare drops | Functional |
| Equipment progression (bronze → iron → steel → verdite) | Functional |
| 29 quests + 6 repeatable contracts, grouped by region and storyline | Functional; every quest is finished by a seasoned AI in a test and in `HeadlessSim --quests` |
| 50–100+ AI adventurers covering activities | Tested (100–500 headless) |
| Basic world chat | Functional |

## Phase 3 — Autonomous population (started early, partially done)
Hierarchical goals, dynamic planning, personalities, knowledge, schedules, login/logout, friends, rivals, social memory, PMs, world hopping, director, inspector, dashboard — **Functional**. Parties, clans, raid groups, lawless-zone hunting and minigames — **Functional + tested** (AI form, join and leave them by the same rules as the player). Ten worlds of nine types (Standard, Quiet, PvP, Roleplaying, Ironman, High-population, Fresh-start, Skill-training, Minigames) with entry rules the AI obey too, and up to eight human characters per realm — **Functional + tested**.

## Phase 4 — Living economy (started early)
Tradehall with escrow/matching/tax/history, no price floor (supply, patience and urgency set prices), merchants who profit from careless traders, AI browsing and standing bids, latest-trades view, sinks, wealth rankings — **Functional**, balance **in progress** (see KNOWN_ISSUES).

## Phase 5 — skills and item uses (started early, 0.2.0)
21 skills, prayer book, potions and interlocking production chains — **Functional + tested** (28 EditMode tests; 7-day 500-adventurer run). A second region, the Emberreach, adds level 60–99 content for every skill, two metal tiers, a quest-locked dungeon and the first boss. 0.4.0 completed the 30-skill roster (Slaying, Construction, Summoning, Divination, Invention, Archaeology, Necromancy, Delving, Sailing). Since then they have proper versions: player houses with furniture perks, familiars and thralls that fight, generated Delving dungeons with bosses, and steerable Sailing — **Functional + tested**. The 0.6 map adds a tutorial isle (Dawnmere) with free-supply tutors, the Westmarch (Millbrook, Goldfurrow Farmstead, Gullhaven, Blackfen and the walled city of Highcrown with its thieves' guild) and the Northreach (the Azure Spire wizards' tower, Silverpine Wood, Hammerdeep and the goblin town of Gnarlwick), with roads, bridges and a ferry; 1,500 AI adventurers by default on desktop and 600 on mobile — **Functional + tested**. Workshop parts (wire, rivets, chain) feed eight new Construction builds and the boats, headless arrows give feathers a use, and bone broth and Divination charms use bones and energy — **Functional + tested**. The ore and bone expansion gives every metal and bone more uses (reinforced armour, remembrance plate, bloomery, altars, ossuary, pyre) — **Functional + tested**. Banks, forges, inns, shops and the Tradehall are walk-in buildings, and the Azure Spire is a three-floor tower with a quest-sealed boss — **Functional + tested**. While you play, extra AI join your world until it has the crowd you picked — **Functional + tested**. Characters have new models, and townsfolk dress for their trade — **Functional**. The Sunfall Coast (east) adds the second city, Corvane, with its own Tradehall, three towns and four camps — **Functional + tested**. The Rimefell (snowy north-east) adds the third city, Rimehold, with a third Tradehall, three towns, four camps, a raid vault and a second home for the top gathering spots — **Functional + tested**.

## Phases 5–10
All **Planned**: more regions beyond the 0.6 map, a team minigame and clan halls, pets, collection-log UI, achievement diaries, large-scale optimisation, art/animation polish, Windows installer, APK packaging.

## Next recommended steps
1. Measure heat and battery drain over a long phone session, and the Performance and Ultra profiles; play-test touch controls by hand.
2. Economy balancing pass (raw-material prices below base; coin inflation ~+400k/week at 500 pop).
3. More group content: a team minigame, clan halls, a raid for the Ashen Warden.
4. Party mechanics for the Ashen Warden, then 2–3 new skills.
