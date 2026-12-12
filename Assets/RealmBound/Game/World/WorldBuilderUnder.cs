using System.Collections.Generic;
using RealmBound.Core.Content;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.AI;

namespace RealmBound.Game.World
{
    /// <summary>
    /// Halls below ground: a stairwell on the surface (the location's spot) and, well away from the overworld, the hall it
    /// leads down to: a lantern-lit cavern with its rocks around the walls and the stairs back up. The hall has
    /// its own little walkable mesh. Who may mine or bank here is all in the simulation; this only shows it.
    /// </summary>
    public partial class WorldBuilder
    {
        static readonly Color CaveStone = MeshKit.Hex("#4a4540"), CaveFloor = MeshKit.Hex("#3a3632"), CaveDark = MeshKit.Hex("#141210"),
                              Vein = MeshKit.Hex("#9ad8ff");

        void BuildUndercroft(LocationDef l, Transform g, MeshBuilder mb, Vector3 c)
        {
            if (!_L.Below.TryGetValue(l.Id, out var o)) return;
            bool lair = l.Monsters.Count > 0;                          // a giants' hold rather than a mine: torchlight and old bones, no glittering veins
            var glow = lair ? MeshKit.Hex("#ff8a40") : Vein;
            // ---- up top: a walled stairwell going down into the dark ----
            mb.M = Matrix4x4.TRS(c, Quaternion.identity, Vector3.one);
            mb.Box(new Vector3(0, 0.03f, 0), new Vector3(3.2f, 0.06f, 4.6f), CaveDark);
            for (int i = 0; i < 5; i++) mb.Box(new Vector3(0, 0.05f, 1.6f - i * 0.8f), new Vector3(2.8f, 0.08f, 0.5f), Color.Lerp(Props.Stone, CaveDark, i / 5f));
            mb.Box(new Vector3(-2f, 0.55f, 0), new Vector3(0.7f, 1.1f, 5.2f), Props.Stone);
            mb.Box(new Vector3(2f, 0.55f, 0), new Vector3(0.7f, 1.1f, 5.2f), Props.Stone);
            mb.Box(new Vector3(0, 0.55f, -2.4f), new Vector3(4.7f, 1.1f, 0.6f), Props.Stone);
            mb.Box(new Vector3(-2f, 1.9f, 2.4f), new Vector3(0.5f, 3.8f, 0.5f), Props.Stone);
            mb.Box(new Vector3(2f, 1.9f, 2.4f), new Vector3(0.5f, 3.8f, 0.5f), Props.Stone);
            mb.Box(new Vector3(0, 3.9f, 2.4f), new Vector3(4.6f, 0.6f, 0.7f), Props.Stone);
            mb.Box(new Vector3(0, 3.1f, 2.65f), new Vector3(2.2f, 0.6f, 0.1f), MeshKit.Hex(lair ? "#6a2a20" : "#2a4a6a"));   // the guild sign (a hold's is red)
            mb.M = Matrix4x4.identity;
            var lamp = new GameObject("stairwell lamp"); lamp.transform.SetParent(g, false); lamp.transform.position = c + new Vector3(0, 3.2f, 2.8f);
            var ll = lamp.AddComponent<Light>(); ll.type = LightType.Point; ll.color = glow; ll.range = 7; ll.intensity = 1.2f; ll.shadows = LightShadows.None;
            var top = MeshKit.Spawn("stairs down", MeshKit.Box(CaveDark), g, c + new Vector3(0, 0.3f, 0.4f), null, false);
            top.transform.localScale = new Vector3(2.8f, 0.6f, 3.2f);
            top.GetComponent<MeshRenderer>().enabled = false;
            var down = top.AddComponent<StairLink>();
            down.Kind = InteractKind.Stairs; down.Location = l.Id; down.Label = $"Stairs down to {l.Name}"; down.Down = true; down.To = _L.StairsFoot(l.Id); down.Reach = 2.6f;
            top.AddComponent<BoxCollider>();

            // ---- below: the hall ----
            var hall = new GameObject(l.Name + " (below)").transform; hall.SetParent(g, false);
            var sources = new List<NavMeshBuildSource>();
            var bounds = new Bounds(o, Vector3.one);
            float H = WorldLayout.HallHalf;
            var floor = MeshKit.Spawn("hall floor", MeshKit.Box(CaveFloor), hall, o + Vector3.down * 0.2f, null, false);
            floor.transform.localScale = new Vector3(H * 2, 0.4f, H * 2);
            floor.AddComponent<BoxCollider>();
            floor.AddComponent<Interactable>().Kind = InteractKind.Ground;
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(o + Vector3.down * 0.2f, Quaternion.identity, Vector3.one), size = new Vector3(H * 2, 0.4f, H * 2), area = 0 });
            bounds.Encapsulate(new Bounds(o, new Vector3(H * 2, 1, H * 2)));
            void Block(Vector3 center, Vector3 size)
            {
                var go = MeshKit.Spawn("cave wall", MeshKit.Box(CaveStone), hall, center);
                go.transform.localScale = size;
                go.AddComponent<BoxCollider>();
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one), size = size + new Vector3(0.3f, 2f, 0.3f), area = 1 });
            }
            const float WallH = 3.6f, T = 1.2f;
            Block(o + new Vector3(0, WallH / 2, H + T / 2), new Vector3(H * 2 + T * 2, WallH, T));
            Block(o + new Vector3(-H - T / 2, WallH / 2, 0), new Vector3(T, WallH, H * 2));
            Block(o + new Vector3(H + T / 2, WallH / 2, 0), new Vector3(T, WallH, H * 2));
            Block(o + new Vector3(0, WallH / 2, -H - T / 2), new Vector3(H * 2 + T * 2, WallH, T));
            // rough rock against the walls, a few timber props holding up the dark, veins of essence glittering in the stone
            var deco = new MeshBuilder { Parts = new List<(int, Matrix4x4)>() };
            var rnd = new System.Random(l.Id.GetHashCode());
            for (int i = 0; i < 28; i++)
            {
                float t = i / 28f * Mathf.PI * 2;
                var p = o + new Vector3(Mathf.Sin(t) * (H - 0.2f), 0, Mathf.Cos(t) * (H - 0.2f));
                p.x = Mathf.Clamp(p.x, o.x - H + 0.6f, o.x + H - 0.6f); p.z = Mathf.Clamp(p.z, o.z - H + 0.6f, o.z + H - 0.6f);
                if (Mathf.Abs(p.x - o.x) < 3.5f && p.z < o.z) continue;   // keep the stairs clear
                deco.M = Matrix4x4.TRS(p, Quaternion.Euler(0, rnd.Next(360), 0), Vector3.one);
                Props.Rock(deco, CaveStone, 300 + i, true, 1.8f + (float)rnd.NextDouble() * 1.4f);
            }
            foreach (var corner in new[] { new Vector3(-H + 1.4f, 0, H - 1.4f), new Vector3(H - 1.4f, 0, H - 1.4f), new Vector3(-H + 1.4f, 0, -H + 1.4f), new Vector3(H - 1.4f, 0, -H + 1.4f) })
            {
                deco.M = Matrix4x4.TRS(o + corner, Quaternion.Euler(0, rnd.Next(360), 0), Vector3.one);
                if (lair) BonePile(deco, rnd, 1.6f); else Props.Crystal(deco, rnd.Next(1000), Vein);
            }
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -H * 0.45f : H * 0.45f, z = i < 2 ? H * 0.35f : -H * 0.15f;
                deco.M = Matrix4x4.TRS(o + new Vector3(x, 0, z), Quaternion.identity, Vector3.one);
                deco.Box(new Vector3(-0.9f, 1.6f, 0), new Vector3(0.3f, 3.2f, 0.3f), Props.Timber);
                deco.Box(new Vector3(0.9f, 1.6f, 0), new Vector3(0.3f, 3.2f, 0.3f), Props.Timber);
                deco.Box(new Vector3(0, 3.25f, 0), new Vector3(2.3f, 0.3f, 0.35f), Props.Timber);
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(o + new Vector3(x - 0.9f, 1, z), Quaternion.identity, Vector3.one), size = new Vector3(0.7f, 3f, 0.7f), area = 1 });
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(o + new Vector3(x + 0.9f, 1, z), Quaternion.identity, Vector3.one), size = new Vector3(0.7f, 3f, 0.7f), area = 1 });
            }
            // the stairs back up, against the south wall
            deco.M = Matrix4x4.TRS(o + new Vector3(0, 0, -H + 0.2f), Quaternion.identity, Vector3.one);
            for (int i = 0; i < 6; i++) deco.Box(new Vector3(0, 0.2f + i * 0.4f, 0.4f + (5 - i) * 0.5f), new Vector3(3f, 0.4f, 0.5f), Color.Lerp(Props.Stone, CaveStone, i / 6f));
            deco.Box(new Vector3(-1.8f, 1.4f, 1.6f), new Vector3(0.5f, 2.8f, 3.4f), CaveStone);
            deco.Box(new Vector3(1.8f, 1.4f, 1.6f), new Vector3(0.5f, 2.8f, 3.4f), CaveStone);
            _L.AddScenery(deco);
            MeshKit.Spawn("hall props", deco.Build(l.Id + "_below"), hall, Vector3.zero);
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(o + new Vector3(0, 1.2f, -H + 1.8f), Quaternion.identity, Vector3.one), size = new Vector3(4.4f, 3f, 3.2f), area = 1 });
            var up = MeshKit.Spawn("stairs up", MeshKit.Box(CaveStone), hall, o + new Vector3(0, 0.6f, -H + 2.2f), null, false);
            up.transform.localScale = new Vector3(3f, 1.2f, 2.6f);
            up.GetComponent<MeshRenderer>().enabled = false;
            var upLink = up.AddComponent<StairLink>();
            upLink.Kind = InteractKind.Stairs; upLink.Location = l.Id; upLink.Label = "Stairs up to " + (_L.PlazaOf(l)?.Name ?? NearestTownName(l)); upLink.Down = false; upLink.To = _L.StairsTop(l.Id); upLink.Reach = 2.8f;
            up.AddComponent<BoxCollider>();
            // the rocks themselves are built with every other node; keep walkers out of them
            foreach (var np in l.Nodes)
                for (int i = 0; i < np.Count; i++)
                {
                    var p = _L.NodePos(l.Id, np.Node, i);
                    sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(p + Vector3.up, Quaternion.identity, Vector3.one), size = new Vector3(1.8f, 3f, 1.8f), area = 1 });
                }
            // lanterns: warm by the stairs and the props, pale blue off the veins
            void Lamp(Vector3 p, Color col, float range, float intensity, bool flicker)
            {
                var go = new GameObject("hall light"); go.transform.SetParent(hall, false); go.transform.position = p;
                var li = go.AddComponent<Light>(); li.type = LightType.Point; li.color = col; li.range = range; li.intensity = intensity; li.shadows = LightShadows.None;
                if (flicker) go.AddComponent<Flicker>();
            }
            Lamp(o + new Vector3(0, 3, -H + 4), MeshKit.Hex("#ffb060"), 11, 1.4f, true);
            Lamp(o + new Vector3(-H * 0.45f, 3, H * 0.35f), MeshKit.Hex("#ffb060"), 10, 1.1f, true);
            Lamp(o + new Vector3(H * 0.45f, 3, H * 0.35f), MeshKit.Hex("#ffb060"), 10, 1.1f, true);
            Lamp(o + new Vector3(0, 4, H * 0.5f), glow, 18, 1.6f, lair);
            Lamp(o + new Vector3(-H * 0.6f, 3, -H * 0.3f), glow, 12, 1.1f, lair);
            Lamp(o + new Vector3(H * 0.6f, 3, -H * 0.3f), glow, 12, 1.1f, lair);
            Label(l.Name, o + new Vector3(0, 5.5f, H * 0.2f), 1.1f, hall, lair ? new Color(1f, 0.75f, 0.6f) : new Color(0.75f, 0.9f, 1f));
            if (lair)
            {
                // a gate of iron bars at the foot of the stairs (open: you're through it once you've a key) and old bones everywhere
                var bars = new MeshBuilder();
                bars.M = Matrix4x4.TRS(o + new Vector3(0, 0, -H + 5.2f), Quaternion.identity, Vector3.one);
                for (int i = 0; i < 9; i++) if (i < 3 || i > 5) bars.Box(new Vector3(-4f + i, 1.6f, 0), new Vector3(0.14f, 3.2f, 0.14f), MeshKit.Hex("#4a4a50"));
                bars.Box(new Vector3(0, 3.2f, 0), new Vector3(9f, 0.2f, 0.2f), MeshKit.Hex("#3a3a40"));
                for (int i = 0; i < 10; i++)
                {
                    bars.M = Matrix4x4.TRS(o + new Vector3(((float)rnd.NextDouble() * 2 - 1) * (H - 3), 0, ((float)rnd.NextDouble() * 1.6f - 0.6f) * (H - 3)), Quaternion.Euler(0, rnd.Next(360), 0), Vector3.one);
                    BonePile(bars, rnd, 0.8f + (float)rnd.NextDouble() * 0.6f);
                }
                MeshKit.Spawn("hold gate and bones", bars.Build(l.Id + "_bones"), hall, Vector3.zero);
            }

            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.35f; settings.agentHeight = 1.8f; settings.agentClimb = 0.5f; settings.agentSlope = 30f;
            bounds.Expand(new Vector3(4, 12, 4));
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            hall.gameObject.AddComponent<NavMeshHolder>().Instance = NavMesh.AddNavMeshData(data);
        }

        /// <summary>A heap of big pale bones and a skull: what's left of whatever the giants (or the wolves) caught.</summary>
        static void BonePile(MeshBuilder mb, System.Random r, float size)
        {
            var bone = MeshKit.Hex("#e2dccb"); var old = MeshKit.Hex("#c8bea4");
            var m0 = mb.M;
            for (int i = 0; i < 6; i++)
            {
                float a = (float)r.NextDouble() * 360f, x = ((float)r.NextDouble() - 0.5f) * size, z = ((float)r.NextDouble() - 0.5f) * size;
                mb.M = m0 * Matrix4x4.TRS(new Vector3(x, 0.08f * size + i * 0.04f, z), Quaternion.Euler(0, a, 90), Vector3.one);
                mb.Cylinder(Vector3.zero, 0.07f * size, 0.07f * size, 0.9f * size, 6, i % 2 == 0 ? bone : old);
            }
            mb.M = m0;
            mb.Box(new Vector3(0.1f * size, 0.18f * size, 0), new Vector3(0.36f, 0.32f, 0.4f) * size, bone);   // a skull
            mb.Box(new Vector3(0.1f * size, 0.08f * size, 0.16f * size), new Vector3(0.26f, 0.12f, 0.12f) * size, old);
        }

        string NearestTownName(LocationDef l)
        {
            string best = "the surface"; float bd = float.MaxValue;
            foreach (var pz in _L.Plazas) { float d = Vector2.Distance(new Vector2(pz.X, pz.Z), new Vector2(l.X, l.Z)); if (d < bd) { bd = d; best = pz.Name; } }
            return best;
        }
    }

    /// <summary>Stairs between the surface and a hall below ground: using them takes you to <see cref="To"/>.</summary>
    public class StairLink : Interactable
    {
        public Vector3 To;
        public bool Down;
    }

    /// <summary>Keeps a hall's walkable mesh for as long as the hall stands.</summary>
    public class NavMeshHolder : MonoBehaviour
    {
        public NavMeshDataInstance Instance;
        void OnDestroy() { if (Instance.valid) Instance.Remove(); }
    }
}
