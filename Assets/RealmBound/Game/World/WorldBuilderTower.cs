using System.Collections.Generic;
using RealmBound.Core.Sim;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using UnityEngine;

namespace RealmBound.Game.World
{
    /// <summary>The Azure Spire, built as three floors you can walk up (see <see cref="SpireTower"/>).</summary>
    public partial class WorldBuilder
    {
        static readonly Color SpireWall = MeshKit.Hex("#d8dce8"), SpireTrim = MeshKit.Hex("#4a6aa8"), SpireFloor = MeshKit.Hex("#8a90a4"),
                              SpireRoof = MeshKit.Hex("#2a3a7a"), SpireWood = MeshKit.Hex("#5a4030"), Umbral = MeshKit.Hex("#7a4ad0");

        void BuildSpireTower(Transform parent)
        {
            var t = _L.Tower;
            var root = new GameObject("Azure Spire (walk-in)").transform; root.SetParent(parent, false);
            var M0 = Matrix4x4.TRS(t.Base, t.Rot, Vector3.one);

            GameObject Part(string name, MeshBuilder b, Transform under, Material mat = null)
            {
                var go = MeshKit.Spawn(name, b.Build(name), under, Vector3.zero, mat);
                return go;
            }
            Transform Node(string name) { var n = new GameObject(name).transform; n.SetParent(root, false); return n; }

            var floors = new Transform[3]; var lows = new Transform[3]; var highs = new Transform[3]; var clicks = new Transform[3];
            for (int k = 0; k < 3; k++) { floors[k] = Node("floor" + k); lows[k] = Node("low" + k); highs[k] = Node("high" + k); clicks[k] = Node("clicks" + k); }
            var roof = Node("roof");
            var cols = Node("walls (colliders)");

            float[] F = SpireTower.FloorY;
            const float cut = 1.15f;
            // ---- walls, in bands so floors above you (and the wall between you and the camera) can be hidden ----
            for (int k = 0; k < 3; k++)
            {
                float yA = k == 0 ? -0.6f : F[k], yTop = k < 2 ? F[k + 1] : SpireTower.TopY;
                var lo = new MeshBuilder { M = M0 }; Walls8(lo, yA, F[k] + cut, k == 0);
                Part("walls low " + k, lo, lows[k]);
                var hi = new MeshBuilder { M = M0 }; Walls8(hi, F[k] + cut, yTop, k == 0);
                // a band of trim at each floor line, and glowing windows on every face but the door's
                for (int i = 0; i < 8; i++)
                {
                    var n = Quaternion.Euler(0, i * 45f, 0);
                    hi.M = M0 * Matrix4x4.TRS(n * new Vector3(0, 0, SpireTower.Apothem + 0.03f), n, Vector3.one);
                    hi.Box(new Vector3(0, yTop - 0.2f, 0), new Vector3(5.9f, 0.4f, 0.14f), SpireTrim);
                    if (k == 0 && i == 0) continue;
                    hi.Box(new Vector3(0, F[k] + 2.4f, 0), new Vector3(0.8f, 1.4f, 0.12f), MeshKit.Hex("#ffe9a0"));
                    hi.Box(new Vector3(0, F[k] + 1.62f, 0.03f), new Vector3(1.1f, 0.14f, 0.16f), SpireTrim);
                }
                Part("walls high " + k, hi, highs[k]);
            }
            // full-height wall colliders (the door gap left open on the ground floor)
            for (int i = 0; i < 8; i++)
            {
                var n = Quaternion.Euler(0, i * 45f, 0);
                float len = SegLen + 0.1f, h = SpireTower.TopY + 1.2f;
                var centre = n * new Vector3(0, 0, SpireTower.Apothem - SpireTower.Wall / 2);
                if (i == 0)
                {
                    float side = (len - SpireTower.DoorWidth) / 2;
                    foreach (var s in new[] { -1f, 1f })
                        WallCollider(cols, t.W(centre + n * new Vector3(s * (SpireTower.DoorWidth / 2 + side / 2), h / 2 - 0.6f, 0)), t.Rot * n, new Vector3(side, h, SpireTower.Wall));
                    float lh = h - SpireTower.DoorHeight - 0.6f;
                    WallCollider(cols, t.W(centre + n * new Vector3(0, SpireTower.DoorHeight + lh / 2, 0)), t.Rot * n, new Vector3(SpireTower.DoorWidth, lh, SpireTower.Wall));
                }
                else WallCollider(cols, t.W(centre + Vector3.up * (h / 2 - 0.6f)), t.Rot * n, new Vector3(len, h, SpireTower.Wall));
            }

            // ---- floors ----
            for (int k = 0; k < 3; k++)
            {
                var fb = new MeshBuilder { M = M0 };
                var pieces = new List<Rect>();
                float a = SpireTower.Apothem + (k == 0 ? 0.35f : -0.05f);
                var sq = Rect.MinMaxRect(-a, -a, a, a);
                if (k == 0) pieces.Add(sq);
                else
                {
                    var h = SpireTower.Holes[k];
                    pieces.Add(Rect.MinMaxRect(sq.xMin, sq.yMin, h.xMin, sq.yMax));
                    pieces.Add(Rect.MinMaxRect(h.xMax, sq.yMin, sq.xMax, sq.yMax));
                    pieces.Add(Rect.MinMaxRect(h.xMin, sq.yMin, h.xMax, h.yMin));
                    pieces.Add(Rect.MinMaxRect(h.xMin, h.yMax, h.xMax, sq.yMax));
                }
                foreach (var pc in pieces)
                {
                    if (pc.width < 0.05f || pc.height < 0.05f) continue;
                    var poly = ClipOct(pc, a);
                    if (poly.Count >= 3) Prism(fb, poly, F[k], k == 0 ? 1.8f : 0.3f, k == 0 ? MeshKit.Hex("#9aa0b0") : SpireFloor);
                }
                // flagstone lines so the floor doesn't read as one flat sheet
                if (k == 0)
                    for (float x = -6f; x <= 6f; x += 1.5f)
                    {
                        float half = Mathf.Min(t.Inner, t.Inner * 1.414f - Mathf.Abs(x)) - 0.1f;
                        fb.Box(new Vector3(x, F[k] + 0.006f, 0), new Vector3(0.05f, 0.01f, 2 * half), MeshKit.Hex("#9aa0b0") * 0.85f);
                    }
                Part("floor " + k, fb, floors[k]);
                // click surfaces (walk targets) for this floor and the ramp rising from it
                foreach (var box in t.Walkable)
                {
                    float topY = box.Center.y + 0.15f - t.Base.y;
                    bool flat = Mathf.Abs(box.Rot.eulerAngles.x) < 1f || Mathf.Abs(box.Rot.eulerAngles.x - 360f) < 1f;
                    if (flat ? Mathf.Abs(topY - F[k]) > 0.3f : !RampFrom(t, box, k)) continue;
                    var go = new GameObject("walk"); go.transform.SetParent(clicks[k], false);
                    go.transform.SetPositionAndRotation(box.Center, box.Rot);
                    go.AddComponent<BoxCollider>().size = box.Size;
                    go.AddComponent<Interactable>().Kind = InteractKind.Ground;
                }
            }
            // ramps (each belongs to the floor it climbs from) with step lines
            for (int r = 0; r < 3; r++)
            {
                var rp = t.Ramps[r]; int k = r == 2 ? 0 : r;
                var d = rp.B - rp.A; float len = d.magnitude;
                var rot = Quaternion.LookRotation(d.normalized, Vector3.up);
                var rb = new MeshBuilder { M = M0 * Matrix4x4.TRS((rp.A + rp.B) / 2, rot, Vector3.one) };
                rb.Box(new Vector3(0, -0.18f, 0), new Vector3(rp.Width, 0.36f, len + 0.3f), r == 2 ? MeshKit.Hex("#9aa0b0") : SpireFloor * 0.95f);
                for (float s = -len / 2 + 0.3f; s < len / 2; s += 0.45f) rb.Box(new Vector3(0, 0.01f, s), new Vector3(rp.Width, 0.03f, 0.06f), SpireFloor * 0.75f);
                if (r < 2) { rb.Box(new Vector3(-rp.Width / 2 - 0.05f, 0.45f, 0), new Vector3(0.08f, 0.08f, len), SpireWood); for (float s = -len / 2 + 0.4f; s < len / 2; s += 1.6f) rb.Box(new Vector3(-rp.Width / 2 - 0.05f, 0.22f, s), new Vector3(0.07f, 0.45f, 0.07f), SpireWood); }
                Part("ramp " + r, rb, floors[k]);
            }

            // ---- furniture ----
            var f0 = new MeshBuilder { M = M0 };
            f0.Cylinder(new Vector3(0, F[0] + 0.005f, 1.2f), 2.6f, 2.6f, 0.02f, 24, MeshKit.Hex("#3a4a8a"));
            f0.Cylinder(new Vector3(0, F[0] + 0.02f, 1.2f), 2.1f, 2.1f, 0.02f, 24, MeshKit.Hex("#6a8ad0"));
            f0.Box(new Vector3(0, F[0] + 0.01f, 5.2f), new Vector3(2.2f, 0.02f, 3.2f), MeshKit.Hex("#7a2a3a"));
            foreach (var p in new[] { new Vector2(-5.2f, -3.3f), new Vector2(-5.6f, 1.2f) }) Brazier(f0, new Vector3(p.x, F[0], p.y));
            // the entrance: a pointed arch and blue-trimmed posts
            foreach (var s in new[] { -1f, 1f }) f0.Box(new Vector3(s * (SpireTower.DoorWidth / 2 + 0.2f), SpireTower.DoorHeight / 2, SpireTower.Apothem + 0.12f), new Vector3(0.35f, SpireTower.DoorHeight, 0.3f), SpireTrim);
            f0.Box(new Vector3(0, SpireTower.DoorHeight + 0.2f, SpireTower.Apothem + 0.12f), new Vector3(SpireTower.DoorWidth + 0.75f, 0.4f, 0.3f), SpireTrim);
            Part("altar hall", f0, floors[0]);
            Light(floors[0], t.W(0, F[0] + 3.2f, 0.5f), "#9ab8ff", 10f, 1.1f);

            var f1 = new MeshBuilder { M = M0 };
            System.Func<Color> books = () => MeshKit.Hex(new[] { "#7a2a3a", "#2a4a7a", "#3a6a3a", "#6a5a2a", "#4a2a6a" }[Random.Range(0, 5)]);
            Shelves(f1, new Vector3(-6.0f, F[1], -0.6f), 3.2f, 90f, books, SpireWood);
            Shelves(f1, new Vector3(-5.6f, F[1], 2.2f), 2.0f, 90f, books, SpireWood);
            Shelves(f1, new Vector3(0.6f, F[1], 6.0f), 3.0f, 180f, books, SpireWood);
            Table(f1, new Vector3(-1.6f, F[1], 0.4f), SpireWood); Candle(f1, new Vector3(-1.4f, F[1] + 0.78f, 0.3f));
            Table(f1, new Vector3(2.0f, F[1], -1.0f), SpireWood); Candle(f1, new Vector3(2.2f, F[1] + 0.78f, -1.1f));
            f1.Box(new Vector3(-1.6f, F[1] + 0.82f, 0.7f), new Vector3(0.4f, 0.08f, 0.3f), MeshKit.Hex("#e8dcc0"));
            Crate(f1, new Vector3(2.8f, F[1], 3.8f), 0.7f, SpireWood); Crate(f1, new Vector3(-5.0f, F[1], -3.0f), 0.6f, SpireWood);
            Part("spire halls", f1, floors[1]);
            Light(floors[1], t.W(-1f, F[1] + 3.0f, 0.5f), "#ffc880", 9f, 1.0f);

            var f2 = new MeshBuilder { M = M0 };
            var rift = new Vector3(-1.0f, F[2], -0.6f);
            f2.Cylinder(rift + Vector3.up * 0.01f, 2.4f, 2.4f, 0.03f, 28, MeshKit.Hex("#2a1a4a"));
            for (int i = 0; i < 4; i++)
            {
                float ang = i * Mathf.PI / 2 + 0.4f; var at = rift + new Vector3(Mathf.Cos(ang) * 3.2f, 0, Mathf.Sin(ang) * 3.2f);
                f2.Box(at + Vector3.up * 1.1f, new Vector3(0.45f, 2.2f, 0.45f), MeshKit.Hex("#3a3448"));
            }
            Brazier(f2, new Vector3(-5.4f, F[2], 2.2f)); Brazier(f2, new Vector3(2.4f, F[2], -4.4f));
            Part("sanctum", f2, floors[2]);
            var glow = new MeshBuilder { M = M0 };
            glow.Cylinder(rift + Vector3.up * 0.04f, 1.7f, 1.7f, 0.02f, 28, Umbral);
            for (int i = 0; i < 4; i++)
            {
                float ang = i * Mathf.PI / 2 + 0.4f; var at = rift + new Vector3(Mathf.Cos(ang) * 3.2f, 0, Mathf.Sin(ang) * 3.2f);
                glow.Sphere(at + Vector3.up * 2.45f, Vector3.one * 0.28f, 5, 8, Umbral);
            }
            Part("rift glow", glow, floors[2], MeshKit.Glow(Umbral * 1.6f));
            Light(floors[2], t.W(rift.x, F[2] + 2.2f, rift.z), "#a070ff", 11f, 2.2f);

            // ---- roof: parapet, spire cone and the beacon ----
            var rf = new MeshBuilder { M = M0 };
            float top = SpireTower.TopY;
            rf.Cylinder(new Vector3(0, top, 0), SpireTower.Apothem + 0.5f, SpireTower.Apothem + 0.5f, 0.5f, 8, SpireTrim);
            for (int i = 0; i < 16; i++)
            {
                float ang = (i + 0.5f) * Mathf.PI * 2 / 16; var at = new Vector3(Mathf.Sin(ang), 0, Mathf.Cos(ang)) * (SpireTower.Apothem + 0.1f);
                rf.Box(at + Vector3.up * (top + 0.85f), new Vector3(0.9f, 0.7f, 0.5f), SpireWall);
            }
            rf.Cone(new Vector3(0, top + 0.5f, 0), SpireTower.Apothem - 0.4f, 10f, 16, SpireRoof);
            rf.Sphere(new Vector3(0, top + 10.9f, 0), Vector3.one * 0.7f, 6, 8, MeshKit.Hex("#9ad0ff"));
            Part("roof", rf, roof);
            Light(roof, t.W(0, top + 11f, 0), "#9ad0ff", 30f, 2.0f);
            Label("The Azure Spire", t.W(0, top + 14f, 0), 1.6f, parent, new Color(0.7f, 0.85f, 1f));

            // ---- the sanctum door, near the top of the second ramp ----
            var rp1 = t.Ramps[1];
            var doorLocal = Vector3.Lerp(rp1.A, rp1.B, SpireTower.DoorT);
            var along = (rp1.B - rp1.A); along.y = 0; along.Normalize();
            var frame = new MeshBuilder { M = M0 * Matrix4x4.TRS(doorLocal, Quaternion.LookRotation(along), Vector3.one) };
            foreach (var s in new[] { -1f, 1f }) frame.Box(new Vector3(s * (rp1.Width / 2 + 0.15f), 1.25f, 0), new Vector3(0.25f, 2.9f, 0.3f), SpireTrim);
            frame.Box(new Vector3(0, 2.75f, 0), new Vector3(rp1.Width + 0.55f, 0.3f, 0.32f), SpireTrim);
            Part("sanctum door frame", frame, floors[1]);
            var door = SanctumDoor.Build(floors[1], t, doorLocal, along, rp1.Width, _db.Locations[t.FloorLocs[2]], _sim);

            var zone = root.gameObject.AddComponent<TowerZone>();
            zone.Tower = t; zone.Floors = floors; zone.Lows = lows; zone.Highs = highs; zone.Clicks = clicks; zone.Roof = roof.gameObject;
        }

        static float SegLen => 2f * SpireTower.Apothem * Mathf.Tan(22.5f * Mathf.Deg2Rad);

        static bool RampFrom(SpireTower t, SpireTower.NavBox box, int k)
        {
            for (int r = 0; r < 3; r++)
            {
                var rp = t.Ramps[r]; int from = r == 2 ? 0 : r;
                if (from == k && (t.W((rp.A + rp.B) / 2) - box.Center).sqrMagnitude < 1.5f) return true;
            }
            return false;
        }

        /// <summary>The eight wall faces between two heights; the ground floor's front face keeps a doorway.</summary>
        static void Walls8(MeshBuilder b, float yA, float yB, bool door)
        {
            if (yB <= yA) return;
            var keep = b.M;
            float len = SegLen + 0.1f, w = SpireTower.Wall;
            for (int i = 0; i < 8; i++)
            {
                var n = Quaternion.Euler(0, i * 45f, 0);
                b.M = keep * Matrix4x4.TRS(n * new Vector3(0, 0, SpireTower.Apothem - w / 2), n, Vector3.one);
                if (i == 0 && door && yA < SpireTower.DoorHeight)
                {
                    float side = (len - SpireTower.DoorWidth) / 2, y1 = Mathf.Min(yB, SpireTower.DoorHeight);
                    foreach (var s in new[] { -1f, 1f }) b.Box(new Vector3(s * (SpireTower.DoorWidth / 2 + side / 2), (yA + y1) / 2, 0), new Vector3(side, y1 - yA, w), SpireWall);
                    if (yB > SpireTower.DoorHeight) b.Box(new Vector3(0, (SpireTower.DoorHeight + yB) / 2, 0), new Vector3(len, yB - SpireTower.DoorHeight, w), SpireWall);
                }
                else b.Box(new Vector3(0, (yA + yB) / 2, 0), new Vector3(len, yB - yA, w), SpireWall);
            }
            b.M = keep;
        }

        static void WallCollider(Transform under, Vector3 centre, Quaternion rot, Vector3 size)
        {
            var go = new GameObject("wall"); go.transform.SetParent(under, false);
            go.transform.SetPositionAndRotation(centre, rot);
            go.AddComponent<BoxCollider>().size = size;
        }

        /// <summary>A rectangle cut down to the octagon (both in local x/z).</summary>
        static List<Vector2> ClipOct(Rect r, float apothem)
        {
            var poly = new List<Vector2> { new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin) };
            for (int i = 0; i < 8; i++)
            {
                float ang = i * Mathf.PI / 4; var n = new Vector2(Mathf.Sin(ang), Mathf.Cos(ang));
                var outp = new List<Vector2>();
                for (int j = 0; j < poly.Count; j++)
                {
                    var p = poly[j]; var q = poly[(j + 1) % poly.Count];
                    float dp = Vector2.Dot(p, n) - apothem, dq = Vector2.Dot(q, n) - apothem;
                    if (dp <= 0) outp.Add(p);
                    if (dp * dq < 0) outp.Add(p + (q - p) * (dp / (dp - dq)));
                }
                poly = outp;
                if (poly.Count < 3) break;
            }
            return poly;
        }

        /// <summary>A flat slab with this outline (clockwise seen from above), its top at yTop.</summary>
        static void Prism(MeshBuilder b, List<Vector2> poly, float yTop, float thick, Color col)
        {
            int n = poly.Count;
            Vector3 T(int i) => new Vector3(poly[i].x, yTop, poly[i].y);
            Vector3 B(int i) => new Vector3(poly[i].x, yTop - thick, poly[i].y);
            for (int i = 1; i < n - 1; i++) { b.Tri(T(0), T(i), T(i + 1), col); b.Tri(B(0), B(i + 1), B(i), col * 0.8f); }
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; b.Quad(B(i), T(i), T(j), B(j), col * 0.9f); }
        }

        static void Brazier(MeshBuilder b, Vector3 at)
        {
            b.Cylinder(at, 0.12f, 0.12f, 0.9f, 8, MeshKit.Hex("#3a3448"));
            b.Cylinder(at + Vector3.up * 0.9f, 0.25f, 0.4f, 0.25f, 10, MeshKit.Hex("#4a4458"));
            b.Sphere(at + Vector3.up * 1.2f, new Vector3(0.25f, 0.2f, 0.25f), 4, 8, MeshKit.Hex("#9ad0ff"));
        }

        static void Light(Transform under, Vector3 p, string col, float range, float intensity)
        {
            var go = new GameObject("light"); go.transform.SetParent(under, false); go.transform.position = p;
            var li = go.AddComponent<Light>(); li.type = LightType.Point; li.color = MeshKit.Hex(col); li.range = range; li.intensity = intensity; li.shadows = LightShadows.None;
        }
    }

    /// <summary>
    /// The ward-door to the Sealed Sanctum. It stays shut to you until you've finished the quest that unseals it
    /// (the simulation also refuses the fight); adventurers who have done the quest pass through, so it swings open for them.
    /// </summary>
    public class SanctumDoor : Interactable
    {
        public Transform Leaf; public GameObject Seal;
        public string Sanctum; Simulation _sim; SpireTower _t;
        float _angle, _nextCheck; bool _humanMay, _open;

        public static SanctumDoor Build(Transform under, SpireTower t, Vector3 local, Vector3 along, float width, Core.Content.LocationDef sanctum, Simulation sim)
        {
            var go = new GameObject("Sanctum door"); go.transform.SetParent(under, false);
            go.transform.SetPositionAndRotation(t.W(local), t.Rot * Quaternion.LookRotation(along));
            var d = go.AddComponent<SanctumDoor>();
            d.Kind = InteractKind.Door; d.Label = "Sanctum door"; d.Location = sanctum.Id; d.Sanctum = sanctum.Id; d._sim = sim; d._t = t;
            var hinge = new GameObject("hinge").transform; hinge.SetParent(go.transform, false); hinge.localPosition = new Vector3(-width / 2, 0, 0);
            var mb = new MeshBuilder();
            mb.Box(new Vector3(width / 2, 1.25f, 0), new Vector3(width, 2.5f, 0.12f), MeshKit.Hex("#3a2a4a"));
            for (int i = 0; i < 3; i++) mb.Box(new Vector3(width / 2, 0.4f + i * 0.85f, 0.07f), new Vector3(width - 0.1f, 0.1f, 0.04f), MeshKit.Hex("#8a7a5a"));
            MeshKit.Spawn("leaf", mb.Build("sanctum door"), hinge, hinge.position);
            var seal = new MeshBuilder();   // a glowing ward-sigil on both faces: a diamond in a square
            foreach (var z in new[] { 0.08f, -0.08f })
            {
                seal.Box(new Vector3(width / 2, 1.3f, z), new Vector3(0.62f, 0.62f, 0.02f), MeshKit.Hex("#7a4ad0"));
                seal.M = Matrix4x4.TRS(new Vector3(width / 2, 1.3f, z * 1.2f), Quaternion.Euler(0, 0, 45), Vector3.one);
                seal.Box(Vector3.zero, new Vector3(0.36f, 0.36f, 0.02f), MeshKit.Hex("#d0b0ff"));
                seal.M = Matrix4x4.identity;
            }
            var sg = MeshKit.Spawn("seal", seal.Build("seal"), hinge, hinge.position, MeshKit.Glow(MeshKit.Hex("#a070ff") * 1.8f), false);
            d.Leaf = hinge; d.Seal = sg;
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, 1.25f, 0); col.size = new Vector3(width, 2.5f, 0.3f);
            return d;
        }

        public bool HumanMayEnter
        {
            get
            {
                var h = _sim?.Human;
                return h != null && Core.Sim.GameRules.LocationAccessible(_sim.Db, h, Sanctum);
            }
        }

        void Update()
        {
            if (Time.time >= _nextCheck)
            {
                _nextCheck = Time.time + 0.25f;
                _humanMay = HumanMayEnter;
                bool someone = false;
                // it swings open only for someone who may pass: an adventurer who has unsealed it and is going up or coming down
                foreach (var v in AdventurerView.Active)
                    if (v != null && v.A != null && (v.transform.position - transform.position).sqrMagnitude < 5f
                        && Core.Sim.GameRules.LocationAccessible(_sim.Db, v.A, Sanctum)
                        && (v.A.Location == Sanctum || v.A.Action?.Location == Sanctum)) { someone = true; break; }
                _open = _humanMay || someone;
                if (Seal.activeSelf == _humanMay) Seal.SetActive(!_humanMay);
            }
            _angle = Mathf.MoveTowards(_angle, _open ? 100f : 0f, Time.deltaTime * 160f);
            Leaf.localRotation = Quaternion.Euler(0, -_angle, 0);
        }
    }

    /// <summary>Cutaway for the Spire: while you're inside, everything above your floor (and the walls in front of you) is hidden.</summary>
    public class TowerZone : MonoBehaviour
    {
        public static TowerZone I;
        public SpireTower Tower;
        public Transform[] Floors, Lows, Highs, Clicks;
        public GameObject Roof;
        int _floor = -2;
        Transform _player; float _nextLook;

        /// <summary>The floor the player is on, or -1 outside.</summary>
        public int PlayerFloor => _floor < -1 ? -1 : _floor;

        void Awake() => I = this;
        void OnDestroy() { if (I == this) I = null; }

        /// <summary>Is this point up the tower above the floor the player stands on (so it shouldn't be drawn)?</summary>
        public static bool Hides(Vector3 p) => I != null && I._floor >= 0 && I.Tower.InFootprint(p, 0.3f) && I.Tower.FloorAt(p) > I._floor;

        /// <summary>Is this point inside the tower on a different floor from the player (so it can't be clicked or reached)?</summary>
        public static bool OtherFloor(Vector3 p) => I != null && I.Tower.InFootprint(p, 0.3f) && I.Tower.FloorAt(p) != Mathf.Max(0, I._floor);

        /// <summary>Are these two points in the tower on different floors (a floor between them)?</summary>
        public static bool FloorsApart(Vector3 a, Vector3 b)
        {
            if (I == null) return false;
            bool ia = I.Tower.InFootprint(a, 0.3f), ib = I.Tower.InFootprint(b, 0.3f);
            if (!ia && !ib) return false;
            return (ia ? I.Tower.FloorAt(a) : 0) != (ib ? I.Tower.FloorAt(b) : 0);
        }

        void LateUpdate()
        {
            if (_player == null)
            {
                if (Time.unscaledTime < _nextLook) return;
                _nextLook = Time.unscaledTime + 0.5f;
                var pc = FindFirstObjectByType<Player.PlayerController>();
                if (pc == null) { Apply(-1); return; }
                _player = pc.transform;
            }
            Apply(Tower.InFootprint(_player.position, -0.1f) ? Tower.FloorAt(_player.position) : -1);
        }

        void Apply(int f)
        {
            if (f == _floor) return;
            _floor = f;
            for (int k = 0; k < 3; k++)
            {
                bool outside = f < 0;
                Set(Floors[k], outside || k <= f);
                Set(Lows[k], outside || k <= f);
                Set(Highs[k], outside || k < f);
                Set(Clicks[k], !outside && k == f);
            }
            Roof.SetActive(f < 0);
        }

        static void Set(Transform t, bool on) { if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on); }
    }
}
