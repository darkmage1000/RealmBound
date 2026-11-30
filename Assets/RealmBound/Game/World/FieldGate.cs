using RealmBound.Core.Sim;
using RealmBound.Game.Characters;
using RealmBound.Game.Render;
using UnityEngine;
using UnityEngine.AI;

namespace RealmBound.Game.World
{
    public class FieldGate : Interactable
    {
        public const float Width = 3.6f;
        public bool IsOpen { get; private set; }
        public Bounds Field { get; private set; }
        public Vector3 Entrance => _hinge.position + Vector3.forward * (Width / 2);

        Transform _hinge;
        HumanInterface _player;
        Quaternion TargetRotation => Quaternion.Euler(0, IsOpen ? 90f : 0f, 0);

        public static FieldGate Build(Transform parent, Vector3 foot, Vector3 latch, string location, Vector3 center, float half, HumanInterface player)
        {
            var hinge = new GameObject("Gate hinge").transform;
            hinge.SetParent(parent, false);
            hinge.position = new Vector3(foot.x, Mathf.Max(foot.y, latch.y), foot.z);
            var mesh = new MeshBuilder();
            float span = Width - 0.18f;
            var wood = MeshKit.Hex("#aa7946");
            foreach (float y in new[] { 0.28f, 0.68f, 1.08f })
                mesh.Box(Vector3.up * y, new Vector3(0.12f, 0.15f, span), wood);
            foreach (float end in new[] { -1f, 1f })
                mesh.Box(new Vector3(0, 0.68f, end * (span / 2 - 0.09f)), new Vector3(0.16f, 1.12f, 0.18f), Props.Timber);
            mesh.M = Matrix4x4.TRS(new Vector3(0.08f, 0.68f, 0), Quaternion.Euler(-Mathf.Atan2(0.8f, span) * Mathf.Rad2Deg, 0, 0), Vector3.one);
            mesh.Box(Vector3.zero, new Vector3(0.08f, 0.12f, Mathf.Sqrt(span * span + 0.64f)), Props.Timber);

            var leaf = MeshKit.Part("Field gate", hinge, mesh.Build("Gate"), Vector3.forward * (Width / 2), Vector3.one);
            var collider = leaf.AddComponent<BoxCollider>();
            collider.center = Vector3.up * 0.65f;
            collider.size = new Vector3(0.28f, 1.4f, Width);
            var obstacle = leaf.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = collider.center;
            obstacle.size = new Vector3(0.42f, 3f, Width + 0.25f);
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;

            var gate = leaf.AddComponent<FieldGate>();
            gate._hinge = hinge;
            gate._player = player;
            gate.Kind = InteractKind.Gate;
            gate.Location = location;
            gate.Id = location + "_west_gate";
            gate.Label = "Field gate";
            gate.Field = new Bounds(center, new Vector3(2 * half, 200f, 2 * half));
            gate.IsOpen = player.IsGateOpen(gate.Id);
            hinge.localRotation = gate.TargetRotation;
            gate.enabled = false;
            return gate;
        }

        public bool CrossesFence(Vector3 from, Vector3 to)
        {
            // Keep using navigation until the actor is clear of the swung leaf and the rails.
            var interior = Field;
            interior.Expand(-2f * (Width + 0.5f));
            if (interior.Contains(from) && interior.Contains(to)) return false;
            var perimeter = Field;
            perimeter.Expand(1.5f);
            if (perimeter.Contains(from) || perimeter.Contains(to)) return true;
            var step = to - from;
            return step.sqrMagnitude > 0.001f && perimeter.IntersectRay(new Ray(from, step.normalized), out float distance) && distance <= step.magnitude;
        }

        public bool SetOpen(bool open, Vector3 actorPosition)
        {
            if (IsOpen == open) return true;
            var along = open ? Vector3.right : Vector3.forward;
            bool InDoorway(Vector3 position)
            {
                var offset = position - _hinge.position;
                offset.y = 0;
                offset -= along * Mathf.Clamp(Vector3.Dot(offset, along), 0f, Width);
                return offset.sqrMagnitude < 0.65f * 0.65f;
            }
            if (InDoorway(actorPosition) || (PlayerAnchor.Position.HasValue && InDoorway(PlayerAnchor.Position.Value))) return false;
            var center = _hinge.position + along * (Width / 2) + Vector3.up * 0.7f;
            foreach (var occupant in Physics.OverlapBox(center, new Vector3(0.24f, 0.9f, Width / 2), Quaternion.LookRotation(along)))
            {
                var it = occupant.GetComponentInParent<Interactable>();
                if (it != null && (it.Kind == InteractKind.Adventurer || it.Kind == InteractKind.Monster)) return false;
            }
            _player.SetGateOpen(Id, open);
            IsOpen = open;
            enabled = true;
            return true;
        }

        void Update()
        {
            _hinge.localRotation = Quaternion.RotateTowards(_hinge.localRotation, TargetRotation, 300f * Time.deltaTime);
            if (Quaternion.Angle(_hinge.localRotation, TargetRotation) < 0.01f) enabled = false;
        }
    }
}
