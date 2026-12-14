using System.Collections.Generic;

namespace RealmBound.Core.Content
{
    // All content definitions are plain data loaded from JSON content packs.
    // Adding content = adding JSON; the simulation, AI, director and economy pick it up automatically.

    public enum SkillCategory { Combat, Gathering, Production, Support }
    public enum EquipSlot { None, Head, Body, Legs, Feet, Hands, Weapon, Shield, Ammo, Neck, Cape }
    public enum CombatStyle { None, Melee, Ranged, Magic }
    public enum LocationKind { Town, Bank, Exchange, Shop, Mine, Forest, Fishing, Hunting, Station, Social, Dungeon, Landmark }
    public enum QuestStepKind { Talk, Kill, Deliver, Visit }

    public class SkillDef
    {
        public string Id;
        public string Name;
        public SkillCategory Category;
        public string Description;
        public string Color = "#ffffff";
        public int Order;                     // sorts after other skills of the same category (newer skills use 1)
    }

    public class Requirement
    {
        public string Skill;
        public int Level;
    }

    public class ItemQty
    {
        public string Item;
        public int Qty = 1;
        public ItemQty() { }
        public ItemQty(string item, int qty) { Item = item; Qty = qty; }
    }

    public class ItemDef
    {
        public string Id;
        public string Name;
        public string Examine = "";
        public int Value = 1;
        public bool Stackable;
        public bool Tradeable = true;
        public bool QuestItem;
        public string Category = "misc";      // ore, bar, log, fish, food, weapon, armour, tool, rune, ammo, hide, misc
        public EquipSlot Slot;
        public List<Requirement> EquipReqs = new List<Requirement>();
        public int AttackBonus, StrengthBonus, RangedBonus, RangedStrength, MagicBonus;
        public int DefMelee, DefRanged, DefMagic;
        public CombatStyle WeaponStyle;
        public int AttackSpeed = 4;           // ticks between attacks
        public bool TwoHanded;
        public string AmmoClass;              // arrows: "arrow"; bows use this to say what they fire
        public int AmmoTier;                  // arrows: tier; bows: max tier they can fire
        public string ProvidesRune;           // elemental staffs: infinite supply of this rune
        public int AmmoRecoverPct;            // quivers: chance (%) that a fired arrow is caught and kept
        public int AutoBuryPct;               // bone satchels: carried, they grind bones as they drop for this share of the burying XP (EquipReqs apply)
        public string ToolType;               // pickaxe, axe, net, flyrod, pot, harpoon, hammer, knife, needle
        public int ToolTier;
        public int Heal;                      // food
        public List<string> BoostSkills = new List<string>();   // potions: temporarily raise these levels
        public int BoostFlat;                 // + levels
        public int BoostPercent;              // + percent of the base level
        public int BoostMinutes = 5;
        public string Companion;              // spirit pouches / thrall scrolls: creature that fights beside you ("wolf", "skeleton"...)
        public int CompanionMaxHit, CompanionSpeed = 4, CompanionAccuracy = 1, CompanionMinutes = 10;
        public int RestorePrayerFlat;         // prayer tonics
        public int RestorePrayerPercent;
        public string Color = "#a0a0a0";
        public string Model = "";             // visual archetype used by the client
        public string Trim;                   // a second colour (a cosmetic's edging, stars or patches)
        public bool Glow;                     // cosmetics: shines in the dark
    }

    public class ResourceNodeDef
    {
        public string Id;
        public string Name;
        public string Skill;
        public int Level = 1;
        public string ToolType;
        public string Bait;                   // consumed per catch (feathers etc)
        public List<string> Products = new List<string>();  // weighted by level-eligibility; first is the main product
        public List<int> ProductLevels = new List<int>();   // level needed for each product (fishing spots give several fish)
        public List<int> ProductXp = new List<int>();
        public List<int> ProductQty = new List<int>();      // items per success (coins: up to this many); default 1
        public float BaseChance = 0.35f;      // chance per attempt at the level requirement with a tier-1 tool
        public float LevelScaling = 0.01f;    // added chance per level above requirement
        public float ToolScaling = 0.05f;     // added chance per tool tier above 1
        public int AttemptTicks = 4;
        public float DepleteChance = 1f;      // chance the node depletes after a success
        public int RespawnTicks = 10;
        /// <summary>A rock holds this much ore (StockMin to StockMax, different each time it refills). Everyone mining it draws from the same pile until it's empty. 0 = the node uses DepleteChance instead.</summary>
        public int StockMin, StockMax;
        public bool HasStock => StockMax > 0;
        /// <summary>How often one haul empties the node, on average.</summary>
        public float EmptiesPerHaul => HasStock ? 2f / (StockMin + StockMax) : DepleteChance;
        public string Color = "#888888";
        public string Model = "rock";
        public string Minigame;               // a delve entrance that runs this minigame (waves for points) instead of a Delving floor
        public List<LootEntry> Finds = new List<LootEntry>();   // a voyage: what drifts on the open sea there (salvaged by sailing over it)
    }

    public class RecipeDef
    {
        public string Id;
        public string Name;
        public string Skill;
        public int Level = 1;
        public string Station = "none";       // furnace, anvil, range, tannery, none
        public string Furniture;              // Construction: built at home it stays there; "decor" or the station it gives your house (range, altar, bank, waystone)
        public string Tool;                   // hammer, knife, needle
        public List<ItemQty> Inputs = new List<ItemQty>();
        public List<ItemQty> Outputs = new List<ItemQty>();
        public int Xp;
        public int Ticks = 3;
        public int CoinCost;                  // service fee paid to the NPC economy (sink)
        public float FailChanceAtLevel;       // e.g. burning food: chance at the level requirement
        public int NoFailLevel;               // level where failing stops
        public string FailItem;               // burnt food etc
        public float SuccessChance = 1f;      // e.g. iron smelting
        public string Skill2;                 // a second skill the recipe needs and trains (superheating: Magic, then Smithing)
        public int Level2;
        public int Xp2;
    }

    public class LootEntry
    {
        public string Item;
        public int Min = 1;
        public int Max = 1;
        public int Weight = 1;
    }

    public class MonsterDef
    {
        public string Id;
        public string Name;
        public int Hitpoints = 5;
        public int Attack = 1, Strength = 1, Defense = 1, Ranged = 1, Magic = 1;
        public int AttackBonus, StrengthBonus;
        public int DefMelee, DefRanged, DefMagic;
        public CombatStyle AttackStyle = CombatStyle.Melee;
        public int MaxHit = 1;
        public int AttackSpeed = 4;
        public bool Aggressive;               // a wild beast: attacks adventurers nearby under twice its level, until they've stayed a while (tolerance)
        public int RespawnTicks = 25;
        public int SlayLevel;                 // Slaying level needed to fight it at all (0 = anyone)
        public List<LootEntry> Always = new List<LootEntry>();
        public List<LootEntry> Drops = new List<LootEntry>();
        public int DropRolls = 1;
        public int NothingWeight = 10;
        public List<LootEntry> Rare = new List<LootEntry>();
        public int RareChance = 0;            // 1 in N
        public string Color = "#7a9a50";
        public string Model = "humanoid";
        public float Scale = 1f;
        public string Slayer;                 // future slayer category
        public bool Hostile;                  // a guard or raider: attacks adventurers nearby under twice its level, every time
        public string PeaceItem;              // ...unless they are wearing this (a disguise)
        public string Dungeon;                // lives only on the floors of this Delving dungeon (node id), nowhere in the open world
        /// <summary>A person you can also rob: the thieving node (placed at the same spot, same count) whose index i is this monster's index i.</summary>
        public string Pickpocket;
        /// <summary>Walks a beat round its location (city guards) instead of milling about one spot.</summary>
        public bool Patrol;
    }

    /// <summary>An activatable prayer. While active it drains prayer points every minute.</summary>
    public class PrayerDef
    {
        public string Id;
        public string Name;
        public int Level = 1;
        public float DrainPerMinute = 3f;
        public List<string> Groups = new List<string>();   // activating one turns off any other sharing a group
        public int AttackPct, StrengthPct, DefensePct, RangedPct, MagicPct, MagicDamagePct;
        public CombatStyle Protect;                          // halves (well, -60%) monster damage of this style
        public float RegenMult = 1f;                         // life point regeneration multiplier
        public int HealPct;                                  // heals this percent of the damage you deal
        public int ReflectPct;                               // a monster that hits you takes this percent of it back
        public string Description = "";
        public string Color = "#f0e6a0";
    }

    public class SpellDef
    {
        public string Id;
        public string Name;
        public int Level = 1;
        public List<ItemQty> Runes = new List<ItemQty>();
        public int MaxHit = 2;
        public int Xp = 5;
        public string Color = "#80c0ff";
        // ---- what sets a combat spell apart (air casts quicker, water slows the foe, earth rarely misses, fire hits hardest) ----
        public int Speed = 5;                 // ticks between casts
        public int Accuracy;                  // percent added to the magic attack roll
        public int Slow;                      // ticks a damaging hit pushes the foe's next attack back
        // ---- utility spells (the UtilitySpells list; combat spells leave these empty) ----
        public string Kind;                   // "teleport" or "alchemy"
        public string Destination;            // teleport: the location you arrive at
        public int Percent;                   // alchemy: coins paid, as a percent of the item's value
        public string Description = "";
    }

    public class NodePlacement { public string Node; public int Count = 1; }
    public class MonsterPlacement { public string Monster; public int Count = 1; public string Tint; }   // Tint: this place's colours (a city's guard tabards)
    public class NpcDef
    {
        public string Id; public string Name; public string Role = ""; public string Greeting = "";
        /// <summary>Tutors: free starter supplies, topped up to Qty while the adventurer's level in Skill is below Below.</summary>
        public List<NpcSupply> Supplies = new List<NpcSupply>();
        /// <summary>How the NPC is drawn: null for a person, "goblin" for a goblin.</summary>
        public string Look;
    }

    public class NpcSupply { public string Item; public int Qty = 1; public string Skill; public int Below = 15; }

    public class LocationDef
    {
        public string Id;
        public string Name;
        public LocationKind Kind;
        public string Region = "thornvale";
        public float X, Z;
        public float Radius = 8f;
        public List<string> Links = new List<string>();
        public List<NodePlacement> Nodes = new List<NodePlacement>();
        public List<MonsterPlacement> Monsters = new List<MonsterPlacement>();
        public List<string> Stations = new List<string>();
        public string Shop;
        public bool Bank;
        /// <summary>A hall below ground (like Runestone Deep under Highcrown): X/Z is the stair down from the surface;
        /// the client builds the hall itself away from the overworld.</summary>
        public bool Underground;
        /// <summary>Deliberately out in the wilds (rare ore, elder woods, deep water, lone altars): exempt from the rule that work sites
        /// sit within <see cref="ContentDb.BankReach"/> of a town bank.</summary>
        public bool Remote;
        public bool Exchange;
        public bool Social;
        public bool Spawn;
        public bool HumanSpawn;               // new human characters start here (the tutorial island); AI start at Spawn
        public string Town;                   // part of this town (buildings face its plaza); the plaza itself names its own id
        public bool City;                     // a walled city plaza
        public string Ferry;                  // a ferry here sails to this location (free, both ways)
        public List<NpcDef> Npcs = new List<NpcDef>();
        public string RequiresQuest;
        /// <summary>A locked hall (giants below a city): fighting here needs this key, bought once from the warden at the stairs.</summary>
        public string KeyItem;
        /// <summary>An upper floor of this landmark's building (the client stacks it there); Floor counts from 0 at the ground.</summary>
        public string Inside;
        public int Floor;
        /// <summary>Lawless ground: adventurers here may attack each other (within a combat-level range). Losers drop their pack to the winner.</summary>
        public bool Pvp;
        /// <summary>A raid lair: its monsters can only be fought by a party with at least this many members here; everyone who helps shares the loot.</summary>
        public int MinParty;
        public int DangerLevel;
        public string Description = "";
        public string Ground = "grass";
    }

    public class ShopStock { public string Item; public int Qty = 10; }

    public class ShopDef
    {
        public string Id;
        public string Name;
        public string Location;
        public string Keeper;
        public List<ShopStock> Stock = new List<ShopStock>();
        public float SellMultiplier = 1.0f;   // price the shop charges = value * this
        public float BuyMultiplier = 0.4f;    // price the shop pays = value * this
        public bool BuysAnything;
        public string Icon;                   // map symbol override (armoury, bowyer, magicshop, tackle, inn, tailor, seeds, apothecary, shop); otherwise worked out from the stock
        public int RestockTicks = 100;        // one unit restocked per item per this many ticks
    }

    public class QuestStep
    {
        public QuestStepKind Kind;
        public string Npc;
        public string Location;
        public string Monster;
        public string Item;
        public int Qty = 1;
        public float DropChance = 1f;         // for Kill steps that drop a quest item
        public string Wear;                   // Talk/Visit steps: must be wearing this item
        public List<ItemQty> Gives = new List<ItemQty>();   // handed over when the step is done
        public string Journal = "";
        public List<string> Dialogue = new List<string>();
    }

    public class QuestReward
    {
        public List<SkillXp> Xp = new List<SkillXp>();
        public List<ItemQty> Items = new List<ItemQty>();
        public int Coins;
    }

    public class SkillXp { public string Skill; public int Amount; }

    public class QuestDef
    {
        public string Id;
        public string Name;
        public string Summary = "";
        public string Difficulty = "Novice";
        public List<Requirement> Requirements = new List<Requirement>();
        public List<string> RequiredQuests = new List<string>();
        public int RequiredCombat;
        public string StartNpc;
        public string StartLocation;
        public List<QuestStep> Steps = new List<QuestStep>();
        public QuestReward Reward = new QuestReward();
        public List<string> CompletionDialogue = new List<string>();
        /// <summary>Region the quest belongs to (journal grouping). Empty = the start location's region.</summary>
        public string Region;
        /// <summary>Storyline this quest is part of, and its place in it (1, 2, 3...). Purely for the journal.</summary>
        public string Series;
        public int SeriesPart;
        /// <summary>A contract that can be taken again once the cooldown has passed. Gives no quest point.</summary>
        public bool Repeatable;
        public int CooldownHours = 24;
    }

    public class WorldDef
    {
        public int Id;
        public string Name;
        public string Type = "Standard";
        public string Activity = "";
        public float PreferenceWeight = 1f;
        public bool Pvp;                      // lawless everywhere outside towns, buildings, lairs and arenas
        public bool IronmanOnly;
        public int MinTotalLevel;             // skill-total worlds
        public int FreshStartDays;            // fresh-start: characters younger than this many days...
        public int FreshStartTotal;           // ...or under this total level
        public string Focus = "";             // roleplay / skilling / minigames: who the world draws (rules unchanged)
    }

    /// <summary>One JSON file. Packs are merged; any array may be omitted.</summary>
    /// <summary>A minigame: waves of real monsters in an arena (a delve entrance with this id), paying points spent on rewards.</summary>
    /// <summary>
    /// A timed contest on a world: whoever earns the most XP in a skill (or kills the most monsters) while it runs wins a spin
    /// of its prize wheel. Runs at set clock hours on set worlds (Schedule).
    /// </summary>
    public class RealmEventDef
    {
        public string Id;
        public string Name;
        public string Description = "";
        public string Skill;                  // score: XP earned in this skill
        public bool Kills;                    // or: monsters killed
        public int Minutes = 20;              // how long it runs
        public int MinScore = 1;              // a winner needs at least this much
        public string Wheel = "festival_wheel";
        public List<EventTimes> Schedule = new List<EventTimes>();
    }

    /// <summary>When an event starts: on these worlds (none = every world), at Minute past each of these clock hours.</summary>
    public class EventTimes { public List<int> Worlds = new List<int>(); public List<int> Hours = new List<int>(); public int Minute; }

    /// <summary>Slot sizes on a prize wheel. The smaller the slot, the rarer what's on it.</summary>
    public enum WheelSize { Big, Medium, Small, Tiny }

    public class WheelSlot { public string Item; public WheelSize Size; }

    /// <summary>A prize wheel: each slot's share of the wheel (and of the odds) follows its size (see <see cref="ContentDb.SlotWeight"/>).</summary>
    public class PrizeWheelDef
    {
        public string Id;
        public string Name;
        public List<WheelSlot> Slots = new List<WheelSlot>();
    }

    public class MinigameDef
    {
        public string Id;
        public string Name;
        public string Node;                   // the arena's entrance node (wave minigames)
        public bool Team;                     // a team minigame (Banner Clash): played on a field, not through a gate
        public string Location;               // a team minigame's field
        public int Waves = 5;
        public int PointsPerWave = 10;
        public int FinishBonus = 25;
        public int MinCombat;                 // combat level needed to step in
        public float Difficulty = 1f;         // waves are picked for combat level × this
        public string Keeper = "the Pitmaster";   // who trades the points for rewards
        public string Description = "";
        public List<MinigameReward> Rewards = new List<MinigameReward>();
    }

    /// <summary>
    /// A designed dungeon floor for a delve entrance (Id = the entrance node). Rooms run in order along the main path;
    /// a side room (Side = true) branches off the main room named in From and can be skipped. Guard rooms hold monsters,
    /// trap rooms hurt anyone who can't get past (Agility or Thieving), a lever room's door needs its levers pulled in the
    /// order its plaque gives, a vault needs the key one of the monsters carries, and the last room holds the boss.
    /// </summary>
    public class DungeonDef
    {
        public string Id;
        public string Name;
        public string Intro = "";
        public List<DungeonRoomDef> Rooms = new List<DungeonRoomDef>();
        /// <summary>
        /// Set on an outer-passages floor: the delve (node id) whose outer passages these are. They're laid out by hand like
        /// the main halls, but their foes are roles ("@weak", "@mid", "@strong", "@boss") filled from monsters fit for the delver.
        /// </summary>
        public string OuterOf;
    }

    /// <summary>One stage of a clan's hall in the Banner Halls: what it costs (coins and materials, given by members) and what it gives them.</summary>
    public class ClanHallTierDef
    {
        public int Tier;
        public string Name;
        public string Description = "";
        public long Coins;
        public List<ItemQty> Materials = new List<ItemQty>();
        public List<string> Stations = new List<string>();   // stations members may use in the hall
        public bool Rest;                                     // members recover their life points and prayer in the hall
        public float XpBonus;                                 // extra share of all XP members earn, anywhere
    }

    public class DungeonRoomDef
    {
        public string Id;
        public string Name;
        public string Text = "";                    // what you see as you step in
        public bool Side;                           // off the main path
        public string From;                         // side rooms: the main room they open off
        public List<MonsterPlacement> Foes = new List<MonsterPlacement>();
        public string KeyCarrier;                   // this monster (in this room) carries the vault key
        public bool Locked;                         // needs the key
        public int TrapDamage;                      // a trap: damage to anyone who fails to get past
        public string TrapSkill;                    // "agility" (dodge) or "thieving" (disarm)
        public int TrapLevel;                       // at this level you always get past
        public int Levers;                          // a lever puzzle on the way out of this room
        public string Riddle = "";                  // the plaque that hints at the order
        public List<string> Order = new List<string>();   // the rune levers, in the order the riddle gives (empty: a seeded order the plaque spells out)
        public bool Boss;                           // the last room: its foes are the floor's boss
        public List<ItemQty> Chest = new List<ItemQty>();
    }

    public class MinigameReward
    {
        public string Item;
        public int Qty = 1;
        public int Cost;
    }

    public class ContentPack
    {
        public List<SkillDef> Skills = new List<SkillDef>();
        public List<ItemDef> Items = new List<ItemDef>();
        public List<ResourceNodeDef> Nodes = new List<ResourceNodeDef>();
        public List<RecipeDef> Recipes = new List<RecipeDef>();
        public List<MonsterDef> Monsters = new List<MonsterDef>();
        public List<SpellDef> Spells = new List<SpellDef>();
        public List<SpellDef> UtilitySpells = new List<SpellDef>();
        public List<PrayerDef> Prayers = new List<PrayerDef>();
        public List<LocationDef> Locations = new List<LocationDef>();
        public List<ShopDef> Shops = new List<ShopDef>();
        public List<QuestDef> Quests = new List<QuestDef>();
        public List<WorldDef> Worlds = new List<WorldDef>();
        public List<MinigameDef> Minigames = new List<MinigameDef>();
        public List<RealmEventDef> Events = new List<RealmEventDef>();
        public List<PrizeWheelDef> Wheels = new List<PrizeWheelDef>();
        public List<DungeonDef> Dungeons = new List<DungeonDef>();
        public List<ClanHallTierDef> ClanHallTiers = new List<ClanHallTierDef>();
        public List<ItemFamily> Families = new List<ItemFamily>();
        /// <summary>Balance knob: multiplies every xp source of a skill (nodes, recipes, spells, combat damage).</summary>
        public Dictionary<string, float> XpRates = new Dictionary<string, float>();
    }

    /// <summary>
    /// Authoring helper: one family entry expands into a full tier of smithable equipment
    /// (items + anvil recipes). Lets a designer add a new metal with ~10 lines of JSON.
    /// </summary>
    public class ItemFamily
    {
        public string Metal;          // id prefix, e.g. "bronze"
        public string Name;           // display prefix, e.g. "Bronze"
        public string Bar;            // bar item id
        public int SmithLevel = 1;    // base smithing level of the tier
        public int EquipLevel = 1;    // attack/defense requirement
        public int Power = 1;         // scales bonuses
        public int ValueBase = 10;
        public string Color = "#b87333";
        public int ToolTier = 1;
        public int AmmoTier = 1;
    }
}
