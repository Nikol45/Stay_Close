using System.Collections;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Den;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent]
    public class NightLighting : MonoBehaviour
    {
        private const string ExposureProperty = "_Exposure";

        [SerializeField, Min(0.1f)] private float fadeToNightDuration = 2.5f;
        [SerializeField, Min(0.1f)] private float fadeToDayDuration = 1.5f;
        [SerializeField, Range(0f, 1f)] private float nightBrightness = 0.12f;

        private DenController den;
        private Light sun;
        private float sunIntensity;
        private Color ambientLight;
        private Color fogColor;
        private Material sky;
        private float skyExposure;
        private float brightness = 1f;
        private Coroutine fade;

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den))
            {
                enabled = false;
                return;
            }

            sun = FindSun();
            if (sun != null)
                sunIntensity = sun.intensity;

            ambientLight = RenderSettings.ambientLight;
            fogColor = RenderSettings.fogColor;

            if (RenderSettings.skybox != null && RenderSettings.skybox.HasProperty(ExposureProperty))
            {
                sky = new Material(RenderSettings.skybox);
                skyExposure = sky.GetFloat(ExposureProperty);
                RenderSettings.skybox = sky;
            }

            den.NightStarted += FadeToNight;
            den.NightEnded += FadeToDay;
        }

        private void OnDestroy()
        {
            if (den != null)
            {
                den.NightStarted -= FadeToNight;
                den.NightEnded -= FadeToDay;
            }

            if (sky != null)
                Destroy(sky);
        }

        private static Light FindSun()
        {
            if (RenderSettings.sun != null)
                return RenderSettings.sun;

            foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type == LightType.Directional)
                    return light;
            }

            return null;
        }

        private void FadeToNight() => StartFade(nightBrightness, fadeToNightDuration);

        private void FadeToDay() => StartFade(1f, fadeToDayDuration);

        private void StartFade(float target, float duration)
        {
            if (fade != null)
                StopCoroutine(fade);

            fade = StartCoroutine(Fade(target, duration));
        }

        private IEnumerator Fade(float target, float duration)
        {
            float start = brightness;
            for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
            {
                Apply(Mathf.Lerp(start, target, time / duration));
                yield return null;
            }

            Apply(target);
            fade = null;
        }

        private void Apply(float value)
        {
            brightness = value;

            if (sun != null)
                sun.intensity = sunIntensity * value;

            RenderSettings.ambientLight = ambientLight * value;
            RenderSettings.fogColor = fogColor * value;

            if (sky != null)
                sky.SetFloat(ExposureProperty, skyExposure * value);
        }
    }
}
