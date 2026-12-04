using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;
using UnityEngine;

namespace RealmBound.Game.World
{
    public enum InteriorKind { Bank, Tradehall, Shop, Guild, Inn, Workshop }

    /// <summary>
    /// A town building you can walk into. Local frame: x across, +z towards the door (which faces the town square),
    /// origin at the floor centre. Everything inside is placed here so the player, the AI and the builder agree.
    /// </summary>
    public class Interior
    {
        public string Loc;
        public InteriorKind Kind;
        public Vector3 Center;          // floor centre (ground height)
        public float Yaw;
        public Vector2 Size;            // x = width, y = depth (outer walls)
        public Quaternion Rot;
        public float WallHeight;
        public const float Wall = 0.3f, DoorWidth = 2.6f, DoorHeight = 2.6f;

        /// <summary>Main counter (bank, Tradehall, shop, bar): local centre, width, and the local direction its customers stand.</summary>
        public Vector2 CounterAt; public float CounterWidth; public Vector2 CounterFacing = Vector2.up;
        /// <summary>Where staff stand behind the counter (local).</summary>
        public readonly List<Vector2> Staff = new List<Vector2>();
        /// <summary>Where customers may stand (local rect min/max).</summary>
        public Vector2 CustomerMin, CustomerMax;

        public float HalfW => Size.x / 2;
        public float HalfD => Size.y / 2;
        public Vector3 Local(float x, float z) => Center + Rot * new Vector3(x, 0, z);
        public Vector3 Local(Vector2 p) => Local(p.x, p.y);
        public Vector3 Dir(Vector2 local) => Rot * new Vector3(local.x, 0, local.y);
        public Vector3 ToLocal(Vector3 w) => Quaternion.Inverse(Rot) * (w - Center);
        public bool Contains(Vector3 w, float margin = 0)
        {
            var p = ToLocal(w);
            return Mathf.Abs(p.x) < HalfW - margin && Mathf.Abs(p.z) < HalfD - margin;
        }
        public Vector3 DoorOutside => Local(0, HalfD + 1.2f);
        public Vector3 DoorInside => Local(0, HalfD - 1.2f);
    }

    public partial class WorldLayout
    {
        public readonly Dictionary<string, Interior> Interiors = new Dictionary<string, Interior>();
        readonly Dictionary<string, Vector3> _stationFace = new Dictionary<string, Vector3>();

        /// <summary>The way a station faces (into its room), if it stands indoors.</summary>
        public Vector3? StationFacing(string loc, string station) => _stationFace.TryGetValue(loc + "|" + station, out var f) ? f : (Vector3?)null;

        public Interior InteriorAt(Vector3 p, float margin = 0)
        {
            foreach (var i in Interiors.Values)
                if ((i.Center - p).sqrMagnitude < 400f && i.Contains(p, margin)) return i;
            return null;
        }

        /// <summary>Would walking straight from a to b go through a wall? (then walk by the navmesh, through the door)</summary>
        public bool CrossesWalls(Vector3 a, Vector3 b)
        {
            if (Tower != null)
            {
                // in or out through the door, between floors, or across the tower: walk by the navmesh
                bool ta = Tower.InFootprint(a, 0.4f), tb = Tower.InFootprint(b, 0.4f);
                if (ta != tb || ta && Mathf.Abs(a.y - b.y) > 1.2f) return true;
                if (!ta)
                {
                    var la = Tower.ToLocal(a); var lb = Tower.ToLocal(b);
                    if (SegmentHitsRect(new Vector2(la.x, la.z), new Vector2(lb.x, lb.z), SpireTower.Apothem + 0.4f, SpireTower.Apothem + 0.4f)) return true;
                }
            }
            foreach (var i in Interiors.Values)
            {
                // broad phase: the segment's distance to the building
                var ab = b - a; ab.y = 0;
                float t = ab.sqrMagnitude < 0.0001f ? 0 : Mathf.Clamp01(Vector3.Dot(i.Center - a, ab) / ab.sqrMagnitude);
                var q = a + ab * t; q.y = i.Center.y;
                float reach = Mathf.Max(i.HalfW, i.HalfD) + 1f;
                if ((q - i.Center).sqrMagnitude > reach * reach) continue;
                bool ia = i.Contains(a, -0.4f), ib = i.Contains(b, -0.4f);
                if (ia != ib) return true;
                if (ia && ib) continue;
                // both outside: does the segment cut through the footprint?
                var la = i.ToLocal(a); var lb = i.ToLocal(b);
                if (SegmentHitsRect(new Vector2(la.x, la.z), new Vector2(lb.x, lb.z), i.HalfW + 0.4f, i.HalfD + 0.4f)) return true;
            }
            return false;
        }

        static bool SegmentHitsRect(Vector2 a, Vector2 b, float hw, float hd)
        {
            // Liang-Barsky clip against the box
            float t0 = 0, t1 = 1; var d = b - a;
            float[] p = { -d.x, d.x, -d.y, d.y }, q = { a.x + hw, hw - a.x, a.y + hd, hd - a.y };
            for (int k = 0; k < 4; k++)
            {
                if (Mathf.Abs(p[k]) < 1e-6f) { if (q[k] < 0) return false; continue; }
                float r = q[k] / p[k];
                if (p[k] < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
                else { if (r < t0) return false; if (r < t1) t1 = r; }
            }
            return true;
        }

        static InteriorKind? InteriorKindOf(LocationDef l, ContentDb db)
        {
            if (l.Id == "highcrown_cathedral") return null;   // the cathedral keeps its own exterior and outdoor altars
            switch (l.Kind)
            {
                case LocationKind.Bank: return InteriorKind.Bank;
                case LocationKind.Exchange: return InteriorKind.Tradehall;
                case LocationKind.Shop: return InteriorKind.Shop;
                case LocationKind.Social: case LocationKind.Town: return InteriorKind.Inn;
                case LocationKind.Station: return l.Stations.Count > 0 ? InteriorKind.Workshop : InteriorKind.Guild;
            }
            return null;
        }

        static Vector2 InteriorSize(InteriorKind k, LocationDef l)
        {
            switch (k)
            {
                case InteriorKind.Bank: return new Vector2(12, 9);
                case InteriorKind.Tradehall: return new Vector2(16, 11);
                case InteriorKind.Inn: return new Vector2(11, 9);
                case InteriorKind.Workshop:
                    int n = l.Stations.Count(s => s != "task_board");
                    return new Vector2(Mathf.Max(9.5f, 3.3f * n + 2.6f), 8.5f);
                default: return new Vector2(9, 8);
            }
        }

        /// <summary>Turn a town building into a room: stations, people and counters move inside.</summary>
        void PlanInterior(LocationDef l, InteriorKind kind, Vector3 center, float yaw, Vector2 size)
        {
            var i = new Interior { Loc = l.Id, Kind = kind, Center = center, Yaw = yaw, Size = size, Rot = Quaternion.Euler(0, yaw, 0) };
            i.WallHeight = kind == InteriorKind.Bank || kind == InteriorKind.Tradehall ? 4.6f : 3.4f;
            Interiors[l.Id] = i;
            float hw = i.HalfW - Interior.Wall, hd = i.HalfD - Interior.Wall;
            Vector3 P(float x, float z) { var w = i.Local(x, z); return Ground(w.x, w.z); }

            // stations: a row along the back wall, facing the door; boards hang on the left wall
            var row = l.Stations.Where(s => s != "task_board").ToList();
            float spacing = row.Count <= 1 ? 0 : Mathf.Min(3.3f, (2 * hw - 2.4f) / (row.Count - 1));
            for (int k = 0; k < row.Count; k++)
            {
                _stationPos[l.Id + "|" + row[k]] = P((k - (row.Count - 1) / 2f) * spacing, -hd + 1.4f);
                _stationFace[l.Id + "|" + row[k]] = i.Dir(Vector2.up);
            }
            if (l.Stations.Contains("task_board"))
            {
                _stationPos[l.Id + "|task_board"] = P(-hw + 0.7f, 0.6f);
                _stationFace[l.Id + "|task_board"] = i.Dir(Vector2.right);
            }

            bool shop = Db.Shops.Values.Any(s => s.Location == l.Id);
            switch (kind)
            {
                case InteriorKind.Bank:
                    i.CounterAt = new Vector2(0, -0.4f); i.CounterWidth = 2 * hw;
                    for (int k = -1; k <= 1; k++) i.Staff.Add(new Vector2(k * hw * 0.55f, -1.4f));
                    i.CustomerMin = new Vector2(-hw + 0.8f, 0.8f); i.CustomerMax = new Vector2(hw - 0.8f, hd - 1.4f);
                    break;
                case InteriorKind.Tradehall:
                    i.CounterAt = new Vector2(0, -1.2f); i.CounterWidth = hw * 1.3f;
                    for (int k = -1; k <= 1; k++) i.Staff.Add(new Vector2(k * hw * 0.42f, -2.1f));
                    i.CustomerMin = new Vector2(-hw + 1f, 0f); i.CustomerMax = new Vector2(hw - 1f, hd - 1.4f);
                    break;
                case InteriorKind.Inn:
                    // the bar runs along the right-hand wall; drinkers face it
                    i.CounterAt = new Vector2(hw - 1.8f, -0.6f); i.CounterWidth = 3.6f; i.CounterFacing = Vector2.left;
                    i.Staff.Add(new Vector2(hw - 0.8f, -0.6f));
                    i.CustomerMin = new Vector2(-hw + 1.6f, -hd + 2.8f); i.CustomerMax = new Vector2(hw - 3.0f, hd - 1.4f);
                    break;
                case InteriorKind.Workshop:
                    if (shop)
                    {
                        i.CounterAt = new Vector2(hw - 1.8f, 0.9f); i.CounterWidth = 2.6f; i.CounterFacing = Vector2.left;
                        i.Staff.Add(new Vector2(hw - 0.8f, 0.9f));
                    }
                    i.CustomerMin = new Vector2(-hw + 1f, -hd + 2.8f); i.CustomerMax = new Vector2(hw - 3f, hd - 1.4f);
                    break;
                default:   // shops and the guild: counter in front of the back shelves
                    i.CounterAt = new Vector2(0, -hd + 2.3f); i.CounterWidth = 3.2f;
                    i.Staff.Add(new Vector2(0, -hd + 1.3f));
                    i.CustomerMin = new Vector2(-hw + 1.2f, -hd + 3.4f); i.CustomerMax = new Vector2(hw - 1.2f, hd - 1.4f);
                    break;
            }

            // named people stand inside, near the front corners, out of the way of the door
            int ni = 0;
            foreach (var npc in l.Npcs)
            {
                float side = ni % 2 == 0 ? -1 : 1;
                if (kind == InteriorKind.Inn && ni == 0) { _npcPos[npc.Id] = P(hw - 0.8f, 0.9f); ni++; continue; }   // the innkeeper works the bar
                if (kind == InteriorKind.Workshop && shop && side > 0) side = -1;                               // keep clear of the shop counter
                _npcPos[npc.Id] = P(side * (hw - 1.1f), hd - 1.6f - (ni / 2) * 1.6f);
                ni++;
            }
        }

        /// <summary>A customer's spot inside a bank, shop, hall or inn (or null for places nobody idles in).</summary>
        Vector3? IndoorIdle(string loc, int adventurerId)
        {
            if (!Interiors.TryGetValue(loc, out var i) || i.Kind == InteriorKind.Workshop) return null;
            var r = new System.Random(adventurerId * 4271 + loc.GetHashCode());
            if (r.NextDouble() < 0.3) return null;   // some loiter outside
            float x = Mathf.Lerp(i.CustomerMin.x, i.CustomerMax.x, (float)r.NextDouble());
            float z = Mathf.Lerp(i.CustomerMin.y, i.CustomerMax.y, (float)r.NextDouble());
            var w = i.Local(x, z);
            return Ground(w.x, w.z);
        }
    }
}
