using RealmBound.Core.Content;

namespace RealmBound.Game.Characters
{
    /// <summary>One place that decides how a gathering node or recipe looks when performed (player and AI alike).</summary>
    public static class ActivityAnim
    {
        // ---- where to stand so the swing lands on the thing (AI and player alike; checked with Editor/SwingPreview) ----

        /// <summary>Distance from a node's centre to stand and work it: the axe head reaches the bark of each kind
        /// of tree, the pick the face of the rock.</summary>
        public static float WorkDistance(ResourceNodeDef nd)
        {
            if (nd.Model == "fishspot") return 3.0f;
            if (nd.Skill == "woodcutting")
                switch (nd.Model)
                {
                    case "oak": case "elder": return 1.22f;
                    case "spiritbark": return 1.1f;
                    case "willow": return 1.06f;
                    case "maple": return 1.03f;
                    default: return 0.97f;
                }
            if (nd.Skill == "mining" || nd.Model == "rock") return 1.3f;
            return 1.5f;
        }

        /// <summary>Distance from a station's centre to work at it: close enough at an anvil for the hammer to land.</summary>
        public static float StationDistance(string station) => station == "anvil" ? 0.68f : 1.5f;

        /// <summary>Distance from a monster's centre for a melee fighter: a weapon's reach (about a metre) past the
        /// front of its body, which depends on its shape (a wolf's snout or a wyrm's head sticks out much further
        /// than a goblin's chest).</summary>
        public static float MeleeStand(MonsterDef m, bool boss)
        {
            float front;
            switch (m.Model)
            {
                case "golem": front = 0.4f; break;
                case "quadruped":   // the tip of the snout on each beast's model (Tools/Blender/creatures.py)
                    switch (CreatureRig.SpeciesOf(m))
                    {
                        case "cow": front = 1.2f; break;
                        case "bear": front = 1.05f; break;
                        case "toad": front = 0.65f; break;
                        case "sheep": case "goat": case "rat": front = 0.9f; break;
                        default: front = 0.95f; break;   // wolves, boars
                    }
                    break;
                case "spider": front = 1.2f; break;
                case "crab": front = 1.1f; break;
                case "serpent": front = 1.3f; break;
                case "wyrm": front = 1.75f; break;
                case "scorpion": front = 1.25f; break;
                case "beetle": front = 0.9f; break;
                case "flyer": front = 0.8f; break;
                case "spirit": front = 0.75f; break;
                case "bird": front = 0.55f; break;
                default: front = 0.25f; break;   // people and people-shaped things
            }
            return 1.0f + front * m.Scale * (boss ? 1.35f : 1f);
        }

        public static RigAction ForNode(ResourceNodeDef nd, out string tool, out bool running)
        {
            running = false;
            switch (nd.Skill)
            {
                case "mining": tool = "pickaxe"; return RigAction.Mine;
                case "woodcutting": tool = "axe"; return RigAction.Chop;
                case "fishing": tool = nd.ToolType == "net" ? "net" : nd.ToolType == "harpoon" ? "spear" : "rod"; return RigAction.Fish;
                case "farming": tool = "trowel"; return RigAction.Farm;   // kneel and dig the trowel into the soil
                case "hunter": tool = null; return RigAction.Craft;
                case "thieving": tool = null; return (nd.Model == "npc" || nd.Model == "guard") ? RigAction.Wave : RigAction.Craft;
                case "agility": tool = null; running = true; return RigAction.Idle;
                case "delving": tool = null; running = true; return RigAction.Idle;
                case "divination": tool = null; return RigAction.Cast;
                case "archaeology": tool = "pickaxe"; return RigAction.Mine;
                case "sailing": tool = null; return RigAction.Craft;
            }
            tool = null; return RigAction.Craft;
        }

        public static RigAction ForRecipe(RecipeDef rc, out string tool)
        {
            tool = null;
            if (rc.Station == "anvil") { tool = "hammer"; return RigAction.Smith; }
            if (rc.Skill == "fletching") { tool = "dagger"; return RigAction.Fletch; }
            if (rc.Skill == "runebinding" || rc.Skill == "summoning" || rc.Skill == "divination" || (rc.Skill == "necromancy" && rc.Station != "none") || (rc.Skill == "prayer" && rc.Station != "none")) return RigAction.Cast;
            if (rc.Skill == "construction" || rc.Skill == "invention") { tool = "hammer"; return RigAction.Smith; }
            if (rc.Skill == "cooking" || rc.Station == "furnace" || rc.Skill == "firemaking") return RigAction.Cook;
            return RigAction.Craft;
        }

        public static string Verb(ResourceNodeDef nd)
        {
            switch (nd.Skill)
            {
                case "mining": return "Mine";
                case "woodcutting": return "Chop down";
                case "farming": return "Harvest";
                case "hunter": return "Set trap at";
                case "thieving": return (nd.Model == "npc" || nd.Model == "guard") ? "Pickpocket" : "Steal from";
                case "agility": return "Run";
                case "fishing": return nd.ToolType == "net" ? "Net" : nd.ToolType == "flyrod" ? "Lure" : nd.ToolType == "pot" ? "Cage" : "Harpoon";
                case "divination": return "Harvest";
                case "archaeology": return "Excavate";
                case "delving": return "Delve";
                case "sailing": return nd.Products.Count == 0 ? "Sail" : "Salvage";
            }
            return "Use";
        }

        public static string Pretty(string id) => string.Join(" ", System.Array.ConvertAll(id.Split('_'), w => w.Length > 0 ? char.ToUpper(w[0]) + w.Substring(1) : w));
    }
}
