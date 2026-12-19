// zvuky okolia podla casu, tyzdna a burky

using System.Collections;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Den;
using StayClose.Game.World;

namespace StayClose.Game.Presentation
{
    [DisallowMultipleComponent]
    public class AmbienceController : MonoBehaviour
    {
        private const float DuskStart = 16f;
        private const float DuskEnd = 20f;

        [Header("Na kamere")]
        [SerializeField] private AudioClip forestDay;
        [SerializeField, Range(0f, 1f)] private float forestVolume = 0.4f;
        [SerializeField] private AudioClip crickets;
        [SerializeField, Range(0f, 1f)] private float cricketsVolume = 0.35f;
        [SerializeField] private AudioClip rain;
        [SerializeField, Range(0f, 1f)] private float rainVolume = 0.6f;

        [Header("Žaby")]
        [SerializeField] private AudioClip frogChorus;
        [Tooltip("Points along the shore of the big lake.")]
        [SerializeField] private Vector3[] lakeChorusPoints =
        {
            new Vector3(233f, 30.5f, 99f), new Vector3(258f, 30.5f, 135f), new Vector3(247f, 30.5f, 60f)
        };
        [Tooltip("The pond by the den croaks only in the evenings of the first week.")]
        [SerializeField] private Vector3 pondChorusPoint = new Vector3(131f, 30.5f, 76f);

        [Header("Sova")]
        [SerializeField] private AudioClip owl;
        [SerializeField] private Vector2 owlInterval = new Vector2(25f, 60f);
        [SerializeField, Min(0)] private int owlCallsPerNight = 3;

        [Header("Ťažba dreva v diaľke")]
        [SerializeField] private AudioVariants chainsaw = new AudioVariants();
        [SerializeField] private AudioVariants loggingTreeFall = new AudioVariants();
        [Tooltip("Point behind the den hill, away from the hunter's cabin, so the sound is quieter there.")]
        [SerializeField] private Vector3 loggingPoint = new Vector3(195f, 45f, 85f);
        [SerializeField, Range(0f, 1f)] private float loggingVolume = 0.35f;
        [Tooltip("Up to this distance the logging is at full volume, then it fades out until the max distance.")]
        [SerializeField] private float loggingMinDistance = 35f;
        [SerializeField] private float loggingMaxDistance = 200f;
        [Tooltip("Seconds of play after waking up when a group of chainsaw sounds starts in the 2nd, 3rd and 4th week.")]
        [SerializeField] private float[] week2Logging = { 45f, 120f, 300f };
        [SerializeField] private float[] week3Logging = { 90f, 210f, 330f };
        [SerializeField] private float[] week4Logging = { 45f, 105f, 165f, 225f, 285f };
        [Tooltip("After loading a save the logging stays quiet at least this many seconds.")]
        [SerializeField, Min(0f)] private float loggingQuietAfterLoad = 30f;

        private GameClock clock;
        private WeekProgression weeks;
        private DenController den;
        private NightLighting lighting;
        private AudioSource forestSource, cricketsSource, rainSource, pondSource;
        private AudioSource[] lakeSources;
        private float nextOwl;
        private int owlCalls;
        private int loggingWeek = -1;
        private int nextLoggingGroup;
        private bool logging;

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out weeks, false);
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            lighting = FindFirstObjectByType<NightLighting>();

            forestSource = CreateLoop(forestDay, gameObject, 0f, 25f);
            cricketsSource = CreateLoop(crickets, gameObject, 0f, 25f);
            rainSource = CreateLoop(rain, gameObject, 0f, 25f);
            lakeSources = new AudioSource[lakeChorusPoints.Length];
            for (int i = 0; i < lakeChorusPoints.Length; i++)
                lakeSources[i] = CreateLoop(frogChorus, CreatePoint("LakeFrogs", lakeChorusPoints[i]), 1f, 50f);
            pondSource = CreateLoop(frogChorus, CreatePoint("PondFrogs", pondChorusPoint), 1f, 25f);
        }

        private GameObject CreatePoint(string pointName, Vector3 position)
        {
            var point = new GameObject(pointName);
            point.transform.SetParent(transform, false);
            point.transform.position = position;
            return point;
        }

        // Loops start at a random place so they never sound the same.
        private static AudioSource CreateLoop(AudioClip clip, GameObject owner, float spatialBlend, float maxDistance)
        {
            if (clip == null) return null;
            AudioSource source = AudioController.CreateSource(owner, spatialBlend, maxDistance, spatialBlend > 0f ? 8f : 1f);
            source.clip = clip;
            source.loop = true;
            source.volume = 0f;
            source.priority = 32;
            source.time = Random.Range(0f, clip.length);
            source.Play();
            return source;
        }

        private void Update()
        {
            if (clock == null) return;

            float hour = clock.GetTimeOfDay();
            // before 6:00 it is still night
            float dusk = hour < 6f ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DuskStart, DuskEnd, hour));
            float evening = hour < 6f ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(DuskStart + 1f, DuskEnd, hour));
            float storm = lighting != null ? lighting.StormAmount : 0f;
            float calm = 1f - storm;
            // in the den the world sounds muffled
            float muffle = den != null && den.IsSleeping ? 0.4f : 1f;
            int week = weeks != null ? weeks.GetCurrentWeek() : 1;

            Fade(forestSource, forestVolume * (1f - dusk) * calm * muffle);
            Fade(cricketsSource, cricketsVolume * evening * calm * muffle);
            Fade(rainSource, rainVolume * (lighting != null ? lighting.RainAmount : 0f) * muffle);
            float lake = Mathf.Lerp(0.3f, 0.8f, dusk) * (1f - storm * 0.7f) * muffle;
            foreach (AudioSource source in lakeSources) Fade(source, lake);
            Fade(pondSource, week == 1 ? 0.25f * dusk * calm * muffle : 0f);

            UpdateOwl(hour, storm);
            UpdateLogging(week);
        }

        private static void Fade(AudioSource source, float target)
        {
            if (source != null)
                source.volume = Mathf.MoveTowards(source.volume, target, Time.deltaTime * 0.5f);
        }

        private void UpdateOwl(float hour, float storm)
        {
            bool night = hour >= DuskEnd && storm <= 0f && (den == null || !den.IsSleeping);
            if (!night || owl == null)
            {
                if (hour < DuskEnd) owlCalls = 0;
                nextOwl = 0f;
                return;
            }
            if (nextOwl <= 0f) nextOwl = Time.time + Random.Range(owlInterval.x, owlInterval.y);
            if (Time.time < nextOwl || owlCalls >= owlCallsPerNight) return;

            // somewhere in a tree around the mother
            Camera listener = Camera.main;
            if (listener == null) return;
            Vector2 around = Random.insideUnitCircle.normalized * Random.Range(25f, 40f);
            Vector3 tree = listener.transform.position + new Vector3(around.x, Random.Range(6f, 10f), around.y);
            AudioController.PlayAt(owl, tree, 0.5f, 60f, AudioController.RandomPitch(0.05f), 5f);
            owlCalls++;
            nextOwl = 0f;
        }

        private void UpdateLogging(int week)
        {
            int current = weeks != null ? weeks.GetCurrentWeek() : 0;
            float[] schedule = week == 2 ? week2Logging : week == 3 ? week3Logging : week == 4 ? week4Logging : null;
            float played = clock.GetPlaySecondsSinceMorning();
            if (current != loggingWeek)
            {
                loggingWeek = current;
                // after loading a save skip the groups that are long over
                nextLoggingGroup = 0;
                while (schedule != null && nextLoggingGroup < schedule.Length && schedule[nextLoggingGroup] < played - 20f)
                    nextLoggingGroup++;
            }

            // groups that come due in the first 30 seconds after a load are skipped
            if (Time.time < clock.RestoredAt + loggingQuietAfterLoad)
            {
                while (schedule != null && nextLoggingGroup < schedule.Length && schedule[nextLoggingGroup] <= played)
                    nextLoggingGroup++;
                return;
            }

            if (logging || schedule == null || nextLoggingGroup >= schedule.Length || played < schedule[nextLoggingGroup])
                return;
            nextLoggingGroup++;
            // no logging in the evening after the theft or in the storm
            if ((lighting != null && lighting.IsGloomy) || (den != null && den.IsSleeping)) return;
            StartCoroutine(LoggingGroup());
        }

        // One to three chainsaw cuts a few seconds apart, then a tree falls.
        private IEnumerator LoggingGroup()
        {
            logging = true;
            int cuts = Random.Range(1, 4);
            for (int i = 0; i < cuts; i++)
            {
                AudioSource cut = PlayLogging(chainsaw.Next());
                yield return new WaitForSeconds((cut != null ? cut.clip.length : 0f) + Random.Range(2f, 5f));
            }
            PlayLogging(loggingTreeFall.Next());
            logging = false;
        }

        private AudioSource PlayLogging(AudioClip clip) =>
            AudioController.PlayAt(clip, loggingPoint, loggingVolume * Random.Range(0.85f, 1f), loggingMaxDistance,
                AudioController.RandomPitch(0.04f), loggingMinDistance, 2000f);
    }
}
