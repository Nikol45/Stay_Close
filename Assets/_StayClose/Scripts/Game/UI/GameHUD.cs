// zobrazuje herné potreby, úlohy a dostupné akcie

using UnityEngine;
using UnityEngine.UI;
using StayClose.Game.Core;
using StayClose.Game.Player;
using System.Collections;
using StayClose.Game.Interaction;
using StayClose.Game.Cub;

namespace StayClose.Game.UI
{
    public class GameHUD : MonoBehaviour
    {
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

        [Header("Death Menu")]
        [SerializeField] private GameObject deathPanel;
        [SerializeField] private Text restartText;
        [SerializeField] private Button restartButton;
        [SerializeField] private Button menuButton;

        [Header("Interaction Aim")]
        [SerializeField] private Color aimCircleColor = new Color(0.95f, 0.93f, 0.85f, 0.65f);
        [SerializeField] private Color aimTargetColor = new Color(1f, 0.93f, 0.62f, 1f);
        private Image aimCircle;
        private Texture2D aimTexture;
        private Sprite aimSprite;
        private GameInput gameInput;
        private PlayerInteraction interaction;
        private PlayerStats playerStats;
        private CubStats cubStats;
        private CubCare cubCare;
        private Image nursingFill;
        private Text careText;
        private GameObject nursingBar;
        private RectTransform messageLayer;
        private Image cubHealthFill;
        private Color origCubHealth, origCubSatiety, origCubHydration;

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
            if (playerStats != null)
                interaction = playerStats.GetComponent<PlayerInteraction>();
            CreateAimCircle();
            if (playerStats != null && gameInput != null)
            {
                var tutorial = GetComponent<TutorialController>();
                if (tutorial == null) tutorial = gameObject.AddComponent<TutorialController>();
                tutorial.Initialize(playerStats, gameInput);
            }

            // Cache original colors for horizontal sliders
            if (healthSlider != null) { healthFill = healthSlider.fillRect.GetComponent<Image>(); origHealth = healthFill.color; }
            if (staminaSlider != null) { staminaFill = staminaSlider.fillRect.GetComponent<Image>(); origStamina = staminaFill.color; }

            // Cache original colors directly from the radial ring images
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
            // Kruh je priamo v HUD, nepotrebuje model ani material zo sceny.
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
            if (aimCircle == null)
                return;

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
            if (messageLayer != null) Destroy(messageLayer.gameObject);
            if (aimSprite != null)
                Destroy(aimSprite);
            if (aimTexture != null)
                Destroy(aimTexture);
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
            // Po rekompilacii presunieme aj uz existujuce hlasenia z maleho HUD na Canvas.
            if (nursingBar != null) PlaceMessage((RectTransform)nursingBar.transform, Vector2.zero);
            if (careText != null) PlaceMessage(careText.rectTransform, new Vector2(0, 24));
            // Odstranenie stareho varovania aj po rekompilacii pocas uz spustenej hry.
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

        private void OnEnable() => EnsureMessageLayer();

        private void OnDisable()
        {
            if (messageLayer != null) messageLayer.gameObject.SetActive(false);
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
            careText.font = restartText != null ? restartText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
            // Skratene maximum ma byt viditelne aj na dlzke vyplne, nie stale ako plnych 100 %.
            float stPct = GetPercentage(playerStats.GetStamina(), playerStats.GetBaseMaximumStamina());

            // Update horizontal bars and apply pulsing
            if (healthSlider != null) { healthSlider.value = hPct; UpdateFillColor(healthFill, origHealth, hPct); }
            if (staminaSlider != null) { staminaSlider.value = stPct; UpdateFillColor(staminaFill, origStamina, stPct); }

            // Update radial rings and apply pulsing directly to the Image component
            if (satietyRing != null) { satietyRing.fillAmount = sPct; UpdateFillColor(satietyRing, origSatiety, sPct); }
            if (hydrationRing != null) { hydrationRing.fillAmount = hyPct; UpdateFillColor(hydrationRing, origHydration, hyPct); }
            if (energyRing != null) { energyRing.fillAmount = ePct; UpdateFillColor(energyRing, origEnergy, ePct); }

            // Handle low health screen fade
            if (bloodVignette != null)
            {
                float vignetteAlpha = 0f;
                if (hPct <= 0.3f) 
                {
                    float severity = 1f - (hPct / 0.3f); 
                    vignetteAlpha = severity; 
                }
                
                Color vColor = Color.black;
                vColor.a = vignetteAlpha;
                bloodVignette.color = vColor;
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

        public IEnumerator FadeOut(float duration)
        {
            if (fadeScreen == null) yield break;
            fadeScreen.gameObject.SetActive(true);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                fadeScreen.color = new Color(0, 0, 0, elapsed / duration);
                yield return null;
            }
            fadeScreen.color = new Color(0, 0, 0, 1);
        }

        public IEnumerator FadeIn(float duration)
        {
            if (fadeScreen == null) yield break;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                fadeScreen.color = new Color(0, 0, 0, 1f - (elapsed / duration));
                yield return null;
            }
            fadeScreen.color = new Color(0, 0, 0, 0);
            fadeScreen.gameObject.SetActive(false);
        }

        public void ShowDeathMenu(int currentDay, PlayerStats stats)
        {
            if (deathPanel != null) deathPanel.SetActive(true);
            if (restartText != null) restartText.text = $"Restart from day {currentDay}";
            
            if (restartButton != null)
            {
                restartButton.onClick.RemoveAllListeners();
                restartButton.onClick.AddListener(() => stats.TriggerRespawn());
            }
            
            if (menuButton != null)
            {
                menuButton.onClick.RemoveAllListeners();
                menuButton.onClick.AddListener(() => Debug.Log("Main Menu not built yet"));
            }
        }

        public void HideDeathMenu()
        {
            if (deathPanel != null) deathPanel.SetActive(false);
        }
    }
}
