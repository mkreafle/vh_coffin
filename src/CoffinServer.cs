using System;
using System.Collections.Generic;
using UnityEngine;

namespace CoffinChest
{
    internal enum DeliveryResult
    {
        /// <summary>There was nothing to move, so there is nothing to tell the player.</summary>
        Nothing,
        Delivered,
        NoCoffin,
        CoffinFull,
        Failed,
    }

    /// <summary>
    /// The server's side: knows who owns which coffin, and moves tombstone contents into it.
    ///
    /// Only the server always has every object in the world, so it does the move, by editing the
    /// saved data of the two objects. The tombstone is a normal vanilla one and is removed only
    /// after its items are in the coffin, so any failure leaves the player's items in it.
    /// </summary>
    internal static class CoffinServer
    {
        internal const string RpcDeliver = "CoffinChest_Deliver";
        internal const string RpcPlaced = "CoffinChest_Placed";
        internal const string RpcQuery = "CoffinChest_Query";

        private const float TickSeconds = 0.25f;
        private const float GiveUpSeconds = 60f;
        // Whoever simulates an object may have an update in flight that would overwrite ours. We
        // take ownership, then wait this long undisturbed before touching the contents.
        private const float HoldSeconds = 1f;
        private const float PlacedGraceSeconds = 10f;
        // Steam refuses network messages over 512 KB, and an object is always sent whole.
        private const int MaxBytes = 300 * 1024;

        private sealed class Delivery
        {
            internal long Peer;
            internal long PlayerId;
            internal ZDOID Tombstone;
            internal float Started;
            internal bool TombstoneSeen;
            internal ZDOID HeldCoffin;
            internal float HeldSince = -1f;
        }

        private sealed class Entry
        {
            internal ZDOID Coffin;
            internal float Added;
            internal bool Seen;
        }

        private static readonly Dictionary<long, Entry> Coffins = new Dictionary<long, Entry>();
        private static readonly List<Delivery> Deliveries = new List<Delivery>();
        private static bool _scanned;
        private static float _nextTick;

        internal static void Start()
        {
            Coffins.Clear();
            Deliveries.Clear();
            _scanned = false;
            ZRoutedRpc.instance.Register<long, ZDOID>(RpcDeliver, OnDeliver);
            ZRoutedRpc.instance.Register<long, ZDOID>(RpcPlaced, OnPlaced);
            ZRoutedRpc.instance.Register<long>(RpcQuery, OnQuery);
        }

        private static bool IsServer => ZNet.instance != null && ZNet.instance.IsServer() && ZDOMan.instance != null;

        private static void OnQuery(long sender, long playerId)
        {
            if (!IsServer) return;
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, CoffinClient.RpcAnswer, HasCoffin(playerId));
        }

        private static void OnPlaced(long sender, long playerId, ZDOID coffin)
        {
            if (!IsServer || HasCoffin(playerId)) return;
            Coffins[playerId] = new Entry { Coffin = coffin, Added = Time.time };
            HasCoffin(playerId);
        }

        private static void OnDeliver(long sender, long playerId, ZDOID tombstone)
        {
            if (!IsServer) return;
            Deliveries.Add(new Delivery { Peer = sender, PlayerId = playerId, Tombstone = tombstone, Started = Time.time });
        }

        private static bool HasCoffin(long playerId)
        {
            if (!_scanned) Scan();
            if (!Coffins.TryGetValue(playerId, out Entry entry)) return false;
            if (ZDOMan.instance.GetZDO(entry.Coffin) != null)
            {
                entry.Seen = true;
                return true;
            }
            // The message about a new coffin can arrive before the coffin itself.
            return !entry.Seen && Time.time - entry.Added < PlacedGraceSeconds;
        }

        private static ZDO FindCoffin(long playerId)
        {
            if (!_scanned) Scan();
            ZDO coffin = Coffins.TryGetValue(playerId, out Entry entry) ? ZDOMan.instance.GetZDO(entry.Coffin) : null;
            return coffin != null && coffin.GetPrefab() == CoffinPiece.PrefabHash ? coffin : null;
        }

        /// <summary>Finds every coffin in the world. Needed once per load; later ones are reported.</summary>
        private static void Scan()
        {
            _scanned = true;
            List<ZDO> found = new List<ZDO>();
            int index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(CoffinPiece.PrefabName, found, ref index)) { }
            foreach (ZDO coffin in found)
            {
                long creator = coffin.GetLong(ZDOVars.s_creator);
                if (creator != 0L && !Coffins.ContainsKey(creator))
                {
                    Coffins[creator] = new Entry { Coffin = coffin.m_uid, Seen = true };
                }
            }
        }

        internal static void Update()
        {
            if (Deliveries.Count == 0 || Time.time < _nextTick || !IsServer) return;
            _nextTick = Time.time + TickSeconds;

            for (int i = Deliveries.Count - 1; i >= 0; i--)
            {
                Delivery delivery = Deliveries[i];
                DeliveryResult? result;
                try
                {
                    result = Advance(delivery);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogError($"Delivery to a coffin failed; the tombstone is unchanged. {e}");
                    result = DeliveryResult.Failed;
                }
                if (result == null) continue;

                Deliveries.RemoveAt(i);
                if (result != DeliveryResult.Delivered) Release(delivery.Tombstone);
                Release(delivery.HeldCoffin);
                Plugin.Log.LogInfo($"Tombstone {delivery.Tombstone} of player {delivery.PlayerId}: {result}.");
                ZRoutedRpc.instance.InvokeRoutedRPC(delivery.Peer, CoffinClient.RpcResult, (int)result.Value);
            }
        }

        /// <summary>One step of a delivery. Null means not finished yet.</summary>
        private static DeliveryResult? Advance(Delivery delivery)
        {
            // Objects are looked up again every step: Valheim recycles them once destroyed.
            ZDO tombstone = ZDOMan.instance.GetZDO(delivery.Tombstone);
            byte[] dropped = tombstone?.GetByteArray(ZDOVars.s_items);
            bool expired = Time.time - delivery.Started > GiveUpSeconds;

            if (dropped == null)
            {
                // Gone after we saw it: somebody emptied it. Otherwise it has yet to reach us.
                if (delivery.TombstoneSeen) return DeliveryResult.Nothing;
                return expired ? DeliveryResult.Failed : (DeliveryResult?)null;
            }
            delivery.TombstoneSeen = true;
            if (tombstone.GetLong(ZDOVars.s_owner) != delivery.PlayerId) return DeliveryResult.Failed;
            if (CoffinStorage.Count(dropped) == 0) return DeliveryResult.Nothing;

            ZDO coffin = FindCoffin(delivery.PlayerId);
            if (coffin == null) return DeliveryResult.NoCoffin;
            if (expired) return DeliveryResult.Failed;

            if (IsOpen(tombstone) || IsOpen(coffin))
            {
                delivery.HeldSince = -1f;
                return null;
            }

            long me = ZDOMan.GetSessionID();
            bool held = tombstone.GetOwner() == me && coffin.GetOwner() == me && delivery.HeldCoffin == coffin.m_uid;
            if (!held || delivery.HeldSince < 0f)
            {
                tombstone.SetOwner(me);
                coffin.SetOwner(me);
                delivery.HeldCoffin = coffin.m_uid;
                delivery.HeldSince = Time.time;
                return null;
            }
            if (Time.time - delivery.HeldSince < HoldSeconds) return null;

            DeliveryResult result = CoffinStorage.Merge(coffin.GetByteArray(ZDOVars.s_items), dropped,
                coffin.GetByteArray(CoffinSlots.Key), MaxBytes, out byte[] merged, out byte[] slots);
            if (result != DeliveryResult.Delivered) return result;

            coffin.Set(ZDOVars.s_items, merged);
            coffin.Set(CoffinSlots.Key, slots);
            coffin.Set(ZDOVars.s_inUse, 0);
            ZDOMan.instance.DestroyZDO(tombstone);
            return DeliveryResult.Delivered;
        }

        private static bool IsOpen(ZDO container)
        {
            if (container.GetInt(ZDOVars.s_inUse) == 0) return false;
            if (container.IsOwner())
            {
                ZNetView view = ZNetScene.instance.FindInstance(container);
                return view != null && view.GetComponent<Container>().IsInUse();
            }
            // A player who disconnected with it open never clears the flag.
            return ZNet.instance.GetPeer(container.GetOwner()) != null;
        }

        /// <summary>Lets the game hand an object back to whichever player is near it.</summary>
        private static void Release(ZDOID id)
        {
            ZDO zdo = id.IsNone() ? null : ZDOMan.instance.GetZDO(id);
            if (zdo != null && zdo.IsOwner()) zdo.SetOwner(0L);
        }
    }
}
