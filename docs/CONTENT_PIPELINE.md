# Content Pipeline

Content lives in `Assets/RealmBound/Resources/Content/*.json`. Every file is a `ContentPack`; any section may be omitted, and packs are merged in file-name order. On load, `ContentDb` validates references (unknown items, missing stations, NPCs not placed anywhere, unreachable locations) and lists warnings in the Unity console, in the headless runner (`--strict` fails on them) and in the `ContentLoadsWithoutWarnings` test.

## Adding content
- **Ore, tree or fish**: add an item and a node, then place the node in a location. The AI can immediately gather, sell and use it, the director tracks it, and the Tradehall prices it.
- **Recipe**: add to `Recipes` with skill, level, station or tool, inputs, outputs and xp. Stations are placed through a location's `Stations` list.
- **Metal tier**: one `Families` entry generates 11 items and 12 recipes (weapons, armour, tools, arrowheads, arrows).
- **Monster**: stats and loot (`Always`, weighted `Drops`, `Rare` with `RareChance`), placed through a location's `Monsters` list.
- **Quest**: steps of kind Talk / Visit / Kill (optionally with a quest-item drop chance) / Deliver, plus requirements, rewards and dialogue. AI adventurers complete quests through the same steps.
  - `Region` groups the quest in the journal (left empty, it's the start location's region). `Series` + `SeriesPart` mark a storyline ("The Umbral Schism", part 2); the next part usually lists the previous one in `RequiredQuests`.
  - `Repeatable: true` + `CooldownHours` makes a **contract**: it can be taken again once the cooldown has passed, counts every time, and gives no quest point. End a contract with a Talk step back to the giver so players hand it in.
  - Quest-item drops count what's in the pack and the bank. If a player loses them before a Deliver step, the quest steps back to the Kill step that drops them.
  - Loading checks every quest: start NPC standing at the start location, known items, skills, monsters (and that they live somewhere), required quests (no loops), series part numbers and contract cooldowns.
  - Check a new quest with `dotnet run -c Release -- --quests` (or `--quest <id> --runs 5`): a level-60 AI (higher for high-combat quests) is handed each quest and must finish it within three game days using the normal rules. The `SeasonedAiCanFinishTheRealmQuests` test does the same for every quest automatically.
- **Region**: add locations with coordinates, links, ground type and radius. The client builds terrain, roads, labels and dressing from them. Name a new region's file so it sorts after the existing region files (for example `zone_<name>.json`): each recipe's activity, and the pacing check, is anchored at the first place in file order that has its station (range, furnace, anvil...), so a file that sorts first moves every cooking and smithing activity there.

## Validation tools
`Tools/HeadlessSim`: `dotnet run -c Release -- --pop 300 --days 7 --verbose --strict` prints coverage per activity and lists activities that were never used.
