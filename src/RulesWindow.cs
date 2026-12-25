using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CoffinChest
{
    /// <summary>The window for choosing what "Store nearby" puts in the open chest.</summary>
    internal static class RulesWindow
    {
        private const float Width = 400f;
        private const float Height = 445f;
        private const int IconColumns = 8;

        private static readonly Color On = new Color(1f, 0.75f, 0.25f);
        private static readonly Color Off = new Color(0.75f, 0.75f, 0.75f);

        private static GameObject _window;
        private static readonly Dictionary<Category, TMP_Text> Toggles = new Dictionary<Category, TMP_Text>();
        private static TMP_Text _feedToggle;
        private static readonly List<Image> Icons = new List<Image>();
        private static Container _chest;

        internal static bool IsOpen => _window != null && _window.activeSelf;

        internal static void Create(InventoryGui gui)
        {
            Toggles.Clear();
            Icons.Clear();
            _chest = null;

            _window = new GameObject("CoffinChest_RulesWindow", typeof(RectTransform), typeof(Image));
            _window.SetActive(false);
            RectTransform rect = (RectTransform)_window.transform;
            // Next to the crafting panel rather than inside the chest's, so it can be drawn above it.
            rect.SetParent(gui.m_crafting.parent, false);
            rect.pivot = Vector2.zero;
            rect.sizeDelta = new Vector2(Width, Height);
            // Also stops clicks from reaching whatever is behind the window.
            Image background = _window.GetComponent<Image>();
            Image chestBackground = gui.m_container.Find("Bkg")?.GetComponent<Image>();
            if (chestBackground != null)
            {
                background.sprite = chestBackground.sprite;
                background.type = chestBackground.type;
                background.material = chestBackground.material;
                background.color = chestBackground.color;
            }
            else background.color = new Color(0.1f, 0.08f, 0.06f, 0.97f);

            Label(gui, "Chest rules", 20f, 24f, On);
            Label(gui, "Store nearby puts these here, even if the chest is empty", 46f, 15f, Color.white);

            int index = 0;
            foreach (Category category in Enum.GetValues(typeof(Category)))
            {
                Vector2 position = new Vector2(index % 2 == 0 ? 105f : 295f, -(78f + index / 2 * 33f));
                Button button = Button(gui, category.ToString(), position, 182f, () => Toggle(category));
                Toggles[category] = button.GetComponentInChildren<TMP_Text>(true);
                index++;
            }

            Label(gui, "Specific items (click one to remove it)", 246f, 15f, Color.white);
            for (int i = 0; i < ChestRules.MaxItems; i++) Icons.Add(Icon(i));

            Button(gui, "Add held item", new Vector2(105f, -358f), 182f, () => AddHeld(gui));
            Button(gui, "Add chest contents", new Vector2(295f, -358f), 182f, AddContents);
            _feedToggle = Button(gui, "Feed animals", new Vector2(200f, -391f), 372f, () => Change(r => r.FeedsAnimals = !r.FeedsAnimals))
                .GetComponentInChildren<TMP_Text>(true);
            Button(gui, "Clear all", new Vector2(105f, -424f), 182f, () => Change(r => { r.Categories.Clear(); r.Items.Clear(); r.FeedsAnimals = false; }));
            Button(gui, "Close", new Vector2(295f, -424f), 182f, Close);
        }

        internal static void ToggleOpen(InventoryGui gui)
        {
            if (_window == null) return;
            if (IsOpen)
            {
                Close();
                return;
            }
            Container chest = InventoryUi.GetOpenChest(gui);
            if (chest == null || !chest.IsOwner()) return;
            if (!ChestAccess.CanUse(chest, Player.m_localPlayer))
            {
                Player.m_localPlayer.Message(MessageHud.MessageType.Center, "Store nearby doesn't use this chest");
                return;
            }
            _chest = chest;
            _window.SetActive(true);
            // Beside the chest, growing upwards so that it stays on the screen.
            Rect panel = gui.m_container.rect;
            _window.transform.position = gui.m_container.TransformPoint(new Vector3(panel.xMax + 12f, panel.yMin, 0f));
            _window.transform.SetAsLastSibling();
            Refresh();
        }

        internal static void Close()
        {
            _chest = null;
            if (_window != null) _window.SetActive(false);
        }

        /// <summary>Closes the window when its chest is closed or taken over.</summary>
        internal static void Update()
        {
            if (!IsOpen) return;
            InventoryGui gui = InventoryGui.instance;
            if (gui == null || _chest == null || InventoryUi.GetOpenChest(gui) != _chest || !_chest.IsOwner()) Close();
        }

        private static void Change(Action<ChestRules> change)
        {
            if (_chest == null || !_chest.IsOwner()) return;
            ChestRules rules = ChestRules.Load(_chest);
            change(rules);
            rules.Save(_chest);
            Refresh();
        }

        private static void Toggle(Category category)
        {
            Change(r =>
            {
                if (!r.Categories.Remove(category)) r.Categories.Add(category);
            });
        }

        private static void AddHeld(InventoryGui gui)
        {
            ItemDrop.ItemData item = InventoryUi.GetDragged(gui);
            if (item?.m_dropPrefab == null)
            {
                Player.m_localPlayer.Message(MessageHud.MessageType.Center, "Pick up an item first, then click Add held item");
                return;
            }
            Add(new[] { item.m_dropPrefab.name });
        }

        private static void AddContents()
        {
            if (_chest == null) return;
            Add(_chest.GetInventory().GetAllItems().Where(i => i.m_dropPrefab != null).Select(i => i.m_dropPrefab.name).Distinct().ToArray());
        }

        private static void Add(string[] prefabs)
        {
            Change(r =>
            {
                foreach (string prefab in prefabs) r.AddItem(prefab);
                if (prefabs.Any(p => !r.Items.Contains(p)))
                {
                    Player.m_localPlayer.Message(MessageHud.MessageType.Center, $"A chest can list {ChestRules.MaxItems} specific items at most");
                }
            });
        }

        private static void RemoveItem(int index)
        {
            Change(r =>
            {
                if (index < r.Items.Count) r.Items.RemoveAt(index);
            });
        }

        private static void Refresh()
        {
            ChestRules rules = ChestRules.Load(_chest);
            foreach (KeyValuePair<Category, TMP_Text> toggle in Toggles)
            {
                ShowToggle(toggle.Value, ItemCategories.Name(toggle.Key), rules.Categories.Contains(toggle.Key));
            }
            ShowToggle(_feedToggle, "Tamed animals eat from this chest", rules.FeedsAnimals);
            for (int i = 0; i < Icons.Count; i++)
            {
                bool used = i < rules.Items.Count;
                Icons[i].gameObject.SetActive(used);
                // An item from a mod that is no longer installed has no icon, but can still be removed.
                if (used) Icons[i].sprite = ChestRules.FindItem(rules.Items[i])?.m_itemData.GetIcon();
            }
        }

        private static void ShowToggle(TMP_Text text, string name, bool on)
        {
            text.text = (on ? "[x] " : "[ ] ") + name;
            text.color = on ? On : Off;
        }

        private static Button Button(InventoryGui gui, string text, Vector2 position, float width, Action action)
        {
            Button button = InventoryUi.AddButton(gui, (RectTransform)_window.transform, "Rules_" + text, text, new Vector2(0f, 1f), position, action);
            ((RectTransform)button.transform).sizeDelta = new Vector2(width, 28f);
            return button;
        }

        private static void Label(InventoryGui gui, string text, float y, float size, Color color)
        {
            GameObject label = new GameObject("Label", typeof(RectTransform));
            Place(label, new Vector2(Width / 2f, -y), new Vector2(Width - 20f, 26f));
            TextMeshProUGUI mesh = label.AddComponent<TextMeshProUGUI>();
            mesh.font = gui.m_containerName.font;
            mesh.fontSharedMaterial = gui.m_containerName.fontSharedMaterial;
            mesh.fontSize = size;
            mesh.color = color;
            mesh.alignment = TextAlignmentOptions.Center;
            mesh.raycastTarget = false;
            mesh.text = text;
        }

        private static Image Icon(int index)
        {
            GameObject icon = new GameObject("Item" + index, typeof(RectTransform), typeof(Image), typeof(Button));
            Place(icon, new Vector2(39f + index % IconColumns * 46f, -(280f + index / IconColumns * 42f)), new Vector2(38f, 38f));
            Image image = icon.GetComponent<Image>();
            image.preserveAspect = true;
            icon.GetComponent<Button>().onClick.AddListener(() => RemoveItem(index));
            return image;
        }

        private static RectTransform Place(GameObject child, Vector2 position, Vector2 size)
        {
            RectTransform rect = (RectTransform)child.transform;
            rect.SetParent(_window.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            return rect;
        }
    }
}
