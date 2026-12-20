// Plays UI sounds in the main menu and during pause.

using UnityEngine;

namespace StayClose.Game.Presentation
{
    public static class InterfaceAudio
    {
        private static AudioClip hover, click, questComplete, inventoryMove;
        private static AudioSource source;
        private static float lastHover;

        // MenuController passes the clips from the Inspector of the current scene.
        public static void Configure(AudioClip hoverClip, AudioClip clickClip, AudioClip questClip, AudioClip moveClip)
        {
            hover = hoverClip;
            click = clickClip;
            questComplete = questClip;
            inventoryMove = moveClip;
        }

        public static void PlayHover()
        {
            // moving quickly over several buttons should not stack the sound
            if (Time.unscaledTime - lastHover < 0.05f) return;
            lastHover = Time.unscaledTime;
            Play(hover, 0.24f);
        }

        public static void PlayClick() => Play(click, 0.5f);
        internal static void PlayQuestStep() => Play(questComplete, 0.16f);
        public static void PlayQuestCue() => Play(questComplete, 0.48f);
        public static void PlayInventoryMove() => Play(inventoryMove, 0.25f);

        private static void Play(AudioClip clip, float volume)
        {
            if (clip == null) return;
            if (source == null)
            {
                var sound = new GameObject("InterfaceAudio");
                Object.DontDestroyOnLoad(sound);
                source = sound.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
            }
            source.PlayOneShot(clip, volume);
        }
    }
}
