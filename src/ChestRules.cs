using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace CoffinChest
{
    /// <summary>
    /// What "Store nearby" puts in a chest: categories, specific items, or both. Saved on the
    /// chest, so everyone shares it. It never limits what players put in by hand. Also holds the
    /// chest's "feeds animals" switch, which has no effect on storing.
    /// </summary>
    internal sealed class ChestRules
    {
        internal const int MaxItems = 16;
        private const string Key = "CoffinChest_Rules";
        private const string CategoryPrefix = "c:";
        private const string ItemPrefix = "i:";
        private const string FeedMark = "feed";

        internal readonly HashSet<Category> Categories = new HashSet<Category>();
        /// <summary>Prefab names, in the order they were added.</summary>
        internal readonly List<string> Items = new List<string>();

        /// <summary>Whether tamed animals may eat from this chest.</summary>
        internal bool FeedsAnimals;

        /// <summary>No rules about what to store.</summary>
        internal bool IsEmpty => Categories.Count == 0 && Items.Count == 0;

        internal static ChestRules Load(Container chest)
        {
            ChestRules rules = new ChestRules();
            string saved = chest.GetComponent<ZNetView>().GetZDO()?.GetString(Key) ?? "";
            foreach (string part in saved.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part == FeedMark) rules.FeedsAnimals = true;
                else if (part.StartsWith(ItemPrefix, StringComparison.Ordinal)) rules.AddItem(part.Substring(ItemPrefix.Length));
                // Skips categories this version does not know.
                else if (part.StartsWith(CategoryPrefix, StringComparison.Ordinal)
                    && Enum.TryParse(part.Substring(CategoryPrefix.Length), out Category category)
                    && Enum.IsDefined(typeof(Category), category))
                {
                    rules.Categories.Add(category);
                }
            }
            return rules;
        }

        /// <summary>Only for a chest this computer controls, such as the one the player has open.</summary>
        internal void Save(Container chest)
        {
            IEnumerable<string> parts = Categories.OrderBy(c => c).Select(c => CategoryPrefix + c).Concat(Items.Select(i => ItemPrefix + i));
            if (FeedsAnimals) parts = parts.Concat(new[] { FeedMark });
            chest.GetComponent<ZNetView>().GetZDO().Set(Key, string.Join("|", parts));
        }

        internal bool AddItem(string prefab)
        {
            if (string.IsNullOrEmpty(prefab) || Items.Contains(prefab) || Items.Count >= MaxItems) return false;
            Items.Add(prefab);
            return true;
        }

        /// <summary>Whether to store this item here. Without rules, a chest takes more of what it has.</summary>
        internal bool Accepts(ItemDrop.ItemData item, Inventory contents)
        {
            if (IsEmpty) return contents.ContainsItemByName(item.m_shared.m_name);
            return Categories.Contains(Category.Anything)
                || (item.m_dropPrefab != null && Items.Contains(item.m_dropPrefab.name))
                || (Categories.Count > 0 && Categories.Contains(ItemCategories.Of(item)));
        }

        /// <summary>The most specific chests are filled first, and "anything else" gets what is left.</summary>
        internal int Order
        {
            get
            {
                if (Categories.Contains(Category.Anything)) return 3;
                if (Items.Count > 0) return 0;
                return Categories.Count > 0 ? 1 : 2;
            }
        }

        internal string Describe()
        {
            List<string> parts = Categories.OrderBy(c => c).Select(ItemCategories.Name).ToList();
            parts.AddRange(Items.Select(DisplayName));
            const int shown = 4;
            return string.Join(", ", parts.Take(shown)) + (parts.Count > shown ? $" and {parts.Count - shown} more" : "");
        }

        internal static ItemDrop FindItem(string prefab)
        {
            UnityEngine.GameObject found = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            return found != null ? found.GetComponent<ItemDrop>() : null;
        }

        private static string DisplayName(string prefab)
        {
            ItemDrop item = FindItem(prefab);
            return item != null ? item.m_itemData.m_shared.m_name : prefab;
        }
    }

    /// <summary>Shows a chest's rules when looking at it.</summary>
    [HarmonyPatch(typeof(Container), nameof(Container.GetHoverText))]
    internal static class Container_GetHoverText_Patch
    {
        private static void Postfix(Container __instance, ref string __result)
        {
            ZNetView view = __instance.GetComponent<ZNetView>();
            if (string.IsNullOrEmpty(__result) || view == null || !view.IsValid()) return;
            ChestRules rules = ChestRules.Load(__instance);
            if (!rules.IsEmpty) __result += Localization.instance.Localize("\n<color=#9fd0ff>Stores: " + rules.Describe() + "</color>");
            if (rules.FeedsAnimals) __result += "\n<color=#9fd0ff>Feeds tamed animals</color>";
        }
    }
}
