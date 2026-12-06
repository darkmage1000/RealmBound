using System.Collections.Generic;
using System.Linq;
using System.Text;
using RealmBound.Core.Content;

namespace RealmBound.Core.Diagnostics
{
    /// <summary>
    /// The combat-level bands every adventurer climbs through (1-2, 4-5, 7-10, 12-15, 17-20, then every ten levels),
    /// and the open-world monsters in each: enough places and enough of them that a crowd of the same level spreads out
    /// instead of queueing for one spawn. Raid lairs, PvP ground and slayer-only beasts don't count: not everyone can fight there.
    /// </summary>
    public static class FightBands
    {
        public static readonly (int Lo, int Hi)[] Bands =
        {
            (1, 2), (4, 5), (7, 10), (12, 15), (17, 20), (25, 30), (35, 40), (45, 50), (55, 60), (65, 70), (75, 80), (85, 90), (95, 100)
        };

        public class Band { public int Lo, Hi, Spawns; public List<(string monster, string loc, int count)> Spots = new List<(string, string, int)>(); public int Places => Spots.Select(s => s.loc).Distinct().Count(); }

        public static List<Band> Of(ContentDb db)
        {
            var res = Bands.Select(b => new Band { Lo = b.Lo, Hi = b.Hi }).ToList();
            foreach (var l in db.LocationList)
            {
                if (l.MinParty > 0 || l.Pvp) continue;
                foreach (var mp in l.Monsters)
                {
                    if (!db.Monsters.TryGetValue(mp.Monster, out var md) || md.SlayLevel > 0 || md.Dungeon != null) continue;
                    int lvl = ContentDb.CombatLevelOf(md);
                    foreach (var b in res)
                        if (lvl >= b.Lo && lvl <= b.Hi) { b.Spots.Add((md.Id, l.Id, mp.Count)); b.Spawns += mp.Count; }
                }
            }
            return res;
        }

        public static string Report(ContentDb db)
        {
            var sb = new StringBuilder("Fight bands (open-world monsters by combat level; places / spawns):\n");
            foreach (var b in Of(db))
            {
                sb.Append($"  {b.Lo,3}-{b.Hi,-3} {b.Places,2} places {b.Spawns,3} spawns  ");
                sb.Append(string.Join(", ", b.Spots.GroupBy(s => s.monster).Select(g => $"{db.Monsters[g.Key].Name} L{ContentDb.CombatLevelOf(db.Monsters[g.Key])} x{g.Sum(x => x.count)}"
                    + (db.Locations[g.First().loc].KeyItem != null ? " (key)" : ""))));
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
