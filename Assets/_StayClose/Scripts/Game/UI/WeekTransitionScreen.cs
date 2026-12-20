// Shows the next week and the upgrade choices defined in the GameplayUI prefab.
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
        [Serializable]
        private sealed class UpgradeCard
        {
            public UpgradeData data;
            public Button button;
            public Outline border;
            public Text name;
            public Text description;
            public Text state;
        }

        private static readonly Dictionary<int, string> Summaries = new Dictionary<int, string>
        {
            { 2, "Mláďa už prijíma pevnú potravu. Pri brlohu ubúda korisť\na z diaľky sa ozýva píla..." },
            { 3, "Mláďa podrástlo a pôjde s tebou aj na výpravy.\nPri chatke sa usadil poľovník a na cestách nastražil pasce." },
            { 4, "V lese už nikde nie sú zvieratá, všetky odišli inam. Sliepky si poľovník oplotil.\nJediný možný úlovok je pri chatke poľovníka. Schyľuje sa k búrke." }
        };

        [Header("Nový týždeň")]
        [SerializeField, HideInInspector] private GameObject screen;
        [SerializeField, HideInInspector] private RectTransform content;
        [SerializeField, HideInInspector] private CanvasGroup contentGroup;
        [SerializeField, HideInInspector] private Text title;
        [SerializeField, HideInInspector] private Text summary;
        [SerializeField, HideInInspector] private GameObject choice;
        [SerializeField] private UpgradeCard[] cards = new UpgradeCard[0];
        [SerializeField, HideInInspector] private Text remainingUpgrades;
        [SerializeField, HideInInspector] private Button continueButton;

        [Header("Úvodný príbeh")]
        [SerializeField, HideInInspector] private GameObject opening;
        [SerializeField, HideInInspector] private Image openingBackground;
        [SerializeField, HideInInspector] private Text openingText;

        private IReadOnlyList<string> storyPages;
        private int storyPage;
        private Action storyFinished;
        private GameController controller;
        private PlayerUpgrades playerUpgrades;
        private UpgradeData chosen;
        private float previousTimeScale = 1f;

        public bool IsOpen => screen.activeSelf || opening.activeSelf;

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out controller);
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerUpgrades, false);
            openingBackground.sprite = CreateTopVignette();
            // the texts come from the upgrade assets, the prefab only shows a preview
            foreach (UpgradeCard card in cards)
            {
                card.name.text = card.data.DisplayName;
                card.description.text = card.data.Description;
            }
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

        public bool TryShow(int week)
        {
            if (IsOpen || playerUpgrades == null) return false;
            title.text = WeekProgression.WeekLabel(week);
            summary.text = Summaries.TryGetValue(week, out string text) ? text : string.Empty;
            chosen = null;
            storyPages = null;
            Open();
            Refresh();
            return true;
        }

        public bool TryShowOpening(IReadOnlyList<string> sentences, Action onFinished)
        {
            if (IsOpen || sentences == null || sentences.Count == 0) return false;
            openingText.text = string.Join("\n", sentences);
            // Keep the world running behind the opening text and block controls until it is confirmed.
            Show(opening, pause: false);
            StartCoroutine(WaitForOpeningConfirmation(onFinished));
            return true;
        }

        private IEnumerator WaitForOpeningConfirmation(Action onFinished)
        {
            yield return new WaitUntil(() => GameInput.WasInteractPressed()
                || Mouse.current?.leftButton.wasPressedThisFrame == true
                || Mouse.current?.rightButton.wasPressedThisFrame == true);
            yield return null;
            Hide(opening, pause: false);
            onFinished?.Invoke();
        }

        public bool TryShowStory(string heading, IReadOnlyList<string> pages, Action onFinished)
        {
            if (IsOpen || pages == null || pages.Count == 0) return false;
            title.text = heading;
            storyPages = pages;
            storyPage = 0;
            storyFinished = onFinished;
            summary.text = pages[0];
            choice.SetActive(false);
            ((RectTransform)continueButton.transform).anchoredPosition = new Vector2(0, -60);
            continueButton.interactable = true;
            Open();
            return true;
        }

        private void Open()
        {
            Show(screen);
            openTime = 0f;
            AnimateOpening();
        }

        // The card fades in and rises a little, also while the game time is stopped.
        private const float OpenDuration = 0.45f;
        private float openTime = OpenDuration;

        private void AnimateOpening()
        {
            openTime = Mathf.Min(OpenDuration, openTime + Time.unscaledDeltaTime);
            float progress = openTime / OpenDuration;
            float eased = 1f - (1f - progress) * (1f - progress);
            contentGroup.alpha = eased;
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, (1f - eased) * -40f);
        }

        private void Show(GameObject view, bool pause = true)
        {
            if (pause)
            {
                previousTimeScale = Time.timeScale;
                Time.timeScale = 0f;
            }
            view.SetActive(true);
            transform.SetAsLastSibling();
            controller.RefreshInputState();
        }

        private void Hide(GameObject view, bool pause = true)
        {
            view.SetActive(false);
            if (pause) Time.timeScale = previousTimeScale;
            controller.RefreshInputState();
        }

        private void LateUpdate()
        {
            if (!screen.activeSelf) return;
            AnimateOpening();
            UIFactory.FitToCanvas(content, 40);
        }

        private void Refresh()
        {
            bool hasChoice = false;
            foreach (UpgradeCard card in cards)
            {
                bool unlocked = playerUpgrades.IsUnlocked(card.data.PlayerUpgrade);
                bool selected = card.data == chosen;
                card.button.interactable = playerUpgrades.CanUnlock(card.data);
                hasChoice |= card.button.interactable;
                card.border.effectColor = selected ? UIFactory.AccentColor : Color.clear;
                string status = unlocked ? "Už odomknuté" : string.Empty;
                card.state.text = selected ? "Vybrané" : status;
                card.state.color = selected ? UIFactory.AccentColor : UIFactory.MutedTextColor;
            }
            choice.SetActive(hasChoice);
            int remaining = playerUpgrades.RemainingUpgradeCount - (chosen != null ? 1 : 0);
            remainingUpgrades.text = "Zostávajúce vylepšenia: " + remaining + "/" + playerUpgrades.TotalUpgradeCount;
            ((RectTransform)continueButton.transform).anchoredPosition = new Vector2(0, hasChoice ? -210 : 20);
            continueButton.interactable = !hasChoice || chosen != null;
        }

        private bool HasChoice()
        {
            foreach (UpgradeCard card in cards)
            {
                if (playerUpgrades.CanUnlock(card.data))
                    return true;
            }
            return false;
        }

        public void Choose(int index)
        {
            if (storyPages != null || index < 0 || index >= cards.Length) return;
            UpgradeData upgrade = cards[index].data;
            if (!playerUpgrades.CanUnlock(upgrade)) return;
            chosen = upgrade;
            Refresh();
        }

        public void Continue()
        {
            if (!IsOpen) return;
            if (storyPages != null)
            {
                ContinueStory();
                return;
            }

            if (chosen == null && HasChoice()) return;
            if (chosen != null) playerUpgrades.TryUnlock(chosen);
            Hide(screen);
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
            Hide(screen);
            Action finished = storyFinished;
            storyFinished = null;
            finished?.Invoke();
        }
    }
}
