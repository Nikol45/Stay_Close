using System.Collections;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Den;
using UnityEngine.Rendering;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent]
    public class NightLighting : MonoBehaviour
    {
        private const string ExposureProperty = "_Exposure";
        private const float DuskStart = 16f;
        private const float DuskEnd = 20f;
        private static readonly Quaternion MoonRotation = Quaternion.Euler(35f, -132f, 0f);

        [SerializeField, HideInInspector, Min(0.1f)] private float fadeToNightDuration = 2.5f;
        [SerializeField, HideInInspector, Min(0.1f)] private float fadeToDayDuration = 1.5f;
        [SerializeField, Range(0f, 1f)] private float nightBrightness = 0.08f;
        [Tooltip("Brightness while sleeping when it is already full night outside.")]
        [SerializeField, Range(0f, 1f)] private float sleepNightBrightness = 0.6f;
        [SerializeField] private Material stormSky;
        [SerializeField] private Material rainMaterial;

        private DenController den;
        private GameClock clock;
        private Light sun;
        private float sunIntensity;
        private Color fogColor;
        private Material sky;
        private float skyExposure;
        private float brightness = 1f;
        private Coroutine fade;
        private Color sunColor;
        private Quaternion sunRotation;
        private float shadowStrength;
        private SphericalHarmonicsL2 dayAmbient;
        private float fogStart;
        private float fogEnd;
        private float reflections;
        private GameObject skyDome;
        private Material skyDomeMaterial;
        private ParticleSystem rain;
        private bool ready;
        private bool stormActive;
        private bool stormNight;
        private float stormAmount;
        private float overcast;
        private float night;
        private float dusk;
        private float evening;
        private Light lightning;
        private Coroutine flash;

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den))
            {
                enabled = false;
                return;
            }

            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock, false);
            sun = FindSun();
            if (sun != null)
            {
                sunIntensity = sun.intensity;
                sunColor = sun.color;
                sunRotation = sun.transform.rotation;
                shadowStrength = sun.shadowStrength;
            }

            dayAmbient = RenderSettings.ambientProbe;
            fogColor = RenderSettings.fogColor;
            fogStart = RenderSettings.fogStartDistance;
            fogEnd = RenderSettings.fogEndDistance;
            reflections = RenderSettings.reflectionIntensity;

            if (RenderSettings.skybox != null && RenderSettings.skybox.HasProperty(ExposureProperty))
            {
                sky = new Material(RenderSettings.skybox);
                skyExposure = sky.GetFloat(ExposureProperty);
                RenderSettings.skybox = sky;
            }

            den.NightStarted += FadeToNight;
            den.NightEnded += FadeToDay;
            ready = true;
            if (stormActive) ApplyWeather();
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
            if (skyDomeMaterial != null)
                Destroy(skyDomeMaterial);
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

        private void FadeToNight()
        {
            if (!stormActive) StartFade(Mathf.Lerp(nightBrightness, sleepNightBrightness, night * night * night), fadeToNightDuration);
        }

        private void FadeToDay()
        {
            if (!stormActive) StartFade(1f, fadeToDayDuration);
        }

        internal void SetStorm(float amount, bool atNight)
        {
            if (stormActive && stormNight == atNight && Mathf.Approximately(stormAmount, amount))
                return;

            stormActive = true;
            stormAmount = amount;
            stormNight = atNight;
            brightness = 1f;
            if (!ready) return;
            if (fade != null)
            {
                StopCoroutine(fade);
                fade = null;
            }
            ApplyWeather();
        }

        internal void SetEvening(float amount) => evening = amount;

        internal float StormAmount => stormActive ? stormAmount : 0f;
        internal float RainAmount => stormActive ? Mathf.InverseLerp(0.24f, 1f, stormAmount) : 0f;
        // darkening after the theft or by the storm
        internal bool IsGloomy => evening > 0f || StormAmount > 0f;

        // Short double flash of a lightning from the given direction.
        internal void FlashLightning(Vector3 direction)
        {
            if (lightning == null)
            {
                var flashObject = new GameObject("Lightning");
                flashObject.transform.SetParent(transform, false);
                lightning = flashObject.AddComponent<Light>();
                lightning.type = LightType.Directional;
                lightning.color = new Color(0.78f, 0.86f, 1f);
                lightning.shadows = LightShadows.None;
                lightning.intensity = 0f;
            }
            // the light shines from above the ravine toward the mother
            lightning.transform.rotation = Quaternion.LookRotation((-direction.normalized - Vector3.up * 1.5f).normalized);
            if (flash != null) StopCoroutine(flash);
            flash = StartCoroutine(Flash());
        }

        internal void ResetTransientLighting()
        {
            if (flash != null) StopCoroutine(flash);
            flash = null;
            if (lightning != null) lightning.enabled = false;

            if (fade != null) StopCoroutine(fade);
            fade = null;
            brightness = 1f;
            if (ready) ApplyWeather();
        }

        private IEnumerator Flash()
        {
            float[] times = { 0f, 0.05f, 0.12f, 0.18f, 0.24f, 0.6f };
            float[] levels = { 0f, 3f, 0.4f, 2.2f, 1.2f, 0f };
            lightning.enabled = true;
            for (float time = 0f; time < times[times.Length - 1]; time += Time.deltaTime)
            {
                int i = 1;
                while (times[i] < time) i++;
                lightning.intensity = Mathf.Lerp(levels[i - 1], levels[i], Mathf.InverseLerp(times[i - 1], times[i], time));
                yield return null;
            }
            lightning.intensity = 0f;
            lightning.enabled = false;
            flash = null;
        }

        internal void ClearStorm()
        {
            if (!stormActive) return;
            stormActive = false;
            if (!ready) return;

            if (rain != null) rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ApplyWeather();
        }

        private void ApplyWeather()
        {
            overcast = stormActive && !stormNight ? stormAmount : 0f;
            night = Mathf.Max(dusk, stormActive && stormNight ? stormAmount : 0f);

            if (sun != null)
            {
                sun.intensity = Blend(sunIntensity, 0.48f, 0.23f) * brightness;
                sun.color = Blend(sunColor, new Color(0.85f, 0.9f, 1f), new Color(0.66f, 0.75f, 0.9f));
                sun.shadowStrength = Blend(shadowStrength, 0.12f, 0.55f);
                sun.transform.rotation = Quaternion.Slerp(sunRotation, MoonRotation, night);
            }

            ApplyAmbient();
            RenderSettings.fogColor = Blend(fogColor, new Color(0.38f, 0.42f, 0.46f), new Color(0.045f, 0.058f, 0.082f)) * brightness;
            RenderSettings.fogStartDistance = Blend(fogStart, 15f, 11f);
            RenderSettings.fogEndDistance = Blend(fogEnd, 92f, 62f);
            RenderSettings.reflectionIntensity = Blend(reflections, 0.3f, 0.14f);

            if (sky != null)
                sky.SetFloat(ExposureProperty, skyExposure * brightness);
            RefreshSkyDome();
        }

        private void ApplyAmbient()
        {
            float day = (1f - overcast) * (1f - night);
            var ambient = new SphericalHarmonicsL2();
            ambient.AddAmbientLight(new Color(0.38f, 0.40f, 0.43f).linear * (overcast * (1f - night))
                + new Color(0.16f, 0.20f, 0.27f).linear * night);
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = (dayAmbient * day + ambient) * brightness;
        }

        private float Blend(float day, float stormDay, float atNight) =>
            Mathf.Lerp(Mathf.Lerp(day, stormDay, overcast), atNight, night);

        private Color Blend(Color day, Color stormDay, Color atNight) =>
            Color.Lerp(Color.Lerp(day, stormDay, overcast), atNight, night);

        private void RefreshSkyDome()
        {
            float opacity = Mathf.Max(overcast, night);
            if (skyDome == null)
            {
                if (stormSky == null || opacity <= 0f) return;
                CreateSkyDome();
            }

            skyDome.SetActive(opacity > 0f);
            skyDomeMaterial.SetFloat("_Opacity", opacity);
            skyDomeMaterial.SetFloat("_Night", night >= overcast ? 1f : 0f);
        }

        private void RefreshDusk()
        {
            float current = clock != null
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DuskStart, DuskEnd, clock.GetHoursSinceMorning())) : 0f;
            current = Mathf.Max(current, evening);
            if (Mathf.Approximately(current, dusk)) return;

            dusk = current;
            ApplyWeather();
        }

        private void LateUpdate()
        {
            if (!ready) return;
            RefreshDusk();

            Camera camera = Camera.main;
            if (camera == null) return;
            if (skyDome != null) skyDome.transform.position = camera.transform.position;
            if (!stormActive || stormAmount <= 0f) return;

            float rainAmount = Mathf.InverseLerp(0.24f, 1f, stormAmount);
            if (rainAmount <= 0f || rainMaterial == null)
            {
                if (rain != null && rain.isPlaying) rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }

            if (rain == null) CreateRain();
            rain.transform.position = camera.transform.position + Vector3.up * 8f;
            var emission = rain.emission;
            emission.rateOverTime = 680f * rainAmount;
            if (!rain.isPlaying) rain.Play();
        }

        private void CreateSkyDome()
        {
            skyDome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            skyDome.name = "StormSky";
            skyDome.transform.SetParent(transform, false);
            skyDome.transform.localScale = Vector3.one * 12f;
            Collider skyCollider = skyDome.GetComponent<Collider>();
            skyCollider.enabled = false;
            Destroy(skyCollider);
            var renderer = skyDome.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            skyDomeMaterial = new Material(stormSky);
            renderer.sharedMaterial = skyDomeMaterial;
        }

        private void CreateRain()
        {
            var emitter = new GameObject("StormRain");
            emitter.transform.SetParent(transform, false);
            emitter.transform.rotation = Quaternion.LookRotation(new Vector3(0.19f, -1f, 0.12f));
            rain = emitter.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rain.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.026f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.46f, 0.57f, 0.68f, 0.22f),
                new Color(0.73f, 0.82f, 0.92f, 0.46f));
            main.maxParticles = 950;

            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(19f, 19f, 0.5f);

            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = rainMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 4f;
            renderer.velocityScale = 0.11f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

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
            ApplyWeather();
        }
    }
}
