using System;
using System.Collections.Generic;

namespace RealmBound.Core.Model
{
    public enum ChatChannel { World, Global, Local, Trade, Clan, Party, Private, Help, System }

    public class ChatMessage
    {
        public long Tick;
        public ChatChannel Channel;
        public int World;
        public int From = -1;          // -1 = system
        public int To = -1;            // private messages
        public string FromName = "";
        public string Text = "";
        public string Location;        // local chat
        public string MapLocation;     // destination linked in the message
        public string SubjectMonster;  // for follow-up questions about a hunt
        public int ReplyTo = -1;
        public int OfferId;            // optional trade offer attached
        public int Clan;               // clan chat: the clan it was said in
        public int Party;              // party chat: the party it was said in
    }

    /// <summary>One running (or just finished) realm event on one world: who's scored what.</summary>
    public class EventRun
    {
        public string Event;
        public int World;
        public long StartTick, EndTick;
        public Dictionary<int, long> Scores = new Dictionary<int, long>();
        public List<int> Entrants = new List<int>();   // AI who signed up for it (their goal ends with it)
        public bool Over;
        public int Winner = -1;
        public string Prize;
        public int Slot = -1;
    }

    public class NewsItem
    {
        public long Tick;
        public string Category = "";   // skill, loot, quest, economy, death, social
        public string Text = "";
        public int Adventurer = -1;
        public int Importance;         // 0..3
    }

    public class MarketOrder
    {
        public int Id;
        public int Owner;
        public string Item;
        public bool Buy;
        public int Price;              // per unit
        public int Qty;
        public int Filled;
        public long Tick;
        public long ExpiresTick;
        public int Remaining => Qty - Filled;
    }

    public class PricePoint
    {
        public int Day;
        public int Avg;
        public int Low;
        public int High;
        public long Volume;
    }

    public class MarketItemState
    {
        public double Guide;           // exponential moving average of trades
        public long LastTradeTick = -1;
        public long VolumeToday;
        public long ValueToday;
        public int LowToday = int.MaxValue, HighToday;
        public List<PricePoint> History = new List<PricePoint>();
        public long TotalVolume;
    }

    public class TradeRecord
    {
        public long Tick;
        public string Item;
        public int Qty;
        public int Price;
        public int Buyer, Seller;
    }

    public class MonsterInstance
    {
        public int Hp;
        public long RespawnTick;       // >0 while dead
        public int EngagedBy = -1;
        /// <summary>Open-world monsters a party fights together: whoever swung first. It attacks only them, and the kill is theirs.</summary>
        public int Tank = -1;
        /// <summary>Raid bosses: damage dealt by each adventurer since it last respawned (everyone who helped gets a share of the loot).</summary>
        public Dictionary<int, int> Hits;
    }

    public class EconomyDay
    {
        public int Day;
        public long CoinsTotal;
        public long CoinsCreated;      // monster drops, quest rewards, shop sales by players
        public long CoinsDestroyed;    // shop purchases, fees, tax
        public Dictionary<string, long> CoinSources = new Dictionary<string, long>();   // created, by source
        public Dictionary<string, long> CoinSinks = new Dictionary<string, long>();     // destroyed, by sink
        public Dictionary<string, long> ShopSales = new Dictionary<string, long>();     // coins paid by NPC shops, by item
        public long ItemsGathered, ItemsCrafted, ItemsConsumed, ItemsDestroyed;
        public long ExchangeVolume, ExchangeValue;
        public int TradehallBuyers;    // distinct AI adventurers with a filled purchase this day
    }

    /// <summary>
    /// A shared goal agreed in chat: both train a skill to a level ("let's both get mining to 40"), or race to it.
    /// The AI side really trains for it (Brain.ChooseGoal) and reports progress honestly.
    /// </summary>
    public class Pact
    {
        public int Id, A, B;               // A: the AI who agreed, B: who asked
        public string Skill;
        public int Target;
        public bool Race;
        public long Tick, EndTick;
        public string Outcome = "";        // "" while on, "done", "dropped"
        public int Winner;                 // a race: who got there first
    }

    public class TradeOffer
    {
        public int Id;
        public int From;               // AI offering
        public int To;                 // usually the human
        public string Item;
        public int Qty;
        public int Price;              // total coins
        public bool SellerIsFrom = true;
        public long ExpiresTick;
        public bool Resolved;
        public bool Accepted;              // human agreed; the AI is walking to the meeting place
        public string MeetLocation;
        public string Outcome = "";
    }

    public class SimSettings
    {
        public bool OfflineProgression = true;
        public float OfflineSpeed = 1f;          // 1 = real time
        public int MaxCatchUpHours = 72;
        public int DecisionIntervalTicks = 100;  // how often a busy agent reconsiders (min)
        public int DirectorIntervalTicks = 50;
        /// <summary>While the human plays, offline adventurers drop in until about this many are online in the human's world (0 = schedules only).</summary>
        public int PrimeTimeCrowd = DefaultCrowd;
        // A positive target admits new AI during simulation. Zero keeps the existing population.
        public int PopulationTarget;
        public const int MaxRealmPopulation = 3000;
        /// <summary>The crowd a new realm starts with. Raised from 100 to 200, then to 400; a realm still on an old default moves up on load.</summary>
        public const int DefaultCrowd = 400;
        /// <summary>Which crowd default this realm has seen (0 = saved when the default was 100).</summary>
        public int CrowdRev;
    }

    /// <summary>Everything that persists. One file = one complete living world, portable between PC and Android.</summary>
    public class WorldState
    {
        public int Version = SaveFormat.CurrentVersion;
        public string SaveId = Guid.NewGuid().ToString("N");
        public string Platform = "";
        public long Seed;
        public ulong RngState;
        public long Tick;
        public DateTime EpochUtc;                // real time at tick 0
        public DateTime LastSavedUtc;
        public int HumanId = -1;
        public int NextAdventurerId = 1;
        public int NextOrderId = 1;
        public int NextOfferId = 1;
        public int NextPactId = 1;
        public List<Pact> Pacts = new List<Pact>();
        public SimSettings Settings = new SimSettings();

        public List<Adventurer> Adventurers = new List<Adventurer>();
        public Dictionary<string, long> DepletedUntil = new Dictionary<string, long>();
        public Dictionary<string, int> NodeTaken = new Dictionary<string, int>();   // ore already mined from rocks that aren't empty yet
        public Dictionary<string, MonsterInstance> MonsterStates = new Dictionary<string, MonsterInstance>();
        public HashSet<string> OpenGates = new HashSet<string>();
        public Dictionary<string, Dictionary<string, int>> ShopStock = new Dictionary<string, Dictionary<string, int>>();
        public List<MarketOrder> Orders = new List<MarketOrder>();
        public Dictionary<string, MarketItemState> Market = new Dictionary<string, MarketItemState>();
        public List<TradeRecord> RecentTrades = new List<TradeRecord>();
        public List<ChatMessage> Chat = new List<ChatMessage>();
        public List<NewsItem> News = new List<NewsItem>();
        public List<EconomyDay> EconomyHistory = new List<EconomyDay>();
        public EconomyDay EconomyToday = new EconomyDay();
        public List<TradeOffer> Offers = new List<TradeOffer>();
        public Dictionary<string, int> FirstCompletions = new Dictionary<string, int>();
        public List<Party> Parties = new List<Party>();
        public List<PartyInvite> PartyInvites = new List<PartyInvite>();
        public List<Clan> Clans = new List<Clan>();
        public int NextPartyId = 1, NextClanId = 1;
        public List<ClashQueue> ClashQueues = new List<ClashQueue>();   // Banner Clash: who's waiting at the field, per world
        public List<ClashMatch> Clashes = new List<ClashMatch>();       // matches being played (and just finished)
        public int NextClashId = 1;
        public List<EventRun> EventRuns = new List<EventRun>();   // realm events running now and lately finished
        /// <summary>The director's memory of what was tried, failed and won, and which spots were contested (so a reload doesn't start it from scratch).</summary>
        public DirectorMemory Demand = new DirectorMemory();
        /// <summary>Set once the realm has its share of artisans (older saves get them on first load).</summary>
        public bool PvpersChecked;   // a realm from before PvP-lovers existed gets its share on load
        public bool ArtisansChecked;
    }

    /// <summary>What the population director remembers between sessions (fading tallies; see DemandWatch).</summary>
    public class DirectorMemory
    {
        public Dictionary<string, NicheMemory> Niches = new Dictionary<string, NicheMemory>();
        /// <summary>"activity|world" → recent "all nodes taken" / "no free monsters" failures there (fading).</summary>
        public Dictionary<string, float> Contested = new Dictionary<string, float>();
    }

    public class NicheMemory { public float Tried, Failed, Won; public long LastWon = -1; }

    public static class SaveFormat
    {
        public const int CurrentVersion = 3;
    }
}
