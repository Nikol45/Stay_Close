// zobrazuje herné potreby, úlohy a dostupné akcie

using UnityEngine;
using UnityEngine.UI;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Player;
using StayClose.Game.Save;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
using StayClose.Game.Cub;
using StayClose.Game.Hunter;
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
        private bool bloodVignetteHidden;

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
        private Text careHint;
        private Text carePercent;
        private RectTransform actionIcons;
        private StormJourney storm;
        private SaveManager saveManager;
        private bool overloaded;
        private GameObject nursingBar;
        private RectTransform messageLayer;
        public bool FailureMenuReady { get; private set; }
        private Image cubHealthFill;
        private Color origCubHealth, origCubSatiety, origCubHydration;
        private PlayerUpgrades playerUpgrades;
        private readonly List<UpgradeIcon> upgradeIcons = new List<UpgradeIcon>();
        private readonly Vector3[] tooltipCorners = new Vector3[4];
        private readonly List<(RectTransform Rect, string Text)> statusTips = new();
        private PlayerInventory playerInventory;
        private RectTransform overloadIcon;
        private Texture2D overloadTexture;
        private Sprite overloadSprite;
        internal static readonly Color OverloadColor = new Color32(255, 158, 53, 255);
        private int upgradeIconVersion = -1;
        private RectTransform statusTooltip;
        private Text statusTooltipText;
        private const float SubtitleDuration = 5f;
        private static readonly Color BarColor = new Color(0.75f, 0.7f, 0.6f);
        private static readonly Color WarningColor = new Color(0.9f, 0.1f, 0.08f);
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
            if (cubCare != null)
            {
                cubCare.Fed += ShowCubAte;
                cubCare.Drank += ShowCubDrank;
                cubCare.MessageShown += ShowSubtitle;
            }
            CreateCareIndicator();
            storm = FindFirstObjectByType<StormJourney>();
            if (SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saveManager, false))
                saveManager.CheckpointCreatedOutsideDen += ShowSaved;
            if (cubNeeds != null) cubNeeds.SetActive(cubStats != null);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameInput, false);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            if (playerStats != null)
            {
                interaction = playerStats.GetComponent<PlayerInteraction>();
                playerInventory = playerStats.GetComponent<PlayerInventory>();
                playerUpgrades = playerStats.GetComponent<PlayerUpgrades>();
            }
            Font font = UIFactory.FindFont(this);
            Canvas screen = UIFactory.FindScreenCanvas(this);
            if (font != null && screen != null)
            {
                CreateDeathScreen(font, screen);
                CreateUpgradeIcons();
                CreateActionIcons(font);
                CreateStatusTooltip(font, screen);
                CreateStoryTexts(font);
                if (story != null) CompassBar.Create(messageLayer, font, story, playerStats);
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
            if (actionIcons != null) actionIcons.gameObject.SetActive(storm == null || !storm.IsUnderway);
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
            RefreshActionBar();
            RefreshStatusTooltip();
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
            if (cubCare != null)
            {
                cubCare.Fed -= ShowCubAte;
                cubCare.Drank -= ShowCubDrank;
                cubCare.MessageShown -= ShowSubtitle;
            }
            if (saveManager != null)
                saveManager.CheckpointCreatedOutsideDen -= ShowSaved;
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
            if (overloadSprite != null) Destroy(overloadSprite);
            if (overloadTexture != null) Destroy(overloadTexture);
            if (deathScreen != null)
                Destroy(deathScreen.gameObject);
            if (statusTooltip != null)
                Destroy(statusTooltip.gameObject);
        }

        private void RefreshActionBar()
        {
            if (nursingBar == null)
                return;

            bool nursing = cubCare != null && cubCare.IsNursing;
            Interactable target = interaction != null ? interaction.GetTarget() : null;
            HunterLoot loot = nursing ? null
                : HunterLoot.ActiveLoot.FirstOrDefault(candidate => candidate.ShowsProgress || candidate == target);
            nursingBar.SetActive(nursing || loot != null);
            float progress = nursing ? cubCare.NursingProgress : loot != null ? loot.PullShare : 0f;
            nursingFill.rectTransform.anchorMax = new Vector2(progress, 1f);
            nursingFill.color = loot != null && loot.IsHunterAboutToWake
                ? Color.Lerp(BarColor, WarningColor, Mathf.PingPong(Time.time * 12f, 1f)) : BarColor;
            careText.text = nursing ? "Kojenie" : loot != null ? loot.HunterStatus : string.Empty;
            careHint.text = nursing ? "E / pohyb: ukončiť" : string.Empty;
            carePercent.text = loot != null ? Mathf.FloorToInt(loot.PullShare * 100f) + " %" : string.Empty;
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

        internal void HideBloodVignette(bool hidden)
        {
            bloodVignetteHidden = hidden;
            SetBloodVignette(0f);
        }

        internal void SetBloodVignette(float alpha)
        {
            if (bloodVignette != null) bloodVignette.color = new Color(1f, 1f, 1f, alpha);
        }

        private void OnEnable() => EnsureMessageLayer();

        private void OnDisable()
        {
            if (messageLayer != null) messageLayer.gameObject.SetActive(false);
            if (statusTooltip != null) statusTooltip.gameObject.SetActive(false);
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
            nursingFill.color = BarColor;
            nursingFill.raycastTarget = false;
            nursingFill.rectTransform.anchorMin = Vector2.zero;
            nursingFill.rectTransform.anchorMax = Vector2.one;
            nursingFill.rectTransform.offsetMin = nursingFill.rectTransform.offsetMax = Vector2.zero;
            careText = CreateBarLabel(new Vector2(0, 24), new Vector2(600, 36), TextAnchor.MiddleCenter);
            careHint = CreateBarLabel(new Vector2(0, -24), new Vector2(600, 36), TextAnchor.MiddleCenter);
            carePercent = CreateBarLabel(new Vector2(165, 0), new Vector2(70, 36), TextAnchor.MiddleLeft);
            nursingBar.SetActive(false);
        }

        private Text CreateBarLabel(Vector2 position, Vector2 size, TextAnchor alignment)
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Text label = UIFactory.Label(nursingBar.transform, font, string.Empty, position, size, 16, alignment);
            label.color = new Color(0.92f, 0.88f, 0.78f);
            return label;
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
            if (overloadIcon != null)
                RefreshOverload();
            RefreshUpgradeIcons();

            // handle low health screen fade
            if (bloodVignette != null && !bloodVignetteHidden)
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

        private void RefreshOverload()
        {
            bool tooHeavy = playerInventory.GetCarriedWeight() > playerInventory.CarryingCapacityKg;
            overloadIcon.gameObject.SetActive(tooHeavy);
            if (tooHeavy && !overloaded)
                ShowSubtitle("Líškin úlovok je príliš ťažký, tvoja stamina má nižšie maximum a míňa sa rýchlejšie.");
            overloaded = tooHeavy;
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
            Text caption = UIFactory.Label(deathScreen, font, "posledné uloženie:", new Vector2(0, 52), new Vector2(420, 26), 16);
            caption.color = UIFactory.MutedTextColor;
            RectTransform checkpoint = UIFactory.Box("Checkpoint", deathScreen, new Vector2(0, 8), new Vector2(420, 56), UIFactory.ButtonColor, false);
            deathCheckpoint = UIFactory.Label(checkpoint, font, string.Empty, Vector2.zero, new Vector2(410, 54), 15);
            restartButton = UIFactory.Button(deathScreen, font, "Načítať uloženie", new Vector2(-135, -80), new Vector2(250, 44), Respawn, 18, UIFactory.PrimaryButtonColor);
            menuButton = UIFactory.Button(deathScreen, font, "Hlavné menu", new Vector2(135, -80), new Vector2(250, 44), ReturnToMenu, 18);
            deathMessage = UIFactory.Label(deathScreen, font, string.Empty, new Vector2(0, -150), new Vector2(800, 40), 18);
            deathMessage.color = UIFactory.MutedTextColor;
            deathScreen.gameObject.SetActive(false);
        }

        public void ShowDeathMenu(SaveEntry checkpoint, PlayerStats stats, bool ravine = false, string message = "")
        {
            if (deathScreen == null) return;
            deadPlayer = stats;
            ShowDeathScreen("Matka zomrela",
                checkpoint != null ? SaveEntryText.Describe(checkpoint) : "Začiatok hry", message, true);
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
            ShowDeathScreen("Mláďa neprežilo", checkpoint != null ? SaveEntryText.Describe(checkpoint) : "Nie je dostupné platné uloženie.",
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

            objectiveText = UIFactory.Label(messageLayer, font, string.Empty, new Vector2(-32, -32), new Vector2(520, 260), 24, TextAnchor.UpperRight);
            objectiveText.rectTransform.anchorMin = objectiveText.rectTransform.anchorMax = new Vector2(1, 1);
            objectiveText.rectTransform.pivot = new Vector2(1, 1);
            objectiveText.color = Color.white;
            objectiveText.lineSpacing = 1.15f;
            var objectiveOutline = objectiveText.gameObject.AddComponent<Outline>();
            objectiveOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            objectiveOutline.effectDistance = new Vector2(1.5f, -1.5f);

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

            string text = StayClose.Game.World.DayProgression.WeekLabel(story.CurrentDay);
            DayTask task = story.CurrentObjective;
            if (task != null)
                text += "\n<size=28><b>" + task.Title + "</b></size>\n" + task.Description;
            else if (story.CanSleep)
                text += "\n<size=28><b>" + story.SleepMessage + "</b></size>";

            objectiveText.text = text;
        }

        private void ShowCubAte() => ShowSubtitle("Mláďa sa najedlo zo zásob v brlohu");

        private void ShowSaved()
        {
            bool subtitleVisible = subtitleText != null && subtitleText.gameObject.activeSelf;
            ShowSubtitle(subtitleVisible ? subtitleText.text + "\nHra uložená" : "Hra uložená");
        }

        private void ShowCubDrank() => ShowSubtitle("Mláďa sa napilo");

        internal void ShowSubtitle(string text)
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

        private void CreateUpgradeIcons()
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
                statusTips.Add((icon, upgrade.DisplayName + "\n" + upgrade.Description));
            }

        }

        private void CreateActionIcons(Font font)
        {
            if (messageLayer == null
                || !SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out InventoryPanel inventory, false))
                return;

            actionIcons = UIFactory.Box("ActionIcons", messageLayer, Vector2.zero, Vector2.zero, Color.clear, false);
            UIFactory.Stretch(actionIcons, messageLayer);
            CubController cub = cubStats != null ? cubStats.GetComponent<CubController>() : null;
            CubCallIcon callIcon = cub != null ? CubCallIcon.Create(actionIcons, font, inventory, cub) : null;
            if (playerStats != null && playerStats.TryGetComponent(out PlayerScent scent))
                AddActionIcon(ScentIcon.Create(actionIcons, font, inventory, scent, callIcon), 0, 0,
                    "Čuchanie\nNa chvíľu odhalí pachy a stopy koristi v okolí.");
            if (callIcon == null)
                return;
            AddActionIcon(callIcon, 0, 0,
                $"Zavolať mláďa / nechať čakať\nMláďa príde, ak je bližšie ako {cub.FollowCallRange:0} m.");
            if (cubStats.TryGetComponent(out CubDistraction distraction))
                AddActionIcon(DistractionCooldownIcon.Create(actionIcons, font, inventory, distraction), 0, 1,
                    "Odlákanie poľovníka\nMláďa si nájde úkryt a z neho vydá zvuk na rozptýlenie poľovníka.");
        }

        private void AddActionIcon(ActionIcon icon, int column, int row, string tip)
        {
            icon.Place(column, row);
            statusTips.Add((icon.Frame, tip));
        }

        private void CreateStatusTooltip(Font font, Canvas canvas)
        {
            CreateOverloadIcon();
            AddStatusTip(healthSlider, "HealthSymbol", "Zdravie matky", "Pri vyčerpaných potrebách zdravie klesá.");
            AddStatusTip(staminaSlider, "StaminaSymbol", "Stamina", "Spotrebúva sa pri šprinte, skoku a ďalších akciách.");
            AddStatusTip(satietyRing, "Sýtosť matky", "Dopĺňa sa jedením.");
            AddStatusTip(hydrationRing, "Hydratácia matky", "Dopĺňa sa pitím a potravou s obsahom vody.");
            AddStatusTip(energyRing, "Odpočinok", "Ubúda pri námahe a kojení. Obnovuje sa spánkom.");
            AddStatusTip(cubHealthSlider, "HealthSymbol", "Zdravie mláďaťa", "Pri vyčerpaných potrebách zdravie klesá.");
            AddStatusTip(cubSatietyRing, "Sýtosť mláďaťa", "Dopĺňa sa mliekom alebo pevnou potravou podľa veku.");
            AddStatusTip(cubHydrationRing, "Hydratácia mláďaťa", "Ukazuje, koľko vody má mláďa.");
            if (transform.Find("PlayerPortrait") is RectTransform playerPortrait)
                statusTips.Add((playerPortrait, "Matka"));
            if (cubNeeds != null && cubNeeds.transform.Find("CubPortrait") is RectTransform cubPortrait)
                statusTips.Add((cubPortrait, "Mláďa"));

            statusTooltip = UIFactory.Box("HUDTooltip", canvas.transform, Vector2.zero, new Vector2(320, 74), UIFactory.WindowColor, false);
            statusTooltip.pivot = new Vector2(0f, 1f);
            UIFactory.Border(statusTooltip, UIFactory.MutedTextColor, 1f);
            statusTooltipText = UIFactory.Label(statusTooltip, font, string.Empty, Vector2.zero, new Vector2(300, 66), 15, TextAnchor.MiddleLeft);
            statusTooltip.gameObject.SetActive(false);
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

        private void AddStatusTip(Graphic icon, string title, string description)
        {
            if (icon != null) statusTips.Add(((RectTransform)icon.transform.parent, title + "\n" + description));
        }

        private void AddStatusTip(Slider bar, string symbolName, string title, string description)
        {
            if (bar == null) return;
            string text = title + "\n" + description;
            if (bar.transform.Find(symbolName) is RectTransform symbol)
                statusTips.Add((symbol, text));
            statusTips.Add(((RectTransform)bar.transform, text));
        }

        private void CreateOverloadIcon()
        {
            if (staminaSlider == null || playerInventory == null) return;

            var bar = (RectTransform)staminaSlider.transform;
            overloadIcon = UIFactory.Box("OverloadIcon", bar, Vector2.zero, new Vector2(26f, 26f), Color.white, false);
            overloadIcon.anchorMin = overloadIcon.anchorMax = new Vector2(1f, 0.5f);
            overloadIcon.anchoredPosition = new Vector2(16f, 0f);

            const int size = 64;
            overloadTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            overloadTexture.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x - 31.5f);
                    float radius = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f));
                    float handleRadius = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 40f));
                    bool body = y >= 16 && y <= 35 && dx <= Mathf.Lerp(15f, 9f, (y - 16f) / 19f);
                    bool handle = handleRadius >= 4f && handleRadius <= 8f;
                    Color color = body || handle ? Color.black : OverloadColor;
                    color.a = Mathf.Clamp01(30.5f - radius);
                    pixels[y * size + x] = color;
                }
            }

            overloadTexture.SetPixels32(pixels);
            overloadTexture.Apply(false, true);
            overloadSprite = Sprite.Create(overloadTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            overloadIcon.GetComponent<Image>().sprite = overloadSprite;
            overloadIcon.gameObject.SetActive(false);
            statusTips.Add((overloadIcon, "Preťažená\nNáklad znižuje maximum staminy a zvyšuje jej spotrebu."));
        }

        private void RefreshStatusTooltip()
        {
            if (statusTooltip == null) return;

            if (Cursor.visible && Cursor.lockState != CursorLockMode.Locked
                && gameController != null && gameController.CanUseInventoryShortcuts && !gameController.IsPaused
                && GameInput.TryReadPointerPosition(out Vector2 position))
            {
                foreach (var tip in statusTips)
                {
                    if (!tip.Rect.gameObject.activeInHierarchy
                        || !RectTransformUtility.RectangleContainsScreenPoint(tip.Rect, position, null))
                        continue;

                    statusTooltip.gameObject.SetActive(true);
                    if (statusTooltipText.text != tip.Text) statusTooltipText.text = tip.Text;
                    statusTooltip.SetAsLastSibling();
                    tip.Rect.GetWorldCorners(tooltipCorners);
                    bool above = tooltipCorners[0].y < Screen.height * 0.5f;
                    statusTooltip.pivot = new Vector2(0f, above ? 0f : 1f);
                    statusTooltip.position = tooltipCorners[above ? 1 : 0];
                    statusTooltip.anchoredPosition += new Vector2(0f, above ? 8f : -8f);
                    return;
                }
            }
            statusTooltip.gameObject.SetActive(false);
        }
    }
}
