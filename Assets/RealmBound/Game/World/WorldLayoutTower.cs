using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>
    /// The Azure Spire as a building you walk up: an octagonal tower with three floors joined by ramps.
    /// Local frame: origin at the ground-floor centre (top of the plinth), +z towards the door (and the bridge).
    /// Floor 0 is the altar hall (the landmark itself), floor 1 and floor 2 are the locations whose
    /// <see cref="LocationDef.Inside"/> names the landmark. The sanctum door stands near the top of the second ramp.
    /// </summary>
    public class SpireTower
    {
        public string Loc;
        public readonly string[] FloorLocs = new string[3];
        public Vector3 Base;
        public float Yaw;
        public Quaternion Rot;
        public const float Apothem = 7f, Wall = 0.4f, DoorWidth = 2.4f, DoorHeight = 2.7f, TopY = 12.9f;
        public static readonly float[] FloorY = { 0f, 4.2f, 8.4f };
        public float Inner => Apothem - Wall;

        public struct Ramp { public Vector3 A, B; public float Width; }
        /// <summary>0: ground → halls (along the back wall), 1: halls → sanctum (along the right wall), 2: the step up from the islet to the door.</summary>
        public readonly Ramp[] Ramps = new Ramp[3];
        /// <summary>Openings cut in a floor for the ramp coming up from below (local x/z).</summary>
        public static readonly Rect[] Holes = { Rect.zero, Rect.MinMaxRect(-2.8f, -5.8f, 3.9f, -3.8f), Rect.MinMaxRect(3.8f, -2.6f, 5.8f, 3.6f) };
        public const float DoorT = 0.7f;

        public Vector3 W(Vector3 local) => Base + Rot * local;
        public Vector3 W(float x, float y, float z) => W(new Vector3(x, y, z));
        public Vector3 ToLocal(Vector3 world) => Quaternion.Inverse(Rot) * (world - Base);
        public static bool InOct(float x, float z, float a) => Mathf.Abs(x) <= a && Mathf.Abs(z) <= a && Mathf.Abs(x) + Mathf.Abs(z) <= a * 1.41421f;
        public bool InFootprint(Vector3 w, float margin = 0) { var p = ToLocal(w); return InOct(p.x, p.z, Apothem + margin); }

        /// <summary>Which floor someone at this height is on (a ramp counts as the floor below until near the top).</summary>
        public int FloorAt(Vector3 w)
        {
            float y = w.y - Base.y;
            return y > FloorY[2] - 1.0f ? 2 : y > FloorY[1] - 1.0f ? 1 : 0;
        }

        public Vector3 SanctumDoor => W(Vector3.Lerp(Ramps[1].A, Ramps[1].B, DoorT));
        /// <summary>Where someone turned back at the sanctum door ends up: halfway down the ramp.</summary>
        public Vector3 BelowDoor => W(Vector3.Lerp(Ramps[1].A, Ramps[1].B, 0.45f));
        public Vector3 DoorOutside => W(0, Ramps[2].A.y, Apothem + 3.2f);
        public bool InSanctum(Vector3 w) => InFootprint(w, -0.2f) && w.y - Base.y > FloorY[2] - 1.0f;

        float RampHeight(Ramp r, Vector3 p, out bool on)
        {
            var a = new Vector2(r.A.x, r.A.z); var b = new Vector2(r.B.x, r.B.z); var q = new Vector2(p.x, p.z);
            var ab = b - a; float len = ab.magnitude; var dir = ab / len;
            float t = Vector2.Dot(q - a, dir) / len;
            float side = Mathf.Abs(dir.x * (q - a).y - dir.y * (q - a).x);
            on = t >= -0.02f && t <= 1.02f && side <= r.Width / 2 + 0.1f;
            return Mathf.Lerp(r.A.y, r.B.y, Mathf.Clamp01(t));
        }

        /// <summary>The surface someone standing here walks on: the floor, ramp or plinth nearest the height they come from (null outside).</summary>
        public float? StandHeight(Vector3 w, float hintY)
        {
            var p = ToLocal(w); float hint = hintY - Base.y;
            float best = 0; float bestD = float.MaxValue; bool any = false;
            void Try(float h) { float d = Mathf.Abs(h - hint); if (d < bestD) { bestD = d; best = h; any = true; } }
            bool inside = InOct(p.x, p.z, Apothem + 0.05f);
            for (int k = 0; k < 3; k++)
            {
                if (!inside || k > 0 && !InOct(p.x, p.z, Inner)) continue;
                if (k > 0 && Holes[k].Contains(new Vector2(p.x, p.z))) continue;
                Try(FloorY[k]);
            }
            for (int i = 0; i < Ramps.Length; i++) { float h = RampHeight(Ramps[i], p, out bool on); if (on) Try(h); }
            return any ? Base.y + best : (float?)null;
        }

        /// <summary>A random spot to stand on one floor, clear of the ramps and walls.</summary>
        public Vector3 SpotOn(int floor, System.Random r)
        {
            for (int tries = 0; tries < 20; tries++)
            {
                float x = Mathf.Lerp(-3.6f, 3.0f, (float)r.NextDouble()), z = Mathf.Lerp(-3.0f, floor == 0 ? 4.6f : 2.8f, (float)r.NextDouble());
                if (floor < 2 && Holes[floor + 1].Contains(new Vector2(x, z))) continue;
                return W(x, FloorY[floor], z);
            }
            return W(0, FloorY[floor], 1f);
        }

        // ---- navigation ----
        public struct NavBox { public Vector3 Center; public Quaternion Rot; public Vector3 Size; }
        /// <summary>Walkable surfaces (floor slabs, ramps) and the corners outside the octagon that must stay unwalkable.</summary>
        public readonly List<NavBox> Walkable = new List<NavBox>(), Blocked = new List<NavBox>();

        public void PlanNav()
        {
            Walkable.Clear(); Blocked.Clear();
            float a = Inner;
            for (int k = 0; k < 3; k++)
            {
                var pieces = new List<Rect>();
                var sq = Rect.MinMaxRect(-a, -a, a, a);
                if (k == 0) { float o = Apothem; pieces.Add(Rect.MinMaxRect(-o, -o, o, o)); }
                else
                {
                    var h = Holes[k];
                    pieces.Add(Rect.MinMaxRect(sq.xMin, sq.yMin, h.xMin, sq.yMax));
                    pieces.Add(Rect.MinMaxRect(h.xMax, sq.yMin, sq.xMax, sq.yMax));
                    pieces.Add(Rect.MinMaxRect(Mathf.Max(h.xMin, sq.xMin), sq.yMin, Mathf.Min(h.xMax, sq.xMax), h.yMin));
                    pieces.Add(Rect.MinMaxRect(Mathf.Max(h.xMin, sq.xMin), h.yMax, Mathf.Min(h.xMax, sq.xMax), sq.yMax));
                }
                foreach (var pc in pieces)
                {
                    if (pc.width < 0.2f || pc.height < 0.2f) continue;
                    Walkable.Add(new NavBox { Center = W(pc.center.x, FloorY[k] - 0.15f, pc.center.y), Rot = Rot, Size = new Vector3(pc.width, 0.3f, pc.height) });
                }
            }
            foreach (var r in Ramps)
            {
                var d = r.B - r.A; var mid = (r.A + r.B) / 2;
                var rot = Rot * Quaternion.LookRotation(d.normalized, Vector3.up);
                Walkable.Add(new NavBox { Center = W(mid) - rot * Vector3.up * 0.15f, Rot = rot, Size = new Vector3(r.Width, 0.3f, d.magnitude + 0.3f) });
            }
            // the octagon's corners: the square floor slabs poke out past the diagonal walls there
            for (int i = 0; i < 4; i++)
            {
                float ang = 45f + i * 90f;
                var n = Quaternion.Euler(0, ang, 0) * Vector3.forward;
                Blocked.Add(new NavBox { Center = W(n * (Apothem + 2.5f) + Vector3.up * 6f), Rot = Rot * Quaternion.Euler(0, ang, 0), Size = new Vector3(8f, 16f, 5f) });
            }
        }
    }

    public partial class WorldLayout
    {
        /// <summary>The walk-in Azure Spire (null if the content has no stacked floors).</summary>
        public SpireTower Tower;

        static bool IsUpperFloor(LocationDef l) => !string.IsNullOrEmpty(l.Inside);

        void PlanTower()
        {
            var floors = Db.LocationList.Where(IsUpperFloor).ToList();
            if (floors.Count == 0 || !Db.Locations.TryGetValue(floors[0].Inside, out var spire)) return;
            var t = new SpireTower { Loc = spire.Id };
            t.FloorLocs[0] = spire.Id;
            foreach (var f in floors) if (f.Inside == spire.Id && f.Floor >= 1 && f.Floor <= 2) t.FloorLocs[f.Floor] = f.Id;
            if (t.FloorLocs[1] == null || t.FloorLocs[2] == null) return;

            // the door looks down the bridge to the shore; the tower stands at the back of the islet
            var c = new Vector3(spire.X, 0, spire.Z);
            var shore = spire.Links.Select(id => Db.Locations.TryGetValue(id, out var o) ? o : null).FirstOrDefault(o => o != null && !IsUpperFloor(o));
            var face = shore != null ? new Vector3(shore.X - spire.X, 0, shore.Z - spire.Z).normalized : Vector3.back;
            t.Yaw = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
            t.Rot = Quaternion.Euler(0, t.Yaw, 0);
            var centre = c - face * 8f;
            float top = 0;
            for (float x = -SpireTower.Apothem; x <= SpireTower.Apothem; x += 1.5f)
                for (float z = -SpireTower.Apothem; z <= SpireTower.Apothem; z += 1.5f)
                {
                    var w = centre + t.Rot * new Vector3(x, 0, z);
                    top = Mathf.Max(top, Sample(w.x, w.z));
                }
            t.Base = new Vector3(centre.x, Mathf.Max(top, WaterLevel + 0.5f) + 0.25f, centre.z);
            t.Ramps[0] = new SpireTower.Ramp { A = new Vector3(3.6f, SpireTower.FloorY[0], -4.8f), B = new Vector3(-3.6f, SpireTower.FloorY[1], -4.8f), Width = 1.6f };
            t.Ramps[1] = new SpireTower.Ramp { A = new Vector3(4.8f, SpireTower.FloorY[1], 3.4f), B = new Vector3(4.8f, SpireTower.FloorY[2], -3.4f), Width = 1.6f };
            var doorOut = centre + t.Rot * new Vector3(0, 0, SpireTower.Apothem + 2.8f);
            float drop = Mathf.Min(0, Sample(doorOut.x, doorOut.z) - t.Base.y);
            t.Ramps[2] = new SpireTower.Ramp { A = new Vector3(0, drop, SpireTower.Apothem + 2.8f), B = new Vector3(0, 0, SpireTower.Apothem - 0.3f), Width = 3.0f };
            t.PlanNav();
            Tower = t;

            // the altar hall: altars round the walls of the ground floor, facing the middle; the waystone outside the door
            var hall = new[] { new Vector2(-5.0f, -1.0f), new Vector2(5.0f, -0.6f), new Vector2(-4.2f, 2.8f), new Vector2(4.2f, 2.8f), new Vector2(0f, -1.8f), new Vector2(-2.4f, -2.6f) };
            int ai = 0;
            foreach (var st in spire.Stations)
            {
                if (st == "waystone")
                {
                    var wp = c + face * 3f + t.Rot * new Vector3(-5.5f, 0, 0); _stationPos[spire.Id + "|" + st] = Ground(wp.x, wp.z);
                    continue;
                }
                var s = hall[Mathf.Min(ai++, hall.Length - 1)];
                _stationPos[spire.Id + "|" + st] = t.W(s.x, 0, s.y);
                var toMid = t.W(0, 0, 1.2f) - t.W(s.x, 0, s.y); toMid.y = 0;
                _stationFace[spire.Id + "|" + st] = toMid.normalized;
            }
            foreach (var npc in spire.Npcs) _npcPos[npc.Id] = t.W(-2.2f, 0, 4.4f);

            // outdoors on the islet, in front of the tower: a fan of free spots
            var outdoor = new List<Vector3>();
            bool hasStone = _stationPos.TryGetValue(spire.Id + "|waystone", out var stone);
            for (int ring = 0; ring < 4; ring++)
                for (int k = -4; k <= 4; k++)
                {
                    float ang = (t.Yaw + k * 24f + ring * 11f) * Mathf.Deg2Rad, r = 5f + ring * 3.2f;
                    var p = c + new Vector3(Mathf.Sin(ang), 0, Mathf.Cos(ang)) * r;
                    if (t.InFootprint(p, 2.2f) || Height(p.x, p.z) < 0.5f || RoadDist(p.x, p.z) < 2.8f) continue;
                    if (hasStone && (p - stone).sqrMagnitude < 25f || outdoor.Any(o => (o.x - p.x) * (o.x - p.x) + (o.z - p.z) * (o.z - p.z) < 16f)) continue;   // room round the waystone and between rocks
                    outdoor.Add(Ground(p.x, p.z));
                }
            int oi = 0;
            Vector3 NextOut() => outdoor.Count == 0 ? Ground(c.x, c.z) : outdoor[oi++ % outdoor.Count];
            foreach (var np in spire.Nodes) for (int i = 0; i < np.Count; i++) _nodePos[Key(spire.Id, np.Node, i)] = NextOut();
            var inHall = new[] { new Vector2(-1.4f, 2.6f), new Vector2(1.8f, 1.2f) };
            int hi = 0;
            foreach (var mp in spire.Monsters)
                for (int i = 0; i < mp.Count; i++)
                    _monsterPos[Key(spire.Id, mp.Monster, i)] = hi < inHall.Length ? t.W(inHall[hi].x, 0, inHall[hi++].y) : NextOut();

            // upper floors
            var spots = new[] { new Vector2(-3.4f, -1.2f), new Vector2(-2.8f, 2.4f), new Vector2(1.2f, 2.6f), new Vector2(0.6f, -1.4f), new Vector2(-1.0f, 0.6f) };
            for (int f = 1; f <= 2; f++)
            {
                var l = Db.Locations[t.FloorLocs[f]];
                int si = 0;
                foreach (var mp in l.Monsters)
                    for (int i = 0; i < mp.Count; i++)
                    {
                        var s = f == 2 && l.Monsters.Count == 1 && mp.Count == 1 ? new Vector2(-1.0f, -0.6f) : spots[si++ % spots.Length];
                        _monsterPos[Key(l.Id, mp.Monster, i)] = t.W(s.x, SpireTower.FloorY[f], s.y);
                    }
                foreach (var npc in l.Npcs) _npcPos[npc.Id] = t.W(-3.2f, SpireTower.FloorY[f], 2.6f);
            }
        }

        /// <summary>On a tower floor: that floor's centre (null for anywhere else).</summary>
        Vector3? TowerCenter(string loc)
        {
            if (Tower == null) return null;
            for (int f = 1; f < 3; f++) if (Tower.FloorLocs[f] == loc) return Tower.W(0, SpireTower.FloorY[f], 0.8f);
            return null;
        }

        int TowerFloorOf(string loc)
        {
            if (Tower == null) return -1;
            for (int f = 0; f < 3; f++) if (Tower.FloorLocs[f] == loc) return f;
            return -1;
        }

        /// <summary>Height to stand at: the tower's floors and ramps where it stands, the ground elsewhere.</summary>
        public float StandHeight(Vector3 p, float hintY)
        {
            if (Tower != null && (Tower.Base.x - p.x) * (Tower.Base.x - p.x) + (Tower.Base.z - p.z) * (Tower.Base.z - p.z) < 400f)
            {
                var h = Tower.StandHeight(p, hintY);
                if (h.HasValue) return h.Value;
            }
            return Ground(p.x, p.z).y;   // on a bridge, the deck (not the riverbed under it)
        }
    }
}
