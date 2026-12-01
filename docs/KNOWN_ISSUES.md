# Known Issues (honest list)

## Not yet built
- No standalone Windows launcher **executable** and no installer. The game builds for Windows and Android; both were launched and reached the world. Android performance has not been measured yet.
- Parties, clans, bosses, raids, dungeon mechanics, PvP/wilderness, housing, minigames and most of the 25–30 target skills are not implemented.
- World types other than Standard/Quiet are listed in the Worlds tab as planned.
- One human character per realm file (create another realm for another character).
- Optional local LLM chat is not implemented (chat is fully procedural/offline).

## Simulation / AI
- **Activity coverage at any instant is ~25%** with 500 adventurers (≈80 online across 3 worlds vs 107 registered activities, 28 of them individual smithing recipes). Over 14 simulated days only ~7 activities were never used. Higher populations are needed for simultaneous full coverage; the dashboard explains every gap.
- AI rarely trains Ranged (max ~17) and Magic (max ~14) in 14-day runs: ammo/rune logistics are expensive for beginners.
- Plan loops are still detected and broken automatically if they occur; the tanning-fee banking loop was fixed in 0.1.1 (none seen in three 300-adventurer, 3-day runs).
- Abstract gathering resolves one item per wake (cost ~16–50k× real time headless with 200–500 adventurers). World creation with 30 days of history at 500 pop takes ~2.5 minutes on PC; longer on phones.

- Times to 99 are reached with multipliers on today's mid-tier content (the best method at 98 is still e.g. Mossback ogres, maple trees, coal and the Thornwatch cliff run). When higher-tier monsters, trees, rocks or courses are added, rerun `dotnet run -c Release -- --pacing` and lower the matching `XpRates` so the targets in `XpPacing.TargetHours` still hold (a test checks every skill stays within ±20%).
- With the faster early levels, top AI adventurers reach 70–80 in Thieving, Agility, Fishing and Firemaking within 7 days; contested gold/gem rocks and the gem stall then cause many "all nodes taken" retries (~450 per day at 500 population). More of those nodes would help.

## Economy
- Since 0.2.0, pickpocketing and more monster coin drops push coin creation further ahead of destruction (about 548k created vs 265k destroyed per week at 500 adventurers). More coin sinks are needed.
- Herbalism is the slowest new skill to be adopted (top level ~11 after 7 days): herbs are scarce and expensive, so potions are rarely worth brewing yet. Flour and Prayer bones also have unmet buy orders.
- Abstract (off-screen) AI fights resolve a whole kill at once, so an AI's prayers can outlast its points by a few seconds at the end of a fight.
- Raw materials trade below base value (e.g. iron ore ~8 vs base 25) because supply outpaces demand; the general-store floor softens but doesn't remove this.
- Net coin creation ≈ +420k/week at 500 population (created ~970k, destroyed ~545k). Needs more sinks (housing, services) in later phases.

## Client
- In the Unity editor, play mode only advances while the editor has focus (Run In Background is now enabled in Player Settings for builds).
- Characters are procedural primitive rigs with code animation — readable and stride-matched but not final art. No skinned meshes yet.
- Monsters pursue and attack whoever is fighting them, but none start fights on their own (no aggressive monsters yet).
- The `com.unity.ai.assistant` package (from the project template) brings App UI, whose "Auto Override Android Manifest" option made the APK crash on launch. It is switched off in `Assets/RealmBound/Settings/AppUISettings.asset`; consider removing the package before release.
- Long developer reports are split into multiple labels (uGUI vertex cap).
