using System.Linq;
using RealmBound.Core.Content;

namespace RealmBound.Game.Audio
{
    /// <summary>
    /// Chooses the music and the background sound for where the player is, from the place's own data, so a new
    /// city, dungeon or camp gets the right sound with no extra work:
    /// <list type="bullet">
    /// <item>a dungeon, an underground hall or a delve: the dungeon theme over a cave;</item>
    /// <item>a city (the plaza or any building that belongs to it): that city's own theme alone;</item>
    /// <item>a camp held by hostile people (poachers, brigands, raiders, claim jumpers): the camp theme over crackling fire;</item>
    /// <item>anywhere else: the wilds theme, over water, the coast, a mine or ember fields where the place has them, and
    /// otherwise alone (<see cref="Quiet"/>).</item>
    /// </list>
    /// The owner found the birdsong, town, forest, wind and night beds annoying or pointless (2026-12-17): only water, coast,
    /// mine, cave and ember are used.
    /// </summary>
    public static class Soundscape
    {
        /// <summary>The music for a boss fight: a lair's monster (<see cref="Boss"/>), or the boss at the end of a delve (<see cref="DelveBoss"/>).</summary>
        public const string Boss = "boss", DelveBoss = "boss_delve";

        /// <summary>The launcher's main theme.</summary>
        public const string Title = "title";

        /// <summary>No background bed: the music plays alone.</summary>
        public const string Quiet = "quiet";

        public static (string music, string bed) Pick(ContentDb db, LocationDef loc, bool night, bool inDelve, bool bossFight = false)
        {
            if (bossFight) return (inDelve ? DelveBoss : Boss, inDelve ? "cave" : loc == null ? Quiet : Bed(loc));
            if (inDelve) return (MusicSynth.Dungeon.Id, "cave");
            if (loc == null) return (MusicSynth.Wilds.Id, Quiet);
            if (loc.Kind == LocationKind.Dungeon || loc.Underground) return (MusicSynth.Dungeon.Id, "cave");

            var plaza = loc.City ? loc : (loc.Town != null && db.Locations.TryGetValue(loc.Town, out var t) && t.City ? t : null);
            if (plaza != null) return (CityTheme(plaza.Id), Quiet);

            if (IsCamp(db, loc)) return (MusicSynth.Camp.Id, "ember");

            return (MusicSynth.Wilds.Id, Bed(loc));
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

        static string Bed(LocationDef loc)
        {
            if (loc.Region == "emberreach" || loc.Ground == "ash") return "ember";
            if (loc.Ground == "cave") return "cave";
            bool coast = loc.Ground == "sand" || loc.Nodes.Any(n => n.Node == "coastal_voyage" || n.Node == "reef_run" || n.Node == "cage_spot" || n.Node == "harpoon_spot");
            if (coast) return "coast";
            if (loc.Kind == LocationKind.Town || loc.Kind == LocationKind.Bank || loc.Kind == LocationKind.Exchange || loc.Kind == LocationKind.Shop || loc.Kind == LocationKind.Social) return Quiet;
            if (loc.Kind == LocationKind.Fishing || loc.Ground == "riverbank" || loc.Ground == "swamp") return "water";
            if (loc.Kind == LocationKind.Mine) return "mine";
            return Quiet;
        }
    }
}
