using System.Linq;
using RealmBound.Core.Content;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// Monster grounds that have no hand-made dressing of their own get one from what lives there, so a place looks like
    /// its monsters belong to it: outlaws in a camp of tents round a fire (a stockade where a captain holds it),
    /// marsh folk in stilt huts among the reeds, the dead among graves and standing stones, trolls and brutes at a cave
    /// mouth with their kills piled outside, beasts at a rocky den, wading birds among reeds and nests.
    /// The props sit at the edge of the ground, clear of where the monsters stand and of the road through it.
    /// </summary>
    public partial class WorldBuilder
    {
        enum LairTheme { None, Outlaws, Marsh, Dead, Brutes, Beasts, Birds, Goblins, Wallow }

        LairTheme ThemeOf(LocationDef l)
        {
            // farm animals and other harmless critters don't make a place a lair
            var mons = l.Monsters.Where(m => _db.Monsters.ContainsKey(m.Monster)).Select(m => _db.Monsters[m.Monster]).Where(m => ContentDb.CombatLevelOf(m) >= 6).ToList();
            if (mons.Count == 0) return LairTheme.None;
            bool Any(params string[] words) => mons.Any(m => words.Any(w => m.Id.Contains(w)));
            if (Any("mirefolk")) return LairTheme.Marsh;
            if (Any("goblin", "mudtooth", "warboss")) return LairTheme.Goblins;
            if (mons.Any(m => m.Model == "outlaw") || Any("bandit", "brigand", "raider", "deserter", "sellsword", "wrecker", "footpad", "highwayman")) return LairTheme.Outlaws;
            if (Any("ghast", "wight", "wraith", "skeleton", "shade", "ghoul", "warden")) return LairTheme.Dead;
            if (mons.Any(m => m.Model == "bird") || Any("toad")) return LairTheme.Birds;
            if (mons.All(m => m.Id.Contains("boar"))) return LairTheme.Wallow;
            if (mons.Any(m => m.Model == "humanoid" && m.Scale >= 1.4f) || Any("troll", "snowmaw", "ogre", "brute", "giant")) return LairTheme.Brutes;
            if (mons.Any(m => m.Model == "quadruped" || CreatureRig.Shapes.Contains(m.Model))) return LairTheme.Beasts;
            return LairTheme.None;
        }

        void DressLair(LocationDef l, Transform g, MeshBuilder mb, System.Random r, Vector3 c)
        {
            var theme = ThemeOf(l);
            if (theme == LairTheme.None) return;
            bool small = l.Kind == LocationKind.Mine || l.Radius < 10;   // a guarded seam: just the guards' fire and a tent or two
            bool snowy = l.Region == "rimefell";
            Vector3 Edge(float minR, float maxR)
            {
                for (int i = 0; i < 24; i++)
                {
                    float a = (float)r.NextDouble() * Mathf.PI * 2, d = minR + (float)r.NextDouble() * (maxR - minR);
                    var p = new Vector3(l.X + Mathf.Cos(a) * d, 0, l.Z + Mathf.Sin(a) * d);
                    if (!_L.IsWater(p.x, p.z) && RoadDist(p.x, p.z) > 3.5f && !NearStation(p)) return _L.Ground(p.x, p.z);
                }
                return Vector3.positiveInfinity;
            }
            bool At(Vector3 p, float yaw = 0)
            {
                if (float.IsInfinity(p.x)) return false;
                mb.M = Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one);
                return true;
            }
            float Facing(Vector3 p) { var d = c - p; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
            Vector3 Fire(Vector3 p)
            {
                if (float.IsInfinity(p.x)) return p;
                mb.M = Matrix4x4.TRS(p, Quaternion.identity, Vector3.one); Props.Campfire(mb); AddFire(g, p);
                return p;
            }
            float rim = l.Radius, outR = l.Radius + 7f;

            switch (theme)
            {
                case LairTheme.Outlaws:
                    if (!small)
                    {
                        bool held = l.Monsters.Any(m => m.Count == 1);   // a captain, chief or thane holds it: a stockade round the camp
                        string colour = l.Region == "rimefell" ? "#5a6470" : l.Region == "sunfall" ? "#7a5a3a" : "#5a4a3a";
                        BuildEnemyCamp(l, g, mb, r, c, colour, held);
                        break;
                    }
                    Fire(Edge(rim * 0.6f, rim + 3));
                    for (int i = 0; i < 2; i++) { var p = Edge(rim * 0.7f, rim + 4); if (At(p, Facing(p))) Props.Tent(mb, MeshKit.Vary(MeshKit.Hex("#5a4a3a"), r, 0.2f)); }
                    { var p = Edge(rim * 0.6f, rim + 3); if (At(p, r.Next(360))) { mb.Box(new Vector3(0, 0.45f, 0), new Vector3(0.9f, 0.9f, 0.9f), RealmProps.Plank); } }
                    break;

                case LairTheme.Goblins:
                    for (int i = 0; i < 4; i++) { var p = Edge(rim * 0.8f, outR); if (At(p, Facing(p))) RealmProps.Hut(mb, 600 + i); }
                    for (int i = 0; i < 3; i++) { if (At(Edge(rim * 0.6f, rim + 3))) RealmProps.Totem(mb, 610 + i); }
                    Fire(Edge(rim * 0.5f, rim));
                    break;

                case LairTheme.Marsh:
                    for (int i = 0; i < 5; i++)
                    {
                        var p = Edge(rim * 0.8f, outR);
                        if (!At(p, Facing(p))) continue;
                        // a hut up on stilts out of the wet
                        for (int k = 0; k < 4; k++) mb.Box(new Vector3(k % 2 == 0 ? -1.1f : 1.1f, 0.6f, k < 2 ? -1.1f : 1.1f), new Vector3(0.18f, 1.6f, 0.18f), RealmProps.DarkWood);
                        mb.M = mb.M * Matrix4x4.Translate(new Vector3(0, 1.2f, 0)); RealmProps.Hut(mb, 620 + i);
                    }
                    for (int i = 0; i < 10; i++) { if (At(Edge(rim * 0.5f, outR + 3))) RealmProps.Reeds(mb, 630 + i); }
                    for (int i = 0; i < 2; i++) { if (At(Edge(rim * 0.6f, rim + 2))) RealmProps.Totem(mb, 640 + i); }
                    break;

                case LairTheme.Dead:
                    for (int i = 0; i < 9; i++) { if (At(Edge(rim * 0.7f, outR), r.Next(360))) Props.Grave(mb, 650 + i); }
                    for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3 + 0.3f; At(_L.Ground(l.X + Mathf.Cos(a) * (rim + 4), l.Z + Mathf.Sin(a) * (rim + 4))); if (RoadDist(mb.M.m03, mb.M.m23) > 3.5f) Props.StandingStone(mb, 660 + i); }
                    for (int i = 0; i < 4; i++) { if (At(Edge(rim + 2, outR + 4), r.Next(360))) Props.Tree(mb, "dead", 670 + i); }
                    { if (At(Edge(rim, outR), r.Next(360))) Props.Mound(mb, 3.5f); }
                    break;

                case LairTheme.Brutes:
                {
                    var mouth = Edge(rim + 1, rim + 4);
                    if (At(mouth, Facing(mouth))) Props.CaveMouth(mb);
                    var stone = snowy ? MeshKit.Hex("#c8d4dc") : Props.Stone;
                    for (int i = 0; i < 7; i++) { if (At(Edge(rim * 0.8f, outR + 2))) Props.Rock(mb, stone, 680 + i, true, 1.8f + (float)r.NextDouble() * 1.4f); }
                    for (int i = 0; i < 4; i++) { if (At(Edge(rim * 0.6f, rim + 2), r.Next(360))) BonePile(mb, r, 1.2f + (float)r.NextDouble() * 0.6f); }
                    break;
                }

                case LairTheme.Beasts:
                {
                    var stone = snowy ? MeshKit.Hex("#c8d4dc") : l.Region == "emberreach" ? MeshKit.Hex("#3a3430") : Props.Stone;
                    // a rocky den at the edge: a ring of boulders round a hollow, bones scattered about
                    var den = Edge(rim, rim + 4);
                    if (!float.IsInfinity(den.x))
                    {
                        for (int i = 0; i < 6; i++)
                        {
                            float a = i * Mathf.PI / 3 + 0.5f;
                            if (i == 0) continue;   // the way in
                            var face = new Vector3(c.x - den.x, 0, c.z - den.z).normalized;
                            float baseA = Mathf.Atan2(face.z, face.x);
                            var p = _L.Ground(den.x + Mathf.Cos(baseA + a) * 2.6f, den.z + Mathf.Sin(baseA + a) * 2.6f);
                            At(p, r.Next(360)); Props.Rock(mb, stone, 700 + i, true, 1.5f + (float)r.NextDouble());
                        }
                        At(den, r.Next(360)); BonePile(mb, r, 1.1f);
                    }
                    for (int i = 0; i < 3; i++) { if (At(Edge(rim * 0.6f, outR), r.Next(360))) BonePile(mb, r, 0.8f + (float)r.NextDouble() * 0.5f); }
                    if (l.Kind == LocationKind.Hunting) for (int i = 0; i < 4; i++) { if (At(Edge(rim, outR + 2))) Props.Rock(mb, stone, 720 + i, true, 1.4f + (float)r.NextDouble()); }
                    break;
                }

                case LairTheme.Birds:
                    for (int i = 0; i < 12; i++) { if (At(Edge(rim * 0.4f, outR + 2))) RealmProps.Reeds(mb, 740 + i); }
                    for (int i = 0; i < 5 && l.Monsters.Any(m => _db.Monsters.TryGetValue(m.Monster, out var md) && md.Model == "bird"); i++)
                    {
                        if (!At(Edge(rim * 0.6f, outR), r.Next(360))) continue;   // a nest of sticks with an egg or two
                        mb.Cylinder(Vector3.zero, 0.9f, 1.1f, 0.35f, 10, MeshKit.Hex("#7a6040"), true, MeshKit.Hex("#5a4630"));
                        mb.Box(new Vector3(0.15f, 0.45f, 0), new Vector3(0.22f, 0.28f, 0.22f), MeshKit.Hex("#e8e0c8"));
                    }
                    break;

                case LairTheme.Wallow:
                    // boars: churned mud wallows, a fallen log or two, rooted-up ground
                    for (int i = 0; i < 4; i++)
                    {
                        if (!At(Edge(rim * 0.5f, rim + 3), r.Next(360))) continue;
                        float rad = 1.4f + (float)r.NextDouble() * 1.2f;
                        mb.Cylinder(new Vector3(0, 0.02f, 0), rad, rad, 0.06f, 12, MeshKit.Hex("#4a3624"), true, MeshKit.Hex("#3e2e1e"));
                    }
                    for (int i = 0; i < 3; i++)
                    {
                        if (!At(Edge(rim * 0.7f, outR), r.Next(360))) continue;
                        mb.M = mb.M * Matrix4x4.TRS(new Vector3(0, 0.35f, 0), Quaternion.Euler(0, 0, 90), Vector3.one);
                        mb.Cylinder(new Vector3(0, -1.6f, 0), 0.35f, 0.3f, 3.2f, 8, MeshKit.Hex("#6a5034"));
                    }
                    break;
            }
        }
    }
}
