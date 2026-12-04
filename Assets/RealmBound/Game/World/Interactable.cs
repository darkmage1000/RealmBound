using UnityEngine;

namespace RealmBound.Game.World
{
    public enum InteractKind { Ground, Node, Monster, Npc, Station, Bank, Exchange, Shop, Adventurer, Gate, House, Portal, Ferry }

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

        public Vector3 Point => transform.position;
    }
}
