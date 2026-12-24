using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CoffinChest
{
    /// <summary>Buttons on the inventory screen, the storage hotkey, and marking slots.</summary>
    internal static class InventoryUi
    {
        private static readonly AccessTools.FieldRef<InventoryGui, ItemDrop.ItemData> DragItem =
            AccessTools.FieldRefAccess<InventoryGui, ItemDrop.ItemData>("m_dragItem");
        private static readonly AccessTools.FieldRef<InventoryGui, Inventory> DragInventory =
            AccessTools.FieldRefAccess<InventoryGui, Inventory>("m_dragInventory");
        private static readonly AccessTools.FieldRef<InventoryGui, int> DragAmount =
            AccessTools.FieldRefAccess<InventoryGui, int>("m_dragAmount");
        private static readonly AccessTools.FieldRef<InventoryGui, Container> OpenChest =
            AccessTools.FieldRefAccess<InventoryGui, Container>("m_currentContainer");

        private static readonly Color LockedColor = new Color(1f, 0.7f, 0.15f, 0.35f);
        private static readonly Color RestockColor = new Color(0.2f, 0.6f, 1f, 0.4f);

        internal static void AddButtons(InventoryGui gui)
        {
            // Above the inventory, where the game leaves a 30 pixel strip free.
            Vector2 topLeft = new Vector2(0f, 1f);
            AddButton(gui, gui.m_player, "StoreNearby", "Store nearby", topLeft, new Vector2(65f, 25f), StoreNearby);
            AddButton(gui, gui.m_player, "SortInventory", "Sort", topLeft, new Vector2(200f, 25f), () => Items.SortPlayer(Player.m_localPlayer));
            AddButton(gui, gui.m_player, "Trash", "Trash", topLeft, new Vector2(335f, 25f), () => Trash(gui));
            AddButton(gui, gui.m_player, "Restock", "Restock", topLeft, new Vector2(470f, 25f), Restock);
            // Below the chest: its top edge is taken by the game's own buttons.
            AddButton(gui, gui.m_container, "SortChest", "Sort chest", new Vector2(0.5f, 0f), new Vector2(-68f, -25f), () => SortOpenChest(gui));
            AddButton(gui, gui.m_container, "Rules", "Rules", new Vector2(0.5f, 0f), new Vector2(68f, -25f), () => RulesWindow.ToggleOpen(gui));
            RulesWindow.Create(gui);
        }

        internal static Container GetOpenChest(InventoryGui gui) => OpenChest(gui);

        internal static ItemDrop.ItemData GetDragged(InventoryGui gui) => DragItem(gui);

        internal static Button AddButton(InventoryGui gui, RectTransform parent, string name, string text, Vector2 anchor, Vector2 position, System.Action action)
        {
            GameObject copy = Object.Instantiate(gui.m_takeAllButton.gameObject, parent, false);
            copy.name = "CoffinChest_" + name;
            // The copy must not answer to the gamepad button that "Take all" is bound to.
            Object.DestroyImmediate(copy.GetComponent<UIGamePad>());
            foreach (UIInputHint hint in copy.GetComponentsInChildren<UIInputHint>(true)) Object.DestroyImmediate(hint.gameObject);

            RectTransform rect = (RectTransform)copy.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(130f, 28f);
            rect.anchoredPosition = position;
            copy.GetComponentInChildren<TMP_Text>(true).text = text;

            Button button = copy.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() =>
            {
                if (Player.m_localPlayer != null && !Player.m_localPlayer.IsTeleporting()) action();
            });
            return button;
        }

        internal static void Update()
        {
            RulesWindow.Update();
            if (Player.m_localPlayer == null) return;
            if (Pressed(Plugin.StoreKey.Value)) StoreNearby();
            else if (Pressed(Plugin.RestockKey.Value)) Restock();
        }

        private static bool Pressed(KeyCode key) => key != KeyCode.None && ZInput.GetKeyDown(key) && !KeyIsTaken();

        private static bool KeyIsTaken()
        {
            return (Chat.instance != null && Chat.instance.HasFocus())
                // The radial menu closes with the ` key.
                || Hud.InRadial()
                || Console.IsVisible() || TextInput.IsVisible() || Menu.IsVisible() || Minimap.InTextInput() || UnifiedPopup.IsVisible()
                || (Hud.instance != null && Hud.instance.m_buildUi.SearchFieldFocused);
        }

        private static void StoreNearby()
        {
            // An item being dragged must not be moved away underneath the cursor.
            if (InventoryGui.instance != null && DragItem(InventoryGui.instance) != null) return;
            Plugin.Instance.StartCoroutine(ChestStacker.Run(Player.m_localPlayer));
        }

        private static void Restock()
        {
            // The stack being dragged could otherwise change size underneath the cursor.
            if (InventoryGui.instance != null && DragItem(InventoryGui.instance) != null) return;
            Plugin.Instance.StartCoroutine(ChestStacker.Restock(Player.m_localPlayer));
        }

        private static void SortOpenChest(InventoryGui gui)
        {
            Container chest = OpenChest(gui);
            if (chest != null && chest.IsOwner() && DragItem(gui) == null) Items.SortChest(chest.GetInventory());
        }

        private static void Trash(InventoryGui gui)
        {
            Player player = Player.m_localPlayer;
            ItemDrop.ItemData item = DragItem(gui);
            Inventory inventory = DragInventory(gui);
            int amount = DragAmount(gui);
            if (item == null || inventory == null)
            {
                player.Message(MessageHud.MessageType.Center, "Pick up an item first, then click Trash");
                return;
            }
            if (item.m_shared.m_questItem || (inventory == player.GetInventory() && Items.IsKept(player, item.m_gridPos)))
            {
                player.Message(MessageHud.MessageType.Center, "That slot is marked. Alt + click it to clear the mark first");
                return;
            }

            Container chest = inventory == player.GetInventory() ? null : OpenChest(gui);
            string name = Localization.instance.Localize(item.m_shared.m_name);
            UnifiedPopup.Push(new YesNoPopup("Trash", $"Permanently delete {amount} x {name}?", () =>
            {
                UnifiedPopup.Pop();
                // Time has passed: only delete exactly what was asked about, if it is still there.
                bool stillOurs = chest == null
                    ? Player.m_localPlayer == player && !player.IsDead()
                    : chest.IsOwner() && OpenChest(gui) == chest;
                if (!stillOurs || !inventory.ContainsItem(item) || item.m_stack < amount) return;
                if (chest == null)
                {
                    player.RemoveEquipAction(item);
                    player.UnequipItem(item, false);
                }
                inventory.RemoveItem(item, amount);
                ClearDrag(gui);
            }, () =>
            {
                UnifiedPopup.Pop();
            }, localizeText: false));
        }

        internal static void ClearDrag(InventoryGui gui)
        {
            AccessTools.Method(typeof(InventoryGui), "SetupDragItem").Invoke(gui, new object[] { null, null, 1 });
        }

        internal static bool TryCycleMark(InventoryGui gui, InventoryGrid grid, Vector2i slot)
        {
            Player player = Player.m_localPlayer;
            if (player == null || grid != gui.m_playerGrid || DragItem(gui) != null) return false;
            if (!ZInput.GetKey(KeyCode.LeftAlt) && !ZInput.GetKey(KeyCode.RightAlt)) return false;
            SlotMark before = Items.GetMark(player, slot);
            SlotMark after = Items.CycleMark(player, slot);
            if (after == before) return true;
            player.Message(MessageHud.MessageType.TopLeft,
                after == SlotMark.Locked ? "Slot locked" : after == SlotMark.Restock ? "Slot will be restocked" : "Slot unmarked");
            return true;
        }

        internal static void DrawMarks(Player player, List<InventoryElement> elements)
        {
            foreach (InventoryElement element in elements)
            {
                Transform mark = element.transform.Find("CoffinChest_Lock");
                SlotMark state = Items.GetMark(player, element.Position);
                bool marked = state != SlotMark.None;
                if (mark == null)
                {
                    if (!marked) continue;
                    mark = CreateMark(element.transform);
                }
                if (mark.gameObject.activeSelf != marked) mark.gameObject.SetActive(marked);
                if (marked) mark.GetComponent<Image>().color = state == SlotMark.Locked ? LockedColor : RestockColor;
            }
        }

        private static Transform CreateMark(Transform slot)
        {
            GameObject mark = new GameObject("CoffinChest_Lock", typeof(RectTransform), typeof(Image));
            RectTransform rect = (RectTransform)mark.transform;
            rect.SetParent(slot, false);
            rect.SetAsFirstSibling(); // behind the item's icon
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Image image = mark.GetComponent<Image>();
            image.raycastTarget = false;
            return rect;
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "Awake")]
    internal static class InventoryGui_Awake_Patch
    {
        private static void Postfix(InventoryGui __instance)
        {
            try
            {
                InventoryUi.AddButtons(__instance);
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogError($"Could not add the inventory buttons; the hotkey still works. {e}");
            }
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "OnSelectedItem")]
    internal static class InventoryGui_OnSelectedItem_Patch
    {
        private static bool Prefix(InventoryGui __instance, InventoryGrid grid, Vector2i pos)
        {
            return !InventoryUi.TryCycleMark(__instance, grid, pos);
        }
    }

    // The game passes a player only when drawing the player's own inventory.
    [HarmonyPatch(typeof(InventoryGrid), "UpdateGui")]
    internal static class InventoryGrid_UpdateGui_Patch
    {
        private static void Postfix(Player player, List<InventoryElement> ___m_elements)
        {
            if (player != null) InventoryUi.DrawMarks(player, ___m_elements);
        }
    }
}
