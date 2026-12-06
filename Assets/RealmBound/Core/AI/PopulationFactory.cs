using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;
using RealmBound.Core.Util;

namespace RealmBound.Core.AI
{
    /// <summary>Creates persistent adventurers: names, looks, personalities, ambitions, schedules, voices.</summary>
    public class PopulationFactory
    {
        readonly Simulation _s;
        readonly Rng _r;
        readonly HashSet<string> _names;

        public PopulationFactory(Simulation s)
        {
            _s = s; _r = s.Rng;
            _names = new HashSet<string>(s.State.Adventurers.Select(a => a.Name.ToLowerInvariant()));
        }

        static readonly string[] Pre = {
            "Iron","Oak","Silent","Lost","Night","Moon","Dragon","Storm","Shadow","Frost","Ember","Wild","Lucky","Grim","Bright","Swift",
            "Rusty","Copper","Mossy","Salty","Sleepy","Brave","Quiet","Mighty","Tiny","Big","Old","Crimson","Golden","Hollow","Raven",
            "Wolf","Bear","Fox","Owl","Pike","Clay","Stone","Thorn","Ash","Willow","Maple","Coal","Tin","Bronze","Misty","Grumpy","Happy",
            "Dusty","Sunny","Rainy","Lazy","Feral","Noble","Humble","Bold","Cosmic","Pixel","Turbo","Captain","Sir","Lady","Doctor","Uncle"};
        static readonly string[] Suf = {
            "Dad","Knight","Merchant","Enjoyer","Slayer","Miner","Fisher","Smith","Hunter","Walker","Blade","Heart","Born","Shield","Fist",
            "Mage","Archer","Rider","Seeker","Wanderer","Chef","Cook","Brewer","Hand","Bones","Beard","Paws","Hammer","Axe","Bow","Rune",
            "Toes","Goblin","Trout","Ore","Log","Spud","Noodle","Biscuit","Pickle","Badger","Otter","Moth","Gnome","Lord","Queen","King"};
        static readonly string[] First = { "Andy","Jen","Bob","Mira","Tom","Kai","Lena","Theo","Rosa","Finn","Ivy","Sam","Ollie","Nora","Dex","Zara","Milo","Ruby","Hugo","Tess","Ezra","Bea","Jonah","Cleo","Rafe","Wren","Otis","Juno" };
        static readonly string[] Solo = { "Moonlight","Knightmare","Wanderlust","Hearthfire","Nightshade","Driftwood","Lantern","Pebble","Bramble","Cinder","Quill","Tidecaller","Starling","Marigold","Ironclad","Thistle","Kestrel","Gloaming" };

        public string UniqueName()
        {
            for (int tries = 0; tries < 200; tries++)
            {
                string n;
                int p = _r.Range(0, 100);
                if (p < 38) n = _r.Pick(Pre) + _r.Pick(Suf);
                else if (p < 55) n = _r.Pick(Pre) + _r.Pick(Suf) + _r.Range(1, 100);
                else if (p < 63) n = "Casual" + _r.Pick(First);
                else if (p < 70) n = _r.Pick(Solo) + (_r.Chance(0.5) ? _r.Range(1, 99).ToString() : "");
                else if (p < 76) n = _r.Pick(new[] { "NoLootFor", "OneMore", "JustOne", "WhereIs", "NotAnother", "AllFor" }) + _r.Pick(new[] { "You", "Me", "Pike", "Log", "Ore", "Drop", "Gold", "Fish" });
                else if (p < 82) n = _r.Pick(new[] { "FishAnd", "MineAnd", "ChopAnd", "Cook", "Skill" }) + _r.Pick(new[] { "Chill", "Relax", "Vibe", "Snooze", "Sip" });
                else if (p < 88) n = _r.Pick(First) + _r.Pick(new[] { "_", "", "x" }) + _r.Range(80, 100);
                else if (p < 93) n = _r.Pick(new[] { "Lost", "Late", "Afk", "Back", "Never" }) + _r.Pick(new[] { "Again", "Agane", "Mode", "Soon", "Lucky" });
                else n = (_r.Pick(Pre) + _r.Pick(Suf)).ToLowerInvariant();
                if (n.Length > 14) continue;
                if (_names.Add(n.ToLowerInvariant())) return n;
            }
            var fb = "Adventurer" + _s.State.NextAdventurerId;
            _names.Add(fb.ToLowerInvariant());
            return fb;
        }

        public bool NameTaken(string name) => _names.Contains(name.ToLowerInvariant());
        public void Reserve(string name) => _names.Add(name.ToLowerInvariant());

        static readonly (Archetype a, int w)[] Mix = {
            (Archetype.Beginner,16),(Archetype.Casual,17),(Archetype.Grinder,8),(Archetype.SkillSpecialist,10),(Archetype.CombatSpecialist,10),
            (Archetype.Merchant,6),(Archetype.QuestCompletionist,6),(Archetype.Social,7),(Archetype.AchievementHunter,4),(Archetype.Ironman,3),
            (Archetype.Explorer,3),(Archetype.Fashionista,2),(Archetype.Competitor,3),(Archetype.Veteran,3),(Archetype.Hopper,2),(Archetype.Artisan,10),(Archetype.Pvper,7)};

        float R(float lo = 0, float hi = 1) => _r.Range(lo, hi);
        float Bias(float b) => Math.Max(0, Math.Min(1, (float)_r.Gaussian(b, 0.18)));

        public Adventurer Create(Archetype? forced = null)
        {
            var arche = forced ?? Mix[_r.WeightedIndex(Mix.Select(m => (float)m.w).ToList())].a;
            var a = new Adventurer { Name = UniqueName(), Archetype = arche };
            var p = a.P;
            p.Ambition = Bias(0.5f); p.Patience = Bias(0.5f); p.Competitiveness = Bias(0.45f); p.Curiosity = Bias(0.5f);
            p.Sociability = Bias(0.5f); p.RiskTolerance = Bias(0.45f); p.Generosity = Bias(0.45f); p.Efficiency = Bias(0.45f);
            p.Persistence = Bias(0.5f); p.FrustrationTolerance = Bias(0.55f); p.Spending = Bias(0.5f); p.LearningSpeed = Bias(0.5f);
            p.Cooperation = Bias(0.5f); p.Recognition = Bias(0.4f);
            a.Knowledge = R(0.15f, 0.6f);
            foreach (var s in _s.Db.SkillList) a.Likes[s.Id] = R(0, 0.5f);
            a.Likes["quest"] = R(0, 0.6f); a.Likes["social"] = R(0, 0.6f); a.Likes["merchant"] = R(0, 0.3f); a.Likes["explore"] = R(0, 0.5f); a.Likes["combat"] = R(0, 0.7f);
            var gatherProd = _s.Db.SkillList.Where(s => s.Category != SkillCategory.Combat).ToList();
            var fav = _r.Pick(gatherProd).Id;
            a.Likes[fav] = R(0.6f, 1f);
            var amb = new Ambition();
            switch (arche)
            {
                case Archetype.Beginner: a.Knowledge = R(0f, 0.12f); p.Efficiency = Bias(0.25f); amb.Kind = _r.Chance(0.5) ? AmbitionKind.TotalLevel : AmbitionKind.CombatMastery; break;
                case Archetype.Casual: p.Efficiency = Bias(0.25f); p.Ambition = Bias(0.3f); amb.Kind = AmbitionKind.Casual; a.Likes["social"] = R(0.4f, 0.9f); break;
                case Archetype.Grinder: p.Efficiency = Bias(0.8f); p.Patience = Bias(0.8f); p.Persistence = Bias(0.8f); amb.Kind = AmbitionKind.MasterSkill; amb.Skill = fav; break;
                case Archetype.SkillSpecialist: amb.Kind = AmbitionKind.MasterSkill; amb.Skill = fav; p.Persistence = Bias(0.7f); a.Likes["combat"] = R(0, 0.25f); break;
                case Archetype.CombatSpecialist: amb.Kind = AmbitionKind.CombatMastery; a.Likes["combat"] = R(0.7f, 1f); p.RiskTolerance = Bias(0.65f); break;
                case Archetype.Merchant: amb.Kind = AmbitionKind.MasterMerchant; a.Likes["merchant"] = R(0.7f, 1f); p.Patience = Bias(0.7f); p.Spending = Bias(0.3f); a.Knowledge = R(0.4f, 0.9f); break;
                case Archetype.QuestCompletionist: amb.Kind = AmbitionKind.AllQuests; a.Likes["quest"] = R(0.7f, 1f); break;
                case Archetype.Social: amb.Kind = AmbitionKind.Helper; p.Sociability = Bias(0.85f); p.Generosity = Bias(0.75f); a.Likes["social"] = R(0.6f, 1f); break;
                case Archetype.AchievementHunter: amb.Kind = AmbitionKind.Collector; p.Persistence = Bias(0.75f); a.Likes["combat"] = R(0.5f, 0.9f); break;
                case Archetype.Ironman: a.Ironman = true; amb.Kind = AmbitionKind.IronmanSelfMade; p.Patience = Bias(0.75f); a.Knowledge = R(0.4f, 0.9f); break;
                case Archetype.Explorer: amb.Kind = AmbitionKind.Explorer; p.Curiosity = Bias(0.85f); a.Likes["explore"] = R(0.7f, 1f); break;
                case Archetype.Fashionista: amb.Kind = AmbitionKind.Fashion; p.Spending = Bias(0.8f); break;
                case Archetype.Competitor: amb.Kind = AmbitionKind.TotalLevel; p.Competitiveness = Bias(0.85f); p.Efficiency = Bias(0.7f); break;
                case Archetype.Veteran: amb.Kind = _r.Chance(0.5) ? AmbitionKind.Wealth : AmbitionKind.TotalLevel; a.Knowledge = R(0.8f, 1f); p.Efficiency = Bias(0.75f); break;
                case Archetype.Hopper: amb.Kind = AmbitionKind.Explorer; p.Persistence = Bias(0.2f); p.Patience = Bias(0.25f); break;
            }
            if (arche == Archetype.Artisan) { a.Ambition = amb; Artisans.Shape(a, _r, id => _s.Db.Skills.ContainsKey(id)); }
            if (arche == Archetype.Pvper) { a.Ambition = amb; Pvpers.Shape(a, _r, id => _s.Db.Skills.ContainsKey(id)); }
            if (amb.Kind == AmbitionKind.MasterSkill && amb.Skill == null) amb.Skill = fav;   // (an artisan's is already one of their crafts)
            amb.Text = AmbitionText(amb);
            if (arche == Archetype.Pvper) amb.Text = "Become a feared fighter";
            a.Ambition = amb;
            if (arche != Archetype.Pvper) a.PreferredStyle = _r.Chance(0.7) ? CombatStyle.Melee : _r.Chance(0.5) ? CombatStyle.Ranged : CombatStyle.Magic;

            // voice
            var c = a.Chat;
            c.Talkativeness = Math.Min(1, p.Sociability * 0.7f + R(0, 0.35f));
            c.Lowercase = _r.Chance(0.45); c.Abbreviations = _r.Chance(0.35); c.TypoRate = _r.Chance(0.3) ? R(0.05f, 0.3f) : 0;
            c.Emotes = _r.Chance(0.3); c.Formal = !c.Lowercase && _r.Chance(0.3); c.Humor = R(); c.NoPunctuation = _r.Chance(0.4);
            c.ShortMessages = _r.Chance(0.3); c.Helpfulness = Math.Min(1, p.Generosity * 0.6f + p.Sociability * 0.3f + R(0, 0.2f));
            if (_r.Chance(0.12)) c.Talkativeness *= 0.2f; // the silent ones

            // look
            a.Look = new Appearance { BodyType = _r.Range(0, 3), SkinTone = _r.Range(0, 6), HairStyle = _r.Range(0, 7), HairColor = _r.Range(0, 9), ShirtColor = _r.Range(0, 12), PantsColor = _r.Range(0, 8), Height = R(0.93f, 1.07f) };

            // schedule
            BuildSchedule(a);
            foreach (var l in _s.Db.LocationList)
                if (l.Kind == LocationKind.Town || l.Kind == LocationKind.Bank || l.Kind == LocationKind.Shop || l.Kind == LocationKind.Station || l.Social || l.Spawn || l.Exchange && a.Knowledge > 0.1f || _r.Chance(a.Knowledge * 0.8f))
                    a.KnownLocations.Add(l.Id);
            return a;
        }

        void BuildSchedule(Adventurer a)
        {
            int sessions = 1; int baseLen = 75; int days = 0;
            switch (a.Archetype)
            {
                case Archetype.Grinder: case Archetype.Competitor: sessions = 2; baseLen = 240; break;
                case Archetype.Merchant: case Archetype.Veteran: sessions = 2; baseLen = 150; break;
                case Archetype.Casual: case Archetype.Beginner: baseLen = 90; sessions = _r.Chance(0.25) ? 2 : 1; break;
                default: baseLen = 130; sessions = _r.Chance(0.35) ? 2 : 1; break;
            }
            int center = _r.Chance(0.6) ? _r.Range(17 * 60, 22 * 60) : _r.Chance(0.5) ? _r.Range(8 * 60, 14 * 60) : _r.Range(0, 3 * 60); // evenings, daytime, night owls
            for (int d = 0; d < 7; d++) if (_r.Chance(a.Archetype == Archetype.Casual ? 0.55 : a.Archetype == Archetype.Grinder ? 0.95 : 0.75)) days |= 1 << d;
            if (days == 0) days = 1 << _r.Range(0, 7);
            for (int i = 0; i < sessions; i++)
            {
                int start = (center + i * _r.Range(180, 420)) % (24 * 60);
                a.Schedule.Add(new PlaySession { DayMask = days, StartMinute = start, LengthMinutes = (int)(baseLen * R(0.7f, 1.4f)) });
            }
        }

        string AmbitionText(Ambition am)
        {
            switch (am.Kind)
            {
                case AmbitionKind.MasterSkill: return "Reach 99 " + _s.Db.Skills[am.Skill].Name;
                case AmbitionKind.Wealth: return "Become the wealthiest adventurer";
                case AmbitionKind.CombatMastery: return "Reach maximum combat level";
                case AmbitionKind.AllQuests: return "Complete every quest";
                case AmbitionKind.Collector: return "Collect every rare drop";
                case AmbitionKind.MasterMerchant: return "Become a master merchant";
                case AmbitionKind.Helper: return "Help new adventurers and make friends";
                case AmbitionKind.Casual: return "Fish, chat and enjoy the realm";
                case AmbitionKind.Explorer: return "Discover every corner of the realm";
                case AmbitionKind.TotalLevel: return "Raise total level as high as possible";
                case AmbitionKind.Fashion: return "Own the finest cosmetic outfits";
                case AmbitionKind.IronmanSelfMade: return "Do everything alone as an Ironman";
                case AmbitionKind.Rival: return "Overtake a rival";
            }
            return "";
        }

        public const int StarterArrows = 40;

        /// <summary>Identical starting kit for every new adventurer, human or AI.</summary>
        public static void StarterKit(Simulation s, Adventurer a)
        {
            a.Skills.Xp[SkillIds.Constitution] = XpTable.XpForLevel(10);
            a.Hitpoints = 10;
            foreach (var id in new[] { "bronze_pickaxe", "bronze_axe", "small_net", "bronze_dagger", "training_bow" })
                if (s.Db.Items.ContainsKey(id)) a.Inv.Add(s.Db, id, 1);
            // like the dagger for melee and cheap runes for magic: a newcomer can start shooting without saving up for a bow
            if (s.Db.Items.ContainsKey("bronze_arrows")) a.Inv.Add(s.Db, "bronze_arrows", StarterArrows);
            if (s.Db.Items.ContainsKey("bread")) a.Inv.Add(s.Db, "bread", 2);
            a.Inv.Add(s.Db, "coins", GameRules.StartingCoins);
            s.CoinsCreated(GameRules.StartingCoins, "starting coins");
            var style = a.PreferredStyle;   // the starter dagger must not turn every archer and mage into a melee fighter
            if (a.Inv.Has("bronze_dagger")) GameRules.Equip(s, a, "bronze_dagger");
            a.PreferredStyle = style;
            a.Location = s.Db.SpawnLocation;
            a.KnownLocations.Add(s.Db.SpawnLocation);
        }
    }
}
