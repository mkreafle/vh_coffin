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

        /// <summary>Puts items the player carries into chests whose rules list them, or that already hold some.</summary>
        internal static IEnumerator Run(Player player)
        {
            Tally tally = new Tally();
            return Visit(player, tally,
                chest => ChestRules.Load(chest).Order,
                chest =>
                {
                    ChestRules rules = ChestRules.Load(chest);
                    return player.GetInventory().GetAllItems().Any(i =>
                        Items.MayStore(player, i, !Plugin.StoreHotbar.Value) && rules.Accepts(i, chest.GetInventory()));
                },
                chest =>
                {
                    ChestRules rules = ChestRules.Load(chest);
                    return Items.StoreMatching(player, chest.GetInventory(), !Plugin.StoreHotbar.Value, i => rules.Accepts(i, chest.GetInventory()));
                },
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
                chest => 0,
                chest => Items.CanRestock(player, chest.GetInventory()),
                chest =>
                {
                    int moved = Items.Restock(player, chest.GetInventory(), out bool limited);
                    tooHeavy |= limited;
                    return moved;
                },
                () => (tally.Moved > 0
                        ? $"Restocked {Count(tally.Moved, "item")} from {Count(tally.Chests, "chest")}"
                        : tooHeavy ? "Nothing restocked" : "Nothing to restock from nearby chests")
                    + (tooHeavy ? ". You can't carry any more" : ""));
        }

        private static string Count(int number, string noun) => $"{number} {noun}{(number == 1 ? "" : "s")}";

        private static IEnumerator Visit(Player player, Tally tally, Func<Container, int> order,
            Func<Container, bool> hasWork, Func<Container, int> work, Func<string> summary)
        {
            if (_running || player == null || player.IsDead() || player.IsTeleporting()) yield break;
            _running = true;
            try
            {
                foreach (Container chest in ChestAccess.Nearby(player, Plugin.StoreRange.Value).OrderBy(order))
                {
                    // Waiting for an earlier chest takes time, so check again.
                    if (!ChestAccess.CanUse(chest, player) || !hasWork(chest)) continue;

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

                    int count = work(chest);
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
