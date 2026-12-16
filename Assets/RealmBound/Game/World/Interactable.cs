using UnityEngine;

namespace RealmBound.Game.World
{
    public enum InteractKind { Ground, Node, Monster, Npc, Station, Bank, Exchange, Shop, Adventurer, Gate, House, Portal, Ferry, Door, Lever, ClanHall, Stairs }

    /// <summary>Tags a clickable world object with the simulation ids it represents.</summary>
    public class Interactable : MonoBehaviour
    {
        public InteractKind Kind;
        public string Location;
        public string Id;
        public int Index = -1;
        public int AdventurerId = -1;
        public string Label;
        public float Reach = 2.2f;
        /// <summary>Where the player stops to work it (trees, rocks, an anvil), so the swing lands; 0 = anywhere in reach.</summary>
        public float WorkDist;
        /// <summary>Indoors: the building it's in (you must be inside to use it) and where to stand to use it.</summary>
        public string Interior;
        public Vector3? ApproachPoint;

        public Vector3 Point => transform.position;
    }
}
