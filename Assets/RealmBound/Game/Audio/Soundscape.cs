using System.Linq;
using RealmBound.Core.Content;

namespace RealmBound.Game.Audio
{
    /// <summary>
    /// Chooses the music and the background sound for where the player is, from the place's own data, so a new
    /// city, dungeon or camp gets the right sound with no extra work:
    /// <list type="bullet">
    /// <item>a dungeon, an underground hall or a delve: the dungeon theme over a cave;</item>
    /// <item>a city (the plaza or any building that belongs to it): that city's own theme over a town's murmur;</item>
    /// <item>a camp held by hostile people (poachers, brigands, raiders, claim jumpers): the camp theme over a fire;</item>
    /// <item>anywhere else: the wilds theme, over a bed that fits the land, the kind of place and the time of day.</item>
    /// </list>
    /// </summary>
    public static class Soundscape
    {
        /// <summary>The music for a boss fight: a lair's monster (<see cref="Boss"/>), or the boss at the end of a delve (<see cref="DelveBoss"/>).</summary>
        public const string Boss = "boss", DelveBoss = "boss_delve";

        public static (string music, string bed) Pick(ContentDb db, LocationDef loc, bool night, bool inDelve, bool bossFight = false)
        {
            if (bossFight) return (inDelve ? DelveBoss : Boss, inDelve ? "cave" : loc == null ? (night ? "night" : "birds") : Bed(loc, night));
            if (inDelve) return (MusicSynth.Dungeon.Id, "cave");
            if (loc == null) return (MusicSynth.Wilds.Id, night ? "night" : "birds");
            if (loc.Kind == LocationKind.Dungeon || loc.Underground) return (MusicSynth.Dungeon.Id, "cave");

            var plaza = loc.City ? loc : (loc.Town != null && db.Locations.TryGetValue(loc.Town, out var t) && t.City ? t : null);
            if (plaza != null) return (CityTheme(plaza.Id), night ? "night" : "town");

            if (IsCamp(db, loc)) return (MusicSynth.Camp.Id, "camp");

            return (MusicSynth.Wilds.Id, Bed(loc, night));
        }

        /// <summary>Each city's theme; a city without one of its own gets a tune made from its name.</summary>
        public static string CityTheme(string plazaId)
        {
            switch (plazaId)
            {
                case "highcrown_plaza": return MusicSynth.Highcrown.Id;
                case "rimehold_plaza": return MusicSynth.Rimehold.Id;
                case "corvane_plaza": return MusicSynth.Corvane.Id;
                case "goldhallow_plaza": return MusicSynth.Goldhallow.Id;
                case "zarathel_plaza": return MusicSynth.Zarathel.Id;
                default: return "city:" + plazaId;
            }
        }

        /// <summary>A camp: out of town, dangerous, and held by outlaws (poachers, smugglers, brigands, raiders, claim jumpers, bandits),
        /// or a place called a camp that people hold (the Mudtooth goblins). Beasts, ogres and giants don't make a camp.</summary>
        public static bool IsCamp(ContentDb db, LocationDef loc)
        {
            if (loc.Town != null || loc.Kind == LocationKind.Town || loc.DangerLevel <= 0 || loc.Monsters.Count == 0) return false;
            int outlaws = 0, people = 0, all = 0;
            foreach (var m in loc.Monsters)
            {
                if (!db.Monsters.TryGetValue(m.Monster, out var md)) continue;
                all += m.Count;
                if (md.Model == "outlaw") outlaws += m.Count;
                if (md.Model == "outlaw" || md.Model == "humanoid") people += m.Count;
            }
            if (all == 0) return false;
            return outlaws * 2 >= all || (loc.Id.Contains("camp") && people * 2 > all);
        }

        static string Bed(LocationDef loc, bool night)
        {
            if (loc.Region == "emberreach" || loc.Ground == "ash") return "ember";
            if (loc.Region == "rimefell" || loc.Region == "northreach" || loc.Ground == "snow") return night ? "night" : "wind";
            if (loc.Ground == "cave") return "cave";
            if (loc.Region == "zarath" && loc.Kind != LocationKind.Town && loc.Ground != "sand") return "wind";   // the wind over the dunes, day and night
            bool coast = loc.Ground == "sand" || loc.Nodes.Any(n => n.Node == "coastal_voyage" || n.Node == "reef_run" || n.Node == "cage_spot" || n.Node == "harpoon_spot");
            if (coast) return "coast";      // the sea doesn't stop at night
            if (night) return "night";
            switch (loc.Kind)
            {
                case LocationKind.Town: case LocationKind.Bank: case LocationKind.Exchange: case LocationKind.Shop: case LocationKind.Social: return "town";
                case LocationKind.Forest: return "forest";
                case LocationKind.Fishing: return "water";
                case LocationKind.Mine: return "mine";
            }
            if (loc.Ground == "forest" || loc.Ground == "autumn") return "forest";
            if (loc.Ground == "riverbank" || loc.Ground == "swamp") return "water";
            return "birds";
        }
    }
}
