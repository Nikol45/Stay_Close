// Finds and temporarily reveals nearby scent targets.

using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Presentation;
using StayClose.Game.Story;

namespace StayClose.Game.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController))]
    public class PlayerScent : MonoBehaviour
    {
        [Header("Scent Pulse")]
        [SerializeField, Min(0.1f)] private float scentRadius = 15f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal float DebugRadius => scentRadius;
#endif
        [SerializeField, Min(0.1f)] private float revealDuration = 5f;
        [SerializeField, Min(0f)] private float fadeDuration = 0.4f;
        [SerializeField, Min(0f)] private float scentCooldown = 8f;

        [Header("Material Assets")]
        [SerializeField] private Material outlineMaterial;
        [SerializeField] private Material trackMaterial;
        [SerializeField] private Material trailMaterial;

        [Header("Prey Tracks")]
        [SerializeField, Range(16, 1024)] private int maximumTracks = 160;
        [SerializeField, Min(0.1f)] private float trackLifetime = 20f;
        [SerializeField, Min(0.1f)] private float trackDisplayScale = 1.35f;

        [Header("Scent Trail")]
        [SerializeField, Min(1f)] private float trailSearchRadius = 60f;
        [SerializeField, Min(0.5f)] private float trailArrivalDistance = 1.5f;
        [Tooltip("The visible trail starts this far from the middle of the fox.")]
        [SerializeField, Min(0f)] private float trailStartDistance = 0.5f;

        private readonly List<ScentTarget> targets = new List<ScentTarget>();
        private PlayerController playerController;
        private GameInput gameInput;
        private ScentTrackPool tracks;
        private ScentTrail trail;
        private PreyController trailedPrey;
        private float revealUntil = float.NegativeInfinity;
        private float nextScentTime = float.NegativeInfinity;
        private bool cooldownHintRequested;
        private bool hasStarted;
        private bool isShuttingDown;
        private bool scentVisible;
        internal StormJourney Storm { get; set; }

        public bool IsScentActive => CanUseScent() && Time.time < revealUntil;
        public float CooldownRemaining => Mathf.Max(0f, nextScentTime - Time.time);
        public float Cooldown => Mathf.Max(revealDuration, scentCooldown);
        public bool CanSniff => CanUseScent() && CooldownRemaining <= 0f;
        internal void ResetCooldown() => nextScentTime = float.NegativeInfinity;
        public float CooldownHintRemaining =>
            cooldownHintRequested && CanUseScent() ? CooldownRemaining : 0f;

        private void Awake()
        {
            playerController = GetComponent<PlayerController>();
            
            EnsureTrackPool();
        }

        private void Start()
        {
            hasStarted = true;
            
            FindInput();
            
            if (outlineMaterial == null || trackMaterial == null)
                Debug.LogError("PlayerScent: Assign the scent outline and track material assets.", this);
        }

        private void OnEnable()
        {
            if (hasStarted)
                FindInput();
        }

        private bool FindInput()
        {
            return SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out gameInput);
        }

        private bool CanUseScent()
        {
            return !isShuttingDown && isActiveAndEnabled && Time.timeScale > 0f &&
                playerController != null && playerController.isActiveAndEnabled &&
                !playerController.IsMovementLocked && gameInput != null && gameInput.GameplayEnabled &&
                (Storm == null || !Storm.IsUnderway);
        }

        private void Update()
        {
            if (!CanUseScent())
            {
                StopScent();
                
                return;
            }

            if (GameInput.WasScentPressed())
                TryUseScent();
        }

        public bool TryUseScent()
        {
            if (gameInput == null && !FindInput())
                return false;
            
            if (!CanUseScent())
                return false;

            if (outlineMaterial == null || trackMaterial == null)
                return false;

            float now = Time.time;
            
            if (now < nextScentTime)
            {
                cooldownHintRequested = true;
                
                return false;
            }

            cooldownHintRequested = false;
            if (AudioController.Instance != null)
                AudioController.Instance.PlaySniff();
            
            float pulseDuration = Mathf.Max(0.1f, revealDuration);
            
            EnsureTrackPool();
            
            FindPreyToTrail();
            revealUntil = now + pulseDuration;

            // start cooldown for activated scent
            nextScentTime = now + Mathf.Max(pulseDuration, Mathf.Max(0f, scentCooldown));
            
            return true;
        }

        private void LateUpdate()
        {
            if (!IsScentActive)
            {
                HideScent();
                return;
            }
            scentVisible = true;
            float alpha = fadeDuration > 0f ? Mathf.Clamp01((revealUntil - Time.time) / fadeDuration) : 1f;
            
            Vector3 origin = transform.position;
            
            float radiusSquared = scentRadius * scentRadius;

            for (int i = targets.Count - 1; i >= 0; i--)
            {
                ScentTarget target = targets[i];
                
                if (target == null)
                {
                    targets.RemoveAt(i);
                    
                    continue;
                }

                bool reveal = target.CanRevealOutline && target.DistanceSquaredFrom(origin) <= radiusSquared;
                
                target.SetScentVisible(reveal, outlineMaterial, alpha);
            }

            if (tracks != null)
                tracks.UpdateVisibility(Time.time, origin, scentRadius, alpha);
            UpdateTrail(origin, alpha);
        }

        private void FindPreyToTrail()
        {
            trailedPrey = null;
            float nearest = trailSearchRadius;
            foreach (ScentTarget target in targets)
            {
                if (target == null || !CanTrail(target.Prey))
                    continue;

                float distance = Vector3.Distance(target.Prey.transform.position, transform.position);
                if (distance > nearest)
                    continue;

                nearest = distance;
                trailedPrey = target.Prey;
            }
        }

        private bool CanTrail(PreyController prey)
        {
            if (prey == null || !prey.CanBeCaught())
                return false;

            return Vector3.Distance(prey.transform.position, transform.position) > trailArrivalDistance;
        }

        private void UpdateTrail(Vector3 origin, float alpha)
        {
            if (trailMaterial == null)
                return;

            if (!CanTrail(trailedPrey))
            {
                trail?.Hide();
                return;
            }

            trail ??= new ScentTrail(trailMaterial);
            trail.Show(BodyCenter(origin), trailedPrey, trailStartDistance, alpha, Time.deltaTime);
        }

        // the trail leads from the middle of the body, not from the pivot near the nose
        private Vector3 BodyCenter(Vector3 fallback) =>
            TryGetComponent(out BoxCollider body) ? body.bounds.center : fallback;

        internal void RestoreCooldown(float remaining)
        {
            StopScent();
            DisposeTracks();
            trailedPrey = null;
            nextScentTime = Time.time + Mathf.Clamp(remaining, 0f, Cooldown);
        }

        public void StopScent()
        {
            // keep cooldown while the effect is hidden
            revealUntil = float.NegativeInfinity;
            
            cooldownHintRequested = false;
            HideScent();
        }

        private void HideScent()
        {
            if (!scentVisible) return;
            scentVisible = false;
            foreach (ScentTarget target in targets)
                if (target != null)
                    target.SetScentVisible(false, null, 0f);
            
            if (tracks != null)
                tracks.HideAll();
            trail?.Hide();
        }

        internal void Register(ScentTarget target)
        {
            if (target != null && !targets.Contains(target))
                targets.Add(target);
        }

        internal void Unregister(ScentTarget target)
        {
            targets.Remove(target);
            
            if (tracks != null)
                tracks.RemoveSource(target);
        }

        internal void RecordTrack(ScentTarget source, Vector3 position, Vector3 normal, Vector3 forward, float size)
        {
            if (isShuttingDown || !isActiveAndEnabled || source == null || !source.CanLeaveTracks)
                return;
            
            EnsureTrackPool();
            
            if (tracks != null)
                tracks.Add(source, position, normal, forward, size * trackDisplayScale, Time.time, scentRadius);
        }

        private void EnsureTrackPool()
        {
            if (isShuttingDown)
                return;
            
            if (tracks != null && !tracks.IsValid)
                DisposeTracks();
            
            if (tracks == null && trackMaterial != null)
                tracks = new ScentTrackPool(transform, trackMaterial,
                    Mathf.Clamp(maximumTracks, 16, 1024), Mathf.Max(0.1f, trackLifetime));
        }

        private void OnDisable() { StopScent(); }
        private void OnApplicationFocus(bool focused) { if (!focused) StopScent(); }

        private void OnApplicationQuit()
        {
            isShuttingDown = true;
            
            StopScent();
            DisposeTracks();
        }

        private void OnDestroy()
        {
            isShuttingDown = true;
            
            StopScent();
            DisposeTracks();
        }

        private void DisposeTracks()
        {
            if (tracks != null)
                tracks.Dispose();
            
            tracks = null;
            trail?.Dispose();
            trail = null;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, scentRadius);
        }
    }
}
