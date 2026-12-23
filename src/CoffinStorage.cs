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

        internal static DeliveryResult Merge(byte[] coffinItems, byte[] droppedItems, int maxBytes, out byte[] merged)
        {
            merged = null;
            if (!TryRead(droppedItems, out Inventory dropped)) return DeliveryResult.Failed;
            Inventory coffin = Empty();
            if (coffinItems != null && !TryRead(coffinItems, out coffin)) return DeliveryResult.Failed;

            HashSet<int> used = new HashSet<int>(coffin.GetAllItems().Select(i => i.m_gridPos.y * Coffin.Columns + i.m_gridPos.x));
            int slot = 0;
            foreach (ItemDrop.ItemData item in dropped.GetAllItems())
            {
                while (used.Contains(slot)) slot++;
                if (slot >= Coffin.Columns * Coffin.MaxRows) return DeliveryResult.CoffinFull;
                int before = coffin.NrOfItems();
                // Tops up matching stacks first and puts only what is left in the slot.
                if (!coffin.AddItem(item, new Vector2i(slot % Coffin.Columns, slot / Coffin.Columns))) return DeliveryResult.Failed;
                if (coffin.NrOfItems() > before) used.Add(slot);
            }

            ZPackage package = new ZPackage();
            coffin.Save(package);
            merged = package.GetArray();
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
