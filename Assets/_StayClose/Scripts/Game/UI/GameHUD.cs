// zobrazuje herné potreby, úlohy a dostupné akcie

using UnityEngine;
using UnityEngine.UI;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Player;
using StayClose.Game.Save;
using System.Collections;
using System.Collections.Generic;
using StayClose.Game.Interaction;
using StayClose.Game.Cub;
using StayClose.Game.Story;
using UnityEngine.EventSystems;

namespace StayClose.Game.UI
{
    public class GameHUD : MonoBehaviour
    {
        private sealed class UpgradeIcon
        {
            public UpgradeData Data;
            public RectTransform Rect;
        }

        [Header("Horizontal Bars")]
        [SerializeField] private Slider healthSlider;
        [SerializeField] private Slider staminaSlider;

        [Header("Circular Radial Rings")]
        [SerializeField] private Image satietyRing;
        [SerializeField] private Image hydrationRing;
        [SerializeField, InspectorName("Rest Ring")] private Image energyRing;

        [Header("Cub Needs")]
        [SerializeField] private GameObject cubNeeds;
        [SerializeField] private Slider cubHealthSlider;
        [SerializeField] private Image cubSatietyRing;
        [SerializeField] private Image cubHydrationRing;

        [Header("Cinematics")]
        [SerializeField] private Image fadeScreen;
        [SerializeField] private Image bloodVignette;

        [Header("Interaction Aim")]
        [SerializeField] private bool showAimCircle;
        [SerializeField] private Color aimCircleColor = new Color(0.95f, 0.93f, 0.85f, 0.65f);
        [SerializeField] private Color aimTargetColor = new Color(1f, 0.93f, 0.62f, 1f);
        private Image aimCircle;
        private Texture2D aimTexture;
        private Sprite aimSprite;
        private GameInput gameInput;
        private GameController gameController;
        private RectTransform deathScreen;
        private Text deathTitle, deathCheckpoint, deathMessage;
        private Button restartButton, menuButton;
        private PlayerStats deadPlayer;
        private PlayerInteraction interaction;
        private PlayerStats playerStats;
        private CubStats cubStats;
        private CubCare cubCare;
        private Image nursingFill;
        private Text careText;
        private GameObject nursingBar;
        private RectTransform messageLayer;
        public bool FailureMenuReady { get; private set; }
        private Image cubHealthFill;
        private Color origCubHealth, origCubSatiety, origCubHydration;
        private PlayerUpgrades playerUpgrades;
        private readonly List<UpgradeIcon> upgradeIcons = new List<UpgradeIcon>();
        private readonly Vector3[] tooltipCorners = new Vector3[4];
        private UpgradeIcon tooltipIcon;
        private int upgradeIconVersion = -1;
        private RectTransform upgradeTooltip;
        private Text upgradeTooltipText;
        private const float SubtitleDuration = 5f;
        private StoryController story;
        private Text objectiveText;
        private Text subtitleText;
        private Coroutine subtitleRoutine;

        private Color origHealth, origSatiety, origHydration, origEnergy, origStamina;
        private Image healthFill, staminaFill;

        private void Start() 
        {
            if (!EnsureMessageLayer())
            {
                Debug.LogError("GameHUD potrebuje nadradeny Canvas pre stredove hlasenia.", this);
                enabled = false;
                return;
            }
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerStats);
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cubStats, false);
            if (cubStats != null) cubCare = cubStats.GetComponent<CubCare>();
            CreateCareIndicator();
            if (cubNeeds != null) cubNeeds.SetActive(cubStats != null);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameInput, false);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            if (playerStats != null)
            {
                interaction = playerStats.GetComponent<PlayerInteraction>();
                playerUpgrades = playerStats.GetComponent<PlayerUpgrades>();
            }
            Font font = UIFactory.FindFont(this);
            Canvas screen = UIFactory.FindScreenCanvas(this);
            if (font != null && screen != null)
            {
                CreateDeathScreen(font, screen);
                CreateUpgradeIcons(font, screen);
                CreateStoryTexts(font);
                if (fadeScreen != null) UIFactory.Stretch(fadeScreen.rectTransform, screen.transform);
            }
            if (bloodVignette != null) UIFactory.Stretch(bloodVignette.rectTransform, GetComponentInParent<Canvas>().transform);
            if (playerStats != null && gameInput != null)
            {
                var tutorial = GetComponent<TutorialController>();
                if (tutorial == null) tutorial = gameObject.AddComponent<TutorialController>();
                tutorial.Initialize(playerStats, gameInput);
            }

            // cache original colors for horizontal sliders
            if (healthSlider != null) { healthFill = healthSlider.fillRect.GetComponent<Image>(); origHealth = healthFill.color; }
            if (staminaSlider != null) { staminaFill = staminaSlider.fillRect.GetComponent<Image>(); origStamina = staminaFill.color; }

            // cache original colors directly from the radial ring images
            if (satietyRing != null) origSatiety = satietyRing.color;
            if (hydrationRing != null) origHydration = hydrationRing.color;
            if (energyRing != null) origEnergy = energyRing.color;
            if (cubHealthSlider != null)
            {
                cubHealthFill = cubHealthSlider.fillRect.GetComponent<Image>();
                origCubHealth = cubHealthFill.color;
            }
            if (cubSatietyRing != null) origCubSatiety = cubSatietyRing.color;
            if (cubHydrationRing != null) origCubHydration = cubHydrationRing.color;

            if (bloodVignette != null)
            {
                bloodVignette.color = new Color(1f, 0f, 0f, 0f);
                bloodVignette.raycastTarget = false;
            }
        }

        private void Update() 
        {
            if (playerStats != null) RefreshPlayerStats();
            if (cubStats != null) RefreshCubStats();
        }

        private void CreateAimCircle()
        {
            // the HUD draws its own aim circle without a scene model or material
            const int size = 64;
            aimTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            aimTexture.name = "Interaction circle";
            aimTexture.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float radius = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f));
                    float alpha = Mathf.Clamp01(1f - Mathf.Abs(radius - 27f) / 2.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            aimTexture.SetPixels(pixels);
            aimTexture.Apply();
            aimSprite = Sprite.Create(aimTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            GameObject circleObject = new GameObject("InteractionAim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            circleObject.transform.SetParent(transform, false);
            aimCircle = circleObject.GetComponent<Image>();
            aimCircle.sprite = aimSprite;
            aimCircle.raycastTarget = false;
            circleObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (cubCare != null && nursingBar != null)
            {
                bool nursing = cubCare.IsNursing;
                nursingBar.SetActive(nursing);
                nursingFill.rectTransform.anchorMax = new Vector2(cubCare.NursingProgress, 1f);
                careText.text = nursing ? "Kojenie   E / pohyb: ukončiť" : cubCare.Message;
            }
            RefreshUpgradeTooltip();
            if (!showAimCircle)
            {
                if (aimCircle != null && aimCircle.gameObject.activeSelf)
                    aimCircle.gameObject.SetActive(false);
                return;
            }

            if (aimCircle == null)
                CreateAimCircle();

            Camera camera = Camera.main;
            bool visible = camera != null && interaction != null && Application.isFocused && Time.timeScale > 0f
                && Cursor.lockState == CursorLockMode.Locked && playerStats != null && playerStats.IsAlive()
                && gameInput != null && gameInput.GameplayEnabled && gameInput.CameraEnabled;
            aimCircle.gameObject.SetActive(visible);
            if (!visible)
                return;

            Canvas canvas = GetComponentInParent<Canvas>();
            Camera canvasCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            float canvasScale = canvas != null ? canvas.scaleFactor : 1f;
            aimCircle.rectTransform.sizeDelta = Vector2.one * interaction.GetAimCircleDiameter(camera) / Mathf.Max(0.01f, canvasScale);
            Vector3 screenCenter = camera.ViewportToScreenPoint(new Vector3(0.5f, 0.5f, 0f));
            RectTransform parent = (RectTransform)aimCircle.transform.parent;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(parent, screenCenter, canvasCamera, out Vector3 worldPosition))
                aimCircle.rectTransform.position = worldPosition;

            Interactable target = interaction != null ? interaction.GetTarget() : null;
            aimCircle.color = target != null && target.CanInteract(interaction) ? aimTargetColor : aimCircleColor;
        }

        private void OnDestroy()
        {
            if (story != null)
            {
                story.ProgressChanged -= RefreshObjective;
                story.SubtitleRequested -= ShowSubtitle;
            }
            if (messageLayer != null) Destroy(messageLayer.gameObject);
            if (aimSprite != null)
                Destroy(aimSprite);
            if (aimTexture != null)
                Destroy(aimTexture);
            if (deathScreen != null)
                Destroy(deathScreen.gameObject);
            if (upgradeTooltip != null)
                Destroy(upgradeTooltip.gameObject);
        }

        private bool EnsureMessageLayer()
        {
            if (messageLayer == null)
            {
                Canvas canvas = GetComponentInParent<Canvas>();
                if (canvas == null) return false;
                messageLayer = new GameObject("HUDMessages", typeof(RectTransform)).GetComponent<RectTransform>();
                messageLayer.SetParent(canvas.rootCanvas.transform, false);
                messageLayer.anchorMin = Vector2.zero;
                messageLayer.anchorMax = Vector2.one;
                messageLayer.offsetMin = messageLayer.offsetMax = Vector2.zero;
            }
            // the root can survive recompilation while readonly row arrays are recreated
            if (nursingBar != null) PlaceMessage((RectTransform)nursingBar.transform, Vector2.zero);
            if (careText != null) PlaceMessage(careText.rectTransform, new Vector2(0, 24));
            // odstranenie stareho varovania aj po rekompilacii pocas uz spustenej hry
            Transform oldWarning = messageLayer.Find("ExhaustionWarning");
            if (oldWarning == null) oldWarning = transform.Find("ExhaustionWarning");
            if (oldWarning != null) Destroy(oldWarning.gameObject);
            messageLayer.gameObject.SetActive(true);
            return true;
        }

        private void PlaceMessage(RectTransform rect, Vector2 offset)
        {
            rect.SetParent(messageLayer, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = offset;
        }

        internal void SetBloodVignette(float alpha)
        {
            if (bloodVignette != null) bloodVignette.color = new Color(1f, 1f, 1f, alpha);
        }

        private void OnEnable() => EnsureMessageLayer();

        private void OnDisable()
        {
            if (messageLayer != null) messageLayer.gameObject.SetActive(false);
            if (upgradeTooltip != null) upgradeTooltip.gameObject.SetActive(false);
            tooltipIcon = null;
            // This image is reparented to the canvas, outside the hidden HUD root.
            if (bloodVignette != null)
            {
                Color color = bloodVignette.color;
                color.a = 0f;
                bloodVignette.color = color;
            }
        }

        private void CreateCareIndicator()
        {
            nursingBar = new GameObject("NursingBar", typeof(RectTransform), typeof(Image));
            nursingBar.transform.SetParent(messageLayer, false);
            var rect = (RectTransform)nursingBar.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(240f, 8f);
            nursingBar.GetComponent<Image>().color = new Color(0.08f, 0.07f, 0.06f, 0.8f);
            nursingBar.GetComponent<Image>().raycastTarget = false;
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(rect, false);
            nursingFill = fill.GetComponent<Image>();
            nursingFill.color = new Color(0.75f, 0.7f, 0.6f);
            nursingFill.raycastTarget = false;
            nursingFill.rectTransform.anchorMin = Vector2.zero;
            nursingFill.rectTransform.anchorMax = Vector2.one;
            nursingFill.rectTransform.offsetMin = nursingFill.rectTransform.offsetMax = Vector2.zero;
            var label = new GameObject("CareMessage", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(messageLayer, false);
            careText = label.GetComponent<Text>();
            careText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            careText.fontSize = 16;
            careText.alignment = TextAnchor.MiddleCenter;
            careText.color = new Color(0.92f, 0.88f, 0.78f);
            careText.raycastTarget = false;
            careText.rectTransform.anchorMin = careText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            careText.rectTransform.anchoredPosition = new Vector2(0, 24);
            careText.rectTransform.sizeDelta = new Vector2(600, 36);
            nursingBar.SetActive(false);
        }

        private void RefreshPlayerStats()
        {
            float hPct = GetPercentage(playerStats.GetHealth(), playerStats.GetMaximumHealth());
            float sPct = GetPercentage(playerStats.GetSatiety(), playerStats.GetMaximumSatiety());
            float hyPct = GetPercentage(playerStats.GetHydration(), playerStats.GetMaximumHydration());
            float ePct = GetPercentage(playerStats.GetRest(), playerStats.GetMaximumRest());
            // skratene maximum ma byt viditelne aj na dlzke vyplne, nie stale ako plnych 100 %
            float stPct = GetPercentage(playerStats.GetStamina(), playerStats.GetBaseMaximumStamina());

            // update horizontal bars and apply pulsing
            if (healthSlider != null) { healthSlider.value = hPct; UpdateFillColor(healthFill, origHealth, hPct); }
            if (staminaSlider != null) { staminaSlider.value = stPct; UpdateFillColor(staminaFill, origStamina, stPct); }

            // update radial rings and apply pulsing directly to the Image component
            if (satietyRing != null) { satietyRing.fillAmount = sPct; UpdateFillColor(satietyRing, origSatiety, sPct); }
            if (hydrationRing != null) { hydrationRing.fillAmount = hyPct; UpdateFillColor(hydrationRing, origHydration, hyPct); }
            if (energyRing != null) { energyRing.fillAmount = ePct; UpdateFillColor(energyRing, origEnergy, ePct); }
            RefreshUpgradeIcons();

            // handle low health screen fade
            if (bloodVignette != null)
            {
                float vignetteAlpha = 0f;
                if (hPct <= 0.3f) 
                {
                    float severity = 1f - (hPct / 0.3f); 
                    vignetteAlpha = severity; 
                }
                
                SetBloodVignette(vignetteAlpha);
            }
        }

        private void RefreshCubStats()
        {
            float hPct = GetPercentage(cubStats.GetHealth(), cubStats.GetMaximumHealth());
            float sPct = GetPercentage(cubStats.GetSatiety(), cubStats.GetMaximumSatiety());
            float hyPct = GetPercentage(cubStats.GetHydration(), cubStats.GetMaximumHydration());

            if (cubHealthSlider != null) { cubHealthSlider.value = hPct; UpdateFillColor(cubHealthFill, origCubHealth, hPct); }
            if (cubSatietyRing != null) { cubSatietyRing.fillAmount = sPct; UpdateFillColor(cubSatietyRing, origCubSatiety, sPct); }
            if (cubHydrationRing != null) { cubHydrationRing.fillAmount = hyPct; UpdateFillColor(cubHydrationRing, origCubHydration, hyPct); }
        }

        private static float GetPercentage(float value, float maximum) =>
            maximum > 0f ? Mathf.Clamp01(value / maximum) : 0f;

        private void UpdateFillColor(Image fill, Color origColor, float percentage)
        {
            if (fill == null) return;

            if (percentage <= 0.2f)
            {
                Color mutedRed = new Color(0.8f, 0.2f, 0.2f);
                float lerp = Mathf.PingPong(Time.time * 3f, 1f); 
                fill.color = Color.Lerp(origColor, mutedRed, lerp);
            }
            else
            {
                fill.color = origColor;
            }
        }

        public void SetVisible(bool visible) 
        {
            gameObject.SetActive(visible);
        }

        public IEnumerator FadeOut(float duration, bool unscaled = false)
        {
            if (fadeScreen == null) yield break;
            fadeScreen.gameObject.SetActive(true);
            fadeScreen.transform.SetAsLastSibling();
            float startAlpha = fadeScreen.color.a;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                fadeScreen.color = new Color(0, 0, 0, Mathf.Lerp(startAlpha, 1f, elapsed / duration));
                yield return null;
            }
            fadeScreen.color = new Color(0, 0, 0, 1);
        }

        public IEnumerator FadeIn(float duration, bool unscaled = false)
        {
            if (fadeScreen == null) yield break;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                fadeScreen.color = new Color(0, 0, 0, 1f - (elapsed / duration));
                yield return null;
            }
            ClearFade();
        }

        internal void ClearFade()
        {
            if (fadeScreen == null) return;
            fadeScreen.color = new Color(0, 0, 0, 0);
            fadeScreen.gameObject.SetActive(false);
        }

        private void CreateDeathScreen(Font font, Canvas canvas)
        {
            deathScreen = UIFactory.Overlay("DeathScreen", canvas.transform, Color.black);
            deathTitle = UIFactory.Label(deathScreen, font, string.Empty, new Vector2(0, 120), new Vector2(600, 56), 40, TextAnchor.MiddleCenter, FontStyle.Bold);
            Text caption = UIFactory.Label(deathScreen, font, "stav pri checkpointe:", new Vector2(0, 52), new Vector2(420, 26), 16);
            caption.color = UIFactory.MutedTextColor;
            RectTransform checkpoint = UIFactory.Box("Checkpoint", deathScreen, new Vector2(0, 8), new Vector2(420, 56), UIFactory.ButtonColor, false);
            deathCheckpoint = UIFactory.Label(checkpoint, font, string.Empty, Vector2.zero, new Vector2(410, 54), 15);
            restartButton = UIFactory.Button(deathScreen, font, "Začať od checkpointu", new Vector2(-135, -80), new Vector2(250, 44), Respawn, 18, UIFactory.PrimaryButtonColor);
            menuButton = UIFactory.Button(deathScreen, font, "Hlavné menu", new Vector2(135, -80), new Vector2(250, 44), ReturnToMenu, 18);
            deathMessage = UIFactory.Label(deathScreen, font, string.Empty, new Vector2(0, -150), new Vector2(800, 40), 18);
            deathMessage.color = UIFactory.MutedTextColor;
            deathScreen.gameObject.SetActive(false);
        }

        public void ShowDeathMenu(SaveEntry checkpoint, PlayerStats stats, bool ravine = false, string message = "")
        {
            if (deathScreen == null) return;
            deadPlayer = stats;
            ShowDeathScreen(ravine ? "You died" : "Matka zomrela",
                checkpoint != null ? SaveEntryText.Describe(checkpoint, 0) : "Začiatok hry", message, true);
            if (ravine) restartButton.interactable = checkpoint != null;
        }

        // the mother and cub death flows share one screen
        private void ShowDeathScreen(string title, string checkpoint, string message, bool interactable)
        {
            FailureMenuReady = false;
            deathTitle.text = title;
            deathCheckpoint.text = checkpoint;
            deathMessage.text = message;
            restartButton.interactable = menuButton.interactable = interactable;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            deathScreen.gameObject.SetActive(true);
            deathScreen.SetAsLastSibling();
        }

        public void HideDeathMenu()
        {
            FailureMenuReady = false;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (deathScreen != null) deathScreen.gameObject.SetActive(false);
        }

        private void Respawn()
        {
            if (gameController != null && gameController.HasFailed) gameController.RetryAfterCubDeath();
            else if (deadPlayer != null) deadPlayer.TriggerRespawn();
        }

        private void ReturnToMenu()
        {
            if (gameController == null) return;
            if (gameController.HasFailed) gameController.ReturnToMenuAfterCubDeath();
            else gameController.ReturnToMenu();
        }

        public void PrepareCubFailure()
        {
            // the fade blocks clicks from reaching the game during the transition
            if (fadeScreen != null) fadeScreen.raycastTarget = true;
            HideDeathMenu();
        }

        public IEnumerator ShowCubFailureMenu(SaveEntry checkpoint, string error)
        {
            if (deathScreen == null) yield break;
            ShowDeathScreen("Mláďa neprežilo", checkpoint != null ? SaveEntryText.Describe(checkpoint, 0) : "Nie je dostupný platný checkpoint.",
                error, false);
            // drzany vstup ani uvolnenie tlacidla z predchadzajucej interakcie nesmu potvrdit zlyhanie
            float readyAt = Time.unscaledTime + 0.2f;
            do
            {
                if (GameInput.IsMenuActivationHeld()) readyAt = Time.unscaledTime + 0.2f;
                yield return null;
            } while (Time.unscaledTime < readyAt || GameInput.IsMenuActivationHeld());
            restartButton.interactable = checkpoint != null;
            menuButton.interactable = true;
            FailureMenuReady = true;
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject((checkpoint != null ? restartButton : menuButton).gameObject);
        }

        private void CreateStoryTexts(Font font)
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false)) return;

            objectiveText = UIFactory.Label(messageLayer, font, string.Empty, new Vector2(-28, -28), new Vector2(380, 180), 17, TextAnchor.UpperRight);
            objectiveText.rectTransform.anchorMin = objectiveText.rectTransform.anchorMax = new Vector2(1, 1);
            objectiveText.rectTransform.pivot = new Vector2(1, 1);

            subtitleText = UIFactory.Label(messageLayer, font, string.Empty, new Vector2(0, 150), new Vector2(900, 60), 20);
            subtitleText.rectTransform.anchorMin = subtitleText.rectTransform.anchorMax = new Vector2(0.5f, 0);
            subtitleText.rectTransform.pivot = new Vector2(0.5f, 0);
            subtitleText.gameObject.SetActive(false);

            story.ProgressChanged += RefreshObjective;
            story.SubtitleRequested += ShowSubtitle;
            RefreshObjective();
        }

        private void RefreshObjective()
        {
            if (objectiveText == null) return;

            string text = "Deň " + story.CurrentDay;
            DayTask task = story.CurrentObjective;
            if (task != null)
                text += "\n<b>" + task.Title + "</b>\n" + task.Description;
            else if (story.CanSleep)
                text += "\n<b>" + story.SleepMessage + "</b>";

            objectiveText.text = text;
        }

        private void ShowSubtitle(string text)
        {
            if (subtitleText == null) return;
            if (subtitleRoutine != null) StopCoroutine(subtitleRoutine);
            subtitleText.text = text;
            subtitleText.gameObject.SetActive(true);
            subtitleRoutine = StartCoroutine(HideSubtitle());
        }

        private IEnumerator HideSubtitle()
        {
            yield return new WaitForSeconds(SubtitleDuration);
            subtitleText.gameObject.SetActive(false);
            subtitleRoutine = null;
        }

        private void CreateUpgradeIcons(Font font, Canvas canvas)
        {
            if (playerUpgrades == null || healthSlider == null) return;
            var bar = (RectTransform)healthSlider.transform;
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(bar);
            RectTransform row = UIFactory.Box("UpgradeIcons", bar, Vector2.zero, Vector2.zero, Color.clear, false);
            row.anchorMin = row.anchorMax = bar.pivot;
            row.anchoredPosition = new Vector2(bounds.max.x + 14f, bounds.center.y);
            foreach (UpgradeData upgrade in playerUpgrades.Upgrades)
            {
                if (upgrade == null || upgrade.Icon == null) continue;
                RectTransform icon = UIFactory.Box(upgrade.name, row, Vector2.zero, new Vector2(30, 30), Color.white, false);
                icon.GetComponent<Image>().sprite = upgrade.Icon;
                upgradeIcons.Add(new UpgradeIcon { Data = upgrade, Rect = icon });
            }

            upgradeTooltip = UIFactory.Box("UpgradeTooltip", canvas.transform, Vector2.zero, new Vector2(320, 74), UIFactory.WindowColor, false);
            upgradeTooltip.pivot = new Vector2(0f, 1f);
            UIFactory.Border(upgradeTooltip, UIFactory.MutedTextColor, 1f);
            upgradeTooltipText = UIFactory.Label(upgradeTooltip, font, string.Empty, Vector2.zero, new Vector2(300, 66), 15, TextAnchor.MiddleLeft);
            upgradeTooltip.gameObject.SetActive(false);
        }

        private void RefreshUpgradeIcons()
        {
            if (playerUpgrades == null || upgradeIconVersion == playerUpgrades.UnlockVersion) return;
            upgradeIconVersion = playerUpgrades.UnlockVersion;
            float x = 15f;
            foreach (UpgradeIcon icon in upgradeIcons)
            {
                bool unlocked = playerUpgrades.IsUnlocked(icon.Data.PlayerUpgrade);
                icon.Rect.gameObject.SetActive(unlocked);
                if (!unlocked) continue;
                icon.Rect.anchoredPosition = new Vector2(x, 0f);
                x += 36f;
            }
        }

        private void RefreshUpgradeTooltip()
        {
            if (upgradeTooltip == null) return;
            UpgradeIcon hovered = null;
            if (gameController != null && gameController.IsInventoryOpen && !gameController.IsPaused)
            {
                foreach (UpgradeIcon icon in upgradeIcons)
                {
                    if (icon.Rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(icon.Rect, Input.mousePosition, null))
                        hovered = icon;
                }
            }
            if (tooltipIcon != hovered)
            {
                tooltipIcon = hovered;
                upgradeTooltip.gameObject.SetActive(hovered != null);
                if (hovered != null)
                {
                    upgradeTooltipText.text = hovered.Data.DisplayName + "\n" + hovered.Data.Description;
                    upgradeTooltip.SetAsLastSibling();
                }
            }
            if (hovered == null) return;
            hovered.Rect.GetWorldCorners(tooltipCorners);
            upgradeTooltip.position = tooltipCorners[0];
            upgradeTooltip.anchoredPosition += new Vector2(0f, -8f);
        }
    }
}
