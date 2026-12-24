using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace CoffinChest
{
    /// <summary>
    /// Lets "use" on a fire, smelter, oven or shield generator take fuel from a nearby chest.
    ///
    /// The game's own method decides whether fuel is needed; this only widens where it looks once
    /// it asks. Mods that make fires burn for free stop that method earlier, so with them nothing
    /// is taken from chests.
    /// </summary>
    internal static class ChestFuel
    {
        internal struct State
        {
            internal bool Active;
            internal int Previous;
        }

        private static readonly List<string> Missing = new List<string>();
        private static bool _active;

        internal static State Begin(Humanoid user)
        {
            Player player = user as Player;
            if (_active || !Plugin.UseFuel.Value || player == null) return default;
            Missing.Clear();
            _active = true;
            return new State { Active = true, Previous = ChestMaterials.BeginSpending(player) };
        }

        /// <summary>The game looked for this item and neither the player nor a chest we control has it.</summary>
        internal static void NotFound(Inventory inventory, string name)
        {
            if (_active && ChestMaterials.IsSpending(inventory)) Missing.Add(name);
        }

        internal static void End(State state, Humanoid user, bool added)
        {
            if (!state.Active) return;
            _active = false;
            ChestMaterials.End(state.Previous);
            if (added || Missing.Count == 0) return;

            Player player = (Player)user;
            List<Container> chests = ChestAccess.Nearby(player, Plugin.UseRange.Value).Where(c => !ChestAccess.IsOpenElsewhere(c)).ToList();
            foreach (string name in Missing)
            {
                Container chest = chests.FirstOrDefault(c => c.GetInventory().HaveItem(name));
                if (chest == null) continue;
                // Another player's game controls it. Holding the key tries again by itself.
                ChestAccess.Ask(chest);
                player.Message(MessageHud.MessageType.Center, "Getting fuel from a nearby chest. Hold the key or try again.");
                return;
            }
        }
    }

    [HarmonyPatch(typeof(Fireplace), nameof(Fireplace.Interact))]
    internal static class Fireplace_Interact_Patch
    {
        private static void Prefix(Humanoid user, out ChestFuel.State __state) => __state = ChestFuel.Begin(user);
        private static void Finalizer(Humanoid user, bool __result, ChestFuel.State __state) => ChestFuel.End(__state, user, __result);
    }

    [HarmonyPatch(typeof(Smelter), "OnAddFuel")]
    internal static class Smelter_OnAddFuel_Patch
    {
        private static void Prefix(Humanoid user, out ChestFuel.State __state) => __state = ChestFuel.Begin(user);
        private static void Finalizer(Humanoid user, bool __result, ChestFuel.State __state) => ChestFuel.End(__state, user, __result);
    }

    [HarmonyPatch(typeof(CookingStation), "OnAddFuelSwitch")]
    internal static class CookingStation_OnAddFuelSwitch_Patch
    {
        private static void Prefix(Humanoid user, out ChestFuel.State __state) => __state = ChestFuel.Begin(user);
        private static void Finalizer(Humanoid user, bool __result, ChestFuel.State __state) => ChestFuel.End(__state, user, __result);
    }

    [HarmonyPatch(typeof(ShieldGenerator), "OnAddFuel")]
    internal static class ShieldGenerator_OnAddFuel_Patch
    {
        private static void Prefix(Humanoid user, out ChestFuel.State __state) => __state = ChestFuel.Begin(user);
        private static void Finalizer(Humanoid user, bool __result, ChestFuel.State __state) => ChestFuel.End(__state, user, __result);
    }
}
