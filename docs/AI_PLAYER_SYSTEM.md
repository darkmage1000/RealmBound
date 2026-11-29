# AI Player System

Every AI adventurer is a persistent `Adventurer` record: identity, look, personality (14 traits), voice (`ChatStyle`), schedule, knowledge, skills, inventory, bank, equipment, quests, ambition, goal stack, relationships, decision log, failures, milestones, kill counts and collection log.

## Decision loop (`Brain.Wake`)
1. **Schedule**: online only inside jittered play sessions (some sessions skipped, lengths vary). Multi-day breaks happen after some logouts (more often for low-persistence or frustrated players). Coming back after a long absence produces "back after a break" chat.
2. **World choice** at login: last world, friends' worlds, crowding, and a preference for quiet worlds that depends on sociability. Adventurers hop worlds when resources are contested.
3. **Execute** the current action unit. On completion or failure, `Decide`.
4. **Decide**: keep promises first (walk to an agreed trade meeting), reconsider goals on completion, boredom, frustration or "fancied a change", then plan.

## Goals
- **Ambitions** (long-term): master a skill, wealth, combat mastery, all quests, collector (rare drops), master merchant, helper, casual, explorer, rival (overtake a specific person), total level, fashion, ironman self-sufficiency.
- **Candidate goals** (medium-term) come from the ambition plus universal wants (each skill, combat, every quest, gear upgrades, socialising, merchanting, exploring). They are scored with likes, boredom, frustration, director need, and noise that shrinks as efficiency rises. Selection is a softmax whose temperature drops for efficient players. The top 10 utilities are kept for the inspector.

## Planner (`Planner.cs`)
Backward chaining from real requirements, re-derived at every decision, for example:
`Train Smithing → craft bronze dagger → need bronze bar → (bank? buy? gather? craft?) → need copper ore → need pickaxe → buy at the forge → need coins → withdraw / sell surplus / earn`.

`Obtain(item)` costs every legitimate source (shop, Tradehall, gathering, crafting, looting) in effort-ticks, adjusted for personality (thrift, likes, ironman) and per-adventurer deterministic knowledge noise, then tries them cheapest first. Cycle and depth guards stop loops like "food → fish → fight → food". When something is unaffordable, the planner switches to earning coins.

Combat planning covers the style kit (bow + arrows, staff + runes, melee weapon), food sized to expected damage (beginners sometimes forget it), resting at low life points, and retreat thresholds set by risk tolerance and knowledge.

## Knowledge
`Knowledge` (0–1) scales how accurately an adventurer perceives training rates and danger, whether they know about the Tradehall, and how well they price. `KnownLocations` grows by travelling and by **chat answers**: a reply in Help chat actually teaches the asker the location.

## Human-like behaviour
Boredom per activity category, frustration after deaths, rage-quits, breaks, inefficient choices by beginners, habits, curiosity-driven exploration, cosmetic spending, rivalries that can replace an ambition, and helping beginners.

## Diagnostics
The F9 inspector shows everything above plus plan text, utilities, decisions, failures, schedule, Tradehall orders, recent chat and an automatic diagnosis (failing goals, idle while online, plan loops).
