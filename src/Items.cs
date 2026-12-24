using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace CoffinChest
{
    /// <summary>Moving, sorting and locking items.</summary>
    internal static class Items
    {
        private const string LockKey = "CoffinChest_LockedSlots";

        private static readonly MethodInfo InventoryChanged = AccessTools.Method(typeof(Inventory), "Changed");

        /// <summary>Recalculates weight and saves, as the game does after its own changes.</summary>
        internal static void Changed(Inventory inventory) => InventoryChanged.Invoke(inventory, new object[] { false, false });

        // Locks belong to slots, not items, so nothing is written on items that others may receive.
        // They are saved with the character.
        internal static bool IsLocked(Player player, Vector2i slot)
        {
            return player.m_customData.TryGetValue(LockKey, out string saved) && saved.Contains(Token(slot));
        }

        internal static void ToggleLock(Player player, Vector2i slot)
        {
            player.m_customData.TryGetValue(LockKey, out string saved);
            saved = saved ?? "";
            saved = saved.Contains(Token(slot)) ? saved.Replace(Token(slot), "") : saved + Token(slot);
            if (saved.Length == 0) player.m_customData.Remove(LockKey);
            else player.m_customData[LockKey] = saved;
        }

        internal static bool HasLocks(Player player) => player.m_customData.ContainsKey(LockKey);

        private static string Token(Vector2i slot) => $"[{slot.x},{slot.y}]";

        internal static bool MayStore(Player player, ItemDrop.ItemData item, bool skipHotbar)
        {
            return !item.m_shared.m_questItem
                && !item.m_equipped
                && !player.IsItemEquiped(item)
                && !(skipHotbar && item.m_gridPos.y == 0)
                && !IsLocked(player, item.m_gridPos);
        }

        /// <summary>Moves what fits of every item the target already has some of. Returns how many moved.</summary>
        internal static int StoreMatching(Player player, Inventory target, bool skipHotbar)
        {
            Inventory source = player.GetInventory();
            int moved = 0;
            foreach (ItemDrop.ItemData item in source.GetAllItems().ToList())
            {
                if (!MayStore(player, item, skipHotbar) || !target.ContainsItemByName(item.m_shared.m_name)) continue;
                int before = item.m_stack;
                if (target.AddItem(item))
                {
                    source.RemoveItem(item);
                    moved += before;
                }
                else
                {
                    // Part of the stack may have topped up others; the game leaves the rest in item.
                    moved += before - item.m_stack;
                }
            }
            if (moved > 0)
            {
                Changed(target);
                Changed(source);
            }
            return moved;
        }

        internal static void SortPlayer(Player player)
        {
            Sort(player.GetInventory(), firstRow: 1,
                isFixed: i => i.m_equipped || player.IsItemEquiped(i) || i.m_shared.m_questItem || IsLocked(player, i.m_gridPos),
                isReserved: slot => IsLocked(player, slot));
        }

        internal static void SortChest(Inventory chest) => Sort(chest, 0, i => false, slot => false);

        private static void Sort(Inventory inventory, int firstRow, Func<ItemDrop.ItemData, bool> isFixed, Func<Vector2i, bool> isReserved)
        {
            List<ItemDrop.ItemData> items = inventory.GetAllItems().Where(i => i.m_gridPos.y >= firstRow && !isFixed(i)).ToList();
            HashSet<Vector2i> taken = new HashSet<Vector2i>(inventory.GetAllItems().Except(items).Select(i => i.m_gridPos));

            items = items
                .OrderBy(i => i.m_shared.m_itemType)
                .ThenBy(i => i.m_shared.m_name, StringComparer.Ordinal)
                .ThenByDescending(i => i.m_quality)
                .ThenByDescending(i => i.m_stack)
                .ToList();
            MergeStacks(inventory, items);

            int next = 0;
            int width = inventory.GetWidth();
            foreach (ItemDrop.ItemData item in items)
            {
                Vector2i slot;
                do
                {
                    slot = new Vector2i(next % width, firstRow + next / width);
                    next++;
                } while (taken.Contains(slot) || isReserved(slot));
                item.m_gridPos = slot;
            }
            Changed(inventory);
        }

        private static void MergeStacks(Inventory inventory, List<ItemDrop.ItemData> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                ItemDrop.ItemData into = items[i];
                for (int j = items.Count - 1; j > i && into.m_stack < into.m_shared.m_maxStackSize; j--)
                {
                    ItemDrop.ItemData from = items[j];
                    if (!CanMerge(into, from)) continue;
                    int amount = Math.Min(from.m_stack, into.m_shared.m_maxStackSize - into.m_stack);
                    into.m_stack += amount;
                    from.m_stack -= amount;
                    if (from.m_stack > 0) continue;
                    items.RemoveAt(j);
                    inventory.GetAllItems().Remove(from);
                }
            }
        }

        private static bool CanMerge(ItemDrop.ItemData a, ItemDrop.ItemData b)
        {
            return a.IsSameType(b) && a.m_quality == b.m_quality && a.m_variant == b.m_variant && a.m_cheated == b.m_cheated
                && a.m_customData.Count == 0 && b.m_customData.Count == 0;
        }
    }

    /// <summary>Makes the game's own "Place stacks" leave locked slots alone too.</summary>
    [HarmonyPatch(typeof(Inventory), nameof(Inventory.StackAll))]
    internal static class Inventory_StackAll_Patch
    {
        private static bool Prefix(Inventory __instance, Inventory fromInventory, bool message, ref int __result)
        {
            Player player = Player.m_localPlayer;
            if (player == null || fromInventory != player.GetInventory() || !Items.HasLocks(player)) return true;
            __result = Items.StoreMatching(player, __instance, skipHotbar: false);
            if (message) player.Message(MessageHud.MessageType.Center, __result > 0 ? "$msg_stackall " + __result : "$msg_stackall_none");
            return false;
        }
    }
}
