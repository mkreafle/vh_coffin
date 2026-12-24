using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace CoffinChest
{
    internal enum SlotMark { None, Locked, Restock }

    /// <summary>Moving, sorting and marking items.</summary>
    internal static class Items
    {
        private const string LockKey = "CoffinChest_LockedSlots";
        private const string RestockKey = "CoffinChest_RestockSlots";

        private static readonly MethodInfo InventoryChanged = AccessTools.Method(typeof(Inventory), "Changed");

        /// <summary>Recalculates weight and saves, as the game does after its own changes.</summary>
        internal static void Changed(Inventory inventory) => InventoryChanged.Invoke(inventory, new object[] { false, false });

        // Marks belong to slots, not items, so nothing is written on items that others may receive.
        // They are saved with the character.

        /// <summary>
        /// What a slot is marked as. A restock mark is for one kind of item: it counts while the
        /// slot is empty or holds that item, not when something else has landed in it.
        /// </summary>
        internal static SlotMark GetMark(Player player, Vector2i slot)
        {
            if (Saved(player, LockKey).Contains(Token(slot))) return SlotMark.Locked;
            string wanted = RestockItem(player, slot);
            if (wanted == null) return SlotMark.None;
            ItemDrop.ItemData item = player.GetInventory().GetItemAt(slot.x, slot.y);
            return item == null || PrefabName(item) == wanted ? SlotMark.Restock : SlotMark.None;
        }

        internal static bool IsKept(Player player, Vector2i slot) => GetMark(player, slot) != SlotMark.None;

        /// <summary>Nothing, locked, restock, and back to nothing. Returns the new mark.</summary>
        internal static SlotMark CycleMark(Player player, Vector2i slot)
        {
            ItemDrop.ItemData item = player.GetInventory().GetItemAt(slot.x, slot.y);
            SlotMark mark = GetMark(player, slot);
            SetRestockItem(player, slot, null);
            switch (mark)
            {
                case SlotMark.None:
                    if (item != null) ToggleLock(player, slot);
                    break;
                case SlotMark.Locked:
                    ToggleLock(player, slot);
                    if (item != null && item.m_shared.m_maxStackSize > 1) SetRestockItem(player, slot, PrefabName(item));
                    break;
            }
            return GetMark(player, slot);
        }

        private static void ToggleLock(Player player, Vector2i slot)
        {
            string saved = Saved(player, LockKey);
            Save(player, LockKey, saved.Contains(Token(slot)) ? saved.Replace(Token(slot), "") : saved + Token(slot));
        }

        // Saved as "[x,y]Prefab[x,y]Prefab".
        private static string RestockItem(Player player, Vector2i slot)
        {
            string saved = Saved(player, RestockKey);
            int start = saved.IndexOf(Token(slot), StringComparison.Ordinal);
            if (start < 0) return null;
            start += Token(slot).Length;
            int end = saved.IndexOf('[', start);
            return end < 0 ? saved.Substring(start) : saved.Substring(start, end - start);
        }

        private static void SetRestockItem(Player player, Vector2i slot, string prefab)
        {
            string saved = Saved(player, RestockKey);
            string old = RestockItem(player, slot);
            if (old != null) saved = saved.Replace(Token(slot) + old, "");
            Save(player, RestockKey, prefab == null ? saved : saved + Token(slot) + prefab);
        }

        private static List<KeyValuePair<Vector2i, string>> RestockSlots(Player player)
        {
            List<KeyValuePair<Vector2i, string>> slots = new List<KeyValuePair<Vector2i, string>>();
            if (Saved(player, RestockKey).Length == 0) return slots;
            Inventory inventory = player.GetInventory();
            for (int y = 0; y < inventory.GetHeight(); y++)
            {
                for (int x = 0; x < inventory.GetWidth(); x++)
                {
                    Vector2i slot = new Vector2i(x, y);
                    if (GetMark(player, slot) == SlotMark.Restock) slots.Add(new KeyValuePair<Vector2i, string>(slot, RestockItem(player, slot)));
                }
            }
            return slots;
        }

        internal static bool HasRestockMarks(Player player) => Saved(player, RestockKey).Length > 0;

        internal static bool HasMarks(Player player) => HasRestockMarks(player) || Saved(player, LockKey).Length > 0;

        private static string Saved(Player player, string key) => player.m_customData.TryGetValue(key, out string saved) ? saved : "";

        private static void Save(Player player, string key, string value)
        {
            if (value.Length == 0) player.m_customData.Remove(key);
            else player.m_customData[key] = value;
        }

        private static string PrefabName(ItemDrop.ItemData item) => item.m_dropPrefab != null ? item.m_dropPrefab.name : "";

        private static string Token(Vector2i slot) => $"[{slot.x},{slot.y}]";

        internal static bool MayStore(Player player, ItemDrop.ItemData item, bool skipHotbar)
        {
            return !item.m_shared.m_questItem
                && !item.m_equipped
                && !player.IsItemEquiped(item)
                && !(skipHotbar && item.m_gridPos.y == 0)
                && !IsKept(player, item.m_gridPos);
        }

        /// <summary>
        /// Moves what fits of every item the target accepts: by default, those it already has some
        /// of. Returns how many moved.
        /// </summary>
        internal static int StoreMatching(Player player, Inventory target, bool skipHotbar, Func<ItemDrop.ItemData, bool> accepts = null)
        {
            Inventory source = player.GetInventory();
            if (accepts == null) accepts = i => target.ContainsItemByName(i.m_shared.m_name);
            int moved = 0;
            foreach (ItemDrop.ItemData item in source.GetAllItems().ToList())
            {
                if (!MayStore(player, item, skipHotbar) || !accepts(item)) continue;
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

        /// <summary>True if the chest has something for a slot marked for restocking.</summary>
        internal static bool CanRestock(Player player, Inventory chest)
        {
            return RestockSlots(player).Any(slot =>
            {
                ItemDrop.ItemData item = player.GetInventory().GetItemAt(slot.Key.x, slot.Key.y);
                return !IsFull(item) && chest.GetAllItems().Any(c => Fits(c, slot.Value, item));
            });
        }

        /// <summary>
        /// Fills the marked slots from the chest, including empty ones, up to what the player can
        /// carry without being slowed down. Returns how many items moved.
        /// </summary>
        internal static int Restock(Player player, Inventory chest, out bool tooHeavy)
        {
            Inventory inventory = player.GetInventory();
            int moved = 0;
            tooHeavy = false;
            foreach (KeyValuePair<Vector2i, string> slot in RestockSlots(player))
            {
                foreach (ItemDrop.ItemData from in chest.GetAllItems().ToList())
                {
                    ItemDrop.ItemData item = inventory.GetItemAt(slot.Key.x, slot.Key.y);
                    if (IsFull(item)) break;
                    if (!Fits(from, slot.Value, item)) continue;

                    int wanted = Math.Min(from.m_stack, from.m_shared.m_maxStackSize - (item?.m_stack ?? 0));
                    float weight = from.GetWeight(1);
                    float spare = player.GetMaxCarryWeight() - inventory.GetTotalWeight();
                    int amount = weight > 0f ? Math.Min(wanted, Math.Max(0, (int)(spare / weight))) : wanted;
                    if (amount < wanted) tooHeavy = true;
                    if (amount == 0) break;
                    if (inventory.MoveItemToThis(chest, from, amount, slot.Key.x, slot.Key.y)) moved += amount;
                }
            }
            return moved;
        }

        private static bool IsFull(ItemDrop.ItemData item) => item != null && item.m_stack >= item.m_shared.m_maxStackSize;

        private static bool Fits(ItemDrop.ItemData from, string prefab, ItemDrop.ItemData existing)
        {
            if (from.m_dropPrefab == null || from.m_dropPrefab.name != prefab) return false;
            return existing != null ? CanMerge(existing, from) : from.m_worldLevel >= Game.m_worldLevel;
        }

        internal static void SortPlayer(Player player)
        {
            // Read before anything moves. Includes restock slots with something else in them now.
            Inventory inventory = player.GetInventory();
            HashSet<Vector2i> reserved = new HashSet<Vector2i>();
            for (int y = 0; y < inventory.GetHeight(); y++)
            {
                for (int x = 0; x < inventory.GetWidth(); x++)
                {
                    Vector2i slot = new Vector2i(x, y);
                    if (IsKept(player, slot) || RestockItem(player, slot) != null) reserved.Add(slot);
                }
            }
            bool IsFixed(ItemDrop.ItemData i) =>
                i.m_equipped || player.IsItemEquiped(i) || i.m_shared.m_questItem || IsKept(player, i.m_gridPos);

            // Items that landed in a restock slot need somewhere else to go. If there is no room,
            // give up those slots; otherwise sorting would push items off the end.
            List<ItemDrop.ItemData> below = inventory.GetAllItems().Where(i => i.m_gridPos.y > 0).ToList();
            int blocked = reserved.Union(below.Where(IsFixed).Select(i => i.m_gridPos)).Count(slot => slot.y > 0);
            int room = inventory.GetWidth() * (inventory.GetHeight() - 1) - blocked;
            if (below.Count(i => !IsFixed(i)) > room) reserved.RemoveWhere(slot => !IsKept(player, slot));

            Sort(inventory, firstRow: 1, isFixed: IsFixed, isReserved: reserved.Contains);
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

    /// <summary>Makes the game's own "Place stacks" leave marked slots alone too.</summary>
    [HarmonyPatch(typeof(Inventory), nameof(Inventory.StackAll))]
    internal static class Inventory_StackAll_Patch
    {
        private static bool Prefix(Inventory __instance, Inventory fromInventory, bool message, ref int __result)
        {
            Player player = Player.m_localPlayer;
            if (player == null || fromInventory != player.GetInventory() || !Items.HasMarks(player)) return true;
            __result = Items.StoreMatching(player, __instance, skipHotbar: false);
            if (message) player.Message(MessageHud.MessageType.Center, __result > 0 ? "$msg_stackall " + __result : "$msg_stackall_none");
            return false;
        }
    }
}
