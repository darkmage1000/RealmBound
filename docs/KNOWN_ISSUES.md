# Known Issues (honest list)

## Not yet built
- No standalone Windows launcher **executable** and no installer. The game builds for Windows and Android; both were launched and reached the world. Android performance has not been measured yet.
- Only one raid lair (the Drowned Bastion), one lawless zone (the Reaving Grounds) and one minigame (the Proving Pit) so far.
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
- PvP among AI is rare: only a small share of AI like hunting, and few AI mine in the Reaving Grounds, so a 14-day run sees 0–7 AI-versus-AI kills. Hunters there will attack you when you're in range.
- In a mature world (45 days), about 200 raid attempts a day still end with "the raid party never gathered" (a member didn't make it to the lair in time).
- A fresh world sees few raids in its first two weeks: the Drowned Bastion needs combat ~47+ to join and ~50+ to lead.
- An occasional "Stuck repeating Equip" loop (an AI re-equipping a bow it owns) predates this release. It shows in a few long runs and is broken automatically.
- The Umbral Eidolon (Sealed Sanctum) is a level-70-ish boss. In a 14-day, 1,000-adventurer run, 77 AI finished The Spire Divided and fought in the Spire Halls, but none was strong enough to take on the Eidolon yet.
- Prime time (more AI in your world while you play) runs extra AI sessions in your world: about 100 online at the default **Busy** setting. That costs a little more CPU, which hasn't been measured on phones yet; pick **Lively** or **Own schedules only** if a phone struggles.
- At 1,000 adventurers, Tradehall volume is about 30–40% lower at day 30 than before the ore-and-bone update, because AI now make more of their own inputs. At 600 adventurers the price index climbs to about 2 by day 90.
- Entering the bigger 0.6 world takes about 5 seconds on PC (terrain and navmesh bake); phone timing hasn't been measured.
- Cinder wyrmlings use the generic four-legged creature model (no wings yet), and the boss uses an enlarged humanoid rig.
- With the faster early levels, top AI adventurers reach 70–80 in Thieving, Agility, Fishing and Firemaking within 7 days; contested gold/gem rocks and the gem stall then cause many "all nodes taken" retries (~450 per day at 500 population). More of those nodes would help.

- Ore and bone expansion: there is no item durability, so "repair" isn't a mechanic (armour spikes are the consumable metal sink instead). Necromancy communions give XP only; they don't unlock permanent abilities. The antifire-style emberward draught is a Defence boost, since there's no dragonfire.
- The XP-pacing tool treats inputs as free, so the high-value Prayer offerings (gilded and forsaken altars, hallowed offerings, the blessed-shard pyre) and remembrance armour were tuned so that no single step beats the skill's 99 target by more than 20%. Their real advantage is more XP per bone or bar, not per hour.

## Economy
- Coins still grow, but slowly: 14-day, 500-adventurer runs create ~275–350k coins per week and destroy ~200–270k (net ~+75k, down from ~+130–220k before waystones and fines). Monster drops are now the largest source. `Coins in` / `Coins out` lines in the world report show the breakdown.
- Herbalism is the slowest new skill to be adopted (top level ~11 after 7 days): herbs are scarce and expensive, so potions are rarely worth brewing yet. Flour and Prayer bones also have unmet buy orders.
- Items no shop sells (flour, big bones, delver bones) still see low Tradehall bids that wait and are raised step by step ("Nobody sold Pot of flour at 6"). The market watch finds many undersold goods (feathers, raw chicken, divination energy) whose supply far outstrips what the population can use; it nudges real buyers but can't absorb a glut that size.
- Abstract (off-screen) AI fights resolve a whole kill at once, so an AI's prayers can outlast its points by a few seconds at the end of a fight.
- There is no price floor on the Tradehall, so glutted raw materials sink far below base value: after a week at 1,000 adventurers, iron, copper and tin ore, feathers, bones and divination energy trade at 1–2 coins (iron ore base 25). Thousands of gatherers produce far more than the smiths and crafters use. Finished goods hold up better (bread 7 of 8, cowhide 10 of 15). Most sellers still ask over the guide and most trades land near it, but the cheapest listings set each trade, so a glutted guide keeps drifting down. The workshop recipes (wire, rivets, chain, headless arrows, bone broth, charms, new Construction builds) add uses, but in a fresh world's first week they don't lift ore, bone or energy prices yet: the iron and steel builds need Construction 24–50 and nobody is that high. NPC orders or upkeep would add steadier demand.
- The economy is busier since AI stopped waiting on unfilled bids: in a 7-day, 1,000-adventurer run, coins created rose to ~2.5M and destroyed to ~1.7M (net ~+0.7M a week, was ~+0.4M). Pickpocketing (~1M) is now the largest coin source.
- Low-level fletchers who can't smith still sometimes bid for arrowheads nobody sells (about 2k waiting in a week at 1,000 adventurers). Arrowheads come only from smiths, who rarely make them to sell.
- Deaths vary a lot between 7-day, 1,000-adventurer runs (about 120–250). Most are quest and combat fights (dire boars on The Runaway Familiar, smugglers on Flour and Falsehoods, cave spiders in Hammerdeep Mine). `--deaths` shows what the victims were doing.
- With AI doing more, contested spots fill up: gem rocks, the gem stall and camp bosses (the smuggler bosun) cause most "all nodes taken" / "no free monsters" retries, and about 14 AI a day pass 25 failures, nearly all of them on those spots.

## Client
- In the Unity editor, play mode only advances while the editor has focus (Run In Background is now enabled in Player Settings for builds).
- Characters are procedural primitive rigs with code animation — readable and stride-matched but not final art. No skinned meshes yet.
- Monsters pursue and attack whoever is fighting them, but none start fights on their own (no aggressive monsters yet).
- The `com.unity.ai.assistant` package (from the project template) brings App UI, whose "Auto Override Android Manifest" option made the APK crash on launch. It is switched off in `Assets/RealmBound/Settings/AppUISettings.asset`; consider removing the package before release.
- Long developer reports are split into multiple labels (uGUI vertex cap).
- The Sanctum door swings open for any AI adventurer standing at it, even before you may go in. Only the door's look is affected: you still can't pass, and the seal stays lit until you finish the quest.
- Character models are still built from simple shapes: no fingers, and faces don't animate.
