using System.Collections.Generic;
using RealmBound.Core.Content;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// Halls below ground (<see cref="LocationDef.Underground"/>), like Runestone Deep under Highcrown. The location's X/Z is
    /// the stairwell on the surface (its <see cref="Center"/>, so routes, the map and travel all go there); the hall itself is
    /// built well east of the overworld (as dungeons are), its rocks and benches laid out around <see cref="Below"/>.
    /// </summary>
    public partial class WorldLayout
    {
        /// <summary>The centre of each hall below ground, by location id.</summary>
        public readonly Dictionary<string, Vector3> Below = new Dictionary<string, Vector3>();
        public const float HallHalf = 15f;
        const float BelowX = 1260f;

        void PlanBelow()
        {
            int i = 0;
            foreach (var l in Db.LocationList)
                if (l.Underground) Below[l.Id] = new Vector3(BelowX, 0, -200 + 120 * i++);
        }

        /// <summary>The hall below ground this point is in (null on the surface).</summary>
        public string BelowAt(float x, float z)
        {
            if (x < BelowX - HallHalf - 8 || Below.Count == 0) return null;
            foreach (var kv in Below)
                if (Mathf.Abs(x - kv.Value.x) <= HallHalf + 6 && Mathf.Abs(z - kv.Value.z) <= HallHalf + 6) return kv.Key;
            return null;
        }
        public string BelowAt(Vector3 p) => BelowAt(p.x, p.z);

        /// <summary>Where a position shows on the map: someone below ground is at the top of the stairs.</summary>
        public Vector3 Surface(Vector3 p)
        {
            var b = BelowAt(p);
            return b == null ? p : Center(b);
        }

        /// <summary>The foot of the stairs in a hall (where you arrive going down), and the spot beside the stairwell up top.</summary>
        public Vector3 StairsFoot(string loc) => Below[loc] + new Vector3(0, 0, -HallHalf + 4.2f);
        public Vector3 StairsTop(string loc) => Center(loc) + new Vector3(0, 0, -4.2f);

        /// <summary>Rocks along the walls, the bank chest and any benches in the middle.</summary>
        void PlaceBelow(LocationDef l)
        {
            var o = Below[l.Id];
            int total = 0; foreach (var np in l.Nodes) total += np.Count;
            int k = 0;
            foreach (var np in l.Nodes)
                for (int i = 0; i < np.Count; i++, k++)
                {
                    // a horseshoe around the hall, open toward the stairs
                    float a = Mathf.Lerp(-140f, 140f, total <= 1 ? 0.5f : k / (float)(total - 1)) * Mathf.Deg2Rad;
                    float r = HallHalf - 3.2f - (k % 2) * 2.2f;
                    _nodePos[Key(l.Id, np.Node, i)] = o + new Vector3(Mathf.Sin(a) * r, 0, Mathf.Cos(a) * r);
                }
            // whatever lives down here (giants in their hold) stands in rows across the far end, clear of the stairs
            int mtotal = 0; foreach (var mp in l.Monsters) mtotal += mp.Count;
            int cols = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(mtotal * 1.5f))), m = 0;
            foreach (var mp in l.Monsters)
                for (int i = 0; i < mp.Count; i++, m++)
                {
                    int row = m / cols, col = m % cols;
                    float x = Mathf.Lerp(-HallHalf + 4f, HallHalf - 4f, cols <= 1 ? 0.5f : col / (float)(cols - 1)) + (row % 2) * 1.6f;
                    float z = HallHalf - 4.5f - row * 5.5f;
                    _monsterPos[Key(l.Id, mp.Monster, i)] = o + new Vector3(x, 0, z);
                }
            int si = 0;
            foreach (var st in l.Stations) { _stationPos[l.Id + "|" + st] = o + new Vector3(-4f + si * 3.2f, 0, -2f); si++; }
            int ni = 0;   // whoever keeps the place stands by the stairwell up top
            foreach (var npc in l.Npcs) { _npcPos[npc.Id] = Ground(l.X + 3.2f + ni * 1.8f, l.Z - 1.5f); ni++; }
        }

        Vector3 BelowIdle(string loc, System.Random r)
        {
            var o = Below[loc];
            return o + new Vector3(((float)r.NextDouble() * 2 - 1) * (HallHalf - 6), 0, ((float)r.NextDouble() * 2 - 1) * (HallHalf - 7));
        }
    }
}
