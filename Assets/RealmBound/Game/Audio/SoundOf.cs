using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Game.Characters;

namespace RealmBound.Game.Audio
{
    /// <summary>
    /// Which effect a piece of work, an attack or a monster makes, from its data, so new content sounds right with no
    /// extra work. Used for the player and for the adventurers working and fighting around them alike.
    /// </summary>
    public static class SoundOf
    {
        /// <summary>A gathering node, when something is taken from it (a catch, a log, an ore...).</summary>
        public static string Node(ResourceNodeDef nd)
        {
            switch (nd.Skill)
            {
                case "mining": return "mine";
                case "woodcutting": return "chop";
                case "fishing": return "reel";
                case "farming": case "herbalism": return "farm";
                case "thieving": return "thieve";
                case "agility": return "agility";
                case "divination": return "wisp";
                case "archaeology": return "dig";
                case "hunter": return "trap";
                case "runebinding": return "rune";
                case "firemaking": return "light";
                case "sailing": return "splash";
                case "summoning": return "summon";
                case "necromancy": return "dark";
                case "prayer": return null;   // the owner wants praying silent
            }
            return nd.Model == "course" ? "agility" : "click";
        }

        /// <summary>A recipe, each time one is made.</summary>
        public static string Recipe(RecipeDef rc)
        {
            if (rc.Station == "anvil") return "smith";
            if (rc.Station == "furnace") return "fire";
            switch (rc.Skill)
            {
                case "smithing": return "smith";
                case "cooking": return "cook";
                case "fletching": return "fletch";
                case "construction": return null;   // the owner wants building silent
                case "invention": return "tinker";
                case "herbalism": return "grind";
                case "runebinding": return "rune";
                case "summoning": return "summon";
                case "necromancy": return "dark";
                case "magic": return "spell";
                case "prayer": return null;   // the owner wants praying silent
                case "firemaking": return "light";
            }
            return "craft";
        }

        /// <summary>An attack by an adventurer: a sword lands or swishes past, a bow looses, a spell goes off.</summary>
        public static string Strike(CombatStyle style, int damage) =>
            style == CombatStyle.Ranged ? "bow" : style == CombatStyle.Magic ? "spell" : damage > 0 ? "hit" : "miss";

        /// <summary>The cry a monster gives when it attacks (null: it fights in silence, like the outlaws).</summary>
        public static string Voice(MonsterDef m)
        {
            switch (m.Model)
            {
                case "spider": case "scorpion": case "beetle": case "crab": case "serpent": return "shriek";
                case "wyrm": case "golem": return "roar";
                case "spirit": return "groan";
                case "bird": case "flyer": return "squawk";
                case "quadruped": return CreatureRig.SpeciesOf(m) == "bear" ? "roar" : "growl";
                case "humanoid":
                    switch (CreatureRig.LookOf(m))
                    {
                        case "skeleton": case "ghoul": case "wraith": return "groan";
                        case "troll": case "giant": case "yeti": return "roar";
                        case "goblin": case "fishfolk": return "growl";
                    }
                    return null;
            }
            return null;
        }
    }
}
