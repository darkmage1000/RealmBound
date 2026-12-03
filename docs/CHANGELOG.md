# Changelog

## 0.4.2 (2026-12-02)
- Help chat gives real directions: when an AI adventurer asks where to train a skill, the answer is a place that trains it (it used to be wherever the asker was standing). Answers only suggest places the asker can use (no quest-locked areas or slayer-only monsters), send Slaying questions to the nearest task board, pick the nearest of equally good spots (Hilda's Forge, not the Cragmoor forge), and say "you can do that anywhere" for Fletching, Firemaking and Herbalism. New skills get proper verbs (sawing, infusing, taking apart, restoring, performing) and chat understands short names (slayer, con, summon, div, arch, necro, dung, sail, rc, herb). `HeadlessSim --help-answers` prints every skill's answer.

## 0.4.1 (2026-12-02)
- Tooltips always stay fully on screen: sized to their real text (wrapped), opening left of or above the pointer near the edges, then clamped. On phones a tapped tooltip stays up for 5 seconds instead of vanishing when the finger lifts.

## 0.4.0 (2026-12-02) — "Thirty Skills"
- **Nine new skills (30 in total)**, each built on systems the AI already plans with, so AI adventurers train and trade them too:
  - **Slaying**: task boards (Tipsy Trout, Cragmoor Outpost) hand out kill tasks; task kills give Slaying xp plus a completion bonus. Gloomwings (Slaying 35, Gloomhollow Mine) and Ashen shades (Slaying 70, Cinderpeak Caldera) can only be fought by slayers. Swapping a task costs 60 coins (sink).
  - **Construction**: saw planks at the Builders' Yard sawmill (fee per plank, a coin sink), smith nails, build furniture at the build site, and build boats (rowboat, sloop, galleon).
  - **Summoning**: infuse spirit pouches at obelisks (Moonwell Circle, Cragmoor) from charms (monster drops), spirit shards and a secondary ingredient; pouches are combat boosts.
  - **Divination**: harvest wisps (Moonwell, Greenhollow, Ambergrove, Elderwood, Stormcrest) for energy; weave energy into spirit shards.
  - **Invention**: take surplus gear and bows apart for parts at the workbench, build devices, the Geared pickaxe/hatchet (best tools in the game) and the Clockwork quiver (85% arrow recovery).
  - **Archaeology**: excavate dig sites with a mattock, restore relics at the Brackenford Museum, and present them to the curator.
  - **Necromancy**: mix inks from bones and energy, perform rituals at ritual circles (Old Barrow, Whispering Stones), bind thrall scrolls (combat boosts).
  - **Delving**: routes through the realm's dungeons (Old Barrow, Mudtooth tunnels, Gloomhollow, the Depths, the Vault).
  - **Sailing**: voyages and wreck salvage from Saltmarsh Coast and Stormbreak Cove, with boats built by Construction (rowboats also sold at Bram's Tackle).
- Three new places: Builders' Yard, Moonwell Circle and Brackenford Museum. Charms added to every monster's drops.
- XP rates tuned so every skill's time to 99 matches its target; the pacing calculator now models Slaying tasks and stackable products.
- Skills tab groups skills (combat, gathering, production, support) and fits all 30. Map icons and legend entries for the new activities; new props for wisps, dig sites, task boards, obelisks, ritual circles, sawmill, build site, workbenches and museum displays.
- AI crafters bank to make room when a product needs a new slot (fixed repeated "Not enough inventory space").

## 0.3.2 (2026-12-01)
- Chat sends with one tap on phones: the keyboard's Done key submits (uGUI onSubmit), and the typing bar's Send fires on touch-down so it works before the closing keyboard hides the bar.

## 0.3.1 (2026-12-01)
- **Waystones (coin sink).** Seven waystones (Chapel of Dawn, Whisperwood, Saltmarsh Coast, Gloomhollow Mine, Cragmoor Outpost, Cinderpeak Mine, Stormcrest Spire) teleport you to any other for 25 coins plus 0.6 per metre (about 100–350 coins); the fee leaves the realm. AI adventurers with coins to spare use them on long trips, so the sink grows with wealth.
- **Pickpocket fines (coin sink).** A failed pickpocket or stall theft has a 12% chance of getting you caught: a short stun and a fine of 3 + level/3 coins (never more than you carry). Thieves keep about half of what they steal.
- In 14-day, 500-adventurer runs, net new coins fell from ~130–220k to ~72–80k per week (waystone fees ~45–60k, fines ~15–35k).
- **Chat on phones.** A Send button next to the chat box; the phone keyboard's Done key sends; while typing on a phone a bar at the top of the screen shows your message, who it goes to, and its own Send button.

## 0.3.0 (2026-12-01) — "The Emberreach"
- **Quivers recover arrows.** New cape-slot gear: Leather quiver (40%, Ranged 10, Crafting 12, also sold at Fletch & Quiver), Fox-tail quiver (60%, Ranged 30, Crafting 34) and Lynx quiver (75%, Ranged 50, Crafting 62). Each shot has that chance of not using up the arrow (the best quiver worn counts; they don't stack). Works the same for players and AI; AI archers buy or craft one once they can afford it. Item tooltips and the Ranged panel show the recovery rate.
- **Items go to players, not shops.** NPC shops no longer pay a guaranteed coin: cheap or glutted goods (arrow shafts, feathers, burnt food) are worth nothing to a shopkeeper, so they have to be traded to someone who levels with them. AI adventurers now list anything another player can train with, or wear, on the Tradehall first. Burnt food is junk and is dropped.
- **Staffs work like you'd expect.** Staffs of air, water, earth and fire (now 260 coins, sold at the Arcanist's Nook), crafted battlestaffs (Crafting 40–52), tomes for the shield slot (winds, tides, stone, ember) and storm/void pendants supply unlimited runes of their element, and they stack (an air staff plus a tome of tides pays for both). Ten one-rune spells (Gust 1, Ripple 5, Stone Shard 9, Cinder Flick 13, Gale 30, Torrent 40, Quake 50, Inferno 58, Storm Lash 66, Void Bolt 80) are free with the right gear. AI mages buy the staff that powers their best free spell; the spellbook shows supplied runes as free.
- **Fixed: every AI was a melee fighter.** The starter dagger and gathering tools overwrote the rolled combat style, so no one trained Ranged or Magic and bows, arrows and runes had no buyers. Archers and mages now keep their style, buy only the arrows they can afford, and fall back to melee only until they can afford supplies again. Save format v3 restores the intended 70/15/15 melee/ranged/magic mix in existing worlds. In 14-day runs the top Magic level went from 11 to 52–58 and Ranged from 14 to 30–45.
- World reports break coins down by source and sink and list what is sold to NPC shops; `HeadlessSim --styles` and `--who <text>` inspect AI combat styles and goals.
- **The Emberreach**, a new high-level region east of Raven's Rest (the world grew from 380 to 555 m wide): Cragmoor Outpost (bank, furnace, anvil, range, altar, supplies shop), Velmora Estate, Elderwood, Frostfang Ridge, Stormcrest Spire, Cinderpeak Mine, Cinderpeak Caldera, Stormbreak Cove and the quest-locked Vault of Echoes. Snowy peaks, volcanic ash slopes, lava pools.
- Two new metal tiers, generated like the others: Emberite (smith 70, wear 40) and Starmetal (smith 85, wear 60) weapons, armour, pickaxes, axes and arrows.
- Training past 60 for every skill: emberite/starmetal/deep gem rocks, elder and spiritbark trees, brineback and deepwater fishing, lynx and salamander hunting, starbloom and voidmoss farming, Velmora thieving, two agility courses (65, 80), storm and void altars, and new recipes for Smithing, Cooking, Fletching, Firemaking, Crafting (wyrmscale, stormweave, diamond amulet, elder staff, lynx cape), Herbalism (six greater potions) and Prayer (wyrm and ancient bones).
- Monsters: frost trolls, cinder wyrmlings (magic attackers), hollow knights and a boss, the Ashen Warden, with rare drops (Frostbite maul, Cinderheart amulet, Hollow crown, Wardenbrand, Warden's aegis). Three spells (Storm Surge 62, Void Lance 75, Tempest 88) and four prayers (Deadeye, Archmage's Will, Sentinel's Oath, Renewal).
- New quest **Embers of the Reach** (Master, needs The Barrow Whisper and combat 50) unlocks the Vault of Echoes.
- XP rates re-tuned with the pacing calculator, so every skill's hours to 99 are on target again, with new content as the best method at the top end. `--pacing-detail <skill> <level>` lists every training method at a level.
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
