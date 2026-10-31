// zobrazuje herné potreby, úlohy a dostupné akcie

using UnityEngine;
using UnityEngine.UI;
using StayClose.Game.Core;
using StayClose.Game.Player;
using System.Collections;
using StayClose.Game.Interaction;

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
        [SerializeField] private Image energyRing;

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

        private Color origHealth, origSatiety, origHydration, origEnergy, origStamina;
        private Image healthFill, staminaFill;

        private void Start() 
        {
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerStats);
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

            if (bloodVignette != null)
            {
                bloodVignette.color = new Color(1f, 0f, 0f, 0f);
                bloodVignette.raycastTarget = false;
            }
        }

        private void Update() 
        {
            if (playerStats == null) return;
            RefreshPlayerStats();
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
            if (aimSprite != null)
                Destroy(aimSprite);
            if (aimTexture != null)
                Destroy(aimTexture);
        }

        private void RefreshPlayerStats()
        {
            float hPct = playerStats.GetHealth() / 100f;
            float sPct = playerStats.GetSatiety() / 100f;
            float hyPct = playerStats.GetHydration() / 100f;
            float ePct = playerStats.GetDailyEnergy() / playerStats.GetMaximumDailyEnergy();
            float stPct = playerStats.GetStamina() / 100f;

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
                
                Color vColor = bloodVignette.color;
                vColor.a = vignetteAlpha;
                bloodVignette.color = vColor;
            }
        }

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
