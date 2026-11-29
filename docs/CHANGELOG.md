# Changelog

## 0.1.0 — "First Light" (2026-11-29)
- New Unity 6 (URP) project with `RealmBound.Core` (pure C# simulation), `RealmBound.Game` (client), `RealmBound.Tests` (EditMode) and `Tools/HeadlessSim` (accelerated, render-free simulation).
- Data-driven content packs (JSON): 13 skills, 125 items (incl. 4 metal tiers generated from "families"), 13 resource nodes, 71 recipes, 8 monsters, 24 locations, 7 shops, 8 quests, 3 worlds. 107 activities auto-registered.
- Autonomous AI adventurers: personalities, archetypes, voices, schedules, ambitions, hierarchical goals, backward-chaining planner, knowledge, boredom/frustration, breaks, world hopping.
- Population director, Tradehall exchange, NPC shops, merchants, chat (event-driven, ambient, help, trade, PMs, offers with real meetings), friendships/rivalries, world news.
- Persistence: versioned checksummed realm files, backups, recovery, export/import, offline catch-up.
- Client: procedural terrain/water/town/props, day-night, stylised shaders, procedural characters & animation, NavMesh movement, context menus, HUD, bank/shop/Tradehall/dialogue/craft/inspect/map windows, F9 AI inspector, F10 population dashboard, integrated launcher, procedural audio & music.
- Fixes found by testing: planner recursion, bank loops, tool hoarding, coin shortage, HP regen, price deflation, exchange tax rounding.
