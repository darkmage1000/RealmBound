# Population Activity Director

- **Registry**: built automatically from content: one activity per (node, location), per (monster, location), per recipe, per quest, per Tradehall and per social location. 107 activities in 0.1.0.
- **Participation**: online adventurers whose current action (or committed goal method) is that activity. Per-world counts are kept too.
- **Eligibility**: recomputed every ~30 simulated minutes (sampled above 400 adventurers) from level, quest and combat checks.
- **Influence, not orders**: `Bonus(activity)` (0.6 + time uncovered + nearness to the human) multiplies the utility of *legitimate* candidates: a training goal for that skill, the choice of training method, the choice of money-maker, the social spot, the quest. Nobody is assigned, teleported or spawned.
- **Crowding** lowers the appeal of over-subscribed nodes and monsters.
- **Reasons** are given for every uncovered activity: missing station, missing quest prerequisite, no eligible adventurers (needs level X), eligible but offline, or "incentive raised for N eligible online (time uncovered)".
- **Market watch** (economic participation): on each eligibility pass it records, per traded item, active buyers and sellers, outstanding buy/sell quantities, time since the last trade, daily volume, potential consumers and their combined coins. Items with sellers waiting and few buyers are "undersold"; adventurers who could legitimately use them (and comfortably afford them) get a Tradehall buy goal in their planning, paid with their own coins at the listed price. No fake orders, no invented coins. `HeadlessSim` prints a summary.
- **Dashboard** (F10): totals, per world, per location, archetypes, level distributions, chat activity, the full coverage table and the health report.

## Realm size and activity coverage

New realms offer 300 to 3,000 AI adventurers. The default is 1,500 on desktop and 600 on mobile. In an existing realm, choose **Settings → Realm population** to admit up to 10 beginners per simulated minute until the selected target is reached. Growth resumes from a save. **Stop new arrivals** keeps everyone who has already joined.

**Settings → While you play → Bustling** invites up to about 500 available adventurers into the player's world for real sessions. Their schedules, breaks and world entry requirements still apply.

These fresh realms used the same content, seed 7 and a midnight UTC start, with no human online. Values are means of 24 hourly samples during the first simulated day. The director counts an activity as covered when it meets its participation minimum and has eligible adventurers.

| AI adventurers | Online | Eligible activities covered at once | Share of eligible activities |
|---:|---:|---:|---:|
| 500 | 44.5 | 26.9 | 6.5% |
| 1,500 | 139.2 | 64.8 | 16.3% |
| 3,000 | 269.2 | 94.6 | 23.8% |

All three realms registered 955 activities. The earlier 14-day test used the 0.1.0 registry of 107 activities and recorded 100 used at least once.
