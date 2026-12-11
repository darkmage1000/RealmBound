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

**Settings → While you play** sets how many adventurers drop in to the player's world for real sessions: Lively (~100), Busy (~200), Packed (~300), Bustling (~500), Thronged (~800). The default is **400** (raised from 200; realms on 100 or 200 move up when they load). Their breaks and world entry rules still apply. About half the realm can be online at once, so a realm of 600 fills World 1 to roughly 400 at most.

### Who drops in, and what they do in the player's world

- **Gaps first.** Drop-ins are drawn more often from adventurers who can do something nobody in the player's world is doing yet: a random sample of 40 uncovered activities, checked against their eligibility. Others still come, at about a third of the rate.
- **The player's world has its own gaps.** For an adventurer in the player's world, an activity counts as covered only if someone in that world does it. An activity covered only in other worlds still gets a smaller pull (0.6).
- **Drop-in sessions don't start breaks.** Multi-day breaks are rolled only when an adventurer's own session ends. Before, every drop-in logout rolled a break, so a big crowd sent much of the realm on 2–15-day breaks within two days.
- **Longer visits.** A drop-in session lasts 0.8–1.5× their usual session (was 0.5–1.1×), and someone who logged off can drop in again after 30 minutes (was an hour).
- **Raids don't swallow the world.** A raid that comes to nothing (the party never gathers, or it's given up) is followed by a 2-hour rest, the same as a cleared raid's 4-hour one. Before, they went straight back for another, and by day 3 about 170 of 200 in the player's world were forming and abandoning raid parties. New raid goals stop once a twelfth of the world's AI are raiding, and leaders stop recruiting once a quarter are.

### Measurements (`HeadlessSim --play`)

`--play [--crowd N]` runs a day of history, then logs a human in to World 1 and keeps them there. Each day it prints the hourly average online in World 1, activities covered there, adventurers at the Tradehall, trades and distinct buyers, plus what World 1's AI are doing and why. `--nobody` keeps the human offline for comparison.

600 adventurers, seed 7 (seed 23 in brackets):

| Crowd | Day | Measure | Before | After |
|---:|---:|---|---:|---:|
| 200 | 1 | Activities covered in World 1 | 102 (106) | 109 (110) |
| 200 | 3 | Activities covered in World 1 | 30 (29) | 93 (97) |
| 200 | 3 | Trades that day | 5,295 (5,446) | 14,360 (15,155) |
| 500 | 2 | Online in World 1 | 303 | 407 |
| 500 | 2 | Activities covered in World 1 | 57 | 169 |
| 500 | 2 | Trades that day | 8,619 | 24,216 |

At the new default crowd of 400 (600 adventurers, seed 7), World 1 held 376 online on day 1 and 391 on day 2, covering 158 and 159 activities, with 34,420 and 26,121 trades. With 1,000 adventurers and a crowd of 500, World 1 held 499 online and covered 188 activities (32% of those someone could do) with 57,372 trades on day 1, and 190 activities on day 3. About 570–700 activities have someone eligible, so even a full World 1 covers roughly a third at once. Most of the rest of an online adventurer's time is walking (about 55–65% of those online are travelling at any moment, mostly on quests), which was the same before these changes.

These fresh realms used the same content, seed 7 and a midnight UTC start, with no human online. Values are means of 24 hourly samples during the first simulated day. The director counts an activity as covered when it meets its participation minimum and has eligible adventurers.

| AI adventurers | Online | Eligible activities covered at once | Share of eligible activities |
|---:|---:|---:|---:|
| 500 | 44.5 | 26.9 | 6.5% |
| 1,500 | 139.2 | 64.8 | 16.3% |
| 3,000 | 269.2 | 94.6 | 23.8% |

All three realms registered 955 activities. The earlier 14-day test used the 0.1.0 registry of 107 activities and recorded 100 used at least once.
