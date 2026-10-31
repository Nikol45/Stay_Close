// Zvuky krokov sa spustaju podla fazy animacie, nie kazdy frame.
using UnityEngine;

namespace StayClose.Game.Presentation
{
    public class AudioController : MonoBehaviour
    {
        [SerializeField] private AudioClip softGroundStep;
        [SerializeField, Range(0f, 1f)] private float footstepVolume = 0.12f;
        private AudioSource footsteps;

        public void PlayFootstep(Vector3 position, bool running)
        {
            if (softGroundStep == null)
                return;
            if (footsteps == null)
            {
                GameObject sound = new GameObject("FootstepAudio");
                sound.transform.SetParent(transform, false);
                footsteps = sound.AddComponent<AudioSource>();
                footsteps.playOnAwake = false;
                footsteps.spatialBlend = 0.35f;
                footsteps.minDistance = 1f;
                footsteps.maxDistance = 12f;
            }
            footsteps.transform.position = position;
            footsteps.pitch = Random.Range(0.94f, 1.06f);
            footsteps.PlayOneShot(softGroundStep, footstepVolume * (running ? 1f : 0.7f));
        }
    }
}
