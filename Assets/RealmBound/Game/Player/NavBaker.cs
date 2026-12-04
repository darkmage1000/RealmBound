using System.Collections.Generic;
using RealmBound.Game.World;
using UnityEngine;
using UnityEngine.AI;

namespace RealmBound.Game.Player
{
    /// <summary>Bakes a runtime NavMesh: dry land is walkable, water and solid props are not.</summary>
    public static class NavBaker
    {
        public static NavMeshDataInstance Bake(WorldLayout L, Transform worldRoot)
        {
            var sources = new List<NavMeshBuildSource>();
            // walkable ground mesh without underwater triangles
            var verts = new List<Vector3>(); var tris = new List<int>();
            const float step = 3f;
            var b = L.Bounds;
            int nx = Mathf.CeilToInt(b.width / step), nz = Mathf.CeilToInt(b.height / step);
            var idx = new int[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
                for (int j = 0; j <= nz; j++)
                {
                    float x = b.xMin + i * step, z = b.yMin + j * step;
                    idx[i, j] = verts.Count; verts.Add(new Vector3(x, L.Sample(x, z), z));
                }
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float h = Mathf.Min(Mathf.Min(verts[idx[i, j]].y, verts[idx[i + 1, j]].y), Mathf.Min(verts[idx[i, j + 1]].y, verts[idx[i + 1, j + 1]].y));
                    if (h < WorldLayout.WaterLevel + 0.05f) continue;
                    tris.Add(idx[i, j]); tris.Add(idx[i, j + 1]); tris.Add(idx[i + 1, j + 1]);
                    tris.Add(idx[i, j]); tris.Add(idx[i + 1, j + 1]); tris.Add(idx[i + 1, j]);
                }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Mesh, sourceObject = mesh, transform = Matrix4x4.identity, area = 0 });
            // bridge decks are walkable ground over the water
            foreach (var br in L.Bridges)
            {
                var along = br.B - br.A;
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS((br.A + br.B) * 0.5f - Vector3.up * 0.1f, Quaternion.LookRotation(along), Vector3.one),
                                                     size = new Vector3(br.Width - 0.6f, 0.2f, along.magnitude + 1f), area = 0 });
            }

            foreach (var col in worldRoot.GetComponentsInChildren<Collider>())
            {
                var it = col.GetComponent<Interactable>();
                if (it != null && (it.Kind == InteractKind.Ground || it.Kind == InteractKind.Monster || it.Kind == InteractKind.Adventurer || it.Kind == InteractKind.Gate || it.Kind == InteractKind.Door)) continue;
                var bnd = col.bounds;
                if (bnd.size.y < 0.3f) continue;
                Vector3 size = bnd.size; Matrix4x4 m = Matrix4x4.TRS(bnd.center, Quaternion.identity, Vector3.one);
                if (col is BoxCollider bc) { m = Matrix4x4.TRS(col.transform.TransformPoint(bc.center), col.transform.rotation, Vector3.one); size = Vector3.Scale(bc.size, col.transform.lossyScale); }
                sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = m, size = size + new Vector3(0.2f, 2f, 0.2f), area = 1 });
            }
            // the walk-in Azure Spire: its floors and ramps are walkable, the corners outside its octagon are not
            if (L.Tower != null)
            {
                foreach (var w in L.Tower.Walkable) sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.Box, transform = Matrix4x4.TRS(w.Center, w.Rot, Vector3.one), size = w.Size, area = 0 });
                foreach (var w in L.Tower.Blocked) sources.Add(new NavMeshBuildSource { shape = NavMeshBuildSourceShape.ModifierBox, transform = Matrix4x4.TRS(w.Center, w.Rot, Vector3.one), size = w.Size, area = 1 });
            }
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.35f; settings.agentHeight = 1.8f; settings.agentClimb = 0.7f; settings.agentSlope = 42f;
            var bounds = new Bounds(new Vector3(b.center.x, 0, b.center.y), new Vector3(b.width, 160, b.height));
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            return NavMesh.AddNavMeshData(data);
        }
    }
}
