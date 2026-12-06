using System.Collections.Generic;

namespace RealmBound.Core.Model
{
    /// <summary>A party of up to five adventurers playing together (raids need one). The human and the AI form them the same way.</summary>
    public class Party
    {
        public const int MaxSize = 5;
        public int Id;
        public int Leader;
        public List<int> Members = new List<int>();
        public long CreatedTick;
        /// <summary>What the leader has in mind ("raid:location", or "" for just adventuring together).</summary>
        public string Purpose = "";
    }

    public class PartyInvite
    {
        public int Party;
        public int From, To;
        public long ExpiresTick;
    }

    public enum ClanRank { Recruit, Member, Officer, Leader }

    public class ClanMember
    {
        public int Id;
        public ClanRank Rank;
        public long JoinedTick;
    }

    /// <summary>A clan: a named group with ranks and its own chat. Clan XP is the XP its members earn while they belong.</summary>
    public class Clan
    {
        public const int MaxSize = 60;
        public int Id;
        public string Name = "";
        public string Motto = "";
        public int Founder;
        public long CreatedTick;
        public List<ClanMember> Members = new List<ClanMember>();
        public double Xp;
        public int RaidKills, PvpKills;
        /// <summary>Lowest total level a recruit needs (0 = anyone).</summary>
        public int MinTotal;
        /// <summary>The clan's hall in the Banner Halls (0 = not built yet), and what members have given toward the next stage.</summary>
        public int HallTier;
        public long Coffers;
        public Dictionary<string, int> Stock = new Dictionary<string, int>();
    }
}
