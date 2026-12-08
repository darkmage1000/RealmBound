using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Core.Model;
using RealmBound.Core.Sim;

namespace RealmBound.Core.Social
{
    /// <summary>
    /// What the optional chat model may know when it voices an adventurer: who they are, what's true about them right
    /// now, and the conversation so far. The model can use any of it to write the line in their own voice; the guard
    /// (<see cref="ChatRewriteCheck.AcceptVoiced"/>) rejects any name or number that isn't in here, so nothing gets made up.
    /// </summary>
    public class VoiceBrief
    {
        public string Name, Persona;
        public List<string> Facts = new List<string>();
        public List<string> Chat = new List<string>();      // "Name: text", oldest first, the line being voiced not included
        public string Listener;                              // who they're talking to (null: nearby chat)
        public List<string> RecentOwn = new List<string>();  // what they said lately (not to be repeated)

        /// <summary>Everything the reply may draw names and numbers from.</summary>
        public string Grounds => string.Join("\n", new[] { Persona }.Concat(Facts).Concat(Chat));
    }

    public partial class ChatSystem
    {
        /// <summary>What they're doing right now, in a few words ("mining iron rocks at Gullcliff Quarry").</summary>
        public string Doing(Adventurer a) => DescribeAction(a);

        /// <summary>The brief for voicing a line <paramref name="a"/> says (to <paramref name="listener"/>, if it's meant for them).</summary>
        public VoiceBrief Brief(Adventurer a, Adventurer listener, ChatMessage line)
        {
            var b = new VoiceBrief { Name = a.Name, Persona = Persona(a), Listener = listener?.Name };
            var f = b.Facts;
            f.Add($"{a.Name} is combat level {a.CombatLevel}, total level {a.Skills.Total(Db.Skills.Keys)}, at {Db.LocName(a.Location ?? Db.SpawnLocation)}.");
            if (a.Action.Kind != ActionKind.None) f.Add($"Doing right now: {DescribeAction(a)}.");
            if (a.Current != null || listener != null && a.PartyId > 0 && a.PartyId == listener.PartyId) f.Add($"Working on: {GoalTalk(a, listener)}.");
            var best = Db.SkillList.Where(s => s.Id != SkillIds.Constitution).OrderByDescending(s => a.Skills.Level(s.Id)).Take(3).ToList();
            f.Add("Best skills: " + string.Join(", ", best.Select(s => $"{s.Name} {a.Skills.Level(s.Id)}")) + ".");
            var recent = a.History.LastOrDefault(m => _s.Tick - m.Tick < Simulation.TicksPerDay);
            if (recent != null) f.Add($"Lately: {recent.Text}.");
            if (listener != null)
            {
                var rel = a.Rel(listener.Id);
                string who = a.PartyId > 0 && a.PartyId == listener.PartyId ? "in your party" : rel.Friend ? "a friend" : rel.Rival ? "a rival" : rel.Interactions > 3 ? "someone you've chatted with before" : "someone you don't know well";
                f.Add($"{listener.Name} is {who}, combat level {listener.CombatLevel}.");
                var mem = rel.Memories.LastOrDefault();
                if (mem != null) f.Add($"You and {listener.Name} once {mem.Text}.");
                // the skill the conversation is about: both levels, so a comparison is true
                var said = _s.State.Chat.Where(m => m.From == listener.Id).ToList().TakeLast(2).Select(m => m.Text);
                foreach (var sk in said.Select(t => Parse(t).Skill).Where(s => s != null).Distinct().Take(2))
                    f.Add($"{Skill(sk)}: {a.Name} {a.Skills.Level(sk)}, {listener.Name} {listener.Skills.Level(sk)}.");
                // the conversation so far between the two of them
                b.Chat = _s.State.Chat.Where(m => m != line && (m.From == listener.Id && (m.To == a.Id || m.To < 0 && m.Channel != ChatChannel.World && m.Channel != ChatChannel.Help)
                                                                || m.From == a.Id && (m.To == listener.Id || m.ReplyTo == listener.Id)))
                    .ToList().TakeLast(6).Select(m => $"{m.FromName}: {m.Text}").ToList();
            }
            b.RecentOwn = _s.State.Chat.Where(m => m.From == a.Id && m != line).ToList().TakeLast(6).Select(m => m.Text).ToList();
            return b;
        }

        /// <summary>A few words on how they come across and how they type, for the chat model.</summary>
        public string Persona(Adventurer a)
        {
            var bits = new List<string>();
            var c = a.Chat; var p = a.P;
            if (p.Sociability > 0.7f) bits.Add("chatty and friendly");
            else if (p.Sociability < 0.3f) bits.Add("quiet, says little");
            if (c.Humor > 0.6f) bits.Add("jokes a lot");
            if (p.Competitiveness > 0.7f) bits.Add("competitive, likes to brag");
            if (p.FrustrationTolerance < 0.3f) bits.Add("easily annoyed");
            if (p.Generosity > 0.7f) bits.Add("generous");
            if (p.Curiosity > 0.7f) bits.Add("curious");
            if (p.Patience > 0.75f) bits.Add("patient and calm");
            if (a.Frustration > 0.5f) bits.Add("fed up today");
            if (bits.Count == 0) bits.Add("relaxed");
            string typing = c.Formal ? "writes in polite full sentences" : c.Lowercase || c.Abbreviations ? "types in lowercase with gamer slang" : c.ShortMessages ? "keeps messages very short" : "types casually";
            if (c.Emotes) typing += ", uses :) and xD";
            if (c.NoPunctuation) typing += ", skips punctuation";
            string dream = a.Ambition == null ? null : a.Ambition.Kind switch
            {
                AmbitionKind.MasterSkill => $"dreams of maxing {Skill(a.Ambition.Skill)}",
                AmbitionKind.Wealth => "wants to get rich",
                AmbitionKind.CombatMastery => "wants to be a top fighter",
                AmbitionKind.AllQuests => "wants to finish every quest",
                AmbitionKind.Collector => "hunts rare drops",
                AmbitionKind.MasterMerchant => "loves trading",
                AmbitionKind.Helper => "likes helping newer players",
                AmbitionKind.Casual => "plays to relax",
                AmbitionKind.Explorer => "loves exploring",
                AmbitionKind.Fashion => "cares about looking good",
                _ => null,
            };
            return string.Join(", ", bits) + "; " + typing + (dream != null ? "; " + dream : "");
        }
    }
}
