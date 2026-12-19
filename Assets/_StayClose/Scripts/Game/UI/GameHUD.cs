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
using System.Text.RegularExpressions;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
using StayClose.Game.Cub;
using StayClose.Game.Hunter;
using StayClose.Game.Presentation;
using StayClose.Game.Story;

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
        private PlayerInteraction interaction;
        private PlayerStats playerStats;
        private PlayerHunt playerHunt;
        private CubStats cubStats;
        private CubController cub;
        private CubCare cubCare;
        private Text cubDistanceLabel;
        private int displayedCubDistance = -1;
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
        private const float ObjectiveWidth = 520f;
        private const int ObjectiveTitleSize = 28;
        private const float ObjectiveTitleOffset = 44f;
        private const float ObjectiveTitleGap = 12f;
        private const float InstructionIconSize = 24f;
        private const float InstructionGap = 9f;
        private const float InstructionLineHeight = 32f;
        private const float InstructionRowGap = 8f;
        private const float StepCheckSize = 22f;
        private static readonly Vector2 ObjectiveCorner = new Vector2(-48f, -44f);
        private static readonly Color ObjectiveOutline = new Color(0f, 0f, 0f, 0.9f);
        private RectTransform objectivePanel;
        private RectTransform objectiveInstructions;
        private Text objectiveWeek, objectiveText;
        private GameClock clock;
        private int shownWeekTime = -1;
        private string instructionText;
        private float instructionsTop, nextGuidanceRefresh;
        private readonly HashSet<string> shownCompletedSteps = new HashSet<string>();
        private static readonly Color StepGreen = new Color(0.6f, 0.92f, 0.55f);
        private static readonly Regex InstructionParts = new Regex(@"\[[^\]]+\]|[^\s\[]+|\[");
        private WeekTask objectiveInText;
        private bool sleepHintInText, objectivePresented;
        internal WeekTask VisibleObjective => objectivePresented ? objectiveInText : null;
        internal bool ShowsSleepHint => objectivePresented && sleepHintInText;
        private Text subtitleText;
        private Text needWarningText;
        private Coroutine subtitleRoutine;

        private Color origHealth, origSatiety, origHydration, origEnergy, origStamina;
        private Image healthFill, staminaFill;

        // feedback effects
        private CanvasGroup objectiveGroup;
        private Coroutine objectiveRoutine;
        private Text doneText;
        private Image doneCheck;
        private Texture2D checkTexture;
        private Sprite checkSprite;
        // while a hunt lesson stops the game, the step to do now pulses in soft gold
        private static readonly Color GuideGold = new Color(1f, 0.8f, 0.36f);
        private Texture2D glowTexture;
        private Sprite glowSprite;
        private Image guideGlow;
        private readonly List<(Text Label, Color Color)> guideTexts = new List<(Text, Color)>();
        private float damageFlash, cubDamageFlash;
        private Image healthTrail, cubHealthTrail;
        private float healthTrailShown = 1f, healthTrailHold, cubTrailShown = 1f, cubTrailHold;
        private readonly Dictionary<RectTransform, Coroutine> shakes = new Dictionary<RectTransform, Coroutine>();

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
            if (playerStats != null)
            {
                playerHunt = playerStats.GetComponent<PlayerHunt>();
                playerStats.Damaged += OnPlayerDamaged;
                playerStats.WarningShown += ShowRejection;
            }
            if (cubStats != null)
            {
                cubStats.Damaged += OnCubDamaged;
                cub = cubStats.GetComponent<CubController>();
                cubCare = cubStats.GetComponent<CubCare>();
            }
            if (cubCare != null)
            {
                cubCare.Fed += ShowCubAte;
                cubCare.Drank += ShowCubDrank;
                cubCare.MessageShown += ShowRejection;
                cubCare.NoticeShown += ShowSubtitle;
            }
            CreateCareIndicator();
            storm = FindFirstObjectByType<StormJourney>();
            clock = FindFirstObjectByType<GameClock>();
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
                CreateUpgradeIcons();
                CreateActionIcons(font);
                CreateStatusTooltip(font, screen);
                CreateStoryTexts(font);
                CreateNeedWarning(font);
                if (story != null && playerStats != null) CompassBar.Create(messageLayer, font, this, playerStats);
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
            healthTrail = CreateTrail(healthSlider);
            cubHealthTrail = CreateTrail(cubHealthSlider);

            if (bloodVignette != null)
            {
                bloodVignette.color = new Color(1f, 0f, 0f, 0f);
                bloodVignette.raycastTarget = false;
            }
        }

        private void Update() 
        {
            damageFlash = Mathf.MoveTowards(damageFlash, 0f, Time.unscaledDeltaTime / 0.7f);
            cubDamageFlash = Mathf.MoveTowards(cubDamageFlash, 0f, Time.unscaledDeltaTime / 0.6f);
            if (playerStats != null) RefreshPlayerStats();
            if (cubStats != null) RefreshCubStats();
            RefreshNeedWarning();
            if (actionIcons != null) actionIcons.gameObject.SetActive(storm == null || !storm.IsUnderway);
            UpdateObjectivePresentation();
            if (objectivePresented && Time.unscaledTime >= nextGuidanceRefresh)
            {
                nextGuidanceRefresh = Time.unscaledTime + 0.1f;
                RefreshObjectiveInstructions(animate: true);
            }
            RefreshWeekAndTime();
            UpdateGuideHighlight();
            UpdatePops();
        }

        // A ring that jumps up (after eating or drinking) swells for a moment.
        private readonly Dictionary<Image, float> lastFill = new Dictionary<Image, float>();
        private readonly Dictionary<Image, float> pops = new Dictionary<Image, float>();
        private readonly List<Image> finishedPops = new List<Image>();
        private float lastStamina = 1f;

        private void WatchGain(Image ring, float value)
        {
            if (ring == null) return;
            if (lastFill.TryGetValue(ring, out float previous) && value > previous + 0.03f)
                pops[ring] = 0.4f;
            lastFill[ring] = value;
        }

        private void UpdatePops()
        {
            if (pops.Count == 0) return;
            finishedPops.Clear();
            var rings = new List<Image>(pops.Keys);
            foreach (Image ring in rings)
            {
                float left = pops[ring] - Time.unscaledDeltaTime;
                if (left <= 0f)
                {
                    ring.rectTransform.localScale = Vector3.one;
                    finishedPops.Add(ring);
                    continue;
                }
                pops[ring] = left;
                ring.rectTransform.localScale = Vector3.one * (1f + 0.22f * Mathf.Sin((1f - left / 0.4f) * Mathf.PI));
            }
            foreach (Image ring in finishedPops) pops.Remove(ring);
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
                cubCare.MessageShown -= ShowRejection;
                cubCare.NoticeShown -= ShowSubtitle;
            }
            if (saveManager != null)
                saveManager.CheckpointCreatedOutsideDen -= ShowSaved;
            if (playerStats != null)
            {
                playerStats.Damaged -= OnPlayerDamaged;
                playerStats.WarningShown -= ShowRejection;
            }
            if (cubStats != null) cubStats.Damaged -= OnCubDamaged;
            if (savedText != null) Destroy(savedText.gameObject);
            if (savedCheck != null) Destroy(savedCheck.gameObject);
            if (checkSprite != null) Destroy(checkSprite);
            if (checkTexture != null) Destroy(checkTexture);
            if (glowSprite != null) Destroy(glowSprite);
            if (glowTexture != null) Destroy(glowTexture);
            if (story != null)
            {
                story.ObjectiveCompleted -= ShowObjectiveDone;
                story.ProgressChanged -= RefreshObjective;
                story.SubtitleRequested -= ShowStorySubtitle;
            }
            if (messageLayer != null) Destroy(messageLayer.gameObject);
            if (aimSprite != null)
                Destroy(aimSprite);
            if (aimTexture != null)
                Destroy(aimTexture);
            if (overloadSprite != null) Destroy(overloadSprite);
            if (overloadTexture != null) Destroy(overloadTexture);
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

        private void OnEnable()
        {
            EnsureMessageLayer();
            ResetObjectiveEffects();
        }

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
            Font font = UIFonts.Regular;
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
            UpdateTrail(healthTrail, hPct, ref healthTrailShown, ref healthTrailHold);
            WatchGain(satietyRing, sPct);
            WatchGain(hydrationRing, hyPct);
            WatchGain(energyRing, ePct);
            // the stamina runs out: the bar shakes once
            if (staminaSlider != null)
            {
                if (stPct <= 0.01f && lastStamina > 0.05f) Shake((RectTransform)staminaSlider.transform, 7f, 0.3f);
                lastStamina = stPct;
            }
            if (staminaSlider != null) { staminaSlider.value = stPct; UpdateFillColor(staminaFill, origStamina, stPct); }

            // update radial rings and apply pulsing directly to the Image component
            if (satietyRing != null) { satietyRing.fillAmount = sPct; BlinkLowNeed(satietyRing, origSatiety, sPct, 0.2f); }
            if (hydrationRing != null) { hydrationRing.fillAmount = hyPct; BlinkLowNeed(hydrationRing, origHydration, hyPct, 0.2f); }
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
                    // beats like a heart, faster when the health is lower
                    float beat = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * Mathf.Lerp(0.75f, 1.75f, severity));
                    vignetteAlpha = severity * beat;
                }
                // a fresh hit flashes over the low health glow
                vignetteAlpha = Mathf.Max(vignetteAlpha, damageFlash);

                SetBloodVignette(vignetteAlpha);
            }
        }

        private void RefreshOverload()
        {
            bool tooHeavy = playerInventory.IsOverloaded;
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

            // the cub needs help already at 30 %, the weak older cub is slower and cannot distract
            if (cubHealthSlider != null)
            {
                cubHealthSlider.value = hPct;
                UpdateFillColor(cubHealthFill, origCubHealth, hPct);
                if (cubHealthFill != null && cubDamageFlash > 0f)
                    cubHealthFill.color = Color.Lerp(cubHealthFill.color, new Color(1f, 0.15f, 0.1f), cubDamageFlash);
            }
            UpdateTrail(cubHealthTrail, hPct, ref cubTrailShown, ref cubTrailHold);
            WatchGain(cubSatietyRing, sPct);
            WatchGain(cubHydrationRing, hyPct);
            if (cubSatietyRing != null) { cubSatietyRing.fillAmount = sPct; BlinkLowNeed(cubSatietyRing, origCubSatiety, sPct, 0.3f); }
            if (cubHydrationRing != null) { cubHydrationRing.fillAmount = hyPct; BlinkLowNeed(cubHydrationRing, origCubHydration, hyPct, 0.3f); }
            RefreshCubDistance();
        }

        private void RefreshCubDistance()
        {
            if (cubDistanceLabel == null) return;

            float distance = cub != null ? cub.DistanceToMother : float.PositiveInfinity;
            bool show = !float.IsInfinity(distance) && cub.GetStage() >= CubStage.WaterTrips && cubStats.IsAlive();
            GameObject badge = cubDistanceLabel.transform.parent.gameObject;
            if (badge.activeSelf != show) badge.SetActive(show);
            if (!show) return;

            int meters = Mathf.CeilToInt(distance);
            if (meters != displayedCubDistance)
            {
                displayedCubDistance = meters;
                cubDistanceLabel.text = $"{meters} m";
            }
            cubDistanceLabel.color = distance > cub.FollowCallRange ? UIFactory.MutedTextColor : UIFactory.TextColor;
        }

        private static float GetPercentage(float value, float maximum) =>
            maximum > 0f ? Mathf.Clamp01(value / maximum) : 0f;

        private void UpdateFillColor(Image fill, Color origColor, float percentage, float warningLevel = 0.2f)
        {
            if (fill == null) return;

            if (percentage <= warningLevel)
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

        // low food or water flashes hard: bright red, fading out and swelling, so it cannot be missed
        private void BlinkLowNeed(Image ring, Color origColor, float percentage, float warningLevel)
        {
            bool low = percentage <= warningLevel;
            if (!low)
            {
                ring.color = origColor;
                if (!pops.ContainsKey(ring)) ring.rectTransform.localScale = Vector3.one;
                return;
            }

            float wave = Mathf.Sin(Time.unscaledTime * 12f) * 0.5f + 0.5f;
            Color alarm = new Color(1f, 0.12f, 0.08f, 1f);
            Color color = Color.Lerp(origColor, alarm, wave);
            color.a = Mathf.Lerp(0.35f, 1f, wave);
            ring.color = color;
            if (!pops.ContainsKey(ring)) ring.rectTransform.localScale = Vector3.one * (1f + 0.14f * wave);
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

        public void PrepareCubFailure()
        {
            // the fade blocks clicks from reaching the game during the transition
            if (fadeScreen != null) fadeScreen.raycastTarget = true;
        }

        private void CreateNeedWarning(Font font)
        {
            needWarningText = UIFactory.Label(messageLayer, font, string.Empty, new Vector2(0f, 218f), new Vector2(900f, 60f), 20);
            needWarningText.rectTransform.anchorMin = needWarningText.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            needWarningText.rectTransform.pivot = new Vector2(0.5f, 0f);
            UIFactory.Border(needWarningText.rectTransform, ObjectiveOutline, 1.5f);
            needWarningText.gameObject.SetActive(false);
        }

        private void RefreshNeedWarning()
        {
            if (needWarningText == null) return;
            string message = GetNeedWarning();
            if (needWarningText.text != message) needWarningText.text = message;
            bool visible = message.Length > 0;
            if (needWarningText.gameObject.activeSelf != visible) needWarningText.gameObject.SetActive(visible);
        }

        private string GetNeedWarning()
        {
            if (cubStats != null && cubStats.IsLosingHealthFromNeeds)
            {
                bool needsMilk = cub != null && cub.CanNurse;
                if (cubStats.GetHydration() <= 0f)
                    return needsMilk ? "Mláďa je smädné a stráca zdravie. Nakoj ho."
                        : "Mláďa je smädné a stráca zdravie. Doveď ho k vode.";
                return needsMilk ? "Mláďa je hladné a stráca zdravie. Nakoj ho."
                    : "Mláďa je hladné a stráca zdravie. Nakŕm ho.";
            }

            if (playerStats == null || !playerStats.IsAlive()) return string.Empty;
            if (playerStats.GetHydration() <= 0f) return "Si smädná. Napi sa.";
            if (playerStats.GetSatiety() <= 0f) return "Si hladná. Najedz sa.";
            return playerStats.GetRest() <= 0f ? "Si vyčerpaná. Oddýchni si v brlohu." : string.Empty;
        }

        private void CreateStoryTexts(Font font)
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false)) return;

            objectivePanel = new GameObject("Objective", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            objectivePanel.SetParent(messageLayer, false);
            PlaceAtTopRight(objectivePanel, ObjectiveCorner);
            objectivePanel.sizeDelta = new Vector2(ObjectiveWidth, ObjectiveTitleOffset);

            objectiveWeek = UIFactory.Label(objectivePanel, font, string.Empty, Vector2.zero,
                new Vector2(ObjectiveWidth, ObjectiveTitleOffset), 24, TextAnchor.UpperRight);
            objectiveWeek.color = new Color(1f, 1f, 1f, 200f / 255f);
            PlaceAtTopRight(objectiveWeek.rectTransform, Vector2.zero);
            UIFactory.Border(objectiveWeek.rectTransform, ObjectiveOutline, 1.5f);

            objectiveText = UIFactory.Label(objectivePanel, font, string.Empty, Vector2.zero,
                new Vector2(ObjectiveWidth, 40f), ObjectiveTitleSize, TextAnchor.UpperRight, FontStyle.Bold);
            objectiveText.color = Color.white;
            objectiveText.lineSpacing = 1.2f;
            objectiveText.verticalOverflow = VerticalWrapMode.Overflow;
            PlaceAtTopRight(objectiveText.rectTransform, new Vector2(0f, -ObjectiveTitleOffset));
            UIFactory.Border(objectiveText.rectTransform, ObjectiveOutline, 1.5f);

            objectiveInstructions = new GameObject("Instructions", typeof(RectTransform)).GetComponent<RectTransform>();
            objectiveInstructions.SetParent(objectivePanel, false);

            subtitleText = UIFactory.Label(messageLayer, font, string.Empty, new Vector2(0, 150), new Vector2(900, 60), 20);
            subtitleText.rectTransform.anchorMin = subtitleText.rectTransform.anchorMax = new Vector2(0.5f, 0);
            subtitleText.rectTransform.pivot = new Vector2(0.5f, 0);
            subtitleText.gameObject.SetActive(false);

            objectiveGroup = objectivePanel.GetComponent<CanvasGroup>();
            objectiveGroup.interactable = objectiveGroup.blocksRaycasts = false;
            story.ObjectiveCompleted += ShowObjectiveDone;
            story.ProgressChanged += RefreshObjective;
            story.SubtitleRequested += ShowStorySubtitle;
            RefreshObjective();
            if (!story.HidesObjective) PresentObjective();
        }

        private static void PlaceAtTopRight(RectTransform rect, Vector2 position)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = position;
        }

        // "2. týždeň · 14.30" in the top right corner, rewritten only every half hour or when the week changes
        private void RefreshWeekAndTime()
        {
            if (objectiveWeek == null || story == null) return;

            int halfHour = clock != null ? Mathf.FloorToInt(Mathf.Repeat(clock.GetTimeOfDay(), 24f) * 2f) : 0;
            int shown = story.CurrentWeek * 100 + halfHour;
            if (shown == shownWeekTime) return;

            shownWeekTime = shown;
            string week = StayClose.Game.World.WeekProgression.WeekLabel(story.CurrentWeek);
            objectiveWeek.text = clock != null ? week + " · " + SaveEntryText.GameTime(clock.GetTimeOfDay()) : week;
        }

        private void RefreshObjective()
        {
            if (objectiveText == null) return;

            RefreshWeekAndTime();
            WeekTask task = story.HudObjective;
            bool sleepHint = task == null && story.CanSleep;
            objectiveText.text = task != null ? task.Title : sleepHint ? story.SleepMessage : string.Empty;
            if (task == objectiveInText && sleepHint == sleepHintInText && instructionText != null) return;

            if (task?.Goal == TaskGoal.StockDen && subtitleText != null && subtitleText.text == story.SleepMessage)
            {
                if (subtitleRoutine != null) StopCoroutine(subtitleRoutine);
                subtitleRoutine = null;
                subtitleText.gameObject.SetActive(false);
            }

            objectiveInText = task;
            sleepHintInText = sleepHint;
            float titleHeight = Mathf.Max(ObjectiveTitleSize + 8f, Mathf.Ceil(objectiveText.preferredHeight));
            objectiveText.rectTransform.sizeDelta = new Vector2(ObjectiveWidth, titleHeight);
            instructionsTop = ObjectiveTitleOffset + titleHeight + ObjectiveTitleGap;
            PlaceAtTopRight(objectiveInstructions, new Vector2(0f, -instructionsTop));
            instructionText = null;
            shownCompletedSteps.Clear();
            RefreshObjectiveInstructions(animate: false);
            HideObjective();
        }

        private void RefreshObjectiveInstructions(bool animate)
        {
            string description = objectiveInText == null ? string.Empty
                : QuestGuidance.Describe(objectiveInText, story, playerHunt);
            if (story.ShowsHuntHideTip)
            {
                if (!string.IsNullOrEmpty(description)) description += "\n";
                description += "?Tip na ďalší lov: Podrž [Ctrl] vo vysokej tráve, aby ťa korisť nevidela.";
            }
            if (story.ShowsCubCarryTip)
            {
                if (!string.IsNullOrEmpty(description)) description += "\n";
                description += "?Stlač [F] pri mláďati a presuň mu predmet do papule. Odľahčíš si náklad.";
            }
            if (description == instructionText) return;

            instructionText = description;
            float height = SetObjectiveInstructions(description, animate, out bool completedStep);
            objectivePanel.sizeDelta = new Vector2(ObjectiveWidth, instructionsTop + height);
            if (completedStep) InterfaceAudio.PlayQuestStep();
        }

        private float SetObjectiveInstructions(string description, bool animate, out bool completedStep)
        {
            completedStep = false;
            foreach (Transform child in objectiveInstructions)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            if (string.IsNullOrWhiteSpace(description))
            {
                objectiveInstructions.sizeDelta = new Vector2(ObjectiveWidth, 0f);
                return 0f;
            }

            guideGlow = null;
            guideTexts.Clear();
            string[] steps = description.Split('\n');
            // the step to do now is the last one that is neither done nor a tip
            int currentStep = System.Array.FindLastIndex(steps, step =>
            {
                string trimmed = step.Trim();
                return trimmed.Length > 0 && trimmed[0] != '+' && trimmed[0] != '?';
            });

            float top = 0f;
            for (int stepIndex = 0; stepIndex < steps.Length; stepIndex++)
            {
                string instruction = steps[stepIndex].Trim();
                if (instruction.Length == 0) continue;

                var row = new GameObject("Step", typeof(RectTransform)).GetComponent<RectTransform>();
                row.SetParent(objectiveInstructions, false);
                PlaceAtTopRight(row, new Vector2(0f, -top));

                bool done = instruction[0] == '+';
                bool tip = instruction[0] == '?';
                if (done || tip) instruction = instruction.Substring(1);

                float availableWidth = ObjectiveWidth - (done ? StepCheckSize + InstructionGap : 0f);
                var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
                content.SetParent(row, false);
                PlaceAtTopRight(content, Vector2.zero);
                var lines = LayoutInstruction(content, instruction, availableWidth, tip);
                float rowHeight = lines.Count * InstructionLineHeight;
                content.sizeDelta = row.sizeDelta = new Vector2(ObjectiveWidth, rowHeight);
                if (stepIndex == currentStep) CreateGuideGlow(row, content, lines, rowHeight);

                if (done)
                {
                    bool newStep = shownCompletedSteps.Add(instruction) && animate;
                    RectTransform check = UIFactory.Box("Completed", row, Vector2.zero, Vector2.one * StepCheckSize, StepGreen, false);
                    check.GetComponent<Image>().sprite = GetCheckSprite();
                    check.anchorMin = check.anchorMax = Vector2.one;
                    check.anchoredPosition = new Vector2(-lines[0].sizeDelta.x - InstructionGap - StepCheckSize * 0.5f,
                        -InstructionLineHeight * 0.5f);

                    var fade = content.gameObject.AddComponent<CanvasGroup>();
                    fade.alpha = 0.66f;
                    var strikes = new List<RectTransform>(lines.Count);
                    foreach (RectTransform line in lines)
                    {
                        RectTransform strike = UIFactory.Box("Strike", line, Vector2.zero,
                            new Vector2(line.sizeDelta.x, 1.5f), StepGreen, false);
                        strike.anchorMin = strike.anchorMax = strike.pivot = new Vector2(0f, 0.5f);
                        strike.anchoredPosition = Vector2.zero;
                        strikes.Add(strike);
                    }
                    if (newStep)
                    {
                        completedStep = true;
                        StartCoroutine(AnimateObjectiveStep(fade, strikes));
                    }
                }
                top += rowHeight + InstructionRowGap;
            }

            float height = Mathf.Max(0f, top - InstructionRowGap);
            objectiveInstructions.sizeDelta = new Vector2(ObjectiveWidth, height);
            return height;
        }

        // A soft gold band behind the current step, hidden until a hunt lesson stops the game.
        private void CreateGuideGlow(RectTransform row, RectTransform content, List<RectTransform> lines, float rowHeight)
        {
            float width = 0f;
            foreach (RectTransform line in lines) width = Mathf.Max(width, line.sizeDelta.x);
            const float padding = 18f;
            RectTransform glow = UIFactory.Box("Guide glow", row, new Vector2(padding * 0.6f, padding * 0.3f),
                new Vector2(width + padding * 2f, rowHeight + padding * 0.6f), Color.clear, false);
            glow.anchorMin = glow.anchorMax = glow.pivot = Vector2.one;
            glow.SetAsFirstSibling();
            guideGlow = glow.GetComponent<Image>();
            guideGlow.sprite = GetGlowSprite();
            guideGlow.enabled = false;
            foreach (Text label in content.GetComponentsInChildren<Text>()) guideTexts.Add((label, label.color));
        }

        private void UpdateGuideHighlight()
        {
            if (guideGlow == null) return;

            bool paused = gameController != null && gameController.IsHuntGuidePaused;
            if (!paused && !guideGlow.enabled) return;

            guideGlow.enabled = paused;
            float pulse = paused ? (Mathf.Sin(Time.unscaledTime * 4.2f) + 1f) * 0.5f : 0f;
            guideGlow.color = new Color(GuideGold.r, GuideGold.g, GuideGold.b, Mathf.Lerp(0.14f, 0.42f, pulse));
            float tint = paused ? Mathf.Lerp(0.35f, 0.9f, pulse) : 0f;
            foreach (var (label, color) in guideTexts)
                if (label != null) label.color = Color.Lerp(color, GuideGold, tint);
        }

        // Fades out toward every edge, so the band has no hard border.
        private Sprite GetGlowSprite()
        {
            if (glowSprite != null) return glowSprite;
            const int width = 64, height = 32;
            glowTexture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Guide glow", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float edgeX = Mathf.Min(x + 0.5f, width - x - 0.5f) / (width * 0.25f);
                    float edgeY = Mathf.Min(y + 0.5f, height - y - 0.5f) / (height * 0.45f);
                    float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeX)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edgeY));
                    pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            glowTexture.SetPixels(pixels);
            glowTexture.Apply();
            glowSprite = Sprite.Create(glowTexture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 32);
            return glowSprite;
        }

        private List<RectTransform> LayoutInstruction(RectTransform parent, string instruction, float availableWidth, bool tip)
        {
            var lines = new List<RectTransform>();
            RectTransform line = AddInstructionLine(parent, lines);
            Text phrase = null;
            float width = 0f;
            int previousEnd = 0;
            foreach (Match match in InstructionParts.Matches(instruction))
            {
                string part = match.Value;
                bool hasSpace = match.Index > previousEnd;
                previousEnd = match.Index + match.Length;
                bool isShortcut = part.Length > 2 && part[0] == '[' && part[part.Length - 1] == ']';
                if (!isShortcut && phrase != null)
                {
                    string previous = phrase.text;
                    float previousWidth = phrase.rectTransform.sizeDelta.x;
                    phrase.text += (hasSpace ? " " : "") + part;
                    float combinedWidth = Mathf.Ceil(phrase.preferredWidth);
                    if (width - previousWidth + combinedWidth <= availableWidth)
                    {
                        phrase.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, combinedWidth);
                        width += combinedWidth - previousWidth;
                        continue;
                    }
                    phrase.text = previous;
                }

                phrase = null;
                RectTransform element;
                if (isShortcut)
                {
                    element = ControlIcons.CreateShortcut(line, part.Substring(1, part.Length - 2),
                        InstructionIconSize, objectiveWeek.font);
                }
                else
                {
                    phrase = UIFactory.Label(line, objectiveWeek.font, part, Vector2.zero,
                        new Vector2(availableWidth, InstructionLineHeight), 22, TextAnchor.MiddleLeft);
                    phrase.horizontalOverflow = HorizontalWrapMode.Overflow;
                    phrase.verticalOverflow = VerticalWrapMode.Overflow;
                    if (tip) phrase.color = new Color(0.94f, 0.91f, 0.8f, 0.78f);
                    element = phrase.rectTransform;
                    element.sizeDelta = new Vector2(Mathf.Ceil(phrase.preferredWidth), InstructionLineHeight);
                    UIFactory.Border(element, ObjectiveOutline, 1.25f);
                }

                float offset = width + (width > 0f && hasSpace ? InstructionGap : 0f);
                if (offset > 0f && offset + element.sizeDelta.x > availableWidth)
                {
                    line.sizeDelta = new Vector2(width, InstructionLineHeight);
                    line = AddInstructionLine(parent, lines);
                    element.SetParent(line, false);
                    offset = 0f;
                }
                element.anchorMin = element.anchorMax = element.pivot = new Vector2(0f, 0.5f);
                element.anchoredPosition = new Vector2(offset, 0f);
                width = offset + element.sizeDelta.x;
            }
            line.sizeDelta = new Vector2(width, InstructionLineHeight);
            return lines;
        }

        private static RectTransform AddInstructionLine(RectTransform parent, List<RectTransform> lines)
        {
            var line = new GameObject("Line", typeof(RectTransform)).GetComponent<RectTransform>();
            line.SetParent(parent, false);
            PlaceAtTopRight(line, new Vector2(0f, -InstructionLineHeight * lines.Count));
            lines.Add(line);
            return line;
        }

        private IEnumerator AnimateObjectiveStep(CanvasGroup fade, List<RectTransform> strikes)
        {
            const float duration = 0.32f;
            for (float time = 0f; time < duration && fade != null && fade.gameObject.activeInHierarchy;
                time += Time.unscaledDeltaTime)
            {
                float progress = time / duration;
                foreach (RectTransform strike in strikes)
                    strike.localScale = new Vector3(progress, 1f, 1f);
                fade.alpha = Mathf.Lerp(1f, 0.66f, progress);
                yield return null;
            }
            if (fade == null) yield break;
            foreach (RectTransform strike in strikes)
                strike.localScale = Vector3.one;
            fade.alpha = 0.66f;
        }

        // ---- feedback effects ----

        private static Image CreateTrail(Slider slider)
        {
            if (slider == null || slider.fillRect == null || slider.direction != Slider.Direction.LeftToRight) return null;
            // lighter bar behind the fill that shows how much health was just lost
            var trail = new GameObject("DamageTrail", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)trail.transform;
            rect.SetParent(slider.fillRect.parent, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Image image = trail.GetComponent<Image>();
            Image fill = slider.fillRect.GetComponent<Image>();
            image.sprite = fill.sprite;
            image.type = fill.type;
            image.color = new Color(1f, 0.78f, 0.72f, 0.9f);
            image.raycastTarget = false;
            return image;
        }

        private static void UpdateTrail(Image trail, float value, ref float shown, ref float hold)
        {
            if (trail == null) return;
            if (value >= shown)
            {
                shown = value;
                hold = 0.45f;
            }
            else
            {
                hold -= Time.unscaledDeltaTime;
                if (hold <= 0f) shown = Mathf.MoveTowards(shown, value, Time.unscaledDeltaTime * 0.5f);
            }
            trail.enabled = shown > value;
            trail.rectTransform.anchorMax = new Vector2(shown, 1f);
        }

        private void OnPlayerDamaged(float amount)
        {
            float max = Mathf.Max(1f, playerStats.GetMaximumHealth());
            // empty needs hurt in tiny ticks, those should not flash
            if (amount < Mathf.Max(1f, max * 0.03f)) return;

            float strength = Mathf.Clamp01(amount / max * 2f);
            damageFlash = Mathf.Max(damageFlash, Mathf.Lerp(0.45f, 1f, strength));
            if (healthSlider != null) Shake((RectTransform)healthSlider.transform, Mathf.Lerp(5f, 14f, strength), 0.3f);
            Camera view = Camera.main;
            if (view != null && view.TryGetComponent(out PlayerCamera playerCamera))
                playerCamera.Shake(Mathf.Lerp(0.03f, 0.12f, strength), Mathf.Lerp(0.2f, 0.4f, strength));
        }

        private void OnCubDamaged(float amount)
        {
            if (amount < Mathf.Max(1f, cubStats.GetMaximumHealth() * 0.03f)) return;
            cubDamageFlash = 1f;
            if (cubNeeds != null && cubNeeds.transform is RectTransform rect) Shake(rect, 8f, 0.35f);
        }

        // Shakes a HUD element and puts it back where it was.
        private void Shake(RectTransform rect, float strength, float duration)
        {
            if (rect == null || !isActiveAndEnabled) return;
            Vector2 home = rect.anchoredPosition;
            if (shakes.TryGetValue(rect, out Coroutine running) && running != null)
            {
                StopCoroutine(running);
                home = shakeHomes[rect];
            }
            shakeHomes[rect] = home;
            shakes[rect] = StartCoroutine(ShakeRoutine(rect, home, strength, duration));
        }

        private readonly Dictionary<RectTransform, Vector2> shakeHomes = new Dictionary<RectTransform, Vector2>();

        private IEnumerator ShakeRoutine(RectTransform rect, Vector2 home, float strength, float duration)
        {
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                float fade = 1f - elapsed / duration;
                if (rect != null) rect.anchoredPosition = home + Random.insideUnitCircle * strength * fade;
                yield return null;
            }
            if (rect != null) rect.anchoredPosition = home;
            shakes[rect] = null;
        }

        private void UpdateObjectivePresentation()
        {
            if (objectiveGroup == null || story == null) return;
            if (story.HidesObjective)
            {
                HideObjective();
                if (objectiveRoutine != null) ResetObjectiveEffects();
                return;
            }
            if (objectiveRoutine != null) return;

            if (!objectivePresented && objectiveInText != null)
            {
                if ((gameController != null && gameController.IsWeekTransitionOpen)
                    || (fadeScreen != null && fadeScreen.isActiveAndEnabled && fadeScreen.color.a > 0f)) return;
                objectiveRoutine = StartCoroutine(ObjectiveArriveRoutine());
                return;
            }
            objectivePresented = true;
            objectiveGroup.alpha = sleepHintInText ? 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 3f) : 1f;
        }

        private void HideObjective()
        {
            objectivePresented = false;
            objectiveGroup.alpha = 0f;
        }

        private void PresentObjective()
        {
            RefreshObjectiveInstructions(animate: false);
            SetObjectiveArrivalProgress(1f);
            objectivePresented = true;
        }

        internal void ResetCheckpointFeedback()
        {
            if (subtitleRoutine != null) StopCoroutine(subtitleRoutine);
            subtitleRoutine = null;
            if (subtitleText != null) subtitleText.gameObject.SetActive(false);
            ResetObjectiveEffects();
            instructionText = null;
            shownCompletedSteps.Clear();
            damageFlash = cubDamageFlash = 0f;
            SetBloodVignette(0f);
        }

        private void ResetObjectiveEffects()
        {
            if (objectiveRoutine != null) { StopCoroutine(objectiveRoutine); objectiveRoutine = null; }
            ClearCompletedObjective();
            if (objectiveGroup != null)
            {
                objectiveGroup.alpha = objectivePresented ? 1f : 0f;
                objectivePanel.anchoredPosition = ObjectiveCorner;
            }
        }

        private void ClearCompletedObjective()
        {
            if (doneText != null)
            {
                doneText.gameObject.SetActive(false);
                Destroy(doneText.gameObject);
                doneText = null;
            }
            if (doneCheck != null)
            {
                doneCheck.gameObject.SetActive(false);
                Destroy(doneCheck.gameObject);
                doneCheck = null;
            }
        }

        // The finished task gets a check mark, floats up and fades. Then the next task slides in.
        private void ShowObjectiveDone(string title)
        {
            if (objectiveText == null || objectiveGroup == null || !isActiveAndEnabled || story.HidesObjective) return;
            ResetObjectiveEffects();
            objectiveRoutine = StartCoroutine(ObjectiveDoneRoutine(title));
        }

        private IEnumerator ObjectiveArriveRoutine()
        {
            const float arriveTime = 0.5f;
            if (objectiveInText != null) InterfaceAudio.PlayQuestCue();
            float elapsed = 0f;
            do
            {
                elapsed += Time.unscaledDeltaTime;
                SetObjectiveArrivalProgress(Mathf.Clamp01(elapsed / arriveTime));
                yield return null;
            }
            while (elapsed < arriveTime);
            PresentObjective();
            objectiveRoutine = null;
        }

        private void SetObjectiveArrivalProgress(float progress)
        {
            float eased = 1f - (1f - progress) * (1f - progress);
            objectiveGroup.alpha = eased;
            objectivePanel.anchoredPosition = ObjectiveCorner + Vector2.right * ((1f - eased) * 50f);
        }

        private Sprite GetCheckSprite()
        {
            if (checkSprite != null) return checkSprite;
            const int size = 32;
            checkTexture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Check mark", wrapMode = TextureWrapMode.Clamp };
            Vector2 a = new Vector2(6f, 16f), b = new Vector2(13f, 8f), c = new Vector2(26f, 24f);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float distance = Mathf.Min(DistanceToSegment(p, a, b), DistanceToSegment(p, b, c));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(2.8f - distance));
                }
            }
            checkTexture.SetPixels(pixels);
            checkTexture.Apply();
            checkSprite = Sprite.Create(checkTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return checkSprite;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        private IEnumerator ObjectiveDoneRoutine(string title)
        {
            Color white = Color.white;
            Color green = new Color(0.6f, 0.92f, 0.55f);
            Vector2 titlePosition = ObjectiveCorner + Vector2.down * ObjectiveTitleOffset;
            HideObjective();

            const float checkSize = 30f;
            float titleWidth = ObjectiveWidth - checkSize - InstructionGap;
            doneText = UIFactory.Label(messageLayer, objectiveText.font, title, Vector2.zero,
                new Vector2(titleWidth, 40f), ObjectiveTitleSize, TextAnchor.UpperRight, FontStyle.Bold);
            doneText.verticalOverflow = VerticalWrapMode.Overflow;
            doneText.rectTransform.sizeDelta = new Vector2(titleWidth, Mathf.Max(40f, Mathf.Ceil(doneText.preferredHeight)));
            PlaceAtTopRight(doneText.rectTransform, titlePosition);
            UIFactory.Border(doneText.rectTransform, ObjectiveOutline, 1.5f);
            float checkX = ObjectiveCorner.x - Mathf.Min(titleWidth, doneText.preferredWidth) - InstructionGap - checkSize * 0.5f;
            Vector2 checkPosition = new Vector2(checkX, titlePosition.y - 17f);
            doneCheck = UIFactory.Box("Check", messageLayer, Vector2.zero, Vector2.one * checkSize, green, false)
                .GetComponent<Image>();
            doneCheck.sprite = GetCheckSprite();
            doneCheck.rectTransform.anchorMin = doneCheck.rectTransform.anchorMax = Vector2.one;
            doneCheck.rectTransform.anchoredPosition = checkPosition;

            const float popTime = 0.3f, holdTime = 0.9f, leaveTime = 0.6f;
            bool leaveStarted = false;
            for (float t = 0f; t < holdTime + leaveTime; t += Time.unscaledDeltaTime)
            {
                float pop = Mathf.Clamp01(t / popTime);
                float overshoot = Mathf.Sin(pop * Mathf.PI * 0.5f) * 1.25f;
                float leave = Mathf.Clamp01((t - holdTime) / leaveTime);
                if (leave > 0f && !leaveStarted)
                {
                    leaveStarted = true;
                    InterfaceAudio.PlayQuestCue();
                }
                Vector2 lift = Vector2.up * (leave * leave * 28f);
                float alpha = 1f - leave;
                doneCheck.rectTransform.localScale = Vector3.one * (t < popTime ? overshoot : Mathf.Lerp(1.25f, 1f, Mathf.Clamp01((t - popTime) / 0.15f)));
                Color color = Color.Lerp(white, green, pop);
                color.a = alpha;
                doneText.color = color;
                doneCheck.color = new Color(green.r, green.g, green.b, alpha);
                doneText.rectTransform.anchoredPosition = titlePosition + lift;
                doneCheck.rectTransform.anchoredPosition = checkPosition + lift;
                yield return null;
            }
            ClearCompletedObjective();
            yield return ObjectiveArriveRoutine();
        }

        private void ShowCubAte()
        {
            if (cubCare != null && !string.IsNullOrEmpty(cubCare.LastMealNote)) ShowSubtitle(cubCare.LastMealNote);
        }

        // Small check mark with text in the corner instead of a subtitle.
        private void ShowSaved()
        {
            if (messageLayer == null || !isActiveAndEnabled) return;
            if (savedRoutine != null) StopCoroutine(savedRoutine);
            if (savedText != null) Destroy(savedText.gameObject);
            if (savedCheck != null) Destroy(savedCheck.gameObject);
            savedRoutine = StartCoroutine(SavedRoutine());
        }

        private Text savedText;
        private Image savedCheck;
        private Coroutine savedRoutine;

        private IEnumerator SavedRoutine()
        {
            Color color = new Color(0.85f, 0.95f, 0.8f);
            savedText = UIFactory.Label(messageLayer, UIFactory.FindFont(this), "Hra uložená", Vector2.zero, new Vector2(240f, 30f), 20, TextAnchor.MiddleRight);
            savedText.rectTransform.anchorMin = savedText.rectTransform.anchorMax = new Vector2(1f, 0f);
            savedText.rectTransform.pivot = new Vector2(1f, 0f);
            savedText.rectTransform.anchoredPosition = new Vector2(-36f, 36f);
            var outline = savedText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            float checkX = -36f - savedText.preferredWidth - 22f;
            savedCheck = UIFactory.Box("Saved check", messageLayer, Vector2.zero, new Vector2(26f, 26f), color, false).GetComponent<Image>();
            savedCheck.sprite = GetCheckSprite();
            savedCheck.rectTransform.anchorMin = savedCheck.rectTransform.anchorMax = new Vector2(1f, 0f);
            savedCheck.rectTransform.anchoredPosition = new Vector2(checkX, 51f);

            const float fadeIn = 0.25f, hold = 2f, fadeOut = 0.6f;
            for (float t = 0f; t < fadeIn + hold + fadeOut; t += Time.unscaledDeltaTime)
            {
                float alpha = t < fadeIn ? t / fadeIn : t > fadeIn + hold ? 1f - (t - fadeIn - hold) / fadeOut : 1f;
                // the check mark pops in with the text
                savedCheck.rectTransform.localScale = Vector3.one * (t < fadeIn + 0.15f ? 1f + 0.3f * Mathf.Sin(Mathf.Clamp01(t / (fadeIn + 0.15f)) * Mathf.PI) : 1f);
                savedText.color = new Color(color.r, color.g, color.b, alpha);
                savedCheck.color = new Color(color.r, color.g, color.b, alpha);
                yield return null;
            }
            Destroy(savedText.gameObject);
            Destroy(savedCheck.gameObject);
            savedRoutine = null;
        }

        private void ShowCubDrank() => ShowSubtitle("Mláďa sa napilo");

        internal void ShowSubtitle(string text) => ShowSubtitleCore(text, false);

        // story texts can be turned off in the settings
        private void ShowStorySubtitle(string text)
        {
            if (GameSettings.ShowSubtitles) ShowSubtitle(text);
        }

        // Refused actions shake sideways, so they differ from normal information.
        internal void ShowRejection(string text) => ShowSubtitleCore(text, true);

        private void ShowSubtitleCore(string text, bool rejected)
        {
            if (subtitleText == null) return;
            if (subtitleRoutine != null) StopCoroutine(subtitleRoutine);
            subtitleText.text = text;
            subtitleText.gameObject.SetActive(true);
            if (subtitleGroup == null)
                subtitleGroup = subtitleText.gameObject.AddComponent<CanvasGroup>();
            subtitleRoutine = StartCoroutine(SubtitleRoutine(rejected));
        }

        private CanvasGroup subtitleGroup;

        private IEnumerator SubtitleRoutine(bool rejected)
        {
            Vector2 home = new Vector2(0f, 150f);
            RectTransform rect = subtitleText.rectTransform;
            const float fadeIn = 0.25f, fadeOut = 0.4f;
            for (float t = 0f; t < fadeIn; t += Time.unscaledDeltaTime)
            {
                float progress = t / fadeIn;
                subtitleGroup.alpha = rejected ? 1f : progress;
                rect.anchoredPosition = rejected
                    ? home + new Vector2(Mathf.Sin(t * 90f) * 10f * (1f - progress), 0f)
                    : home + new Vector2(0f, (1f - progress) * -16f);
                yield return null;
            }
            subtitleGroup.alpha = 1f;
            rect.anchoredPosition = home;

            yield return new WaitForSeconds(SubtitleDuration);

            for (float t = 0f; t < fadeOut; t += Time.unscaledDeltaTime)
            {
                subtitleGroup.alpha = 1f - t / fadeOut;
                yield return null;
            }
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
            CubCallIcon callIcon = cub != null ? CubCallIcon.Create(actionIcons, font, inventory, cub) : null;
            if (playerStats != null && playerStats.TryGetComponent(out PlayerScent scent))
                AddActionIcon(ScentIcon.Create(actionIcons, font, inventory, scent, callIcon), 0, 0,
                    "Čuchanie\nNa chvíľu odhalí pachy a stopy koristi v okolí.");
            if (callIcon == null)
                return;
            AddActionIcon(callIcon, 0, 0,
                $"Zavolať mláďa / nechať čakať\n{cub.CallRangeHint}");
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
            {
                statusTips.Add((cubPortrait, "Mláďa"));
                if (cub != null) CreateCubDistanceBadge(cubPortrait, font);
            }

            statusTooltip = UIFactory.Box("HUDTooltip", canvas.transform, Vector2.zero, new Vector2(320, 74), UIFactory.WindowColor, false);
            statusTooltip.pivot = new Vector2(0f, 1f);
            UIFactory.Border(statusTooltip, UIFactory.MutedTextColor, 1f);
            statusTooltipText = UIFactory.Label(statusTooltip, font, string.Empty, Vector2.zero, new Vector2(300, 66), 15, TextAnchor.MiddleLeft);
            statusTooltip.gameObject.SetActive(false);
        }

        private void CreateCubDistanceBadge(RectTransform portrait, Font font)
        {
            var size = new Vector2(59f, 22f);
            RectTransform badge = UIFactory.Box("CubDistance", portrait, Vector2.zero, size, UIFactory.WindowColor, false);
            badge.anchorMin = badge.anchorMax = Vector2.one;
            badge.pivot = new Vector2(1f, 0.5f);
            badge.anchoredPosition = new Vector2(9f, -7f);
            cubDistanceLabel = UIFactory.Label(badge, font, string.Empty, Vector2.zero, size, 15, TextAnchor.MiddleCenter, FontStyle.Bold);
            badge.gameObject.SetActive(false);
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
