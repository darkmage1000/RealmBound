using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace RealmBound.Core.Content
{
    /// <summary>
    /// Merged, indexed, validated view of every content pack, plus derived knowledge
    /// (where items come from, travel routes, the activity registry).
    /// </summary>
    public class ContentDb
    {
        public readonly Dictionary<string, SkillDef> Skills = new Dictionary<string, SkillDef>();
        public readonly List<SkillDef> SkillList = new List<SkillDef>();
        public readonly Dictionary<string, ItemDef> Items = new Dictionary<string, ItemDef>();
        public readonly Dictionary<string, ResourceNodeDef> Nodes = new Dictionary<string, ResourceNodeDef>();
        public readonly Dictionary<string, RecipeDef> Recipes = new Dictionary<string, RecipeDef>();
        public readonly Dictionary<string, MonsterDef> Monsters = new Dictionary<string, MonsterDef>();
        public readonly Dictionary<string, SpellDef> Spells = new Dictionary<string, SpellDef>();
        public readonly List<SpellDef> SpellList = new List<SpellDef>();
        /// <summary>Spells cast outside combat: teleports and alchemy (superheating and the like are magic recipes).</summary>
        public readonly Dictionary<string, SpellDef> UtilitySpells = new Dictionary<string, SpellDef>();
        public readonly List<SpellDef> UtilityList = new List<SpellDef>();
        public readonly Dictionary<string, PrayerDef> Prayers = new Dictionary<string, PrayerDef>();
        public readonly List<PrayerDef> PrayerList = new List<PrayerDef>();
        public readonly Dictionary<string, LocationDef> Locations = new Dictionary<string, LocationDef>();
        public readonly List<LocationDef> LocationList = new List<LocationDef>();
        public readonly Dictionary<string, ShopDef> Shops = new Dictionary<string, ShopDef>();
        public readonly Dictionary<string, QuestDef> Quests = new Dictionary<string, QuestDef>();
        public readonly Dictionary<string, MinigameDef> Minigames = new Dictionary<string, MinigameDef>();
        public readonly List<RealmEventDef> Events = new List<RealmEventDef>();
        public readonly Dictionary<string, PrizeWheelDef> Wheels = new Dictionary<string, PrizeWheelDef>();

        /// <summary>A wheel slot's share of the wheel: big 12, medium 6, small 3, the one very small slot 1.</summary>
        public static int SlotWeight(WheelSize s) => s == WheelSize.Big ? 12 : s == WheelSize.Medium ? 6 : s == WheelSize.Small ? 3 : 1;
        public static string RarityName(WheelSize s) => s == WheelSize.Big ? "Common" : s == WheelSize.Medium ? "Uncommon" : s == WheelSize.Small ? "Rare" : "Legendary";

        HashSet<string> _prizes;
        /// <summary>A prize wheel item: only won or traded between players (no shop buys it, alchemy won't touch it).</summary>
        public bool IsPrize(string item)
        {
            if (_prizes == null) _prizes = new HashSet<string>(Wheels.Values.SelectMany(w => w.Slots).Select(s => s.Item));
            return item != null && _prizes.Contains(item);
        }

        /// <summary>How rare a prize is: set by the smallest wheel slot it sits in. Null for anything not on a wheel.</summary>
        public WheelSize? Rarity(string item)
        {
            WheelSize? best = null;
            foreach (var w in Wheels.Values) foreach (var s in w.Slots) if (s.Item == item && (best == null || s.Size > best)) best = s.Size;
            return best;
        }
        /// <summary>Designed dungeon floors, by delve entrance node.</summary>
        public readonly List<ClanHallTierDef> ClanHallTiers = new List<ClanHallTierDef>();
        public readonly Dictionary<string, DungeonDef> Dungeons = new Dictionary<string, DungeonDef>();
        public readonly List<QuestDef> QuestList = new List<QuestDef>();
        public readonly List<WorldDef> Worlds = new List<WorldDef>();
        public readonly Dictionary<string, float> XpRates = new Dictionary<string, float>();
        public float XpRate(string skill) => XpRates.TryGetValue(skill, out var r) ? r : 1f;

        // ---- derived ----
        public readonly Dictionary<string, List<RecipeDef>> RecipesProducing = new Dictionary<string, List<RecipeDef>>();
        public readonly Dictionary<string, List<RecipeDef>> RecipesUsing = new Dictionary<string, List<RecipeDef>>();
        public readonly Dictionary<string, List<ResourceNodeDef>> NodesProducing = new Dictionary<string, List<ResourceNodeDef>>();
        public readonly Dictionary<string, List<MonsterDef>> MonstersDropping = new Dictionary<string, List<MonsterDef>>();
        public readonly Dictionary<string, List<ShopDef>> ShopsSelling = new Dictionary<string, List<ShopDef>>();
        public readonly Dictionary<string, List<LocationDef>> NodeLocations = new Dictionary<string, List<LocationDef>>();
        public readonly Dictionary<string, List<LocationDef>> MonsterLocations = new Dictionary<string, List<LocationDef>>();
        public readonly Dictionary<string, List<LocationDef>> StationLocations = new Dictionary<string, List<LocationDef>>();
        public readonly Dictionary<string, string> NpcLocation = new Dictionary<string, string>();
        public readonly Dictionary<string, NpcDef> Npcs = new Dictionary<string, NpcDef>();
        public readonly List<ActivityDef> Activities = new List<ActivityDef>();
        public readonly Dictionary<string, ActivityDef> ActivityById = new Dictionary<string, ActivityDef>();
        public List<string> BankLocations = new List<string>();
        /// <summary>Every Tradehall. They share one order book; adventurers use the nearest one they know.</summary>
        public List<string> ExchangeLocations = new List<string>();
        /// <summary>The realm's first Tradehall (the one nearest the starting town).</summary>
        public string ExchangeLocation;
        public string NearestExchange(string from) => NearestOf(from ?? SpawnLocation, ExchangeLocations);
        public string SpawnLocation;
        public string HumanSpawnLocation;   // new human characters (the tutorial island); falls back to SpawnLocation

        int[,] _next; float[,] _dist; Dictionary<string, int> _locIndex = new Dictionary<string, int>();
        public readonly List<string> Warnings = new List<string>();

        public static JsonSerializerSettings JsonSettings()
        {
            var s = new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Ignore,
                MissingMemberHandling = MissingMemberHandling.Ignore,
                ObjectCreationHandling = ObjectCreationHandling.Replace,
            };
            s.Converters.Add(new StringEnumConverter());
            return s;
        }

        public static ContentDb Load(IEnumerable<string> jsonPacks)
        {
            var db = new ContentDb();
            var settings = JsonSettings();
            foreach (var json in jsonPacks)
            {
                var pack = JsonConvert.DeserializeObject<ContentPack>(json, settings);
                db.Merge(pack);
            }
            db.Build();
            return db;
        }

        void Merge(ContentPack p)
        {
            foreach (var f in p.Families) ExpandFamily(f, p);
            foreach (var x in p.Skills) { Skills[x.Id] = x; }
            foreach (var x in p.Items) Items[x.Id] = x;
            foreach (var x in p.Nodes) Nodes[x.Id] = x;
            foreach (var x in p.Recipes) Recipes[x.Id] = x;
            foreach (var x in p.Monsters) Monsters[x.Id] = x;
            foreach (var x in p.Spells) Spells[x.Id] = x;
            foreach (var x in p.UtilitySpells) UtilitySpells[x.Id] = x;
            foreach (var x in p.Prayers) Prayers[x.Id] = x;
            foreach (var x in p.Locations) Locations[x.Id] = x;
            foreach (var x in p.Shops) Shops[x.Id] = x;
            foreach (var x in p.Quests) { if (Quests.ContainsKey(x.Id)) Warnings.Add($"Quest {x.Id} is defined twice"); Quests[x.Id] = x; }
            foreach (var x in p.Minigames) Minigames[x.Id] = x;
            foreach (var x in p.Events) { Events.RemoveAll(e => e.Id == x.Id); Events.Add(x); }
            foreach (var x in p.Wheels) Wheels[x.Id] = x;
            foreach (var x in p.Dungeons) Dungeons[x.Id] = x;
            foreach (var x in p.ClanHallTiers) { ClanHallTiers.RemoveAll(t => t.Tier == x.Tier); ClanHallTiers.Add(x); ClanHallTiers.Sort((u, v) => u.Tier.CompareTo(v.Tier)); }
            foreach (var x in p.Worlds) if (!Worlds.Any(w => w.Id == x.Id)) Worlds.Add(x);
            foreach (var kv in p.XpRates) XpRates[kv.Key] = kv.Value;
        }

        // ---------------- family expansion (authoring tool) ----------------
        void ExpandFamily(ItemFamily f, ContentPack p)
        {
            int pw = f.Power;
            void Weapon(string key, string name, int atk, int str, int speed, int bars, int lvlOff, string model)
            {
                var id = f.Metal + "_" + key;
                p.Items.Add(new ItemDef
                {
                    Id = id, Name = f.Name + " " + name, Category = "weapon", Slot = EquipSlot.Weapon,
                    WeaponStyle = CombatStyle.Melee, AttackBonus = atk, StrengthBonus = str, AttackSpeed = speed,
                    Value = f.ValueBase * bars + 5, Color = f.Color, Model = model,
                    EquipReqs = new List<Requirement> { new Requirement { Skill = "attack", Level = f.EquipLevel } },
                    Examine = "A " + name.ToLower() + " forged from " + f.Name.ToLower() + "."
                });
                AddSmith(id, f, bars, lvlOff, 1, p);
            }
            void Armour(string key, string name, EquipSlot slot, int def, int bars, int lvlOff, string model)
            {
                var id = f.Metal + "_" + key;
                p.Items.Add(new ItemDef
                {
                    Id = id, Name = f.Name + " " + name, Category = "armour", Slot = slot,
                    DefMelee = def, DefRanged = def, DefMagic = -Math.Max(1, def / 6),
                    Value = f.ValueBase * bars + 5, Color = f.Color, Model = model,
                    EquipReqs = new List<Requirement> { new Requirement { Skill = "defense", Level = f.EquipLevel } },
                    Examine = "Protective " + name.ToLower() + " of " + f.Name.ToLower() + "."
                });
                AddSmith(id, f, bars, lvlOff, 1, p);
            }
            void Tool(string key, string name, string toolType, string skill, int lvlOff, string model)
            {
                var id = f.Metal + "_" + key;
                p.Items.Add(new ItemDef
                {
                    Id = id, Name = f.Name + " " + name, Category = "tool", ToolType = toolType, ToolTier = f.ToolTier,
                    Slot = EquipSlot.Weapon, WeaponStyle = CombatStyle.Melee, AttackBonus = 1 + 2 * pw, StrengthBonus = 1 + 2 * pw, AttackSpeed = 5,
                    Value = f.ValueBase * 2 + 10, Color = f.Color, Model = model,
                    EquipReqs = new List<Requirement> { new Requirement { Skill = skill, Level = Math.Max(1, f.EquipLevel) } },
                    Examine = "Used for " + (toolType == "pickaxe" ? "mining" : "cutting trees") + "."
                });
                AddSmith(id, f, 2, lvlOff, 1, p);
            }
            Weapon("dagger", "dagger", 3 + 4 * pw, 2 + 3 * pw, 4, 1, 0, "dagger");
            Weapon("sword", "sword", 5 + 6 * pw, 4 + 6 * pw, 4, 1, 4, "sword");
            Weapon("battleaxe", "battleaxe", 4 + 7 * pw, 8 + 10 * pw, 6, 3, 10, "battleaxe");
            Armour("helm", "helm", EquipSlot.Head, 3 + 3 * pw, 1, 3, "helm");
            Armour("shield", "shield", EquipSlot.Shield, 6 + 5 * pw, 3, 8, "shield");
            Armour("platelegs", "platelegs", EquipSlot.Legs, 8 + 7 * pw, 3, 12, "platelegs");
            Armour("platebody", "platebody", EquipSlot.Body, 12 + 12 * pw, 5, 18, "platebody");
            Armour("gauntlets", "gauntlets", EquipSlot.Hands, 1 + 2 * pw, 1, 2, "gloves");
            Armour("boots", "boots", EquipSlot.Feet, 1 + 2 * pw, 1, 1, "boots");
            Tool("pickaxe", "pickaxe", "pickaxe", "mining", 6, "pickaxe");
            Tool("axe", "axe", "axe", "woodcutting", 2, "axe");

            var headId = f.Metal + "_arrowheads";
            p.Items.Add(new ItemDef { Id = headId, Name = f.Name + " arrowheads", Category = "ammo", Stackable = true, Value = Math.Max(1, f.ValueBase / 8), Color = f.Color, Model = "arrowheads", Examine = "Fit to headless arrows to make arrows." });
            AddSmith(headId, f, 1, 5, 15, p);
            var arrowId = f.Metal + "_arrows";
            p.Items.Add(new ItemDef
            {
                Id = arrowId, Name = f.Name + " arrows", Category = "ammo", Stackable = true, Slot = EquipSlot.Ammo,
                AmmoClass = "arrow", AmmoTier = f.AmmoTier, RangedStrength = 5 + 7 * pw, Value = Math.Max(1, f.ValueBase / 10),
                Color = f.Color, Model = "arrows",
                EquipReqs = new List<Requirement> { new Requirement { Skill = "ranged", Level = f.EquipLevel } },
                Examine = "Arrows with " + f.Name.ToLower() + " heads."
            });
            p.Recipes.Add(new RecipeDef
            {
                Id = "fletch_" + arrowId, Name = f.Name + " arrows", Skill = "fletching", Level = Math.Max(1, f.SmithLevel - 1 + (f.Power - 1) * 0),
                // headless arrows (shafts + feathers, workshop.json) take the heads
                Station = "none", Inputs = new List<ItemQty> { new ItemQty("headless_arrow", 15), new ItemQty(headId, 15) },
                Outputs = new List<ItemQty> { new ItemQty(arrowId, 15) }, Xp = 20 + 25 * pw, Ticks = 3
            });
            ExpandMetalUses(f, p);
        }

        /// <summary>
        /// Everything else a metal tier is good for (ore_and_bone expansion): reinforced armour, remembrance armour laid to rest
        /// at a cenotaph for Smithing XP, throwing knives, armour spikes, and taking the reinforced pieces apart for Invention.
        /// </summary>
        static void ExpandMetalUses(ItemFamily f, ContentPack p)
        {
            int pw = f.Power, barXp = 12 + 13 * pw;
            string rivets = pw <= 1 ? "bronze_rivets" : "iron_rivets";
            string parts = pw <= 2 ? "simple_parts" : "sturdy_parts";
            // reinforced armour: the plain piece, more bars and rivets; a quarter better and a little higher to wear
            void Reinforce(string key, string name, EquipSlot slot, int def, int bars, int lvlOff, string model)
            {
                string baseId = f.Metal + "_" + key, id = "reinforced_" + baseId;
                int d = (int)Math.Round(def * 1.25);
                p.Items.Add(new ItemDef
                {
                    Id = id, Name = "Reinforced " + f.Name.ToLower() + " " + name, Category = "armour", Slot = slot,
                    DefMelee = d, DefRanged = d, DefMagic = -Math.Max(1, def / 6),
                    Value = f.ValueBase * (bars + 2 + bars / 2) + 20, Color = f.Color, Model = model,
                    EquipReqs = new List<Requirement> { new Requirement { Skill = "defense", Level = Math.Min(99, f.EquipLevel + 5) } },
                    Examine = "Riveted " + f.Name.ToLower() + " " + name + ", reinforced with extra plates."
                });
                int extra = Math.Max(1, bars / 2 + 1), riv = 2 + bars;
                p.Recipes.Add(new RecipeDef
                {
                    Id = "smith_" + id, Name = id, Skill = "smithing", Level = Math.Min(99, f.SmithLevel + lvlOff + 6), Station = "anvil", Tool = "hammer",
                    Inputs = new List<ItemQty> { new ItemQty(baseId, 1), new ItemQty(f.Bar, extra), new ItemQty(rivets, riv) },
                    Outputs = new List<ItemQty> { new ItemQty(id, 1) }, Xp = extra * barXp + riv * 2, Ticks = 4
                });
                p.Recipes.Add(new RecipeDef
                {
                    Id = "disassemble_" + id, Name = id, Skill = "invention", Level = Math.Max(1, f.SmithLevel), Station = "workbench",
                    Inputs = new List<ItemQty> { new ItemQty(id, 1) },
                    Outputs = new List<ItemQty> { new ItemQty(parts, Math.Max(2, (bars + extra) * (pw <= 2 ? 2 : 1))) },
                    Xp = 20 + 4 * (bars + extra) + 8 * pw, Ticks = 2
                });
            }
            Reinforce("helm", "helm", EquipSlot.Head, 3 + 3 * pw, 1, 3, "helm");
            Reinforce("shield", "shield", EquipSlot.Shield, 6 + 5 * pw, 3, 8, "shield");
            Reinforce("platelegs", "platelegs", EquipSlot.Legs, 8 + 7 * pw, 3, 12, "platelegs");
            Reinforce("platebody", "platebody", EquipSlot.Body, 12 + 12 * pw, 5, 18, "platebody");

            // remembrance armour: forged only to be laid to rest at a smiths' cenotaph. Roughly 1.8x the Smithing XP per bar,
            // and the bars are gone for good. Can't be traded: smiths buy the bars, not the armour.
            string rem = f.Metal + "_remembrance_plate";
            p.Items.Add(new ItemDef { Id = rem, Name = f.Name + " remembrance plate", Category = "relic", Tradeable = false, Value = f.ValueBase * 6, Color = f.Color, Model = "platebody",
                Examine = "Ceremonial plate, forged to be laid to rest at a smiths' cenotaph." });
            p.Recipes.Add(new RecipeDef
            {
                Id = "smith_" + rem, Name = rem, Skill = "smithing", Level = Math.Min(99, f.SmithLevel + 20), Station = "anvil", Tool = "hammer",
                Inputs = new List<ItemQty> { new ItemQty(f.Bar, 6) }, Outputs = new List<ItemQty> { new ItemQty(rem, 1) }, Xp = 6 * barXp, Ticks = 6
            });
            p.Recipes.Add(new RecipeDef
            {
                Id = "inter_" + rem, Name = "Lay " + f.Name.ToLower() + " plate to rest", Skill = "smithing", Level = Math.Min(99, f.SmithLevel + 20), Station = "cenotaph",
                Inputs = new List<ItemQty> { new ItemQty(rem, 1) }, Xp = (int)(6 * barXp * 0.8), Ticks = 5
            });

            // throwing knives: thrown from a throwing harness (ranged weapon, ore_and_bone pack)
            string knives = f.Metal + "_throwing_knife";
            p.Items.Add(new ItemDef
            {
                Id = knives, Name = f.Name + " throwing knife", Category = "ammo", Stackable = true, Slot = EquipSlot.Ammo,
                AmmoClass = "knife", AmmoTier = f.AmmoTier, RangedStrength = 4 + 6 * pw, Value = Math.Max(1, f.ValueBase / 6), Color = f.Color, Model = "dagger",
                EquipReqs = new List<Requirement> { new Requirement { Skill = "ranged", Level = f.EquipLevel } },
                Examine = "Balanced for throwing from a harness."
            });
            AddSmith(knives, f, 1, 2, 8, p);

            // armour spikes: fitted before a fight, they make armour bite (a short Defence boost)
            string spikes = f.Metal + "_armour_spikes";
            p.Items.Add(new ItemDef
            {
                Id = spikes, Name = f.Name + " armour spikes", Category = "spikes", Stackable = true, Value = Math.Max(2, f.ValueBase / 3), Color = f.Color, Model = "arrowheads",
                BoostSkills = new List<string> { "defense" }, BoostFlat = 1 + pw, BoostMinutes = 10,
                EquipReqs = new List<Requirement> { new Requirement { Skill = "defense", Level = f.EquipLevel } },
                Examine = "Fit to your armour before a fight: +" + (1 + pw) + " Defence for 10 minutes."
            });
            AddSmith(spikes, f, 1, 4, 4, p);
        }

        static void AddSmith(string itemId, ItemFamily f, int bars, int lvlOff, int outQty, ContentPack p)
        {
            p.Recipes.Add(new RecipeDef
            {
                Id = "smith_" + itemId, Name = itemId, Skill = "smithing", Level = Math.Min(99, f.SmithLevel + lvlOff),
                Station = "anvil", Tool = "hammer",
                Inputs = new List<ItemQty> { new ItemQty(f.Bar, bars) },
                Outputs = new List<ItemQty> { new ItemQty(itemId, outQty) },
                Xp = (int)(bars * (12 + 13 * f.Power)), Ticks = 4
            });
        }

        // ---------------- indexing ----------------
        static void AddTo<T>(Dictionary<string, List<T>> d, string key, T v)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!d.TryGetValue(key, out var l)) d[key] = l = new List<T>();
            if (!l.Contains(v)) l.Add(v);
        }

        void Build()
        {
            // apply per-skill xp rates once, so every system (AI estimates, UI, pacing tools) sees final values
            foreach (var n in Nodes.Values) for (int i = 0; i < n.ProductXp.Count; i++) n.ProductXp[i] = (int)Math.Round(n.ProductXp[i] * XpRate(n.Skill));
            foreach (var r in Recipes.Values) { r.Xp = (int)Math.Round(r.Xp * XpRate(r.Skill)); if (r.Skill2 != null) r.Xp2 = (int)Math.Round(r.Xp2 * XpRate(r.Skill2)); }
            foreach (var s in UtilitySpells.Values) s.Xp = (int)Math.Round(s.Xp * XpRate("magic"));
            UtilityList.AddRange(UtilitySpells.Values.Where(s => s.Kind != "teleport" || (s.Destination != null && Locations.ContainsKey(s.Destination))).OrderBy(s => s.Level));
            foreach (var s in Spells.Values) s.Xp = (int)Math.Round(s.Xp * XpRate("magic"));
            SkillList.AddRange(Skills.Values.OrderBy(s => s.Category).ThenBy(s => s.Order));   // stable: combat, gathering, production, support
            SpellList.AddRange(Spells.Values.OrderBy(s => s.Level));
            PrayerList.AddRange(Prayers.Values.OrderBy(s => s.Level));
            LocationList.AddRange(Locations.Values);
            QuestList.AddRange(Quests.Values);
            foreach (var q in QuestList)
                if (string.IsNullOrEmpty(q.Region)) q.Region = q.StartLocation != null && Locations.TryGetValue(q.StartLocation, out var ql) ? ql.Region : "thornvale";
            if (Worlds.Count == 0) Worlds.Add(new WorldDef { Id = 1, Name = "World 1" });

            foreach (var r in Recipes.Values)
            {
                foreach (var o in r.Outputs) AddTo(RecipesProducing, o.Item, r);
                foreach (var i in r.Inputs) AddTo(RecipesUsing, i.Item, r);
            }
            foreach (var n in Nodes.Values)
                foreach (var prod in n.Products) AddTo(NodesProducing, prod, n);
            foreach (var m in Monsters.Values)
            {
                if (m.Dungeon != null) continue;   // dungeon-only monsters aren't a way to farm an item: they only appear on delves
                foreach (var l in m.Always) AddTo(MonstersDropping, l.Item, m);
                foreach (var l in m.Drops) AddTo(MonstersDropping, l.Item, m);
                foreach (var l in m.Rare) AddTo(MonstersDropping, l.Item, m);
            }
            foreach (var s in Shops.Values)
                foreach (var st in s.Stock) AddTo(ShopsSelling, st.Item, s);

            foreach (var loc in LocationList)
            {
                foreach (var n in loc.Nodes) AddTo(NodeLocations, n.Node, loc);
                foreach (var m in loc.Monsters) AddTo(MonsterLocations, m.Monster, loc);
                foreach (var st in loc.Stations) AddTo(StationLocations, st, loc);
                foreach (var npc in loc.Npcs) { NpcLocation[npc.Id] = loc.Id; Npcs[npc.Id] = npc; }
                if (loc.Bank) BankLocations.Add(loc.Id);
                if (loc.Exchange) ExchangeLocations.Add(loc.Id);
                if (loc.Spawn) SpawnLocation = loc.Id;
                if (loc.HumanSpawn) HumanSpawnLocation = loc.Id;
            }
            if (SpawnLocation == null && LocationList.Count > 0) SpawnLocation = LocationList[0].Id;
            HumanSpawnLocation ??= SpawnLocation;

            // symmetric links
            foreach (var loc in LocationList)
                foreach (var l in loc.Links.ToList())
                {
                    if (!Locations.TryGetValue(l, out var other)) { Warnings.Add($"Location {loc.Id} links to unknown {l}"); continue; }
                    if (!other.Links.Contains(loc.Id)) other.Links.Add(loc.Id);
                }
            BuildRoutes();
            ExchangeLocation = ExchangeLocations.Count > 0 ? NearestOf(SpawnLocation, ExchangeLocations) : null;
            BuildActivities();
            Validate();
        }

        /// <summary>How far (in route distance, about 20 seconds' walk) a common work site may be from a bank: the big mining, woodcutting,
        /// fishing and farming spots sit by towns; only rare resources lie further out.</summary>
        public const float BankReach = 110f;
        static readonly HashSet<string> MakingSkills = new HashSet<string> { "mining", "woodcutting", "fishing", "hunter", "farming", "divination", "archaeology" };

        /// <summary>Is this a work site: somewhere to gather (mine, chop, fish, hunt, farm, harvest wisps, dig) or a crafting bench that
        /// makes something? A cooking range at a camp or inn doesn't make a place a work site.</summary>
        public bool MakesThings(LocationDef l) =>
            l.Nodes.Any(n => Nodes.TryGetValue(n.Node, out var nd) && MakingSkills.Contains(nd.Skill)) ||
            l.Stations.Any(st => st != "none" && st != "range" && Recipes.Values.Any(r => r.Station == st && r.Outputs.Count > 0));

        void BuildRoutes()
        {
            int n = LocationList.Count;
            for (int i = 0; i < n; i++) _locIndex[LocationList[i].Id] = i;
            _dist = new float[n, n]; _next = new int[n, n];
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) { _dist[i, j] = i == j ? 0 : float.MaxValue / 4; _next[i, j] = i == j ? i : -1; }
            for (int i = 0; i < n; i++)
                foreach (var l in LocationList[i].Links)
                    if (_locIndex.TryGetValue(l, out int j))
                    {
                        float d = RawDistance(LocationList[i], LocationList[j]) * 1.12f;
                        _dist[i, j] = d; _next[i, j] = j;
                    }
            for (int k = 0; k < n; k++) for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
                        if (_dist[i, k] + _dist[k, j] < _dist[i, j]) { _dist[i, j] = _dist[i, k] + _dist[k, j]; _next[i, j] = _next[i, k]; }
        }

        public static float RawDistance(LocationDef a, LocationDef b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z; return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public float Distance(string from, string to)
        {
            if (from == to) return 0;
            if (!_locIndex.TryGetValue(from, out int i) || !_locIndex.TryGetValue(to, out int j)) return float.MaxValue / 4;
            return _dist[i, j];
        }

        public List<string> Route(string from, string to)
        {
            var r = new List<string>();
            if (!_locIndex.TryGetValue(from, out int i) || !_locIndex.TryGetValue(to, out int j)) return r;
            if (_next[i, j] < 0) return r;
            r.Add(from);
            while (i != j) { i = _next[i, j]; r.Add(LocationList[i].Id); }
            return r;
        }

        public string NearestOf(string from, IEnumerable<string> candidates)
        {
            string best = null; float bd = float.MaxValue;
            foreach (var c in candidates) { float d = Distance(from, c); if (d < bd) { bd = d; best = c; } }
            return best;
        }

        // ---------------- activity registry ----------------
        void BuildActivities()
        {
            void Add(ActivityDef a) { if (ActivityById.ContainsKey(a.Id)) return; Activities.Add(a); ActivityById[a.Id] = a; }
            foreach (var loc in LocationList)
            {
                foreach (var np in loc.Nodes)
                {
                    if (!Nodes.TryGetValue(np.Node, out var nd)) { Warnings.Add($"{loc.Id}: unknown node {np.Node}"); continue; }
                    if (nd.Minigame != null) continue;   // a minigame's gate isn't skill training (AI go there for the minigame itself)
                    Add(new ActivityDef { Id = $"gather:{nd.Id}@{loc.Id}", Kind = ActivityKind.Gather, Skill = nd.Skill, Location = loc.Id, Target = nd.Id, Level = nd.Level, Name = $"{nd.Name} ({loc.Name})", MinParticipants = 1 });
                }
                foreach (var mp in loc.Monsters)
                {
                    if (!Monsters.TryGetValue(mp.Monster, out var md)) { Warnings.Add($"{loc.Id}: unknown monster {mp.Monster}"); continue; }
                    Add(new ActivityDef { Id = $"combat:{md.Id}@{loc.Id}", Kind = ActivityKind.Combat, Skill = "attack", Location = loc.Id, Target = md.Id, Level = loc.MinParty > 0 && loc.DangerLevel > 0 ? loc.DangerLevel : CombatLevelOf(md), Name = $"Fighting {md.Name} ({loc.Name})", MinParticipants = 1 });   // a raid boss: the lair's recommended level, since a party shares the fight
                }
                if (loc.Exchange) Add(new ActivityDef { Id = $"trade@{loc.Id}", Kind = ActivityKind.Trade, Location = loc.Id, Name = $"Trading at {loc.Name}", MinParticipants = 3 });
                if (loc.Social) Add(new ActivityDef { Id = $"social@{loc.Id}", Kind = ActivityKind.Social, Location = loc.Id, Name = $"Socialising at {loc.Name}", MinParticipants = 2 });
            }
            foreach (var r in Recipes.Values)
            {
                string loc = null;
                if (r.Station != "none" && StationLocations.TryGetValue(r.Station, out var sl)) loc = sl[0].Id;
                else if (r.Station != "none") Warnings.Add($"Recipe {r.Id} needs station {r.Station} which exists nowhere");
                Add(new ActivityDef { Id = $"craft:{r.Id}", Kind = ActivityKind.Craft, Skill = r.Skill, Location = loc, Target = r.Id, Level = r.Level, Name = $"{Pretty(r)}", MinParticipants = 1 });
            }
            foreach (var q in QuestList)
                Add(new ActivityDef { Id = $"quest:{q.Id}", Kind = ActivityKind.Quest, Location = q.StartLocation, Target = q.Id, Name = $"Quest: {q.Name}", MinParticipants = 1 });
        }

        public string Pretty(RecipeDef r)
        {
            var o = r.Outputs.Count > 0 && Items.TryGetValue(r.Outputs[0].Item, out var it) ? it.Name : r.Name;
            string verb = r.Skill == "cooking" ? "Cooking" : r.Skill == "smithing" ? (r.Station == "furnace" ? "Smelting" : "Smithing") : r.Skill == "fletching" ? "Fletching"
                : r.Skill == "firemaking" ? "Burning" : r.Skill == "prayer" ? (r.Station == "none" ? "Burying" : "Offering") : r.Skill == "herbalism" ? "Brewing"
                : r.Skill == "runebinding" ? "Binding"
                : r.Skill == "construction" ? (r.Id.StartsWith("saw_") ? "Sawing" : "Building")
                : r.Skill == "summoning" ? "Infusing" : r.Skill == "divination" ? "Weaving"
                : r.Skill == "invention" ? (r.Id.StartsWith("disassemble_") ? "Taking apart" : "Building")
                : r.Skill == "archaeology" ? (r.Id.StartsWith("present_") ? "Presenting" : "Restoring")
                : r.Skill == "necromancy" ? (r.Id.StartsWith("mix_") ? "Mixing" : r.Id.StartsWith("ritual_") ? "Performing" : "Binding")
                : "Crafting";
            // taking something apart names what goes in, not the parts that come out
            if (r.Id.StartsWith("disassemble_") && r.Inputs.Count > 0 && Items.TryGetValue(r.Inputs[0].Item, out var src)) o = src.Name;
            // xp-only builds, rituals and presentations name the recipe itself
            if (r.Outputs.Count == 0 || r.Id.StartsWith("restore_")) o = r.Name;
            return verb + " " + o;
        }

        public static int CombatLevelOf(MonsterDef m)
        {
            double b = 0.25 * (m.Defense + m.Hitpoints);
            double melee = 0.325 * (m.Attack + m.Strength);
            double rng = 0.325 * (m.Ranged * 1.5);
            double mag = 0.325 * (m.Magic * 1.5);
            return Math.Max(1, (int)(b + Math.Max(melee, Math.Max(rng, mag))));
        }

        void Validate()
        {
            foreach (var r in Recipes.Values)
            {
                foreach (var i in r.Inputs) if (!Items.ContainsKey(i.Item)) Warnings.Add($"Recipe {r.Id}: unknown input {i.Item}");
                foreach (var o in r.Outputs) if (!Items.ContainsKey(o.Item)) Warnings.Add($"Recipe {r.Id}: unknown output {o.Item}");
                if (!Skills.ContainsKey(r.Skill)) Warnings.Add($"Recipe {r.Id}: unknown skill {r.Skill}");
            }
            foreach (var n in Nodes.Values) foreach (var p in n.Products) if (!Items.ContainsKey(p)) Warnings.Add($"Node {n.Id}: unknown product {p}");
            foreach (var m in Monsters.Values)
            {
                foreach (var l in m.Always.Concat(m.Drops).Concat(m.Rare)) if (!Items.ContainsKey(l.Item)) Warnings.Add($"Monster {m.Id}: unknown loot {l.Item}");
                if (m.Dungeon != null && !Nodes.ContainsKey(m.Dungeon)) Warnings.Add($"Monster {m.Id}: unknown dungeon {m.Dungeon}");
                if (m.PeaceItem != null && !Items.ContainsKey(m.PeaceItem)) Warnings.Add($"Monster {m.Id}: unknown peace item {m.PeaceItem}");
            }
            foreach (var s in Shops.Values) foreach (var st in s.Stock) if (!Items.ContainsKey(st.Item)) Warnings.Add($"Shop {s.Id}: unknown item {st.Item}");
            foreach (var q in QuestList)
            {
                // with hundreds of quests planned, every link a quest makes is checked here
                if (q.StartLocation == null || !Locations.ContainsKey(q.StartLocation)) Warnings.Add($"Quest {q.Id}: unknown start location {q.StartLocation}");
                else if (q.StartNpc != null && !(NpcLocation.TryGetValue(q.StartNpc, out var sl) && sl == q.StartLocation)) Warnings.Add($"Quest {q.Id}: {q.StartNpc} is not at {q.StartLocation}");
                if (q.Steps.Count == 0) Warnings.Add($"Quest {q.Id}: no steps");
                foreach (var rq in q.RequiredQuests) if (!Quests.ContainsKey(rq)) Warnings.Add($"Quest {q.Id}: unknown required quest {rq}");
                foreach (var r in q.Requirements) if (!Skills.ContainsKey(r.Skill)) Warnings.Add($"Quest {q.Id}: unknown skill {r.Skill}");
                foreach (var x in q.Reward.Xp) if (!Skills.ContainsKey(x.Skill)) Warnings.Add($"Quest {q.Id}: unknown reward skill {x.Skill}");
                foreach (var it in q.Reward.Items) if (!Items.ContainsKey(it.Item)) Warnings.Add($"Quest {q.Id}: unknown reward item {it.Item}");
                if (!string.IsNullOrEmpty(q.Series) && q.SeriesPart <= 0) Warnings.Add($"Quest {q.Id}: series {q.Series} needs a part number");
                if (q.Repeatable && q.CooldownHours <= 0) Warnings.Add($"Quest {q.Id}: repeatable with no cooldown");
                if (RequiresItself(q.Id, q.Id, 0)) Warnings.Add($"Quest {q.Id}: its prerequisites loop back to it");
                foreach (var st in q.Steps)
                {
                    if (st.Kind == QuestStepKind.Kill && st.Monster != null && !MonsterLocations.ContainsKey(st.Monster)) Warnings.Add($"Quest {q.Id}: {st.Monster} lives nowhere");
                    if ((st.Kind == QuestStepKind.Talk || st.Kind == QuestStepKind.Deliver) && st.Npc == null && st.Location == null) Warnings.Add($"Quest {q.Id}: a {st.Kind} step with nobody to see");
                    if (st.Kind == QuestStepKind.Visit && st.Location != null && !Locations.ContainsKey(st.Location)) Warnings.Add($"Quest {q.Id}: unknown location {st.Location}");
                    if (st.Item != null && !Items.ContainsKey(st.Item)) Warnings.Add($"Quest {q.Id}: unknown item {st.Item}");
                    if (st.Monster != null && !Monsters.ContainsKey(st.Monster)) Warnings.Add($"Quest {q.Id}: unknown monster {st.Monster}");
                    if (st.Npc != null && !NpcLocation.ContainsKey(st.Npc)) Warnings.Add($"Quest {q.Id}: npc {st.Npc} not placed anywhere");
                    if (st.Wear != null && !Items.ContainsKey(st.Wear)) Warnings.Add($"Quest {q.Id}: unknown worn item {st.Wear}");
                    foreach (var g in st.Gives) if (!Items.ContainsKey(g.Item)) Warnings.Add($"Quest {q.Id}: unknown given item {g.Item}");
                }
            }
            foreach (var g in QuestList.Where(q => !string.IsNullOrEmpty(q.Series)).GroupBy(q => q.Series))
                foreach (var dup in g.GroupBy(q => q.SeriesPart).Where(x => x.Count() > 1)) Warnings.Add($"Series {g.Key}: two quests are part {dup.Key}");
            foreach (var l in LocationList)
            {
                if (l.Ferry != null && !Locations.ContainsKey(l.Ferry)) Warnings.Add($"Location {l.Id}: ferry to unknown {l.Ferry}");
                if (l.Town != null && !(Locations.TryGetValue(l.Town, out var tp) && tp.Town == tp.Id)) Warnings.Add($"Location {l.Id}: town {l.Town} is not a location that heads its own town");
                foreach (var npc in l.Npcs) if (npc.Look != null && npc.Look != "goblin") Warnings.Add($"NPC {npc.Id}: unknown look {npc.Look}");
                foreach (var npc in l.Npcs) foreach (var sp in npc.Supplies)
                    {
                        if (!Items.ContainsKey(sp.Item)) Warnings.Add($"Npc {npc.Id}: unknown supply {sp.Item}");
                        if (sp.Skill != null && !Skills.ContainsKey(sp.Skill)) Warnings.Add($"Npc {npc.Id}: unknown supply skill {sp.Skill}");
                    }
            }
            // reachability
            if (SpawnLocation != null)
                foreach (var l in LocationList)
                    if (Distance(SpawnLocation, l.Id) > 1e9f) Warnings.Add($"Location {l.Id} unreachable from spawn");
        }

        bool RequiresItself(string root, string q, int depth)
        {
            if (depth > 20 || !Quests.TryGetValue(q, out var d)) return false;
            foreach (var rq in d.RequiredQuests) if (rq == root || RequiresItself(root, rq, depth + 1)) return true;
            return false;
        }

        public ItemDef Item(string id) { Items.TryGetValue(id, out var d); return d; }
        public string ItemName(string id) => Items.TryGetValue(id, out var d) ? d.Name : id;
        public string LocName(string id) => id != null && Locations.TryGetValue(id, out var d) ? d.Name : (id ?? "somewhere");
    }

    public enum ActivityKind { Gather, Craft, Combat, Quest, Trade, Social }

    /// <summary>A trackable gameplay activity generated automatically from content.</summary>
    public class ActivityDef
    {
        public string Id;
        public ActivityKind Kind;
        public string Skill;
        public string Location;
        public string Target;
        public int Level;
        public string Name;
        public int MinParticipants = 1;
    }
}
