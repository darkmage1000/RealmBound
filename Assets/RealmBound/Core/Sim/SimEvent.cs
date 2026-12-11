namespace RealmBound.Core.Sim
{
    public enum SimEventType
    {
        LevelUp, ItemGathered, ItemCrafted, MonsterKilled, RareDrop, Died, QuestStarted, QuestCompleted,
        TradeCompleted, OrderPlaced, LoggedIn, LoggedOut, WorldHopped, GoalChosen, GoalCompleted, GoalAbandoned,
        Arrived, EquipmentUpgraded, NeedHelp, PriceSpike, PriceCrash, NodeContested, FirstEver, ChatPosted, Frustrated,
        BoughtFromShop, SoldToShop, HouseBuilt, DungeonCleared, MinigameWon, PlayerKilled, RaidCleared, ClanHallBuilt, EventWon
    }

    /// <summary>Everything noteworthy that happens is published here. Chat, news, relationships and stats react to it.</summary>
    public class SimEvent
    {
        public SimEventType Type;
        public long Tick;
        public int Actor = -1;
        public int Other = -1;
        public string Skill;
        public int Level;
        public string Item;
        public int Qty;
        public string Monster;
        public string Quest;
        public string Location;
        public int World;
        public string Text;
        public long Value;
    }
}
