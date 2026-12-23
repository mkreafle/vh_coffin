using System.Collections.Generic;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>The player's side: asks for deliveries, reports the outcome, limits building to one.</summary>
    internal static class CoffinClient
    {
        internal const string RpcAnswer = "CoffinChest_Answer";
        internal const string RpcResult = "CoffinChest_Result";

        private const float QuerySeconds = 1f;
        private const float AnswerLifetime = 4f;
        // Longer than the server's own limit, so this only triggers if it never replies.
        private const float NoReplySeconds = 75f;
        private const float MessageDelay = 3f;

        private static bool _hasCoffin;
        private static float _answeredAt;
        private static float _placedAt;
        private static float _nextQuery;
        private static readonly List<float> Waiting = new List<float>();
        private static string _message;
        private static float _aliveSince;

        internal static void Start()
        {
            _hasCoffin = false;
            _answeredAt = _placedAt = float.MinValue;
            _nextQuery = 0f;
            _aliveSince = -1f;
            _message = null;
            Waiting.Clear();
            ZRoutedRpc.instance.Register<bool>(RpcAnswer, OnAnswer);
            ZRoutedRpc.instance.Register<int>(RpcResult, OnResult);
        }

        internal static void OnTombstoneCreated(ZNetView tombstone, long playerId)
        {
            if (tombstone == null || !tombstone.IsValid()) return;
            Waiting.Add(Time.time);
            ZRoutedRpc.instance.InvokeRoutedRPC(CoffinServer.RpcDeliver, playerId, tombstone.GetZDO().m_uid);
        }

        internal static void OnCoffinPlaced(ZNetView coffin)
        {
            _hasCoffin = true;
            _placedAt = _answeredAt = Time.time;
            ZRoutedRpc.instance.InvokeRoutedRPC(CoffinServer.RpcPlaced,
                Game.instance.GetPlayerProfile().GetPlayerID(), coffin.GetZDO().m_uid);
        }

        /// <summary>A message saying why a coffin cannot be built now, or null if it can.</summary>
        internal static string WhyCannotBuild()
        {
            if (Time.time - _answeredAt > AnswerLifetime) return "Checking whether you already have a coffin. Try again in a moment.";
            return _hasCoffin ? "You already have a coffin. Remove it before building another." : null;
        }

        private static void OnAnswer(long sender, bool hasCoffin)
        {
            // An answer to a question asked just before placing would be out of date.
            if (Time.time - _placedAt < 5f) return;
            _hasCoffin = hasCoffin;
            _answeredAt = Time.time;
        }

        private static void OnResult(long sender, int result)
        {
            if (Waiting.Count > 0) Waiting.RemoveAt(0);
            switch ((DeliveryResult)result)
            {
                case DeliveryResult.Nothing: break;
                case DeliveryResult.Delivered: _message = "Your belongings are in your coffin."; break;
                case DeliveryResult.NoCoffin: _message = "You have no coffin! Your belongings are in a tombstone where you died."; break;
                case DeliveryResult.CoffinFull: _message = "Your coffin is full! Your belongings are in a tombstone where you died."; break;
                default: _message = "Your coffin could not be reached! Your belongings are in a tombstone where you died."; break;
            }
        }

        internal static void Update()
        {
            Player player = Player.m_localPlayer;
            if (Waiting.Count > 0 && Time.time - Waiting[0] > NoReplySeconds) OnResult(0L, (int)DeliveryResult.Failed);

            // Hold the message until the player has respawned and can read it.
            if (player == null || player.IsDead())
            {
                _aliveSince = -1f;
                return;
            }
            if (_aliveSince < 0f) _aliveSince = Time.time;
            if (_message != null && Time.time - _aliveSince > MessageDelay)
            {
                player.Message(MessageHud.MessageType.Center, _message);
                _message = null;
            }

            if (Time.time >= _nextQuery && player.InPlaceMode() && CoffinPiece.Is(player.GetSelectedPiece()))
            {
                _nextQuery = Time.time + QuerySeconds;
                ZRoutedRpc.instance.InvokeRoutedRPC(CoffinServer.RpcQuery, Game.instance.GetPlayerProfile().GetPlayerID());
            }
        }
    }
}
