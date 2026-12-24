using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>
    /// Lets crafting and building use materials from nearby chests.
    ///
    /// The game counts and removes materials through the player's inventory. While it is running one
    /// of its crafting or building methods, and only then, those calls also include chests:
    ///  - Showing: what menus display. Counts every usable chest nearby.
    ///  - Spending: the moment of crafting or building. Counts only chests this computer controls,
    ///    with current contents, so what was counted is really there to remove.
    /// </summary>
    internal static class ChestMaterials
    {
        private enum Mode { Off, Showing, Spending }

        private const float CountLifetime = 0.25f;
        private const float PrepareSeconds = 0.5f;

        private static Mode _mode;
        private static List<Container> _ready;
        private static int _quality = 1;
        private static int _times = 1;
        private static float _nextPrepare;
        private static float _countedAt;
        private static readonly Dictionary<string, List<KeyValuePair<int, int>>> Counted = new Dictionary<string, List<KeyValuePair<int, int>>>();

        internal static void Start()
        {
            _mode = Mode.Off;
            _ready = null;
            _nextPrepare = 0f;
            _countedAt = float.MinValue;
        }

        // Scopes. Each returns the previous mode, to be restored when the game's method ends.

        internal static int BeginShowing(Player player) => Begin(player, _mode == Mode.Spending ? Mode.Spending : Mode.Showing);

        /// <summary>For menus the game redraws in the middle of crafting.</summary>
        internal static int BeginMenu(Player player) => Begin(player, Mode.Showing);

        internal static int BeginSpending(Player player, int quality = 1, int times = 1)
        {
            int previous = Begin(player, Mode.Spending);
            if (_mode == Mode.Spending && previous != (int)Mode.Spending)
            {
                _ready = null;
                _quality = quality;
                _times = times;
            }
            return previous;
        }

        internal static void End(int previous) => _mode = (Mode)previous;

        private static int Begin(Player player, Mode mode)
        {
            int previous = (int)_mode;
            // With free building on, the game still removes whatever it finds; leave chests alone.
            bool enabled = Plugin.UseChests.Value && player != null && player == Player.m_localPlayer && !player.NoCostCheat();
            _mode = enabled ? mode : Mode.Off;
            return previous;
        }

        /// <summary>
        /// Chests that can be spent from. Found when first needed, then kept: nothing else can
        /// change them before the game's method returns.
        /// </summary>
        private static List<Container> Ready =>
            _ready ?? (_ready = ChestAccess.Nearby(Player.m_localPlayer, Plugin.UseRange.Value).Where(ChestAccess.IsReady).ToList());

        internal static bool IsSpending(Inventory inventory) => _mode == Mode.Spending && Applies(inventory);

        private static bool Applies(Inventory inventory)
        {
            return _mode != Mode.Off && Player.m_localPlayer != null && inventory == Player.m_localPlayer.GetInventory();
        }

        private static int Carried(Inventory inventory, string name, int quality)
        {
            Mode mode = _mode;
            _mode = Mode.Off;
            try { return inventory.CountItems(name, quality); }
            finally { _mode = mode; }
        }

        /// <summary>How many of an item chests add to the player's own count.</summary>
        internal static int Extra(Inventory inventory, string name, int quality)
        {
            if (name == null || !Applies(inventory)) return 0;
            if (_mode == Mode.Spending) return Ready.Sum(c => c.GetInventory().CountItems(name, quality));

            if (Time.time - _countedAt > CountLifetime || Time.time < _countedAt) CountAll();
            return Counted.TryGetValue(name, out List<KeyValuePair<int, int>> counts)
                ? counts.Where(c => quality < 0 || c.Key == quality).Sum(c => c.Value)
                : 0;
        }

        /// <summary>Menus ask for hundreds of counts per frame, so they share one short-lived tally.</summary>
        private static void CountAll()
        {
            _countedAt = Time.time;
            Counted.Clear();
            foreach (Container chest in ChestAccess.Nearby(Player.m_localPlayer, Plugin.UseRange.Value))
            {
                if (ChestAccess.IsOpenElsewhere(chest)) continue;
                foreach (ItemDrop.ItemData item in chest.GetInventory().GetAllItems())
                {
                    if (item.m_worldLevel < Game.m_worldLevel) continue;
                    if (!Counted.TryGetValue(item.m_shared.m_name, out List<KeyValuePair<int, int>> counts))
                    {
                        Counted[item.m_shared.m_name] = counts = new List<KeyValuePair<int, int>>();
                    }
                    counts.Add(new KeyValuePair<int, int>(item.m_quality, item.m_stack));
                }
            }
        }

        /// <summary>
        /// Takes from chests what the player does not carry. Returns how many are left for the game
        /// to remove from the player.
        /// </summary>
        internal static int Spend(Inventory inventory, string name, int amount, int quality)
        {
            if (_mode != Mode.Spending || !Applies(inventory)) return amount;
            int carried = Carried(inventory, name, quality);
            int missing = amount - carried;
            if (missing <= 0) return amount;

            foreach (Container chest in Ready)
            {
                int take = Math.Min(missing, chest.GetInventory().CountItems(name, quality));
                if (take <= 0) continue;
                chest.GetInventory().RemoveItem(name, take, quality);
                missing -= take;
                if (missing == 0) break;
            }
            _countedAt = float.MinValue;
            if (missing > 0) Plugin.Log.LogWarning($"{missing} x {name} could not be taken from nearby chests.");
            return carried;
        }

        /// <summary>An example of the item from a chest, for recipes that use any one of several ingredients.</summary>
        internal static ItemDrop.ItemData FindIngredient(Player player, Recipe recipe, int quality, int times, int amount)
        {
            Inventory carried = player.GetInventory();
            IEnumerable<Container> chests = _mode == Mode.Spending
                ? Ready
                : ChestAccess.Nearby(player, Plugin.UseRange.Value).Where(c => !ChestAccess.IsOpenElsewhere(c));
            List<ItemDrop.ItemData> items = chests.SelectMany(c => c.GetInventory().GetAllItems()).ToList();
            CraftingStation station = player.GetCurrentCraftingStation();
            bool upgrader = station != null && station.m_upgrader;
            // The price belongs to one ingredient, so only one with that price can be the match.
            foreach (Piece.Requirement requirement in recipe.m_resources.Where(r =>
                r.m_resItem != null && r.m_upgraderResource == upgrader && r.GetAmount(quality) * times == amount))
            {
                string name = requirement.m_resItem.m_itemData.m_shared.m_name;
                ItemDrop.ItemData found = items
                    .Where(i => i.m_shared.m_name == name && i.m_worldLevel >= Game.m_worldLevel)
                    .OrderBy(i => i.m_quality)
                    .FirstOrDefault(i => carried.CountItems(name, i.m_quality) >= amount);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Whether a material that has to come from a chest was made with cheats.</summary>
        internal static bool WouldUseCheated(Inventory inventory, Piece.Requirement[] requirements)
        {
            if (_mode != Mode.Spending || !Applies(inventory)) return false;
            return requirements.Where(r => r.m_resItem != null).Any(r =>
            {
                string name = r.m_resItem.m_itemData.m_shared.m_name;
                return Carried(inventory, name, -1) < r.GetAmount(_quality) * _times
                    && Ready.Any(c => c.GetInventory().ItemCheated(name));
            });
        }

        // Getting control of chests ahead of time.

        internal static void Update()
        {
            Player player = Player.m_localPlayer;
            if (player == null || !Plugin.UseChests.Value || Time.time < _nextPrepare || !player.InPlaceMode()) return;
            _nextPrepare = Time.time + PrepareSeconds;
            Piece piece = player.GetSelectedPiece();
            if (piece != null && !IsFree(player, piece)) Prepare(player, piece.m_resources, r => r.m_amount);
        }

        private static bool IsFree(Player player, Piece piece)
        {
            return piece.m_repairPiece || piece.m_removePiece || player.NoCostCheat() || ZoneSystem.instance.GetGlobalKey(piece.FreeBuildKey());
        }

        internal static void PrepareCraft(Player player, Recipe recipe, int quality, int multiplier)
        {
            if (!Plugin.UseChests.Value || player == null || recipe == null || player.NoCostCheat()) return;
            Prepare(player, recipe.m_resources, r => r.GetAmount(quality) * multiplier);
        }

        /// <summary>Asks for control of enough nearby chests to cover what the player does not carry.</summary>
        private static void Prepare(Player player, Piece.Requirement[] requirements, Func<Piece.Requirement, int> amount)
        {
            List<Container> chests = ChestAccess.Nearby(player, Plugin.UseRange.Value)
                .Where(c => !ChestAccess.IsOpenElsewhere(c))
                // Prefer chests already controlled, so two builders do not keep taking them from each other.
                .OrderBy(c => ChestAccess.IsReady(c) ? 0 : 1)
                .ToList();
            foreach (Piece.Requirement requirement in requirements.Where(r => r.m_resItem != null))
            {
                ItemDrop.ItemData.SharedData item = requirement.m_resItem.m_itemData.m_shared;
                int missing = amount(requirement) - Carried(player.GetInventory(), item.m_name, -1);
                foreach (Container chest in chests)
                {
                    if (missing <= 0) break;
                    int count = chest.GetInventory().CountItems(item.m_name);
                    if (count == 0) continue;
                    if (!ChestAccess.IsReady(chest)) ChestAccess.Ask(chest);
                    // Recipes need all of one quality, so a mixed total proves nothing.
                    if (item.m_maxQuality <= 1) missing -= count;
                }
            }
        }

        /// <summary>A message saying why the piece cannot be paid for this instant, or null if it can.</summary>
        internal static string WhyCannotPay(Player player, Piece piece)
        {
            if (!Plugin.UseChests.Value || player != Player.m_localPlayer || IsFree(player, piece)) return null;
            // Not affordable even on paper: not ours to judge.
            if (!player.HaveRequirements(piece, Player.RequirementMode.CanBuild)) return null;
            int previous = BeginSpending(player);
            try
            {
                if (player.HaveRequirements(piece, Player.RequirementMode.CanBuild)) return null;
            }
            finally
            {
                End(previous);
            }
            Prepare(player, piece.m_resources, r => r.m_amount);
            return "Getting materials from nearby chests. Try again in a moment.";
        }
    }

    // What the game counts and removes.

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.CountItems))]
    internal static class Inventory_CountItems_Patch
    {
        private static void Postfix(Inventory __instance, string name, int quality, ref int __result)
        {
            __result += ChestMaterials.Extra(__instance, name, quality);
        }
    }

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.HaveItem), typeof(string), typeof(bool))]
    internal static class Inventory_HaveItem_Patch
    {
        private static void Postfix(Inventory __instance, string name, ref bool __result)
        {
            if (__result) return;
            __result = ChestMaterials.Extra(__instance, name, -1) > 0;
            if (!__result) ChestFuel.NotFound(__instance, name);
        }
    }

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.RemoveItem), typeof(string), typeof(int), typeof(int), typeof(bool))]
    internal static class Inventory_RemoveItem_Patch
    {
        private static void Prefix(Inventory __instance, string name, ref int amount, int itemQuality)
        {
            amount = ChestMaterials.Spend(__instance, name, amount, itemQuality);
        }
    }

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.ItemCheated), typeof(Piece.Requirement[]), typeof(int), typeof(bool))]
    internal static class Inventory_ItemCheated_Patch
    {
        private static void Postfix(Inventory __instance, Piece.Requirement[] resources, ref bool __result)
        {
            if (!__result) __result = ChestMaterials.WouldUseCheated(__instance, resources);
        }
    }

    // When it does so for crafting or building. Finalizers run even if the method fails.

    [HarmonyPatch(typeof(Player), "HaveRequirementItems")]
    internal static class Player_HaveRequirementItems_Patch
    {
        private static void Prefix(Player __instance, out int __state) => __state = ChestMaterials.BeginShowing(__instance);
        private static void Finalizer(int __state) => ChestMaterials.End(__state);
    }

    [HarmonyPatch(typeof(Player), nameof(Player.HaveRequirements), typeof(Piece), typeof(Player.RequirementMode))]
    internal static class Player_HaveRequirements_Patch
    {
        private static void Prefix(Player __instance, out int __state) => __state = ChestMaterials.BeginShowing(__instance);
        private static void Finalizer(int __state) => ChestMaterials.End(__state);
    }

    [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.SetupRequirement))]
    internal static class InventoryGui_SetupRequirement_Patch
    {
        private static void Prefix(Player player, out int __state) => __state = ChestMaterials.BeginShowing(player);
        private static void Finalizer(int __state) => ChestMaterials.End(__state);
    }

    [HarmonyPatch(typeof(Player), nameof(Player.GetFirstRequiredItem))]
    internal static class Player_GetFirstRequiredItem_Patch
    {
        private static void Prefix(Player __instance, out int __state) => __state = ChestMaterials.BeginShowing(__instance);

        // The game found enough, but looks for the item itself only in the player's inventory.
        private static void Postfix(Player __instance, Recipe recipe, int qualityLevel, int craftMultiplier, int amount, ref ItemDrop.ItemData __result)
        {
            if (__result == null && amount > 0) __result = ChestMaterials.FindIngredient(__instance, recipe, qualityLevel, craftMultiplier, amount);
        }

        private static void Finalizer(int __state) => ChestMaterials.End(__state);
    }

    [HarmonyPatch(typeof(Player), nameof(Player.ConsumeResources))]
    internal static class Player_ConsumeResources_Patch
    {
        private static void Prefix(Player __instance, out int __state) => __state = ChestMaterials.BeginSpending(__instance);
        private static void Finalizer(int __state) => ChestMaterials.End(__state);
    }

    [HarmonyPatch(typeof(InventoryGui), "UpdateCraftingPanel")]
    internal static class InventoryGui_UpdateCraftingPanel_Patch
    {
        private static void Prefix(out int __state) => __state = ChestMaterials.BeginMenu(Player.m_localPlayer);
        private static void Finalizer(int __state) => ChestMaterials.End(__state);
    }

    // Crafting takes a couple of seconds, which is the time needed to get control of the chests.
    [HarmonyPatch(typeof(InventoryGui), "OnCraftPressed")]
    internal static class InventoryGui_OnCraftPressed_Patch
    {
        private static void Postfix(Recipe ___m_craftRecipe, ItemDrop.ItemData ___m_craftUpgradeItem, bool ___m_multiCrafting, int ___m_multiCraftAmount)
        {
            ChestMaterials.PrepareCraft(Player.m_localPlayer, ___m_craftRecipe,
                ___m_craftUpgradeItem == null ? 1 : ___m_craftUpgradeItem.m_quality + 1, ___m_multiCrafting ? ___m_multiCraftAmount : 1);
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
    internal static class InventoryGui_DoCrafting_Patch
    {
        private static bool Prefix(Player player, Recipe ___m_craftRecipe, ItemDrop.ItemData ___m_craftUpgradeItem,
            bool ___m_multiCrafting, int ___m_multiCraftAmount, out int __state)
        {
            int quality = ___m_craftUpgradeItem == null ? 1 : ___m_craftUpgradeItem.m_quality + 1;
            int times = ___m_multiCrafting ? ___m_multiCraftAmount : 1;
            bool free = player.NoCostCheat() || ZoneSystem.instance.GetGlobalKey(GlobalKeys.NoCraftCost);
            bool shown = ___m_craftRecipe != null && player.HaveRequirements(___m_craftRecipe, false, quality, times);
            __state = ChestMaterials.BeginSpending(player, quality, times);
            if (___m_craftRecipe == null || free || player.HaveRequirements(___m_craftRecipe, false, quality, times)) return true;
            // The game would cancel here too, but without a word, and for some recipes with an error.
            if (shown) player.Message(MessageHud.MessageType.Center, "Could not get the materials from a nearby chest. Try again.");
            return false;
        }

        private static void Finalizer(int __state) => ChestMaterials.End(__state);
    }
}
