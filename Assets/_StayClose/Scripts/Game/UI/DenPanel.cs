// Menu brloha. Sklad zobrazuje okno inventara, tento panel doplna vylepsenia brloha, ulozenia a akcie.
using System;
using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.Inventory;
using StayClose.Game.Save;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent, RequireComponent(typeof(DenController))]
    public class DenPanel : MonoBehaviour
    {
        private enum View { Upgrades, Saves, Confirm }

        private sealed class UpgradeRow
        {
            public UpgradeData Data;
            public Button Button;
            public Text Materials;
            public GameObject Check;
        }

        private const float RowWidth = InventoryWindow.DenColumnWidth - 40;
        private const string CubInSleepSpotMessage = "Tu leží mláďa. Ľahni si kúsok vedľa neho.";
        private View view;
        private RectTransform upgradesRoot, savesRoot, confirmRoot;
        private readonly List<UpgradeRow> upgradeRows = new List<UpgradeRow>();
        private readonly List<Button> saveRows = new List<Button>();
        private List<SaveEntry> entries = new List<SaveEntry>();
        private SaveEntry selected;
        private Text title, confirmation, savesLabel;
        private Button sleep, save, saves, cancel;
        private DenController den;
        private InventoryPanel inventory;
        private SaveManager saveManager;
        private Font font;
        private bool wasOpen;
        private int mouthVersion = -1, storageVersion = -1;
        private bool buildAccess;
        private readonly Dictionary<ItemData, int> availableMaterials = new();

        private void Start()
        {
            den = GetComponent<DenController>();
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saveManager)
                || !SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out inventory)
                || (font = inventory.UIFont) == null)
            { enabled = false; return; }

            RectTransform content = Group("Content", inventory.DenArea);
            title = UIFactory.Label(content, font, string.Empty, new Vector2(0, -30), new Vector2(RowWidth, 34), 22);
            upgradesRoot = Group("Upgrades", content);
            savesRoot = Group("SaveList", content);
            confirmRoot = Group("Confirmation", content);
            BuildUpgradeRows(-100);
            for (int index = 0; index < 5; index++)
            {
                int row = index;
                saveRows.Add(UIFactory.Button(savesRoot, font, string.Empty, new Vector2(0, -98 - index * 64),
                    new Vector2(RowWidth, 56), () => SelectSave(row), 15));
            }
            confirmation = UIFactory.Label(confirmRoot, font, string.Empty, new Vector2(0, -170), new Vector2(RowWidth, 150), 18);
            cancel = UIFactory.Button(confirmRoot, font, "Zrušiť", new Vector2(-95, -300), new Vector2(170, 42), ShowSaves);
            UIFactory.Button(confirmRoot, font, "Načítať", new Vector2(95, -300), new Vector2(170, 42), ConfirmLoad);

            RectTransform footer = inventory.DenFooter;
            const float gap = 12f;
            float width = (footer.sizeDelta.x - 2 * gap) / 3f;
            var size = new Vector2(width, footer.sizeDelta.y);
            sleep = UIFactory.Button(footer, font, "Spánok", new Vector2(-(width + gap), 0), size, Sleep, 19, UIFactory.PrimaryButtonColor);
            save = UIFactory.Button(footer, font, "Uložiť", Vector2.zero, size, Save);
            saves = UIFactory.Button(footer, font, string.Empty, new Vector2(width + gap, 0), size, ToggleSaves);
            savesLabel = saves.GetComponentInChildren<Text>();
        }

        public bool IsOpen() => isActiveAndEnabled && inventory != null && inventory.IsOpen() && inventory.CurrentDen == den;

        public void Open()
        {
            if (!isActiveAndEnabled || IsOpen()) return;
            inventory.OpenStorage(den);
        }

        public void Close()
        {
            if (IsOpen()) inventory.Close();
        }

        private void LateUpdate()
        {
            // cub care also opens the storage layout, so start each visit on upgrades
            bool open = IsOpen();
            if (open && !wasOpen) ShowUpgrades();
            wasOpen = open;
            if (!open) return;
            sleep.interactable = den.IsSleepAvailable(true);
            save.interactable = den.CanSaveManually();
            saves.interactable = view != View.Upgrades || save.interactable;
            if (view == View.Upgrades && (mouthVersion != (inventory.Mouth?.ContentsVersion ?? -1)
                || storageVersion != (inventory.Storage?.ContentsVersion ?? -1) || buildAccess != den.CanOpenMenu()))
                RefreshUpgrades();
        }

        private void Sleep()
        {
            if (!den.IsSleepAvailable(true)) return;
            if (den.IsCubInSleepSpot)
            {
                inventory.ShowMessage(CubInSleepSpotMessage);
                return;
            }

            Close();
            den.TrySleep();
        }

        private void Save() => inventory.ShowMessage(saveManager.TrySaveManual() ? "Hra uložená." : "Uloženie zlyhalo.");

        private void ToggleSaves()
        {
            if (view == View.Upgrades) ShowSaves();
            else ShowUpgrades();
        }

        private void ShowUpgrades()
        {
            SetView(View.Upgrades, "VYLEPŠENIA");
            RefreshUpgrades();
        }

        private void BuildUpgradeRows(float y)
        {
            IReadOnlyList<UpgradeData> recipes = den.Upgrades != null ? den.Upgrades.Recipes : Array.Empty<UpgradeData>();
            foreach (UpgradeData recipe in recipes)
            {
                if (recipe == null) continue;
                Button button = UIFactory.Button(upgradesRoot, font, string.Empty, new Vector2(0, y), new Vector2(RowWidth, 88), () => Build(recipe));
                const float textWidth = RowWidth - 70;
                const float textX = -RowWidth * 0.5f + 14 + textWidth * 0.5f;
                UIFactory.Label(button.transform, font, recipe.DisplayName, new Vector2(textX, 24), new Vector2(textWidth, 26), 18, TextAnchor.MiddleLeft);
                Text description = UIFactory.Label(button.transform, font, recipe.Description, new Vector2(textX, 1), new Vector2(textWidth, 20), 13,
                    TextAnchor.MiddleLeft, FontStyle.Italic);
                description.color = UIFactory.MutedTextColor;
                Text materials = UIFactory.Label(button.transform, font, string.Empty, new Vector2(textX, -23), new Vector2(textWidth, 22), 14, TextAnchor.MiddleLeft);
                materials.color = UIFactory.MutedTextColor;
                RectTransform box = UIFactory.Box("Checkbox", button.transform, new Vector2(RowWidth * 0.5f - 32, 0), new Vector2(28, 28), UIFactory.WindowColor, false);
                UIFactory.Border(box, UIFactory.TextColor, 1.5f);
                GameObject check = UIFactory.Box("Check", box, Vector2.zero, new Vector2(16, 16), UIFactory.AccentColor, false).gameObject;
                upgradeRows.Add(new UpgradeRow { Data = recipe, Button = button, Materials = materials, Check = check });
                y -= 100;
            }
        }

        private void RefreshUpgrades()
        {
            mouthVersion = inventory.Mouth?.ContentsVersion ?? -1;
            storageVersion = inventory.Storage?.ContentsVersion ?? -1;
            buildAccess = den.CanOpenMenu();
            availableMaterials.Clear();
            foreach (UpgradeRow row in upgradeRows)
            {
                bool built = den.Upgrades.IsBuilt(row.Data.DenUpgrade);
                row.Check.SetActive(built);
                row.Materials.text = built ? "Postavené" : MaterialsText(row.Data);
                row.Button.interactable = den.Upgrades.CanBuild(row.Data, AvailableMaterial);
            }
        }

        private void Build(UpgradeData recipe)
        {
            inventory.ShowMessage(den.Upgrades.TryBuild(recipe) ? "Postavené: " + recipe.DisplayName + "." : "Chýbajú materiály.");
            RefreshUpgrades();
        }

        private string MaterialsText(UpgradeData recipe)
        {
            var parts = new List<string>();
            foreach (var requirement in DenUpgrades.GetRequiredMaterials(recipe))
                if (requirement.Key != null)
                    parts.Add(requirement.Key.DisplayName + " " + AvailableMaterial(requirement.Key) + "/" + requirement.Value);
            return string.Join("  ·  ", parts);
        }

        private int AvailableMaterial(ItemData item)
        {
            if (!availableMaterials.TryGetValue(item, out int count))
                availableMaterials[item] = count = den.Upgrades.CountAvailable(item);
            return count;
        }

        private void ShowSaves()
        {
            selected = null;
            entries = saveManager.GetLoadEntries();
            SetView(View.Saves, "NAČÍTAŤ HRU");
            for (int index = 0; index < saveRows.Count; index++)
            {
                saveRows[index].gameObject.SetActive(index < entries.Count);
                if (index < entries.Count)
                    saveRows[index].GetComponentInChildren<Text>(true).text = SaveEntryText.Describe(entries[index], index);
            }
            if (entries.Count == 0) inventory.ShowMessage("Žiadne dostupné uloženia.");
        }

        private void SelectSave(int index)
        {
            if (index < 0 || index >= entries.Count) return;
            selected = entries[index];
            SetView(View.Confirm, "NAČÍTAŤ HRU");
            confirmation.text = "Načítať Deň " + selected.Day + " o " + SaveEntryText.GameTime(selected.GameHour)
                + "?\nAktuálny neuložený postup sa nahradí.\nPred načítaním sa vytvorí záloha.";
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(cancel.gameObject);
        }

        private void ConfirmLoad()
        {
            if (!IsOpen() || view != View.Confirm || selected == null) return;
            if (saveManager.TryRestoreSelected(selected.Id)) Close();
            else inventory.ShowMessage("Načítanie zlyhalo. Vyber uloženie znova.");
        }

        private void SetView(View next, string heading)
        {
            view = next;
            upgradesRoot.gameObject.SetActive(next == View.Upgrades);
            savesRoot.gameObject.SetActive(next == View.Saves);
            confirmRoot.gameObject.SetActive(next == View.Confirm);
            title.text = heading;
            savesLabel.text = next == View.Upgrades ? "Načítať" : "Vylepšenia";
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private static RectTransform Group(string name, Transform parent)
        {
            RectTransform group = UIFactory.Box(name, parent, Vector2.zero, Vector2.zero, Color.clear, false);
            group.anchorMin = group.anchorMax = new Vector2(0.5f, 1f);
            group.anchoredPosition = Vector2.zero;
            return group;
        }

        private void OnDisable() => Close();
    }
}
