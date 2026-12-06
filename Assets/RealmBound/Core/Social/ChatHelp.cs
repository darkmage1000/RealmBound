using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Social
{
    public partial class ChatSystem
    {
        ChatMessage RecentTopic(Adventurer h, ChatChannel ch, int to, bool hunt)
        {
            return _s.State.Chat.LastOrDefault(m =>
                _s.Tick - m.Tick <= 5 * Simulation.TicksPerMinute &&
                (hunt ? m.SubjectMonster != null && m.From >= 0 : m.MapLocation != null && m.ReplyTo == h.Id) &&
                (ch == ChatChannel.Private
                    ? m.From == to && (m.Channel == ch && m.To == h.Id || hunt && m.Channel == ChatChannel.World && m.World == h.World)
                    : m.Channel == ch && m.World == h.World && (ch != ChatChannel.Local || m.Location == h.Location)
                      && (ch != ChatChannel.Party || m.Party == h.PartyId) && (ch != ChatChannel.Clan || m.Clan == h.ClanId)));
        }

        string NearestReachable(Adventurer h, IEnumerable<LocationDef> sites) =>
            Db.NearestOf(h.Location ?? Db.SpawnLocation, sites.Where(l => GameRules.LocationAccessible(Db, h, l.Id)).Select(l => l.Id));

        string RouteHint(Adventurer h, string loc)
        {
            var from = h.Location ?? Db.SpawnLocation;
            if (from == loc) return "You're already at " + Db.LocName(loc) + ".";
            var route = Db.Route(from, loc);
            if (route.Count > 2) return $"From {Db.LocName(from)}, head toward {Db.LocName(route[1])} first.";
            return $"Head from {Db.LocName(from)} to {Db.LocName(loc)}.";
        }

        // Look up the answer once, even in an empty world. Only real online adventurers speak as players.
        bool TryGuideAnswer(Intent it, Adventurer h, out string text, out string loc)
        {
            text = null;
            loc = null;
            if (it.Kind == IntentKind.ItemUse || it.Kind == IntentKind.Make)
            {
                var index = it.Kind == IntentKind.Make ? Db.RecipesProducing : Db.RecipesUsing;
                IEnumerable<RecipeDef> recipes = Array.Empty<RecipeDef>();
                if (it.Item != null && index.TryGetValue(it.Item, out var matches)) recipes = matches;
                if (it.Station != null) recipes = recipes.Where(r => r.Station == it.Station);
                var options = recipes.Select(r => (recipe: r, site: r.Station != "none" && Db.StationLocations.TryGetValue(r.Station, out var places) ? NearestReachable(h, places) : null))
                    .Where(x => x.site != null || x.recipe.Station == "none")
                    .OrderBy(x => x.recipe.Level > h.Skills.Level(x.recipe.Skill))
                    .ThenBy(x => x.recipe.Level).ThenBy(x => x.recipe.Inputs.Count)
                    .ThenBy(x => x.site == null ? 0 : Db.Distance(h.Location ?? Db.SpawnLocation, x.site)).FirstOrDefault();
                var r = options.recipe;
                if (r == null)
                {
                    if (it.Item != null && Db.Items.TryGetValue(it.Item, out var item))
                        text = it.Kind == IntentKind.Make ? $"There's no crafting recipe for {item.Name}. Try asking where to get it." : item.Examine;
                    return !string.IsNullOrEmpty(text);
                }
                loc = options.site;
                string ingredients = string.Join(" and ", r.Inputs.Select(i => $"{i.Qty} {Item(i.Item).ToLowerInvariant()}"));
                string where = loc == null ? "anywhere" : $"at the {r.Station.Replace('_', ' ')} in {Db.LocName(loc)}";
                if (r.Outputs.Count == 0) text = $"Use {ingredients} for {r.Name} {where}.";
                else
                {
                    string output = string.Join(" and ", r.Outputs.Select(o => $"{o.Qty} {Item(o.Item).ToLowerInvariant()}"));
                    text = $"You can turn {ingredients} into {output} {where}.";
                }
                text += $" Needs {Skill(r.Skill)} {r.Level}" + (r.Tool != null ? $" and a {Item(r.Tool)}" : "") + ".";
                return true;
            }
            if (it.Kind == IntentKind.Advice && it.Skill != null)
            {
                loc = BestSpotFor(it.Skill, h, 1, out var how);
                if (how != null) text = $"{Skill(it.Skill)} {h.Skills.Level(it.Skill)}? Try {how}" + (loc != null ? $" at {Db.LocName(loc)}." : ". You can do that anywhere.");
                return text != null;
            }
            if (it.Kind != IntentKind.Directions) return false;
            loc = it.Location;
            string method = null;
            if (loc == null && it.Station != null && Db.StationLocations.TryGetValue(it.Station, out var stations))
            {
                loc = NearestReachable(h, stations);
                method = $"The {it.Station.Replace('_', ' ')}";
            }
            else if (loc == null && it.Item != null)
            {
                if (Db.NodesProducing.TryGetValue(it.Item, out var nodes))
                {
                    var sources = nodes.Where(n => Db.NodeLocations.ContainsKey(n.Id))
                        .Select(n => (node: n, site: NearestReachable(h, Db.NodeLocations[n.Id]))).Where(x => x.site != null)
                        .OrderBy(x => x.node.Level > h.Skills.Level(x.node.Skill)).ThenBy(x => Db.Distance(h.Location ?? Db.SpawnLocation, x.site)).ToList();
                    if (sources.Count > 0)
                    {
                        var source = sources[0];
                        loc = source.site;
                        method = $"{source.node.Name} ({Skill(source.node.Skill)} {source.node.Level})";
                    }
                }
                if (loc == null) loc = WhereToGet(it.Item, out method);
            }
            else if (loc == null && it.Monster != null && Db.MonsterLocations.TryGetValue(it.Monster, out var lairs)) loc = NearestReachable(h, lairs);
            else if (loc == null && it.Skill != null) loc = BestSpotFor(it.Skill, h, 1, out method);
            if (loc != null)
            {
                text = (string.IsNullOrEmpty(method) ? Db.LocName(loc) : $"{method} — {Db.LocName(loc)}") + ". " + RouteHint(h, loc);
                if (!GameRules.LocationAccessible(Db, h, loc)) text += $" Requires {Db.Quests[Db.Locations[loc].RequiresQuest].Name}.";
                else if (!GameRules.HasKey(Db, h, loc)) text += $" You'll need a {Db.ItemName(Db.Locations[loc].KeyItem)} from the warden there.";
            }
            else if (!string.IsNullOrEmpty(method)) text = method + ". You can do that anywhere.";
            return text != null;
        }

        readonly Dictionary<int, string> _lastStory = new Dictionary<int, string>();

        string Story(Adventurer a, out string monster)
        {
            monster = null;
            var memories = a.History.Skip(Math.Max(0, a.History.Count - 5)).Select(m => m.Text).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
            if (memories.Count == 0)
                return a.Current != null ? $"Ask me again after this one. Today's plan is {a.Current.Describe(Db)}." : $"Quiet day for me in {Db.LocName(a.Location ?? Db.SpawnLocation)}. What's happening your way?";
            if (memories.Count > 1 && _lastStory.TryGetValue(a.Id, out var previous)) memories.Remove(previous);
            var entry = _s.Rng.Pick(memories);
            _lastStory[a.Id] = entry;
            if (entry.StartsWith("Rare drop: ") || entry.StartsWith("Died to "))
                monster = Db.Monsters.Values.FirstOrDefault(m => entry.EndsWith(" to " + m.Name) || entry.Contains(" from " + m.Name + " (kc "))?.Id;
            if (entry.StartsWith("Died to ")) return entry.Substring(8) + (a.Chat.Humor > 0.45f ? " sent me on a very fast trip home. Next time I'm packing lunch." : " got me last time. That fight is still on my mind.");
            if (entry.StartsWith("Rare drop: ")) return "Best line in my loot log? " + entry.Substring(11) + ".";
            if (entry.StartsWith("Started a rivalry with ")) return "I've got a score to settle with " + entry.Substring(23) + ".";
            return (a.Chat.Humor > 0.6f ? "A page from my extremely distinguished career: " : a.P.Competitiveness > 0.6f ? "One for my record book: " : "Here's one from my journal: ") + entry + ".";
        }
    }
}
