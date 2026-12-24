using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>
    /// "Store nearby" and "Restock": move items between the player and nearby chests, one chest at
    /// a time, nearest first.
    /// </summary>
    internal static class ChestStacker
    {
        private sealed class Tally
        {
            internal int Moved;
            internal int Chests;
            internal int Busy;
        }

        private static bool _running;

        internal static void Start() => _running = false;

        /// <summary>Puts items the player carries into chests that already hold some of the same item.</summary>
        internal static IEnumerator Run(Player player)
        {
            Tally tally = new Tally();
            return Visit(player, tally,
                chest => player.GetInventory().GetAllItems().Any(i =>
                    Items.MayStore(player, i, !Plugin.StoreHotbar.Value) && chest.ContainsItemByName(i.m_shared.m_name)),
                chest => Items.StoreMatching(player, chest, skipHotbar: !Plugin.StoreHotbar.Value),
                () => tally.Moved > 0
                    ? $"Stored {Count(tally.Moved, "item")} in {Count(tally.Chests, "chest")}"
                    : "Nothing to store in nearby chests");
        }

        /// <summary>Fills the slots the player marked for restocking.</summary>
        internal static IEnumerator Restock(Player player)
        {
            if (player != null && !Items.HasRestockMarks(player))
            {
                player.Message(MessageHud.MessageType.Center, "Nothing is marked for restocking. Alt + click an item twice to mark it");
                return Enumerable.Empty<object>().GetEnumerator();
            }
            Tally tally = new Tally();
            bool tooHeavy = false;
            return Visit(player, tally,
                chest => Items.CanRestock(player, chest),
                chest =>
                {
                    int moved = Items.Restock(player, chest, out bool limited);
                    tooHeavy |= limited;
                    return moved;
                },
                () => (tally.Moved > 0
                        ? $"Restocked {Count(tally.Moved, "item")} from {Count(tally.Chests, "chest")}"
                        : tooHeavy ? "Nothing restocked" : "Nothing to restock from nearby chests")
                    + (tooHeavy ? ". You can't carry any more" : ""));
        }

        private static string Count(int number, string noun) => $"{number} {noun}{(number == 1 ? "" : "s")}";

        private static IEnumerator Visit(Player player, Tally tally, Func<Inventory, bool> hasWork, Func<Inventory, int> work, Func<string> summary)
        {
            if (_running || player == null || player.IsDead() || player.IsTeleporting()) yield break;
            _running = true;
            try
            {
                foreach (Container chest in ChestAccess.Nearby(player, Plugin.StoreRange.Value))
                {
                    // Waiting for an earlier chest takes time, so check again.
                    if (!ChestAccess.CanUse(chest, player) || !hasWork(chest.GetInventory())) continue;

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
                            tally.Busy++;
                            continue;
                        }
                    }

                    int count = work(chest.GetInventory());
                    if (count > 0)
                    {
                        tally.Moved += count;
                        tally.Chests++;
                    }
                }
            }
            finally
            {
                // Also reached after an error, so one failure cannot disable the feature.
                _running = false;
            }
            if (player == null) yield break;

            string text = summary();
            if (tally.Busy > 0) text += $" ({tally.Busy} in use)";
            player.Message(MessageHud.MessageType.Center, text);
        }
    }
}
