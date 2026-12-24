using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace CoffinChest
{
    /// <summary>
    /// Remembers which inventory slot each item was in when its owner died, so "Take all" can put
    /// it back there, as a tombstone does. Saved on the coffin rather than on the items, which
    /// would carry it along wherever they go.
    /// </summary>
    internal static class CoffinSlots
    {
        internal const string Key = "CoffinChest_Slots";
        private const int Version = 1;

        internal sealed class Entry
        {
            internal string Item;
            internal Vector2i InCoffin;
            internal Vector2i InInventory;

            internal bool Matches(ItemDrop.ItemData item) => item.m_dropPrefab != null && item.m_dropPrefab.name == Item;
        }

        internal static byte[] Write(List<Entry> entries)
        {
            ZPackage package = new ZPackage();
            package.Write(Version);
            package.Write(entries.Count);
            foreach (Entry entry in entries)
            {
                package.Write(entry.Item);
                package.Write(entry.InCoffin);
                package.Write(entry.InInventory);
            }
            return package.GetArray();
        }

        /// <summary>Never fails: without this information items are still safe, just not in order.</summary>
        internal static List<Entry> Read(byte[] saved)
        {
            List<Entry> entries = new List<Entry>();
            if (saved == null || saved.Length == 0) return entries;
            try
            {
                ZPackage package = new ZPackage(saved);
                if (package.ReadInt() != Version) return entries;
                int count = package.ReadInt();
                for (int i = 0; i < count; i++)
                {
                    entries.Add(new Entry { Item = package.ReadString(), InCoffin = package.ReadVector2i(), InInventory = package.ReadVector2i() });
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Could not read the item slots saved on a coffin. {e.Message}");
                entries.Clear();
            }
            return entries;
        }

        /// <summary>Moves everything that fits to the player, remembered items first.</summary>
        internal static void TakeAll(Inventory coffin, Inventory player, List<Entry> entries)
        {
            foreach (KeyValuePair<ItemDrop.ItemData, Vector2i> pair in Match(coffin, entries))
            {
                Vector2i slot = pair.Value;
                if (player.GetItemAt(slot.x, slot.y) == null) player.MoveItemToThis(coffin, pair.Key, pair.Key.m_stack, slot.x, slot.y);
            }
            foreach (ItemDrop.ItemData item in coffin.GetAllItems().ToList())
            {
                // Without room for all of a stack, this tops up others and leaves the rest here.
                if (player.AddItem(item)) coffin.RemoveItem(item);
            }
            Items.Changed(player);
            Items.Changed(coffin);
        }

        /// <summary>
        /// Pairs items with their old slots, latest death first. Items that were moved around in
        /// the coffin, for example by sorting it, are paired with any slot that held the same item.
        /// </summary>
        private static List<KeyValuePair<ItemDrop.ItemData, Vector2i>> Match(Inventory coffin, List<Entry> entries)
        {
            Dictionary<Entry, ItemDrop.ItemData> found = new Dictionary<Entry, ItemDrop.ItemData>();
            HashSet<ItemDrop.ItemData> rest = new HashSet<ItemDrop.ItemData>(coffin.GetAllItems());
            foreach (Entry entry in entries)
            {
                ItemDrop.ItemData item = coffin.GetItemAt(entry.InCoffin.x, entry.InCoffin.y);
                if (item != null && entry.Matches(item) && rest.Remove(item)) found[entry] = item;
            }
            foreach (Entry entry in entries.Where(e => !found.ContainsKey(e)))
            {
                ItemDrop.ItemData item = rest.FirstOrDefault(entry.Matches);
                if (item != null && rest.Remove(item)) found[entry] = item;
            }
            return entries.Where(found.ContainsKey)
                .Select(e => new KeyValuePair<ItemDrop.ItemData, Vector2i>(found[e], e.InInventory)).ToList();
        }
    }

    /// <summary>The "Take all" button, when the open chest is a coffin.</summary>
    [HarmonyPatch(typeof(InventoryGui), "OnTakeAll")]
    internal static class InventoryGui_OnTakeAll_Patch
    {
        private static bool Prefix(InventoryGui __instance, Container ___m_currentContainer)
        {
            Player player = Player.m_localPlayer;
            if (player == null || ___m_currentContainer == null || ___m_currentContainer.GetComponent<Coffin>() == null) return true;
            if (player.IsTeleporting() || !___m_currentContainer.IsOwner()) return false;

            InventoryUi.ClearDrag(__instance);
            Inventory coffin = ___m_currentContainer.GetInventory();
            ZDO zdo = ___m_currentContainer.GetComponent<ZNetView>().GetZDO();
            CoffinSlots.TakeAll(coffin, player.GetInventory(), CoffinSlots.Read(zdo.GetByteArray(CoffinSlots.Key)));
            if (coffin.NrOfItems() == 0) zdo.Set(CoffinSlots.Key, new byte[0]);
            return false;
        }
    }
}
