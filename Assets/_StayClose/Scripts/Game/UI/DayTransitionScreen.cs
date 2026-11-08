// Obrazovka "O tri dni neskôr" po spanku: zhrnie vynechane dni a necha minut ziskany bod vylepsenia.
using System;
using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Player;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent]
    public class DayTransitionScreen : MonoBehaviour
    {
        private sealed class UpgradeCard
        {
            public UpgradeData Data;
            public Button Button;
            public Outline Border;
            public Text State;
        }

        private static readonly Dictionary<int, string> Summaries = new Dictionary<int, string>
        {
            { 4, "Mláďa už prijíma pevnú potravu. Pri brlohu ubúda korisť\na z diaľky sa ozýva píla..." },
            { 7, "Mláďa podrástlo a pôjde s tebou aj na výpravy.\nPri chatke sa usadil poľovník a na cestách nastražil pasce." },
            { 10, "Voľná korisť už úplne pozmizla a sliepky poľovníka sú zavreté v ohrade.\nNad lesom sa schyľuje k búrke." }
        };

        private static readonly Color ScreenColor = new Color(0.13f, 0.14f, 0.13f, 1f);
        private static readonly Color CardColor = new Color(0.2f, 0.22f, 0.2f, 1f);
        private readonly List<UpgradeCard> cards = new List<UpgradeCard>();
        private RectTransform root, content, choice;
        private Text summary;
        private Button continueButton;
        private GameController controller;
        private PlayerUpgrades playerUpgrades;
        private UpgradeData chosen;
        private float previousTimeScale = 1f;

        public bool IsOpen => root != null && root.gameObject.activeSelf;

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out InventoryPanel inventory)
                || !SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out controller))
                return;
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerUpgrades, false);
            Font font = inventory.UIFont;
            Canvas canvas = UIFactory.FindScreenCanvas(this);
            if (font == null || canvas == null) return;

            root = UIFactory.Overlay("DayTransition", canvas.transform, ScreenColor);
            content = UIFactory.Box("Content", root, Vector2.zero, new Vector2(960, 520), Color.clear, false);
            UIFactory.Label(content, font, "O tri dni neskôr…", new Vector2(0, 190), new Vector2(900, 60), 40, TextAnchor.MiddleCenter, FontStyle.Bold);
            summary = UIFactory.Label(content, font, string.Empty, new Vector2(0, 115), new Vector2(900, 70), 20, TextAnchor.MiddleCenter, FontStyle.Italic);
            summary.color = UIFactory.MutedTextColor;
            choice = UIFactory.Box("UpgradeChoice", content, new Vector2(0, -40), new Vector2(760, 220), Color.clear, false);
            UIFactory.Label(choice, font, "Získal si bod vylepšenia - vyber jedno vylepšenie:", new Vector2(0, 90), new Vector2(760, 34), 20);
            BuildCards(font);
            continueButton = UIFactory.Button(content, font, "Pokračovať", new Vector2(0, -210), new Vector2(240, 46), Continue, 20, UIFactory.PrimaryButtonColor);
            root.gameObject.SetActive(false);
        }

        private void BuildCards(Font font)
        {
            IReadOnlyList<UpgradeData> upgrades = playerUpgrades != null ? playerUpgrades.Upgrades : Array.Empty<UpgradeData>();
            const float width = 230f;
            float x = -(upgrades.Count - 1) * (width + 20) * 0.5f;
            foreach (UpgradeData upgrade in upgrades)
            {
                if (upgrade == null) continue;
                Button button = UIFactory.Button(choice, font, string.Empty, new Vector2(x, -25), new Vector2(width, 160), () => Choose(upgrade), 19, CardColor);
                Outline border = button.gameObject.AddComponent<Outline>();
                border.effectDistance = new Vector2(3, -3);
                UIFactory.Label(button.transform, font, upgrade.DisplayName, new Vector2(0, 52), new Vector2(width - 20, 30), 20, TextAnchor.MiddleCenter, FontStyle.Bold);
                Text description = UIFactory.Label(button.transform, font, upgrade.Description, new Vector2(0, -2), new Vector2(width - 24, 70), 14);
                description.color = UIFactory.MutedTextColor;
                Text state = UIFactory.Label(button.transform, font, string.Empty, new Vector2(0, -58), new Vector2(width - 20, 24), 14);
                cards.Add(new UpgradeCard { Data = upgrade, Button = button, Border = border, State = state });
                x += width + 20;
            }
        }

        public bool TryShow(int day)
        {
            if (root == null || IsOpen) return false;
            summary.text = Summaries.TryGetValue(day, out string text) ? text : string.Empty;
            chosen = null;
            choice.gameObject.SetActive(HasChoice());
            ((RectTransform)continueButton.transform).anchoredPosition = new Vector2(0, choice.gameObject.activeSelf ? -210 : 20);
            previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            Refresh();
            controller.RefreshInputState();
            return true;
        }

        private void LateUpdate()
        {
            if (!IsOpen) return;
            UIFactory.FitToCanvas(content, 40);
            Refresh();
        }

        private void Refresh()
        {
            foreach (UpgradeCard card in cards)
            {
                bool unlocked = playerUpgrades.IsUnlocked(card.Data.PlayerUpgrade);
                card.Button.interactable = playerUpgrades.CanUnlock(card.Data);
                card.Border.effectColor = card.Data == chosen ? UIFactory.AccentColor : new Color(0, 0, 0, 0);
                card.State.text = card.Data == chosen ? "Vybrané" : unlocked ? "Už odomknuté" : string.Empty;
                card.State.color = card.Data == chosen ? UIFactory.AccentColor : UIFactory.MutedTextColor;
            }
            continueButton.interactable = !HasChoice() || chosen != null;
        }

        private bool HasChoice()
        {
            if (playerUpgrades == null) return false;
            foreach (UpgradeCard card in cards)
            {
                if (playerUpgrades.CanUnlock(card.Data))
                    return true;
            }
            return false;
        }

        private void Choose(UpgradeData upgrade)
        {
            if (playerUpgrades.CanUnlock(upgrade))
                chosen = upgrade;
        }

        private void Continue()
        {
            if (!IsOpen || (chosen == null && HasChoice())) return;
            if (chosen != null) playerUpgrades.TryUnlock(chosen);
            root.gameObject.SetActive(false);
            Time.timeScale = previousTimeScale;
            controller.RefreshInputState();
        }

        private void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
        }
    }
}
