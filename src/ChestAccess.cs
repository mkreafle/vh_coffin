using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>
    /// Finds chests near the player and gets permission to change them. Only one computer at a time
    /// controls a chest; this uses the game's own request to take that over, which its current
    /// controller refuses while the chest is open.
    /// </summary>
    internal static class ChestAccess
    {
        /// <summary>
        /// The game loads a square around the player that, with standard settings, reaches at least
        /// this far wherever they stand. It takes control of anything outside that square away.
        /// </summary>
        internal const float MaxRange = 64f;

        internal const float AnswerSeconds = 1.5f;
        private const float LateReplySeconds = 10f;

        internal sealed class Request
        {
            internal float Sent;
            internal bool Denied;
            internal bool Fulfilled;
            internal int RepliesExpected;

            internal bool Waiting => !Denied && Time.time - Sent < AnswerSeconds;
        }

        private static readonly MethodInfo LoadSaved = AccessTools.Method(typeof(Container), "Load");
        private static readonly Dictionary<Container, Request> Requests = new Dictionary<Container, Request>();

        internal static void Start() => Requests.Clear();

        /// <summary>Chests the player may use, nearest first.</summary>
        internal static List<Container> Nearby(Player player, float range)
        {
            Vector3 centre = player.transform.position;
            List<Piece> pieces = new List<Piece>();
            Piece.GetAllPiecesInRadius(centre, range, pieces);
            return pieces
                .Where(p => p.IsPlacedByPlayer())
                .Select(p => p.GetComponent<Container>())
                .Where(c => CanUse(c, player))
                .OrderBy(c => (c.transform.position - centre).sqrMagnitude)
                .ToList();
        }

        internal static bool CanUse(Container chest, Player player)
        {
            // Coffins are left out on purpose: what is in one belongs to whoever died.
            if (chest == null || chest.GetInventory() == null || chest.GetComponent<Coffin>() != null) return false;
            // Carts and ships keep their storage on a different object.
            ZNetView view = chest.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || chest.m_wagon != null || chest.m_rootObjectOverride != null) return false;
            // The loaded area is smaller on the lowest simulation distance.
            if (!ZNetScene.InActiveArea(chest.transform.position, player.transform.position)) return false;
            if (chest.m_checkGuardStone && !PrivateArea.CheckAccess(chest.transform.position, 0f, false)) return false;
            switch (chest.m_privacy)
            {
                case Container.PrivacySetting.Public: return true;
                case Container.PrivacySetting.Private: return chest.GetComponent<Piece>().GetCreator() == player.GetPlayerID();
                default: return false;
            }
        }

        internal static bool IsOpenElsewhere(Container chest)
        {
            ZNetView view = chest.GetComponent<ZNetView>();
            return !view.IsOwner() && view.HasOwner() && view.GetZDO().GetInt(ZDOVars.s_inUse) == 1;
        }

        /// <summary>
        /// True if this computer controls the chest, in which case its contents are now up to date
        /// and safe to change until the end of the frame.
        /// </summary>
        internal static bool IsReady(Container chest)
        {
            if (!chest.GetComponent<ZNetView>().IsOwner()) return false;
            // The game reloads contents only once a second. This does nothing if they are current.
            LoadSaved.Invoke(chest, null);
            if (Requests.TryGetValue(chest, out Request request)) request.Fulfilled = true;
            return true;
        }

        /// <summary>
        /// Asks for control. Permission can arrive before the chest's latest contents do, but
        /// control arrives together with them, so callers wait for <see cref="IsReady"/>.
        /// A private chest only grants it to its builder, whom <paramref name="playerId"/> can name.
        /// </summary>
        internal static Request Ask(Container chest, long? playerId = null)
        {
            if (Requests.TryGetValue(chest, out Request last) && !last.Fulfilled && Time.time - last.Sent < AnswerSeconds) return last;
            // Replies still on their way from earlier requests must be recognised as ours too.
            Request request = new Request { Sent = Time.time, RepliesExpected = Outstanding(last) };
            Requests[chest] = request;
            ZNetView view = chest.GetComponent<ZNetView>();
            if (!view.HasOwner())
            {
                view.ClaimOwnership();
            }
            else if (!view.IsOwner())
            {
                request.RepliesExpected++;
                if (playerId == null) chest.StackAll();
                else view.InvokeRPC("RPC_RequestStack", playerId.Value);
            }
            return request;
        }

        private static int Outstanding(Request request)
        {
            return request != null && Time.time - request.Sent < LateReplySeconds ? request.RepliesExpected : 0;
        }

        /// <summary>
        /// True if this reply was for us, so the game must not act on it. Each request gets one
        /// reply; any further one is for the player's own "stack all".
        /// </summary>
        internal static bool TakeReply(Container chest, bool granted)
        {
            if (!Requests.TryGetValue(chest, out Request request) || Outstanding(request) == 0) return false;
            request.RepliesExpected--;
            request.Denied = !granted;
            return true;
        }
    }

    [HarmonyPatch(typeof(Container), "RPC_StackResponse")]
    internal static class Container_StackResponse_Patch
    {
        private static bool Prefix(Container __instance, bool granted) => !ChestAccess.TakeReply(__instance, granted);
    }
}
