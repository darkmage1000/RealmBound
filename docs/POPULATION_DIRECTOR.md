# Population Activity Director

- **Registry**: built automatically from content: one activity per (node, location), per (monster, location), per recipe, per quest, per Tradehall and per social location. 107 activities in 0.1.0.
- **Participation**: online adventurers whose current action (or committed goal method) is that activity. Per-world counts are kept too.
- **Eligibility**: recomputed every ~30 simulated minutes (sampled above 400 adventurers) from level, quest and combat checks.
- **Influence, not orders**: `Bonus(activity)` (0.6 + time uncovered + nearness to the human) multiplies the utility of *legitimate* candidates: a training goal for that skill, the choice of training method, the choice of money-maker, the social spot, the quest. Nobody is assigned, teleported or spawned.
- **Crowding** lowers the appeal of over-subscribed nodes and monsters.
- **Reasons** are given for every uncovered activity: missing station, missing quest prerequisite, no eligible adventurers (needs level X), eligible but offline, or "incentive raised for N eligible online (time uncovered)".
- **Market watch** (economic participation): on each eligibility pass it records, per traded item, active buyers and sellers, outstanding buy/sell quantities, time since the last trade, daily volume, potential consumers and their combined coins. Items with sellers waiting and few buyers are "undersold"; adventurers who could legitimately use them (and comfortably afford them) get a Tradehall buy goal in their planning, paid with their own coins at the listed price. No fake orders, no invented coins. `HeadlessSim` prints a summary.
- **Dashboard** (F10): totals, per world, per location, archetypes, level distributions, chat activity, the full coverage table and the health report.

Measured (500 adventurers, 14 days): about 25% of activities covered at any given moment; 100 of 107 used at some point. See KNOWN_ISSUES.md.
