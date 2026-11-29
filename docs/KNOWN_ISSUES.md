# Known Issues (honest list)

## Not yet built
- No standalone Windows launcher **executable**, no installer, no Android APK build has been produced or tested on a device.
- Parties, clans, bosses, raids, dungeon mechanics, PvP/wilderness, housing, minigames and most of the 25–30 target skills are not implemented.
- World types other than Standard/Quiet are listed in the Worlds tab as planned.
- One human character per realm file (create another realm for another character).
- Optional local LLM chat is not implemented (chat is fully procedural/offline).

## Simulation / AI
- **Activity coverage at any instant is ~25%** with 500 adventurers (≈80 online across 3 worlds vs 107 registered activities, 28 of them individual smithing recipes). Over 14 simulated days only ~7 activities were never used. Higher populations are needed for simultaneous full coverage; the dashboard explains every gap.
- AI rarely trains Ranged (max ~17) and Magic (max ~14) in 14-day runs: ammo/rune logistics are expensive for beginners.
- Occasional plan loops are detected and broken ("Stuck repeating Bank"), most often around tanning leather; root cause not fully removed.
- Abstract gathering resolves one item per wake (cost ~16–50k× real time headless with 200–500 adventurers). World creation with 30 days of history at 500 pop takes ~2.5 minutes on PC; longer on phones.

## Economy
- Raw materials trade below base value (e.g. iron ore ~8 vs base 25) because supply outpaces demand; the general-store floor softens but doesn't remove this.
- Net coin creation ≈ +420k/week at 500 population (created ~970k, destroyed ~545k). Needs more sinks (housing, services) in later phases.

## Client
- In the Unity editor, play mode only advances while the editor has focus (Run In Background is now enabled in Player Settings for builds).
- Characters are procedural primitive rigs with code animation — readable and stride-matched but not final art. No skinned meshes yet.
- Monster AI in the client is visual only (wandering); aggression toward the player is not implemented.
- Long developer reports are split into multiple labels (uGUI vertex cap).
