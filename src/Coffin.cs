using HarmonyLib;
using UnityEngine;

namespace CoffinChest
{
    /// <summary>Behaviour of a coffin that exists in the world, on top of the vanilla container.</summary>
    internal class Coffin : MonoBehaviour, IPlaced
    {
        internal const int Columns = 8;
        internal const int MinRows = 4;
        // 1000 slots. Valheim saves an item's row in one byte, so 256 rows is the hard limit.
        internal const int MaxRows = 125;

        private static readonly AccessTools.FieldRef<Container, bool> InUse =
            AccessTools.FieldRefAccess<Container, bool>("m_inUse");

        private ZNetView _view;
        private Container _container;

        private void Awake()
        {
            _view = GetComponent<ZNetView>();
            _container = GetComponent<Container>();
            // No network object means this is the Hammer's placement preview.
            if (_view.GetZDO() != null) InvokeRepeating(nameof(Refresh), 0.5f, 0.5f);
        }

        /// <summary>Called by the game on the builder's machine only.</summary>
        public void OnPlaced()
        {
            CoffinClient.OnCoffinPlaced(_view);
        }

        private void Refresh()
        {
            if (!_view.IsValid()) return;

            // The server takes ownership to deliver items, which closes the window for whoever has
            // the coffin open. Vanilla would leave this flag set and never load the new contents.
            if (!_view.IsOwner()) InUse(_container) = false;

            Inventory inventory = _container.GetInventory();
            int rows = RowsFor(inventory);
            if (rows > inventory.GetHeight() || (rows < inventory.GetHeight() && !_container.IsInUse()))
            {
                inventory.SetHeight(rows);
            }
        }

        /// <summary>Enough rows for everything inside plus one row's worth of empty slots.</summary>
        internal static int RowsFor(Inventory inventory)
        {
            int rows = Mathf.CeilToInt((inventory.NrOfItems() + Columns) / (float)Columns);
            foreach (ItemDrop.ItemData item in inventory.GetAllItems())
            {
                rows = Mathf.Max(rows, item.m_gridPos.y + 1);
            }
            return Mathf.Clamp(rows, MinRows, MaxRows);
        }
    }
}
