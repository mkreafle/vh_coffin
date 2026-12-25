using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>
    /// Lets hungry tamed animals eat from chests marked for it. The game decides when an animal
    /// looks for food; this only acts when it found none on the ground. It runs on the computer
    /// that controls the animal, so each meal is taken once.
    /// </summary>
    internal static class AnimalFeeding
    {
        // Kept here because searching every building piece for each hungry animal would be slow.
        private static readonly List<Container> Chests = new List<Container>();

        internal static void Track(Container chest)
        {
            // Without an inventory it is only a preview of a piece being placed.
            if (chest.GetInventory() != null) Chests.Add(chest);
        }

        /// <summary>True if the animal ate something.</summary>
        internal static bool TryFeed(MonsterAI animal, Tameable tameable)
        {
            if (!Plugin.FeedAnimals.Value || tameable == null || !tameable.IsTamed() || !tameable.IsHungry()) return false;
            HashSet<string> food = new HashSet<string>(animal.m_consumeItems.Where(i => i != null).Select(i => i.m_itemData.m_shared.m_name));

            foreach (Container chest in MarkedChests(animal.transform.position))
            {
                if (FindFood(chest, food) == null) continue;
                if (!ChestAccess.IsReady(chest))
                {
                    // Another player's game controls it. The animal looks again in a few seconds.
                    // Whoever marked the chest could open it, so its builder's permission is used.
                    ChestAccess.Ask(chest, chest.GetComponent<Piece>().GetCreator());
                    continue;
                }
                // The contents may just have been updated.
                ItemDrop.ItemData item = FindFood(chest, food);
                if (item == null) continue;
                ItemDrop eaten = item.m_dropPrefab.GetComponent<ItemDrop>();
                if (!chest.GetInventory().RemoveOneItem(item)) continue;
                Eat(animal, eaten);
                return true;
            }
            return false;
        }

        /// <summary>What the game does after an animal eats something from the ground.</summary>
        private static void Eat(MonsterAI animal, ItemDrop eaten)
        {
            animal.m_onConsumedItem?.Invoke(eaten);
            animal.GetComponent<Humanoid>()?.m_consumeItemEffects.Create(animal.transform.position, Quaternion.identity);
            animal.GetComponent<ZSyncAnimation>()?.SetTrigger("consume");
        }

        private static ItemDrop.ItemData FindFood(Container chest, HashSet<string> food)
        {
            return chest.GetInventory().GetAllItems().FirstOrDefault(i => i.m_dropPrefab != null && food.Contains(i.m_shared.m_name));
        }

        /// <summary>Marked chests in range that nobody has open, nearest first.</summary>
        private static List<Container> MarkedChests(Vector3 centre)
        {
            Chests.RemoveAll(c => c == null);
            float range = Plugin.FeedRange.Value;
            return Chests
                .Where(c => (c.transform.position - centre).sqrMagnitude <= range * range && IsUsable(c))
                .OrderBy(c => (c.transform.position - centre).sqrMagnitude)
                .ToList();
        }

        private static bool IsUsable(Container chest)
        {
            ZNetView view = chest.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || chest.GetComponent<Piece>() == null || chest.GetComponent<Coffin>() != null) return false;
            return ChestRules.Load(chest).FeedsAnimals
                && !chest.IsInUse() && !ChestAccess.IsOpenElsewhere(chest)
                && ZNetScene.InActiveArea(chest.transform.position, ZNet.instance.GetReferencePosition());
        }
    }

    [HarmonyPatch(typeof(Container), "Awake")]
    internal static class Container_Awake_Patch
    {
        private static void Postfix(Container __instance) => AnimalFeeding.Track(__instance);
    }

    // The game calls this every few seconds for a hungry animal that isn't fighting.
    [HarmonyPatch(typeof(MonsterAI), "FindClosestConsumableItem")]
    internal static class MonsterAI_FindClosestConsumableItem_Patch
    {
        private static void Postfix(MonsterAI __instance, Tameable ___m_tamable, ItemDrop __result)
        {
            if (__result == null) AnimalFeeding.TryFeed(__instance, ___m_tamable);
        }
    }
}
