using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CoffinChest
{
    // Saved by name on chests, so renaming one would lose it from existing rules.
    internal enum Category
    {
        Food,
        Meads,
        Wood,
        OresAndMetals,
        OtherMaterials,
        Weapons,
        Armor,
        Ammo,
        Trophies,
        Anything,
    }

    /// <summary>
    /// Sorts every item into one category. Materials are told apart by what the game does with
    /// them (smelting, cooking, recipes) so that items from other mods mostly fall into place too.
    /// </summary>
    internal static class ItemCategories
    {
        private static readonly Dictionary<Category, string> Names = new Dictionary<Category, string>
        {
            { Category.Food, "Food and ingredients" },
            { Category.Meads, "Meads" },
            { Category.Wood, "Wood" },
            { Category.OresAndMetals, "Ores and metals" },
            { Category.OtherMaterials, "Other materials" },
            { Category.Weapons, "Weapons and tools" },
            { Category.Armor, "Armor" },
            { Category.Ammo, "Ammo and bait" },
            { Category.Trophies, "Trophies" },
            { Category.Anything, "Anything else" },
        };

        private static readonly string[] WoodPrefabs = { "Wood", "FineWood", "RoundLog", "ElderBark", "YggdrasilWood", "Blackwood", "Frostwood" };

        // The rules below miss these, mostly because the game also uses them for something else.
        private static readonly string[] MetalPrefabs = { "Flametal", "FlametalOre" };
        private static readonly string[] FoodPrefabs = { "Barley", "OatFlour", "Turnip", "Thistle", "Dandelion", "FishAnglerRaw" };
        private static readonly string[] FoodPrefixes = { "Spice", "Feast" };

        // Prefab names of materials that belong somewhere other than "other materials".
        private static Dictionary<string, Category> _materials;

        internal static void Start() => _materials = null;

        internal static string Name(Category category) => Names[category];

        internal static Category Of(ItemDrop.ItemData item)
        {
            ItemDrop.ItemData.SharedData shared = item.m_shared;
            switch (shared.m_itemType)
            {
                case ItemDrop.ItemData.ItemType.Consumable:
                    return shared.m_food > 0f || shared.m_foodStamina > 0f || shared.m_foodEitr > 0f ? Category.Food : Category.Meads;
                case ItemDrop.ItemData.ItemType.Fish:
                    return Category.Food;
                case ItemDrop.ItemData.ItemType.OneHandedWeapon:
                case ItemDrop.ItemData.ItemType.TwoHandedWeapon:
                case ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft:
                case ItemDrop.ItemData.ItemType.Bow:
                case ItemDrop.ItemData.ItemType.Shield:
                case ItemDrop.ItemData.ItemType.Torch:
                case ItemDrop.ItemData.ItemType.Tool:
                case ItemDrop.ItemData.ItemType.Attach_Atgeir:
                    return Category.Weapons;
                case ItemDrop.ItemData.ItemType.Helmet:
                case ItemDrop.ItemData.ItemType.Chest:
                case ItemDrop.ItemData.ItemType.Legs:
                case ItemDrop.ItemData.ItemType.Hands:
                case ItemDrop.ItemData.ItemType.Shoulder:
                case ItemDrop.ItemData.ItemType.Utility:
                case ItemDrop.ItemData.ItemType.Trinket:
                    return Category.Armor;
                case ItemDrop.ItemData.ItemType.Ammo:
                case ItemDrop.ItemData.ItemType.AmmoNonEquipable:
                    return Category.Ammo;
                case ItemDrop.ItemData.ItemType.Trophy:
                    return Category.Trophies;
            }
            if (_materials == null) _materials = FindMaterials();
            return item.m_dropPrefab != null && _materials.TryGetValue(item.m_dropPrefab.name, out Category category)
                ? category
                : Category.OtherMaterials;
        }

        private static Dictionary<string, Category> FindMaterials()
        {
            HashSet<string> metals = new HashSet<string>();
            HashSet<string> food = new HashSet<string>();
            HashSet<string> meads = new HashSet<string>();
            HashSet<string> otherUse = new HashSet<string>();

            foreach (GameObject prefab in ZNetScene.instance.m_prefabs.Where(p => p != null))
            {
                Smelter smelter = prefab.GetComponent<Smelter>();
                // Coal-fired: the smelter and blast furnace, but not the windmill or spinning wheel.
                if (smelter != null && smelter.m_fuelItem != null && smelter.m_fuelItem.name == "Coal")
                {
                    foreach (Smelter.ItemConversion conversion in smelter.m_conversion)
                    {
                        Add(metals, conversion.m_from);
                        Add(metals, conversion.m_to);
                    }
                }
                CookingStation cooking = prefab.GetComponent<CookingStation>();
                if (cooking != null)
                {
                    // Moulds for weapons and armor are baked in an oven too.
                    foreach (CookingStation.ItemConversion conversion in cooking.m_conversion.Where(c => IsEaten(c.m_to))) Add(food, conversion.m_from);
                }
                Fermenter fermenter = prefab.GetComponent<Fermenter>();
                if (fermenter != null) fermenter.m_conversion.ForEach(c => Add(meads, c.m_from));
                Piece piece = prefab.GetComponent<Piece>();
                if (piece != null && prefab.GetComponent<ItemDrop>() == null)
                {
                    foreach (Piece.Requirement requirement in piece.m_resources) Add(otherUse, requirement.m_resItem);
                }
            }

            List<Recipe> recipes = ObjectDB.instance.m_recipes
                .Where(r => r != null && r.m_item != null && r.m_resources.Any(q => q.m_resItem != null)).ToList();
            // Alloys, and things made of nothing but metal. Twice, because nails are made of alloys.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (Recipe recipe in recipes.Where(r => IsMaterial(r.m_item) &&
                    r.m_resources.Where(q => q.m_resItem != null).All(q => metals.Contains(q.m_resItem.name))))
                {
                    metals.Add(recipe.m_item.name);
                }
            }
            // Ingredients that are good for nothing but cooking and brewing.
            HashSet<string> cooked = new HashSet<string>();
            foreach (Recipe recipe in recipes)
            {
                bool edible = food.Contains(recipe.m_item.name) || meads.Contains(recipe.m_item.name)
                    || IsEaten(recipe.m_item);
                foreach (Piece.Requirement requirement in recipe.m_resources) Add(edible ? cooked : otherUse, requirement.m_resItem);
            }
            cooked.ExceptWith(otherUse);
            food.UnionWith(cooked);

            Dictionary<string, Category> found = new Dictionary<string, Category>();
            food.UnionWith(FoodPrefabs);
            food.UnionWith(ObjectDB.instance.m_items.Select(i => i.name).Where(n => FoodPrefixes.Any(p => n.StartsWith(p, System.StringComparison.Ordinal))));
            metals.UnionWith(MetalPrefabs);
            foreach (string name in food) found[name] = Category.Food;
            foreach (string name in meads) found[name] = Category.Meads;
            foreach (string name in metals) found[name] = Category.OresAndMetals;
            foreach (string name in WoodPrefabs) found[name] = Category.Wood;
            return found;
        }

        private static bool IsEaten(ItemDrop item) =>
            item != null && item.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Consumable;

        private static bool IsMaterial(ItemDrop item) => item.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Material;

        private static void Add(HashSet<string> names, ItemDrop item)
        {
            if (item != null) names.Add(item.name);
        }
    }
}
