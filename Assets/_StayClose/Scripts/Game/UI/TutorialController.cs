// Kratka pomoc sleduje skutocne ovladanie, herne akcie nevykonava.
using StayClose.Game.Core;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    public class TutorialController : MonoBehaviour
    {
        private const int BaseHintCount = 10;
        private const int EatHintIndex = BaseHintCount;
        private const int DropHintIndex = BaseHintCount + 1;

        [SerializeField, Min(1f)] private float itemHintDuration = 4f;
        [SerializeField, Min(0.01f)] private float fadeDuration = 0.2f;
        [SerializeField] private Vector2 cornerOffset = new Vector2(28, 28);
        [Tooltip("Vodorovný rozostup stĺpcov. Menšia hodnota ich priblíži.")]
        [SerializeField, Min(0f)] private float columnSpacing = 240f;

        private PlayerStats stats;
        private PlayerHunt hunt;
        private PlayerInventory inventory;
        private ItemContainer container;
        private InventoryPanel panel;
        private GameInput input;
        private RectTransform root;
        private CanvasGroup group;
        private CanvasGroup itemGroup;
        private readonly RectTransform[] rows = new RectTransform[BaseHintCount + 2];
        private readonly Text[] keys = new Text[BaseHintCount + 2];
        private readonly Text[] descriptions = new Text[BaseHintCount + 2];
        private float itemTime;
        private int selectedCount;
        private int selectedSlot = -1;
        private StayClose.Game.Data.ItemData selectedDefinition;
        private bool subscribed;
        private string displayed;

        private bool HasCompleteUI()
        {
            if (root == null || group == null || itemGroup == null) return false;
            for (int i = 0; i < rows.Length; i++)
                if (rows[i] == null || keys[i] == null || descriptions[i] == null) return false;
            return true;
        }

        public void Initialize(PlayerStats player, GameInput gameInput)
        {
            if (HasCompleteUI() || player == null || gameInput == null) return;
            // Po rekompilacii moze root prezit, ale readonly polia riadkov sa vytvoria nanovo.
            Unsubscribe();
            if (root != null) Destroy(root.gameObject);
            root = null;
            group = itemGroup = null;
            displayed = null;
            stats = player;
            input = gameInput;
            hunt = player.GetComponent<PlayerHunt>();
            inventory = player.GetComponent<PlayerInventory>();
            if (!SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out panel, false)
                || inventory == null) return;
            container = inventory.GetContainer();
            Canvas canvas = GetComponentInParent<Canvas>();
            if (container == null || canvas == null || panel.UIFont == null) return;
            root = new GameObject("ControlHints", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            root.SetParent(canvas.transform, false);
            root.anchorMin = root.anchorMax = new Vector2(1, 0);
            root.pivot = new Vector2(1, 0);
            root.anchoredPosition = new Vector2(-cornerOffset.x, cornerOffset.y);
            root.sizeDelta = new Vector2(540, 200);
            group = root.GetComponent<CanvasGroup>();
            group.alpha = 0;
            group.interactable = group.blocksRaycasts = false;
            var itemRoot = new GameObject("ItemHints", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            itemRoot.SetParent(root, false);
            itemRoot.anchorMin = itemRoot.anchorMax = new Vector2(1, 0);
            itemRoot.pivot = new Vector2(1, 0);
            itemRoot.anchoredPosition = new Vector2(0, 172);
            itemRoot.sizeDelta = new Vector2(540, 28);
            itemGroup = itemRoot.GetComponent<CanvasGroup>();
            itemGroup.alpha = 0;
            for (int i = 0; i < rows.Length; i++)
                CreateHint(i, i < BaseHintCount ? root : itemRoot);
            keys[EatHintIndex].text = "F";
            descriptions[EatHintIndex].text = "Zjesť";
            rows[EatHintIndex].anchoredPosition = new Vector2(-columnSpacing, 0);
            keys[DropHintIndex].text = "G";
            descriptions[DropHintIndex].text = "Položiť";
            rows[DropHintIndex].anchoredPosition = Vector2.zero;
            RefreshSelection(false);
            Subscribe();
        }

        private void CreateHint(int index, Transform parent)
        {
            rows[index] = new GameObject("Hint" + index, typeof(RectTransform)).GetComponent<RectTransform>();
            rows[index].SetParent(parent, false);
            rows[index].anchorMin = rows[index].anchorMax = new Vector2(1, 0);
            rows[index].pivot = new Vector2(1, 0);
            rows[index].sizeDelta = new Vector2(260, 28);
            keys[index] = Label(rows[index], "Key", new Vector2(-90, 0), new Vector2(80, 28), 13);
            var badge = new GameObject("Badge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            badge.transform.SetParent(rows[index], false);
            var rect = (RectTransform)badge.transform;
            rect.anchoredPosition = keys[index].rectTransform.anchoredPosition;
            rect.sizeDelta = keys[index].rectTransform.sizeDelta;
            badge.GetComponent<Image>().color = new Color(0.04f, 0.07f, 0.05f, 0.7f);
            badge.GetComponent<Image>().raycastTarget = false;
            rect.SetAsFirstSibling();
            descriptions[index] = Label(rows[index], "Action", new Vector2(44, 0), new Vector2(172, 28), 16);
            descriptions[index].alignment = TextAnchor.MiddleLeft;
        }

        private Text Label(Transform parent, string name, Vector2 position, Vector2 size, int fontSize)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent, false);
            label.font = panel.UIFont;
            label.fontSize = fontSize;
            label.color = new Color(0.94f, 0.92f, 0.84f);
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.rectTransform.anchoredPosition = position;
            label.rectTransform.sizeDelta = size;
            return label;
        }

        private void Subscribe()
        {
            if (subscribed || container == null || inventory == null || !HasCompleteUI()) return;
            inventory.SelectionChanged += OnSelectionChanged;
            container.Changed += OnContentsChanged;
            subscribed = true;
        }
        private void OnEnable() => Subscribe();
        private void OnSelectionChanged() => RefreshSelection(true);
        private void OnContentsChanged() => RefreshSelection(false);
        private void RefreshSelection(bool selected)
        {
            selectedSlot = inventory.SelectedSlot;
            var contents = container.GetSlot(selectedSlot);
            var definition = contents.Count > 0 ? contents[0].GetDefinition() : null;
            bool changed = definition != selectedDefinition || contents.Count != selectedCount;
            selectedDefinition = definition;
            selectedCount = contents.Count;
            if (input.GameplayEnabled && (changed || selected))
                itemTime = selectedCount > 0 ? itemHintDuration : 0f;
        }

        private void LateUpdate()
        {
            if (!HasCompleteUI())
            {
                // HUD alebo jeho font este pri prvom pokuse nemusel byt pripraveny.
                if (stats == null)
                    SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out stats, false);
                if (input == null)
                    SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out input, false);
                if (stats == null || input == null) return;
                Initialize(stats, input);
                if (!HasCompleteUI()) return;
            }
            if (stats == null || input == null || inventory == null || container == null || panel == null) return;
            if (selectedSlot != inventory.SelectedSlot)
                RefreshSelection(true);
            bool gameplay = input.GameplayEnabled && Time.timeScale > 0 && stats.IsAlive() && Application.isFocused;
            if (!gameplay || !GameSettings.ShowControlHints)
            {
                group.alpha = 0;
                itemGroup.alpha = 0;
                if (panel.IsOpen() || !GameSettings.ShowControlHints)
                    itemTime = 0;
                return;
            }
            itemTime = Mathf.Max(0f, itemTime - Time.deltaTime);
            bool aiming = hunt != null && hunt.IsAiming();
            bool canUseItems = inventory.CanUseItems();
            string content = aiming ? "MB2|Lovecký skok\nMB1|Zrušiť\nKoliesko|Vzdialenosť"
                : canUseItems ? "WASD|Pohyb\nMyš|Rozhliadanie\nShift|Beh\nCtrl|Zakrádanie\nE|Interakcia\nMedzerník|Skok\nV|Pohľad\nTab|Inventár\nMB2|Lovecký skok\nC|Čuchanie"
                : string.Empty;
            SetContent(content, aiming);
            float fade = Time.deltaTime / Mathf.Max(0.01f, fadeDuration);
            group.alpha = Mathf.MoveTowards(group.alpha, string.IsNullOrEmpty(content) ? 0 : 1, fade);
            bool showItem = canUseItems && !aiming && itemTime > 0 && selectedCount > 0;
            rows[EatHintIndex].gameObject.SetActive(container.GetOldestFood(inventory.SelectedSlot) != null);
            itemGroup.alpha = selectedCount == 0 ? 0f
                : Mathf.MoveTowards(itemGroup.alpha, showItem ? 1 : 0, fade);
        }

        private void SetContent(string content, bool aiming)
        {
            if (string.IsNullOrEmpty(content) || content == displayed) return;
            displayed = content;
            string[] lines = content.Split('\n');
            for (int i = 0; i < BaseHintCount; i++)
            {
                rows[i].gameObject.SetActive(i < lines.Length);
                if (i >= lines.Length) continue;
                string[] parts = lines[i].Split('|');
                keys[i].text = parts[0];
                descriptions[i].text = parts[1];
                int row = aiming || i < 5 ? i : i - 5;
                int rowCount = aiming ? lines.Length : 5;
                float x = !aiming && i < 5 ? -columnSpacing : 0;
                rows[i].anchoredPosition = new Vector2(x, (rowCount - 1 - row) * 32);
            }
        }

        private void Unsubscribe()
        {
            if (subscribed)
            {
                if (inventory != null) inventory.SelectionChanged -= OnSelectionChanged;
                if (container != null) container.Changed -= OnContentsChanged;
                subscribed = false;
            }
        }

        private void OnDisable()
        {
            Unsubscribe();
            if (group != null) group.alpha = 0;
            if (itemGroup != null) itemGroup.alpha = 0;
        }
        private void OnDestroy() { if (root != null) Destroy(root.gameObject); }
    }
}
