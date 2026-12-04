# Known Issues (honest list)

## Not yet built
- No standalone Windows launcher **executable** and no installer. The game builds for Windows and Android; both were launched and reached the world. Android performance has not been measured yet.
- Parties, clans, raids, PvP/wilderness and minigames are not implemented.
- World types other than Standard/Quiet are listed in the Worlds tab as planned.
- One human character per realm file (create another realm for another character).
- Optional local LLM chat is not implemented (chat is fully procedural/offline).

## Simulation / AI
- **Activity coverage at any instant is ~25%** with 500 adventurers (≈80 online across 3 worlds vs 107 registered activities, 28 of them individual smithing recipes). Over 14 simulated days only ~7 activities were never used. Higher populations are needed for simultaneous full coverage; the dashboard explains every gap.
- Ranged and Magic are now even for AI (7-day runs: archers average Ranged ~7–9, mages Magic ~7–9). Fletchers' bows still end up in NPC shops because there are only ~70 archers per 500 adventurers.
- Plan loops are still detected and broken automatically if they occur; the tanning-fee banking loop was fixed in 0.1.1 (none seen in three 300-adventurer, 3-day runs).
- Abstract gathering resolves one item per wake (cost ~16–50k× real time headless with 200–500 adventurers). World creation with 30 days of history at 500 pop takes ~2.5 minutes on PC; longer on phones.

- Whenever training content changes, rerun `dotnet run -c Release -- --pacing` and adjust `XpRates` so the targets in `XpPacing.TargetHours` still hold (a test checks every skill stays within ±20%). Combat XP depends only on damage dealt, so Mossback ogres (low defence) still edge out the Emberreach monsters for pure XP by a few percent; the new monsters pay off in loot.
- Delving dungeons are a straight-ish chain of rooms with no side branches, traps or puzzles yet. Only the first dungeon (Barrow passages) has residents of its own (barrow rats, crypt ghouls, a barrow wight boss); deeper floors draw on monsters from the open world.
- Steered Sailing has wind and rocks but no currents and nothing in the open sea to find; AI sailors still sail abstract laps (they don't strike rocks, and they never earn the player's clean-lap bonus). Sailing doesn't show buoys or rocks on the minimap.
- Divination is the easiest new skill for AI adventurers (no tools, energy stacks), so the top diviner races ahead in the first weeks; the 99 target (150 h) still holds for a single efficient player.
- Emberreach content needs levels 60–99, so a fresh 500-adventurer world doesn't use it in its first week; AI adventurers move in as they level.
- The 0.6 regional quests are mid-level (The Goblin Guise needs combat 15, Fog on the Fen combat 35, A Lesson in Lockwork Thieving 20 plus gold bars), so a fresh 1,000-adventurer world finishes few or none of them in its first week. A test hands every quest to a seasoned AI (level 60, or 25 above the quest's combat level) and checks it finishes using the normal rules.
- With the Tradehall only in Highcrown (a long walk west of Brackenford), Tradehall trade is about 20% lower in the first week and waystone fees roughly doubled. New AI adventurers who start in Brackenford buy runes and arrows from NPC shops further away (Highcrown, the Azure Spire, Huntsman's Camp) or get them as monster drops.
- The Azure Spire's wizards share the islet with the altars and the rune shop; they never attack first, so runebinders can ignore them, but the islet gets crowded when many AI train there.
- The three high enemy camps (Umbral Encampment, Raiders' Hold, Ashen Marauders' Camp) see no AI in a fresh world's first week: nobody is high enough yet, and the Umbral cultists attack the mid-level AI who could fight them. They fill up as the population levels.
- The higher quests and contracts (Beyond the Lake, The Warchief's Horn, Ashes on the Wind, and the brigand, cult, raider and marauder contracts) weren't finished by any AI in a fresh world's first week; nobody is high enough yet. Contracts were taken 9 times in that week, all at the two low camps. The quest checker shows a strong enough AI finishes each one.
- Quest rewards are now the second-largest coin source (about 380k in a fresh world's first week, most of it one-off rewards for the new low-level quests). Contracts pay little so far; watch them as more AI reach the high camps.
- In very small worlds (the 40-adventurer test worlds), an AI that runs out of food can spend hours bidding at the Tradehall because nobody sells food. It now tries another way after an unfilled bid, but food remains the weak point for high-level AI far from Highcrown.
- Camp bosses (brigand captain, raider warchief) respawn slowly but the XP-pacing tool doesn't model respawn, so their armour was raised to keep them from topping the training tables.
- Haverley Fields has a single gate (west side, facing Brackenford). Coming from Saltmarsh, Greenhollow or Mudtooth Camp you walk round to it automatically, which takes a few extra seconds.
- Entering the bigger 0.6 world takes about 5 seconds on PC (terrain and navmesh bake); phone timing hasn't been measured.
- Cinder wyrmlings use the generic four-legged creature model (no wings yet), and the boss uses an enlarged humanoid rig.
- With the faster early levels, top AI adventurers reach 70–80 in Thieving, Agility, Fishing and Firemaking within 7 days; contested gold/gem rocks and the gem stall then cause many "all nodes taken" retries (~450 per day at 500 population). More of those nodes would help.

## Economy
- Coins still grow, but slowly: 14-day, 500-adventurer runs create ~275–350k coins per week and destroy ~200–270k (net ~+75k, down from ~+130–220k before waystones and fines). Monster drops are now the largest source. `Coins in` / `Coins out` lines in the world report show the breakdown.
- Herbalism is the slowest new skill to be adopted (top level ~11 after 7 days): herbs are scarce and expensive, so potions are rarely worth brewing yet. Flour and Prayer bones also have unmet buy orders.
- Items no shop sells (flour, big bones, delver bones) still see low Tradehall bids that wait and are raised step by step ("Nobody sold Pot of flour at 6"). The market watch finds many undersold goods (feathers, raw chicken, divination energy) whose supply far outstrips what the population can use; it nudges real buyers but can't absorb a glut that size.
- Abstract (off-screen) AI fights resolve a whole kill at once, so an AI's prayers can outlast its points by a few seconds at the end of a fight.
- Raw materials trade below base value (e.g. iron ore ~8 vs base 25) because supply outpaces demand. Shops now pay nothing for glutted goods, so there is no store floor for cheap items; they sell to players or not at all.

## Client
- In the Unity editor, play mode only advances while the editor has focus (Run In Background is now enabled in Player Settings for builds).
- Characters are procedural primitive rigs with code animation — readable and stride-matched but not final art. No skinned meshes yet.
- Monsters pursue and attack whoever is fighting them, but none start fights on their own (no aggressive monsters yet).
- The `com.unity.ai.assistant` package (from the project template) brings App UI, whose "Auto Override Android Manifest" option made the APK crash on launch. It is switched off in `Assets/RealmBound/Settings/AppUISettings.asset`; consider removing the package before release.
- Long developer reports are split into multiple labels (uGUI vertex cap).
