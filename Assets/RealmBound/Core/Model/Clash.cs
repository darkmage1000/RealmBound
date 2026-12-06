using System.Collections.Generic;

namespace RealmBound.Core.Model
{
    /// <summary>
    /// One fighter in a Banner Clash match. Match life points are kept apart from the adventurer's own:
    /// nobody dies, nothing is used up, and a knocked-out fighter is back on their feet after a short count.
    /// </summary>
    public class ClashFighter
    {
        public int Id, Team;
        public int Hp, MaxHp;
        public int Stance;                 // 0 away from both banners, 1 raiding the enemy banner, 2 guarding their own
        public long KoUntil, ReadyTick, NextAttackTick;
        public int Kos, Downs, Damage, BannerDamage, Points;
        public int Target = -1;            // a chosen foe (adventurer id), -1 = let the fighter pick
        public long AttackTick; public int AttackOn = -1, AttackDmg;   // the last swing: at whom (-1 the banner) and for how much
        public long HitTick; public int HitDmg;                         // the last hit taken
        public bool Out(long tick) => tick < KoUntil;
    }

    /// <summary>A Banner Clash match: two teams, two banners, one field. The first banner to fall loses.</summary>
    public class ClashMatch
    {
        public int Id, World;
        public long StartTick, EndTick;
        public int[] Banner = new int[2];
        public int BannerMax;
        public List<ClashFighter> Fighters = new List<ClashFighter>();
        public int Winner = -2;            // -2 still going, -1 a draw, else the winning team (0 or 1)
        public long OverTick;
        public string Result;
        public bool Over => Winner != -2;
    }

    /// <summary>The adventurers waiting at the field for the next match on one world.</summary>
    public class ClashQueue
    {
        public int World;
        public List<int> Ids = new List<int>();
        public long Since;
    }
}
