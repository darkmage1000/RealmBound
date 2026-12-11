using System;
using System.Collections.Generic;
using RealmBound.Core.Content;

namespace RealmBound.Core.Model
{
    public enum Archetype
    {
        Beginner, Casual, Grinder, SkillSpecialist, CombatSpecialist, Merchant, QuestCompletionist,
        Social, AchievementHunter, Ironman, Explorer, Fashionista, Competitor, Veteran, Hopper,
        Artisan,  // trains production skills on bought materials, and earns the coins some other way
        Pvper     // lives for fighting other adventurers: combat and the skills that help it, and the lawless places
    }

    public class Appearance
    {
        public int BodyType;      // 0 masculine frame, 1 feminine frame, 2 stocky
        public int SkinTone;      // index into client palette
        public int HairStyle;     // 0 bald .. n
        public int HairColor;
        public int ShirtColor;
        public int PantsColor;
        public float Height = 1f;
    }

    public class Personality
    {
        public float Ambition, Patience, Competitiveness, Curiosity, Sociability, RiskTolerance, Generosity,
            Efficiency, Persistence, FrustrationTolerance, Spending, LearningSpeed, Cooperation, Recognition;
    }

    public class ChatStyle
    {
        public float Talkativeness = 0.3f;  // 0 silent .. 1 chatterbox
        public bool Lowercase;
        public bool Abbreviations;
        public float TypoRate;
        public bool Emotes;
        public bool Formal;
        public float Humor;
        public bool NoPunctuation;
        public bool ShortMessages;
        public float Helpfulness = 0.5f;
    }

    public class PlaySession
    {
        public int DayMask = 127;           // bit per weekday
        public int StartMinute;             // minute of day
        public int LengthMinutes = 90;
    }

    public enum ActionKind { None, Idle, Travel, Gather, Craft, Fight, Bank, ShopBuy, ShopSell, Exchange, QuestTalk, Socialize, Equip, Pray, Teleport, TakeTask, BuyHouse, Duel, Cast }

    /// <summary>Serializable action state. Execution lives in Sim.ActionRunner so saves never contain code.</summary>
    public class ActionState
    {
        public ActionKind Kind;
        public string Location;
        public string Target;
        public string Item;
        public int NodeIndex = -1;
        public int Count;
        public int Done;
        public int Price;
        public long StartTick, EndTick;
        public List<string> Route;
        public string Reason = "";
        public string ActivityId;
        public int Fails;
        public int MonsterHp;
        public long NextAttackTick, MonsterNextAttackTick;
        [NonSerialized] public long LastAttackTick, LastMonsterAttackTick;
        public bool HumanDriven;
        public bool Arrest;               // a guard who caught you stealing: he beats you down, then lets you go (never kills)
        public string DelveNode;          // fighting inside this delve entrance's dungeon (Delving)
    }

    public enum GoalKind
    {
        ReachLevel, AcquireItem, CompleteQuest, EarnCoins, CombatLevel, UpgradeGear, Merchanting, Socialize,
        Explore, KillMonster, TotalLevel, CollectItems, Restock, BuyHouse, Raid, HuntPlayers, Minigame
    }

    /// <summary>What an adventurer was carrying when they died: it lies where they fell for ten minutes.</summary>
    public class Grave
    {
        public string Location;
        public int World;
        public long DiedTick, ExpireTick;
        public long Value;
        public string Cause;
        public List<ItemStack> Items = new List<ItemStack>();
    }

    /// <summary>A won spin of a prize wheel: the slot it landed on was rolled (and the prize given) when the event ended.</summary>
    public class PrizeSpin { public string Wheel, Event, Item; public int Slot; public long Tick; }

    public class Goal
    {
        public GoalKind Kind;
        public string Skill;
        public string Item;
        public string Quest;
        public string Monster;
        public long Target;
        public long CreatedTick;
        public string Reason = "";
        public int Failures;
        public long LastProgressTick;
        public long ProgressValue;
        public string Method;              // chosen activity id (sticky until it fails)
        public int Cycles;                 // completed work cycles toward this goal
        public string For;                 // what reaching it opens up ("Oak shortbow"): what they say they're after
        public int ForWhom;                // a favour asked by this adventurer (the human): kept until done, then reported or handed over
        public int Gift;                   // a favour that makes things: how many go to ForWhom
        public string Then;                // a favour with a second part: "food" = cook some for ForWhom once this is done
        public string WaitFor;             // set aside while their Tradehall bid for this item fills (they train something else meanwhile)
        public long WaitUntil;
        public string Describe(ContentDb db)
        {
            switch (Kind)
            {
                case GoalKind.ReachLevel: return $"Reach level {Target} {db.Skills[Skill].Name}";
                case GoalKind.AcquireItem: return $"Obtain {Target}x {db.ItemName(Item)}";
                case GoalKind.CompleteQuest: return $"Complete {db.Quests[Quest].Name}";
                case GoalKind.EarnCoins: return Item != null ? $"Supply {db.ItemName(Item)} to waiting buyers" : $"Save {Target:N0} coins";
                case GoalKind.BuyHouse: return "Buy a house at Hearthfield Lots";
                case GoalKind.CombatLevel: return $"Reach combat level {Target}";
                case GoalKind.UpgradeGear: return "Upgrade equipment";
                case GoalKind.Merchanting: return "Flip items at the Tradehall";
                case GoalKind.Socialize: return "Hang out in town";
                case GoalKind.Explore: return "Explore " + db.LocName(Item);
                case GoalKind.KillMonster: return $"Kill {Target} {db.Monsters[Monster].Name}";
                case GoalKind.TotalLevel: return $"Reach total level {Target}";
                case GoalKind.CollectItems: return $"Collect {Target} unique items";
                case GoalKind.Restock: return "Restock supplies";
                case GoalKind.Raid: return $"Raid {db.LocName(Item)}";
                case GoalKind.HuntPlayers: return "Hunt adventurers in " + db.LocName(Item);
                case GoalKind.Minigame: return "Play " + (db.Minigames.TryGetValue(Item ?? "", out var mg) ? mg.Name : Item);
            }
            return Kind.ToString();
        }
    }

    public enum AmbitionKind { MasterSkill, Wealth, CombatMastery, AllQuests, Collector, MasterMerchant, Helper, Casual, Explorer, Rival, TotalLevel, Fashion, IronmanSelfMade }

    public class Ambition
    {
        public AmbitionKind Kind;
        public string Skill;
        public long Target;
        public int RivalId;
        public string Text = "";
    }

    public class QuestProgress
    {
        public int Step;
        public int Count;
        public bool Completed;
        public long StartedTick, CompletedTick;
        public int Times;      // completions (repeatable contracts can be done many times)
    }

    public class Relation
    {
        public int Other;
        public float Affinity;
        public int Interactions;
        public bool Friend, Rival, Ignored;
        public long LastTick;
        public string LastShared = "";
        // ---- what they've really been through together (BondSystem) ----
        public List<SharedMemory> Memories = new List<SharedMemory>();   // newest last, a handful kept
        public long GaveValue, GotValue;      // coins' worth of things this adventurer gave them / got from them
        public string GotItem;                // the last thing they gave this adventurer
        public int Outings;                   // separate sessions spent adventuring side by side
        public int TogetherMinutes;           // side by side since the last outing was counted
        public long LastOutingTick, LastGiftTick;
        public string RivalSkill, RivalMonster;   // what a rivalry is about (friendly ones too: Rival stays false)
        public int RivalLead;                 // 1 ahead, -1 behind, 0 level (at the last check)
    }

    /// <summary>Something two adventurers really did together. Text reads after "we": "took down the Frost Giant".</summary>
    public class SharedMemory
    {
        public long Tick;
        public string Key, Text;
    }

    /// <summary>A player-owned house: each piece of furniture is a Construction recipe built there once.</summary>
    public class HouseState
    {
        public List<string> Furniture = new List<string>();
        public long BoughtTick;
    }

    /// <summary>
    /// A generated dungeon floor (Delving). Rooms of real monsters picked for the adventurer's strength, a boss at the end.
    /// Fights inside use the normal combat rules; only the monsters are private to this run.
    /// </summary>
    public class DelveRun
    {
        public string Node, Location;             // the delve entrance (resource node) and where it is
        public int Seed, Rooms, Room;             // Room = the first room not yet cleared
        public List<DelveFoe> Foes = new List<DelveFoe>();
        public long StartTick, RoomStartTick;
        public bool Complete;
        public double XpEarned;
        public int Kills;
        // ---- a designed floor (Dungeon != null): rooms by index into its DungeonDef ----
        public string Dungeon;
        public int Current;                                  // the room the adventurer is in
        public List<int> Cleared = new List<int>();          // rooms with nothing left alive (and their chest taken)
        public List<int> Visited = new List<int>();          // rooms stepped into (traps are sprung once)
        public List<int> Solved = new List<int>();           // rooms whose lever door is open
        public int LeverStep;
        public bool HasKey;
    }

    /// <summary>A steered Sailing voyage: pass the buoys in order; each lap pays Sailing XP at the lap course's rate.</summary>
    public class VoyageRun
    {
        public string Node, Location;
        public int Seed, Buoys, Next, Laps;
        public long StartTick, LapStartTick, LastBuoyTick, LastHitTick;
        public double XpEarned;
        public int Hits, LapHits, CleanLaps;   // rocks struck (whole voyage / this lap), laps sailed without touching one
        public long LastFindTick = -100000; public int Finds;   // flotsam salvaged
    }

    public class DelveFoe
    {
        public string Monster;
        public int Room, MaxHp;
        public bool Boss;
        public MonsterInstance M = new MonsterInstance();
        public bool Dead => M.Hp <= 0;
    }

    /// <summary>A summoned familiar or bound thrall: attacks whatever you fight until it fades.</summary>
    public class CompanionState
    {
        public string Item;               // the pouch/scroll it came from (stats live on the ItemDef)
        public long Expires, NextHit, LastHitTick;
        public int LastHit;
        public bool Active(long tick) => Item != null && tick < Expires;
    }

    public class LogEntry
    {
        public long Tick;
        public string Text;
        public LogEntry() { }
        public LogEntry(long t, string s) { Tick = t; Text = s; }
    }

    public class Adventurer
    {
        public int Id;
        public string Name;
        public bool IsHuman;
        public bool Ironman;
        public long CreatedTick;
        public int AccountAgeDays;             // how long they had "played" before the world began
        public Archetype Archetype;
        public Appearance Look = new Appearance();
        public Personality P = new Personality();
        public ChatStyle Chat = new ChatStyle();
        public List<PlaySession> Schedule = new List<PlaySession>();
        public long BreakUntilTick;

        public SkillSet Skills = new SkillSet();
        public int Hitpoints = 10;
        public Inventory Inv = new Inventory();
        public Inventory Bank = new Inventory { Capacity = 400, StackAll = true };
        public Equipment Gear = new Equipment();
        public CombatStyle PreferredStyle = CombatStyle.Melee;
        public string SlayTask;               // Slaying: monster to hunt
        public int SlayLeft, SlayTasksDone, DelvesDone;
        public CombatStyle NaturalStyle = CombatStyle.None;   // an archer or mage who fell back to melee for lack of supplies; they try again later
        public CombatStyle? SelectedStyle;  // human override; existing characters follow their weapon until they choose
        public string TrainingFocus = SkillIds.Attack;  // which melee skill combat xp goes into
        public string AutoSpell;

        public int World = 1;
        public string Location;
        public bool Online;
        public long OnlineSinceTick, SessionEndTick, LastLogoutTick;
        public long NextWakeTick;
        public long LastRegenTick;
        public long NextBankBrowseTick;
        public int LastTradehallBuyDay = -1;
        public CompanionState Familiar, Thrall;
        public HouseState House;                  // Construction: a deed at Hearthfield Lots and the furniture built in it
        public DelveRun Delve;                    // Delving: inside a generated dungeon (null when not)
        public VoyageRun Voyage;                  // Sailing: steering a boat round a buoy course (the player; AI sail abstract laps)
        public Dictionary<string, int> Boosts = new Dictionary<string, int>();   // potion boosts (+levels)
        public long BoostUntilTick;
        public float PrayerPoints = 1;                 // max = Prayer level; recharged at altars or with tonics
        public HashSet<string> ActivePrayers = new HashSet<string>();
        public long PrayerTick;                        // last time drain was applied

        public float Knowledge;                 // 0 newcomer .. 1 veteran
        public HashSet<string> KnownLocations = new HashSet<string>();
        public Dictionary<string, long> TutorTicks = new Dictionary<string, long>();   // last time each tutor handed out supplies
        public Dictionary<string, QuestProgress> Quests = new Dictionary<string, QuestProgress>();

        public Ambition Ambition = new Ambition();
        public List<Goal> Goals = new List<Goal>();
        public Goal Current;
        public ActionState Action = new ActionState();
        public string PlanText = "";
        public Dictionary<string, float> Boredom = new Dictionary<string, float>();
        public Dictionary<string, float> Likes = new Dictionary<string, float>();   // skill ids + "quest","social","merchant","explore","combat"
        public string LastActivity;
        public string LastActionSig;
        public int RepeatCount;
        public int LastWorld = 1;
        public float Frustration;
        public long GoalStartedTick;
        public Dictionary<string, float> LastUtility = new Dictionary<string, float>();

        public Dictionary<int, Relation> Relations = new Dictionary<int, Relation>();
        public int ClanId;
        public int ClanHall;                  // the stage of their clan's hall (kept up to date by the clan system)
        public int PartyId;                       // 0 = not in a party
        public long IdleWithLeaderSince;          // a follower with nothing to join in with has stood around since then (0 = busy)
        public Dictionary<string, int> Points = new Dictionary<string, int>();   // minigame reward points, by minigame id
        public int PvpKills, PvpDeaths, RaidKills;
        public long LastRaidTick;      // when they last helped bring a raid boss down
        public long RaidCalledOffTick; // when a raid of theirs last came to nothing (they don't go straight back for another)
        public bool DropIn;            // this session is an extra one in the human's world (prime time), not one of their own
        public long LastSellTripTick;  // when they last set off to sell their surplus (a trip every few minutes is no way to play)
        public string EarnMethod;      // the money-maker they settled on (kept between steps, not re-chosen every time)
        public int SellErrand;         // steps left on a selling errand already under way (they finish it instead of turning back)
        public long SkullUntilTick;               // attacked someone in a lawless zone recently (they may fight back freely)
        public string TolerLoc; public long TolerSinceTick;   // where they've been staying, and since when (wild beasts there lose interest after a while)
        public List<LogEntry> Decisions = new List<LogEntry>();
        public List<LogEntry> History = new List<LogEntry>();
        public List<LogEntry> Failures = new List<LogEntry>();
        public Dictionary<string, int> KillCounts = new Dictionary<string, int>();
        public HashSet<string> CollectionLog = new HashSet<string>();
        /// <summary>Goods taken by thieving and not yet banked, by item (counts are capped at what's still in the pack). Caught again, the owner takes them back.</summary>
        public Dictionary<string, int> Stolen = new Dictionary<string, int>();
        /// <summary>Dead and not yet back: a ghost can walk but not work, fight or trade. Back to life at a waystone, or at the grave by recovering it.</summary>
        public bool Ghost;
        public Grave Grave;
        public int Deaths;
        public long CoinsEarned, CoinsSpent;
        public long LastChatTick;
        public int PendingMeetWith;            // adventurer id they agreed to meet
        public string AskedFight;              // the party leader asked them to go and kill these (monster id)
        public PrizeSpin Spin;                 // a prize wheel spin the player has won and not watched yet
        public long AskedFightUntil;
        public string PendingMeetLocation;
        public long PendingMeetUntil;          // a meet-up agreed in chat: wait there until then (0 = only while a trade is pending)
        public int LaterFor;                   // told someone "after this goal": message them when it's done
        public long LaterUntil;

        public int CombatLevel => Skills.CombatLevel();
        public int MaxHp => Skills.Level(SkillIds.Constitution);
        public long Coins => Inv.Count("coins") + Bank.Count("coins");

        public void Log(long tick, string text)
        {
            Decisions.Add(new LogEntry(tick, text));
            if (Decisions.Count > 60) Decisions.RemoveAt(0);
        }

        public void Milestone(long tick, string text)
        {
            History.Add(new LogEntry(tick, text));
            if (History.Count > 120) History.RemoveAt(0);
        }

        public void Fail(long tick, string text)
        {
            Failures.Add(new LogEntry(tick, text));
            if (Failures.Count > 40) Failures.RemoveAt(0);
        }

        public Relation Rel(int other)
        {
            if (!Relations.TryGetValue(other, out var r)) Relations[other] = r = new Relation { Other = other };
            return r;
        }

        /// <summary>Finished at least once (a repeatable contract that is being done again still counts).</summary>
        public bool QuestDone(string q) => Quests.TryGetValue(q, out var p) && (p.Completed || p.Times > 0);
    }
}
