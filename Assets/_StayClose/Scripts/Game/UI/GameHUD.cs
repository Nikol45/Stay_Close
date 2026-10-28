// zobrazuje herné potreby, úlohy a dostupné akcie

using UnityEngine;
using UnityEngine.UI;
using StayClose.Game.Core;
using StayClose.Game.Player;
using System.Collections;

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
        [SerializeField] private Text continueText;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button menuButton;

        private PlayerStats playerStats;

        private Color origHealth, origSatiety, origHydration, origEnergy, origStamina;
        private Image healthFill, staminaFill;

        private void Start() 
        {
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerStats);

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
            if (continueText != null) continueText.text = $"Continue (Day {currentDay})";
            
            if (continueButton != null)
            {
                continueButton.onClick.RemoveAllListeners();
                continueButton.onClick.AddListener(() => stats.TriggerRespawn());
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