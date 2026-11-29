# Testing

## Automated (Unity EditMode, `RealmBound.Tests`) — 8/8 passing (2026-11-29)
Content validation, XP curve, inventory slots and stacking, Tradehall escrow/matching/tax (this caught a float-rounding bug in the tax), gathering rules, human quest completion, save round-trip plus corruption detection, and a 2-hour population smoke test (xp gained, items gathered, inventories within 28 slots, no negative coins).

Run them from Window > General > Test Runner > EditMode.

## Headless accelerated simulation (`Tools/HeadlessSim`)
```
cd Tools/HeadlessSim
dotnet run -c Release -- --pop 500 --days 14 --report-every 7 --inspect 4 --chat 50 --save ../../Logs/headless/test.rbworld
```
Options: `--prof` (section profiler + bank-loop tally), `--stuck` (inspect adventurers caught in plan loops), `--verbose` (coverage per activity), `--strict` (fail on content warnings).

### Latest results (500 adventurers, 14 simulated days, 72 s real time)
Median total level 208 (max 504), top combat level 60; about 1,850 quest completions, including 39 completions of The Barrow Whisper (which unlocks the Depths); 1,195 friendships and 74 rivalries; 124 deaths; 132 rare drops; 447 unique lines in the last 495 chat messages. The 1.4 MB save reloaded and the world resumed correctly.

## Play-mode checks performed
Launcher renders; realm creation with simulated history; character creation; entering the world builds terrain, town, props and NavMesh; AI adventurers materialise and animate; the human mines copper through the real rule path; natural-language chat is answered with real data and produces a real trade offer; Tradehall window shows live market data; AI inspector renders.

## Bugs found and fixed through testing
Planner infinite recursion; bank/tool deposit loops; tool hoarding filling inventories; coin starvation; life points never regenerating (retreat loops); full Tradehall slots blocking AI orders; deflationary price spiral; 2% tax rounding; dashboard text exceeding the uGUI per-label limit; launcher error colour.
