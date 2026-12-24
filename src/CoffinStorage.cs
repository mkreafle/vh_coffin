using System.Collections.Generic;
using System.Linq;

namespace CoffinChest
{
    /// <summary>Combines saved inventories. Works on copies, so a failure changes nothing.</summary>
    internal static class CoffinStorage
    {
        internal static int Count(byte[] items)
        {
            ZPackage package = new ZPackage(items);
            package.ReadInt(); // format version
            return package.ReadUShort();
        }

        internal static DeliveryResult Merge(byte[] coffinItems, byte[] droppedItems, byte[] savedSlots, int maxBytes,
            out byte[] merged, out byte[] slots)
        {
            merged = slots = null;
            if (!TryRead(droppedItems, out Inventory dropped)) return DeliveryResult.Failed;
            Inventory coffin = Empty();
            if (coffinItems != null && !TryRead(coffinItems, out coffin)) return DeliveryResult.Failed;

            HashSet<int> used = new HashSet<int>(coffin.GetAllItems().Select(i => i.m_gridPos.y * Coffin.Columns + i.m_gridPos.x));
            // Combining stacks would lose track of which slot each came from, so only do it when short of space.
            bool combine = Coffin.Columns * Coffin.MaxRows - used.Count < dropped.NrOfItems();
            List<CoffinSlots.Entry> entries = new List<CoffinSlots.Entry>();
            int slot = 0;
            foreach (ItemDrop.ItemData item in dropped.GetAllItems())
            {
                while (used.Contains(slot)) slot++;
                if (slot >= Coffin.Columns * Coffin.MaxRows) return DeliveryResult.CoffinFull;
                int before = coffin.NrOfItems();
                Vector2i from = item.m_gridPos;
                Vector2i to = new Vector2i(slot % Coffin.Columns, slot / Coffin.Columns);
                if (!combine)
                {
                    item.m_gridPos = to;
                    coffin.GetAllItems().Add(item);
                }
                // Tops up matching stacks first and puts only what is left in the slot.
                else if (!coffin.AddItem(item, to)) return DeliveryResult.Failed;
                if (coffin.NrOfItems() == before) continue;
                used.Add(slot);
                entries.Add(new CoffinSlots.Entry { Item = item.m_dropPrefab.name, InCoffin = to, InInventory = from });
            }

            ZPackage package = new ZPackage();
            coffin.Save(package);
            merged = package.GetArray();

            // Keep what is known about earlier deaths, unless those items are gone.
            HashSet<Vector2i> added = new HashSet<Vector2i>(entries.Select(e => e.InCoffin));
            entries.AddRange(CoffinSlots.Read(savedSlots).Where(e =>
            {
                ItemDrop.ItemData item = coffin.GetItemAt(e.InCoffin.x, e.InCoffin.y);
                return item != null && e.Matches(item) && !added.Contains(e.InCoffin);
            }));
            slots = CoffinSlots.Write(entries);
            return merged.Length > maxBytes ? DeliveryResult.CoffinFull : DeliveryResult.Delivered;
        }

        private static bool TryRead(byte[] items, out Inventory inventory)
        {
            inventory = Empty();
            inventory.Load(new ZPackage(items));
            // Loading silently skips items this server does not know, for instance from a mod only
            // the player has. Saving the result would delete them, so refuse instead.
            return inventory.NrOfItems() == Count(items);
        }

        private static Inventory Empty() => new Inventory("", null, 256, 256);
    }
}
