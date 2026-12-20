using System.Collections;
using UnityEngine;

namespace StayClose.Game.Presentation
{
    [System.Serializable]
    public class AudioVariants
    {
        [SerializeField] private AudioClip[] clips;
        private int previous = -1;

        public bool HasClips => clips != null && clips.Length > 0;

        public AudioClip Next()
        {
            if (!HasClips) return null;
            if (clips.Length == 1) return clips[0];

            int index = previous < 0 ? Random.Range(0, clips.Length)
                : (previous + Random.Range(1, clips.Length)) % clips.Length;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[index] != null && index != previous)
                {
                    previous = index;
                    return clips[index];
                }
                index = (index + 1) % clips.Length;
            }
            return previous >= 0 && previous < clips.Length ? clips[previous] : null;
        }
    }

    // Plays the mother's own sounds on the camera and shared world sounds at a point.
    public class AudioController : MonoBehaviour
    {
        public static AudioController Instance { get; private set; }
        private const float DrinkSoundDelay = 1.5f;

        [Header("Matka")]
        // Fallback for prefabs that only have the original single step.
        [SerializeField] private AudioClip softGroundStep;
        [SerializeField] private AudioVariants playerSteps = new AudioVariants();
        [SerializeField, Range(0f, 1f)] private float footstepVolume = 0.12f;
        [SerializeField] private AudioClip landing;
        [SerializeField] private AudioClip collapse;
        [SerializeField] private AudioClip sniff;
        [SerializeField] private AudioClip callFollow;
        [SerializeField] private AudioClip callWait;
        [SerializeField] private AudioClip eat;
        [SerializeField] private AudioClip drink;
        [SerializeField] private AudioClip meatTear;
        [SerializeField] private AudioClip nursing;
        // the breastfeeding recording is only softly audible
        [SerializeField, Range(0f, 1f)] private float nursingVolume = 0.24f;

        [Header("Svet")]
        [SerializeField] private AudioClip trapSnap;

        private AudioSource footsteps;
        private AudioSource[] voices;
        private int nextVoice;
        private AudioSource meatTearSource;
        private AudioSource nursingSource;

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // 3D source on an actor. The source is created once and reused.
        public static void PlaySpatial(ref AudioSource source, Transform actor, AudioClip clip,
            float volume, bool allowOverlap = false, float maxDistance = 25f, float pitch = 1f)
        {
            if (clip == null || actor == null || !actor.gameObject.activeInHierarchy) return;
            if (source == null) source = CreateSource(actor.gameObject, 1f, maxDistance);
            source.maxDistance = maxDistance;
            if (!allowOverlap) source.Stop();
            source.pitch = pitch;
            source.PlayOneShot(clip, volume);
        }

        public static AudioSource CreateSource(GameObject owner, float spatialBlend, float maxDistance,
            float minDistance = 1f)
        {
            AudioSource source = owner.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = spatialBlend;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.dopplerLevel = 0f;
            return source;
        }

        // One-shot at a point that keeps playing after the caller is destroyed.
        public static AudioSource PlayAt(AudioClip clip, Vector3 position, float volume, float maxDistance,
            float pitch = 1f, float minDistance = 1f, float lowPass = 0f)
        {
            if (clip == null) return null;
            var sound = new GameObject("Sound_" + clip.name);
            sound.transform.position = position;
            AudioSource source = CreateSource(sound, 1f, maxDistance, minDistance);
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            if (lowPass > 0f) sound.AddComponent<AudioLowPassFilter>().cutoffFrequency = lowPass;
            source.Play();
            Destroy(sound, clip.length / Mathf.Max(0.1f, pitch) + 0.2f);
            return source;
        }

        public static float RandomPitch(float range) => Random.Range(1f - range, 1f + range);

        public void PlayFootstep(Vector3 position, bool running)
        {
            AudioClip step = playerSteps.Next() ?? softGroundStep;
            if (step == null)
                return;
            if (footsteps == null)
            {
                GameObject sound = new GameObject("FootstepAudio");
                sound.transform.SetParent(transform, false);
                footsteps = CreateSource(sound, 0.35f, 12f);
            }
            footsteps.transform.position = position;
            footsteps.pitch = RandomPitch(0.06f);
            footsteps.PlayOneShot(step, footstepVolume * (running ? 1f : 0.7f));
        }

        // Sounds of the mother herself play on the camera.
        private void PlayOwn(AudioClip clip, float volume, float pitch = 1f)
        {
            if (clip == null) return;
            if (voices == null)
            {
                voices = new AudioSource[4];
                for (int i = 0; i < voices.Length; i++)
                    voices[i] = CreateSource(gameObject, 0f, 25f);
            }
            AudioSource source = voices[nextVoice];
            nextVoice = (nextVoice + 1) % voices.Length;
            source.Stop();
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.Play();
        }

        public void PlayLanding(float strength) => PlayOwn(landing, Mathf.Lerp(0.018f, 0.045f, strength), RandomPitch(0.05f));
        // The broken half of the hunter's loot lands with two layered thumps, much louder than the fox.
        public void PlayLootFall(Vector3 position)
        {
            PlayAt(landing, position, 1f, 50f, 0.75f, 10f);
            PlayAt(landing, position, 1f, 50f, 0.6f, 10f);
        }
        public void PlaySniff() => PlayOwn(sniff, 0.14f, RandomPitch(0.04f));
        public void PlayCall(bool follow) => PlayOwn(follow ? callFollow : callWait, 0.34f, RandomPitch(0.03f));
        // The mother falls at the end.
        public void PlayCollapse() => PlayOwn(collapse != null ? collapse : landing, 0.8f, 0.8f);

        public void PlayEat() => PlayOwn(eat, 0.7f, RandomPitch(0.05f));
        // The cub uses the same clips with a higher pitch.
        public void PlayCubEat(Vector3 position) => PlayAt(eat, position, 0.55f, 15f, 1.2f);

        public void PlayDrink(Transform drinker, bool isCub = false) =>
            StartCoroutine(PlayDrinkAfterDelay(drinker, isCub));

        private IEnumerator PlayDrinkAfterDelay(Transform drinker, bool isCub)
        {
            yield return new WaitForSeconds(DrinkSoundDelay);
            if (drinker == null || !drinker.gameObject.activeInHierarchy) yield break;

            if (isCub) PlayAt(drink, drinker.position, 0.55f, 15f, 1.2f);
            else PlayOwn(drink, 0.7f, RandomPitch(0.05f));
        }

        public void PlayTrap(Vector3 position) => PlayAt(trapSnap, position, 1f, 40f, RandomPitch(0.04f), 3f);

        // Each new pull starts the tearing from the beginning.
        public void StartMeatTear()
        {
            if (meatTear == null) return;
            if (meatTearSource == null)
            {
                meatTearSource = CreateSource(gameObject, 0f, 25f);
                meatTearSource.loop = true;
                meatTearSource.pitch = 0.72f;
                meatTearSource.volume = 0.6f;
            }
            meatTearSource.clip = meatTear;
            meatTearSource.Stop();
            meatTearSource.time = 0f;
            meatTearSource.Play();
        }

        public void StopMeatTear()
        {
            if (meatTearSource != null) meatTearSource.Stop();
        }

        public void StartNursing(Transform cub)
        {
            if (nursing == null || cub == null) return;
            if (nursingSource == null)
            {
                var sound = new GameObject("NursingAudio");
                nursingSource = CreateSource(sound, 1f, 15f, 2f);
                nursingSource.loop = true;
            }
            nursingSource.volume = nursingVolume;
            nursingSource.transform.position = cub.position;
            if (nursingSource.isPlaying) return;
            nursingSource.clip = nursing;
            nursingSource.time = Random.Range(0f, nursing.length);
            nursingSource.Play();
        }

        public void StopNursing()
        {
            if (nursingSource != null) nursingSource.Stop();
        }
    }
}
