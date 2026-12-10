using RealmBound.Core.Content;

namespace RealmBound.Game.Characters
{
    /// <summary>One place that decides how a gathering node or recipe looks when performed (player and AI alike).</summary>
    public static class ActivityAnim
    {
        public static RigAction ForNode(ResourceNodeDef nd, out string tool, out bool running)
        {
            running = false;
            switch (nd.Skill)
            {
                case "mining": tool = "pickaxe"; return RigAction.Mine;
                case "woodcutting": tool = "axe"; return RigAction.Chop;
                case "fishing": tool = nd.ToolType == "net" ? "net" : nd.ToolType == "harpoon" ? "spear" : "rod"; return RigAction.Fish;
                case "farming": tool = "hammer"; return RigAction.Craft;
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
