# Changelog

## Unreleased
- Map icons: every location gets a pictogram from what is actually there (bank, Tradehall, shops, altars, smithing, cooking, crafting, runes, mining, trees, fishing, hunting, farming, agility, thieving, monsters, dungeons), on the world map (M) with a legend and on the minimap. Hover for what's there; click an icon, or anywhere on the world map, to walk there across the whole realm. Dangerous places get a red ring.

## 0.2.0 (2026-11-30) — "Every Item Has a Use"
- 8 new skills (21 total): Prayer, Agility, Thieving, Farming, Hunter, Firemaking, Herbalism, Runebinding.
- Prayer book (button under Combat, hotkey P): 20 prayers that boost accuracy, strength, defence, ranged or magic, protection wards that cut monster damage by 60%, and faster healing. Prayers drain points while active; recharge at an altar or with a prayer tonic. AI adventurers use the same prayers and recharge at altars.
- Potions (Herbalism): attack, strength, defence, hawkeye, mystic, elixir of vigor and prayer tonic. Drink from the pack; AI veterans bring and drink them.
- New production chains: wheat → flour → bread and fish pies; potato stews; flax → player-made bowstrings; gold ore and gems → amulets; pelts → fur cap and cape; silk → silk robe; rune essence → player-made runes at six altars; bones, wolf fangs, ogre tusks and glimmer shards feed Prayer and potions.
- Agility makes all travel faster (players and AI); Thieving brings in coins, food, silk and gems.
- 5 new locations (Chapel of Dawn, Greenhollow Allotments with a windmill and seed store, Foxglove Heath, Whispering Stones, Ridgeway Course) plus altars, a spinning wheel, gold and gem rocks and market stalls in existing places.
- 179 items, 109 recipes, 33 resource nodes, 165 auto-registered activities. A test now fails if any item has no use.
- RuneScape-style pacing: the xp curve now totals 13,034,431 xp at level 99 (level 92 is about half-way). Per-skill `XpRates` in `core.json` are tuned with a new time-to-99 calculator (`HeadlessSim --pacing`) so an efficient player needs about 100h per melee skill, 85h Ranged, 75h Magic, 125–150h for Woodcutting/Fishing/Mining, 45–70h for production skills and up to 160–180h for Agility and Runebinding. Level 50 takes only 1–2h and 70 about 10h, as players expect.
- Save format v2: older realms are migrated on load, keeping every adventurer's levels and progress into the current level.

## 0.1.1 (2026-11-30)
- Combat panel (Accurate/Aggressive/Defensive melee, spellbook, ranged readiness), 13 m spell and bow reach, NavMesh monster pursuit, fence safespots, Haverley Fields gate, new Tradehall window, shop and pack fixes (handed-off work, verified: 18 tests passing).
- Fixed the tanning-fee banking loop: crafting batches are capped by the fees an adventurer can pay; if they can't pay at all they go earn coins.
- First standalone Windows build, smoke-tested; developer flags `-rbautoplay` and `-rbshot <file>` for automated checks.
- First Android APK (IL2CPP, ARM64, min API 26); `link.xml` keeps save and content types from being stripped.
- Day/night and performance profiles no longer edit shared assets during editor Play mode.
- `Tools/HeadlessSim/HeadlessSim.csproj` is now tracked in git.
- Android: fixed a launch crash (App UI pointed the manifest at a missing activity); launcher frame now fits any screen and UI scale; verified on a Galaxy S26+, including loading a PC save.

## 0.1.0 — "First Light" (2026-11-29)
- New Unity 6 (URP) project with `RealmBound.Core` (pure C# simulation), `RealmBound.Game` (client), `RealmBound.Tests` (EditMode) and `Tools/HeadlessSim` (accelerated, render-free simulation).
- Data-driven content packs (JSON): 13 skills, 125 items (incl. 4 metal tiers generated from "families"), 13 resource nodes, 71 recipes, 8 monsters, 24 locations, 7 shops, 8 quests, 3 worlds. 107 activities auto-registered.
- Autonomous AI adventurers: personalities, archetypes, voices, schedules, ambitions, hierarchical goals, backward-chaining planner, knowledge, boredom/frustration, breaks, world hopping.
- Population director, Tradehall exchange, NPC shops, merchants, chat (event-driven, ambient, help, trade, PMs, offers with real meetings), friendships/rivalries, world news.
- Persistence: versioned checksummed realm files, backups, recovery, export/import, offline catch-up.
- Client: procedural terrain/water/town/props, day-night, stylised shaders, procedural characters & animation, NavMesh movement, context menus, HUD, bank/shop/Tradehall/dialogue/craft/inspect/map windows, F9 AI inspector, F10 population dashboard, integrated launcher, procedural audio & music.
- Fixes found by testing: planner recursion, bank loops, tool hoarding, coin shortage, HP regen, price deflation, exchange tax rounding.
