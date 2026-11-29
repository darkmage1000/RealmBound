using System;
using System.Collections.Generic;
using System.Linq;
using RealmBound.Core.Content;

namespace RealmBound.Core.Model
{
    public class ItemStack
    {
        public string Id;
        public int Qty;
        public ItemStack() { }
        public ItemStack(string id, int qty) { Id = id; Qty = qty; }
    }

    /// <summary>
    /// Slot-limited carried inventory (28 slots). Stackable items use one slot; others use one slot each.
    /// Bank storage reuses the same type with a large capacity and everything stacking.
    /// </summary>
    public class Inventory
    {
        public const int CarrySlots = 28;
        public int Capacity = CarrySlots;
        public bool StackAll;                 // banks stack everything
        public List<ItemStack> Slots = new List<ItemStack>();

        public int UsedSlots => Slots.Count;
        public int FreeSlots => Capacity - Slots.Count;
        public bool IsFull => Slots.Count >= Capacity;

        public int Count(string id)
        {
            int c = 0;
            for (int i = 0; i < Slots.Count; i++) if (Slots[i].Id == id) c += Slots[i].Qty;
            return c;
        }

        public bool Has(string id, int qty = 1) => Count(id) >= qty;

        public bool HasToolType(ContentDb db, string toolType, out ItemDef best)
        {
            best = null;
            foreach (var s in Slots)
            {
                var d = db.Item(s.Id);
                if (d != null && d.ToolType == toolType && (best == null || d.ToolTier > best.ToolTier)) best = d;
            }
            return best != null;
        }

        bool Stacks(ContentDb db, string id) => StackAll || (db.Item(id)?.Stackable ?? false);

        public int SpaceFor(ContentDb db, string id)
        {
            if (Stacks(db, id)) return (Count(id) > 0 || FreeSlots > 0) ? int.MaxValue : 0;
            return FreeSlots;
        }

        public bool CanAdd(ContentDb db, string id, int qty) => SpaceFor(db, id) >= qty;

        /// <summary>Adds up to qty; returns how many were actually added.</summary>
        public int Add(ContentDb db, string id, int qty)
        {
            if (qty <= 0) return 0;
            if (Stacks(db, id))
            {
                for (int i = 0; i < Slots.Count; i++)
                    if (Slots[i].Id == id) { Slots[i].Qty += qty; return qty; }
                if (FreeSlots <= 0) return 0;
                Slots.Add(new ItemStack(id, qty));
                return qty;
            }
            int added = 0;
            while (added < qty && FreeSlots > 0) { Slots.Add(new ItemStack(id, 1)); added++; }
            return added;
        }

        /// <summary>Removes up to qty; returns how many were removed.</summary>
        public int Remove(string id, int qty)
        {
            int removed = 0;
            for (int i = Slots.Count - 1; i >= 0 && removed < qty; i--)
            {
                if (Slots[i].Id != id) continue;
                int take = Math.Min(qty - removed, Slots[i].Qty);
                Slots[i].Qty -= take; removed += take;
                if (Slots[i].Qty <= 0) Slots.RemoveAt(i);
            }
            return removed;
        }

        public IEnumerable<string> DistinctIds() => Slots.Select(s => s.Id).Distinct();

        public long Value(ContentDb db, Func<string, int> price = null)
        {
            long v = 0;
            foreach (var s in Slots) v += (long)(price != null ? price(s.Id) : (db.Item(s.Id)?.Value ?? 0)) * s.Qty;
            return v;
        }
    }

    public class Equipment
    {
        public Dictionary<EquipSlot, string> Worn = new Dictionary<EquipSlot, string>();
        public int AmmoQty;

        public string Get(EquipSlot s) => Worn.TryGetValue(s, out var v) ? v : null;
        public ItemDef Def(ContentDb db, EquipSlot s) { var id = Get(s); return id == null ? null : db.Item(id); }

        public int Sum(ContentDb db, Func<ItemDef, int> f)
        {
            int t = 0;
            foreach (var kv in Worn) { var d = db.Item(kv.Value); if (d != null) t += f(d); }
            return t;
        }
    }
}
