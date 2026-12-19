// Obrazovka po spánku ukáže nový týždeň a výber schopnosti matky.
using System;
using System.Collections;
using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Player;
using StayClose.Game.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent]
    public class WeekTransitionScreen : MonoBehaviour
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
            { 2, "Mláďa už prijíma pevnú potravu. Pri brlohu ubúda korisť\na z diaľky sa ozýva píla..." },
            { 3, "Mláďa podrástlo a pôjde s tebou aj na výpravy.\nPri chatke sa usadil poľovník a na cestách nastražil pasce." },
            { 4, "Voľná korisť už úplne pomizla a ku sliepkam v poľovníkovej ohrade sa už nedá dostať kvôli opravenému plotu.\nSchyľuje sa k búrke." }
        };

        private static readonly Color ScreenColor = new Color(0.13f, 0.14f, 0.13f, 1f);
        private static readonly Color CardColor = new Color(0.2f, 0.22f, 0.2f, 1f);
        private readonly List<UpgradeCard> cards = new List<UpgradeCard>();

        private RectTransform root, content, choice, opening;
        private Text openingText;
        private Text title;
        private Text summary;
        private Text remainingUpgrades;
        private IReadOnlyList<string> storyPages;
        private int storyPage;
        private Action storyFinished;
        private Button continueButton;
        private GameController controller;
        private PlayerUpgrades playerUpgrades;
        private UpgradeData chosen;
        private float previousTimeScale = 1f;

        public bool IsOpen => root != null && (root.gameObject.activeSelf || opening.gameObject.activeSelf);

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out InventoryPanel inventory)
                || !SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out controller))
                return;
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerUpgrades, false);
            Font font = inventory.UIFont;
            Canvas canvas = UIFactory.FindScreenCanvas(this);
            if (font == null || canvas == null) return;

            root = UIFactory.Overlay("WeekTransition", canvas.transform, ScreenColor);
            content = UIFactory.Box("Content", root, Vector2.zero, new Vector2(960, 520), Color.clear, false);
            title = UIFactory.Label(content, UIFonts.Heading, string.Empty, new Vector2(0, 190), new Vector2(900, 60), 40);
            summary = UIFactory.Label(content, font, string.Empty, new Vector2(0, 115), new Vector2(900, 70), 20, TextAnchor.MiddleCenter, FontStyle.Italic);
            summary.color = UIFactory.MutedTextColor;
            choice = UIFactory.Box("UpgradeChoice", content, new Vector2(0, -40), new Vector2(760, 220), Color.clear, false);
            UIFactory.Label(choice, font, "Získal si bod vylepšenia - vyber jedno vylepšenie:", new Vector2(0, 90), new Vector2(760, 34), 20);
            BuildCards(font);
            remainingUpgrades = UIFactory.Label(choice, font, string.Empty, new Vector2(0, -125), new Vector2(760, 24), 16);
            remainingUpgrades.color = UIFactory.MutedTextColor;
            continueButton = UIFactory.Button(content, font, "Pokračovať", new Vector2(0, -210), new Vector2(240, 46), Continue, 20, UIFactory.PrimaryButtonColor);
            root.gameObject.SetActive(false);
            BuildOpening(canvas, font);
        }

        private void BuildOpening(Canvas canvas, Font font)
        {
            opening = UIFactory.Box("OpeningStory", canvas.transform, Vector2.zero, new Vector2(0f, 460f), Color.white);
            opening.anchorMin = new Vector2(0f, 1f);
            opening.anchorMax = Vector2.one;
            opening.pivot = new Vector2(0.5f, 1f);
            opening.GetComponent<Image>().sprite = CreateTopVignette();
            openingText = UIFactory.Label(opening, font, string.Empty, new Vector2(0, 95), new Vector2(1200, 170), 26);
            Text prompt = UIFactory.Label(opening, font, "E - Pokračovať", new Vector2(0, -45), new Vector2(400, 36), 22, TextAnchor.MiddleCenter, FontStyle.Bold);
            openingText.color = prompt.color = Color.white;
            openingText.lineSpacing = 1.4f;
            opening.gameObject.SetActive(false);
        }

        private static Sprite CreateTopVignette()
        {
            const int height = 128;
            var texture = new Texture2D(1, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < height; y++)
                texture.SetPixel(0, y, new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, y / (height * 0.55f))));
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, 1, height), new Vector2(0.5f, 0.5f));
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
                UIFactory.Label(button.transform, UIFonts.Heading, upgrade.DisplayName, new Vector2(0, 52), new Vector2(width - 20, 30), 20);
                Text description = UIFactory.Label(button.transform, font, upgrade.Description, new Vector2(0, -2), new Vector2(width - 24, 70), 14);
                description.color = UIFactory.MutedTextColor;
                Text state = UIFactory.Label(button.transform, font, string.Empty, new Vector2(0, -58), new Vector2(width - 20, 24), 14);
                cards.Add(new UpgradeCard { Data = upgrade, Button = button, Border = border, State = state });
                x += width + 20;
            }
        }

        public bool TryShow(int week)
        {
            if (root == null || IsOpen) return false;
            title.text = WeekProgression.WeekLabel(week);
            summary.text = Summaries.TryGetValue(week, out string text) ? text : string.Empty;
            chosen = null;
            storyPages = null;
            Open();
            Refresh();
            return true;
        }

        public void TryShowOpening(IReadOnlyList<string> sentences)
        {
            if (root == null || IsOpen || sentences == null || sentences.Count == 0) return;
            openingText.text = string.Join("\n", sentences);
            // the world keeps running under the opening text, only the controls wait for confirmation
            // like a popup the cursor stays visible until the text is confirmed
            Show(opening, pause: false);
            StartCoroutine(WaitForOpeningConfirmation());
        }

        private IEnumerator WaitForOpeningConfirmation()
        {
            yield return new WaitUntil(() => GameInput.WasInteractPressed()
                || Mouse.current?.leftButton.wasPressedThisFrame == true
                || Mouse.current?.rightButton.wasPressedThisFrame == true);
            yield return null;
            Hide(opening, pause: false);
        }

        public bool TryShowStory(string heading, IReadOnlyList<string> pages, Action onFinished)
        {
            if (root == null || IsOpen || pages == null || pages.Count == 0) return false;
            title.text = heading;
            storyPages = pages;
            storyPage = 0;
            storyFinished = onFinished;
            summary.text = pages[0];
            choice.gameObject.SetActive(false);
            ((RectTransform)continueButton.transform).anchoredPosition = new Vector2(0, -60);
            continueButton.interactable = true;
            Open();
            return true;
        }

        private void Open()
        {
            UIFactory.FitToCanvas(content, 40);
            Show(root);
            openTime = 0f;
        }

        // The card fades in and rises a little, also while the game time is stopped.
        private const float OpenDuration = 0.45f;
        private float openTime = OpenDuration;
        private CanvasGroup contentGroup;

        private void AnimateOpening()
        {
            // ?? does not work with Unity objects, a missing component is a fake null
            if (contentGroup == null && !content.TryGetComponent(out contentGroup))
                contentGroup = content.gameObject.AddComponent<CanvasGroup>();
            openTime = Mathf.Min(OpenDuration, openTime + Time.unscaledDeltaTime);
            float progress = openTime / OpenDuration;
            float eased = 1f - (1f - progress) * (1f - progress);
            contentGroup.alpha = eased;
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, (1f - eased) * -40f);
        }

        private void Close() => Hide(root);

        private void Show(RectTransform screen, bool pause = true)
        {
            if (pause)
            {
                previousTimeScale = Time.timeScale;
                Time.timeScale = 0f;
            }
            screen.gameObject.SetActive(true);
            screen.SetAsLastSibling();
            controller.RefreshInputState();
        }

        private void Hide(RectTransform screen, bool pause = true)
        {
            screen.gameObject.SetActive(false);
            if (pause) Time.timeScale = previousTimeScale;
            controller.RefreshInputState();
        }

        private Vector2 canvasSize;

        private void LateUpdate()
        {
            if (!IsOpen) return;
            AnimateOpening();
            Vector2 size = ((RectTransform)content.parent).rect.size;
            if (canvasSize == size) return;
            canvasSize = size;
            UIFactory.FitToCanvas(content, 40);
        }

        private void Refresh()
        {
            bool hasChoice = false;
            foreach (UpgradeCard card in cards)
            {
                bool unlocked = playerUpgrades.IsUnlocked(card.Data.PlayerUpgrade);
                bool selected = card.Data == chosen;
                card.Button.interactable = playerUpgrades.CanUnlock(card.Data);
                hasChoice |= card.Button.interactable;
                card.Border.effectColor = selected ? UIFactory.AccentColor : Color.clear;
                string status = unlocked ? "Už odomknuté" : string.Empty;
                card.State.text = selected ? "Vybrané" : status;
                card.State.color = selected ? UIFactory.AccentColor : UIFactory.MutedTextColor;
            }
            choice.gameObject.SetActive(hasChoice);
            int remaining = playerUpgrades.RemainingUpgradeCount - (chosen != null ? 1 : 0);
            remainingUpgrades.text = "Zostávajúce vylepšenia: " + remaining + "/" + playerUpgrades.TotalUpgradeCount;
            ((RectTransform)continueButton.transform).anchoredPosition = new Vector2(0, hasChoice ? -210 : 20);
            continueButton.interactable = !hasChoice || chosen != null;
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
            if (!playerUpgrades.CanUnlock(upgrade)) return;
            chosen = upgrade;
            Refresh();
        }

        private void Continue()
        {
            if (!IsOpen) return;
            if (storyPages != null)
            {
                ContinueStory();
                return;
            }

            if (chosen == null && HasChoice()) return;
            if (chosen != null) playerUpgrades.TryUnlock(chosen);
            Close();
        }

        private void ContinueStory()
        {
            storyPage++;
            if (storyPage < storyPages.Count)
            {
                summary.text = storyPages[storyPage];
                return;
            }

            storyPages = null;
            Close();
            Action finished = storyFinished;
            storyFinished = null;
            finished?.Invoke();
        }

        private void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
            if (opening != null) Destroy(opening.gameObject);
        }
    }
}
