using System.Collections;
using System.Linq;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>
    /// "Store nearby": moves items the player carries into nearby chests that already hold some of
    /// the same item.
    /// </summary>
    internal static class ChestStacker
    {
        private static bool _running;

        internal static void Start() => _running = false;

        internal static IEnumerator Run(Player player)
        {
            if (_running || player == null || player.IsDead() || player.IsTeleporting()) yield break;
            _running = true;
            int moved = 0, chests = 0, busy = 0;
            try
            {
                foreach (Container chest in ChestAccess.Nearby(player, Plugin.StoreRange.Value))
                {
                    // Waiting for an earlier chest takes time, so check again.
                    if (!ChestAccess.CanUse(chest, player) || !HasWork(player, chest)) continue;

                    if (!ChestAccess.IsReady(chest))
                    {
                        ChestAccess.Request request = ChestAccess.Ask(chest);
                        while (chest != null && request.Waiting && ChestAccess.CanUse(chest, player) && !ChestAccess.IsReady(chest))
                        {
                            yield return null;
                        }
                        if (player == null || player.IsDead()) break;
                        if (!ChestAccess.CanUse(chest, player)) continue;
                        if (!ChestAccess.IsReady(chest))
                        {
                            busy++;
                            continue;
                        }
                    }

                    int count = Items.StoreMatching(player, chest.GetInventory(), skipHotbar: !Plugin.StoreHotbar.Value);
                    if (count > 0)
                    {
                        moved += count;
                        chests++;
                    }
                }
            }
            finally
            {
                // Also reached after an error, so one failure cannot disable the feature.
                _running = false;
            }
            if (player == null) yield break;

            string text = moved > 0
                ? $"Stored {moved} {(moved == 1 ? "item" : "items")} in {chests} {(chests == 1 ? "chest" : "chests")}"
                : "Nothing to store in nearby chests";
            if (busy > 0) text += $" ({busy} in use)";
            player.Message(MessageHud.MessageType.Center, text);
        }

        private static bool HasWork(Player player, Container chest)
        {
            return player.GetInventory().GetAllItems().Any(i =>
                Items.MayStore(player, i, !Plugin.StoreHotbar.Value) && chest.GetInventory().ContainsItemByName(i.m_shared.m_name));
        }
    }
}
