// Allows an object to be highlighted by scent.

using UnityEngine;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Player;

namespace StayClose.Game.Presentation
{
    [DisallowMultipleComponent]
    public class ScentTarget : MonoBehaviour
    {
        public enum ScentKind { Prey, Item, Trap, Water, Material, Hideout, Neutral }
        public enum PreyTrackStyle { Mouse = 0, Frog = 1, Rabbit = 2 }

        // Preserve existing prefab settings.
        [SerializeField] private Renderer targetRenderer;
        [SerializeField] private Color highlightColor = Color.green;
        [SerializeField] private ScentKind scentKind = ScentKind.Prey;

        [Header("Scent Outline")]
        [SerializeField] private Color outlineColor = new Color(1f, 0.98f, 0.85f, 1f);
        [SerializeField, Min(0.001f)] private float outlineWidth = 0.025f;

        [Header("Prey Tracks")]
        [SerializeField] private PreyTrackStyle trackStyle = PreyTrackStyle.Mouse;
        [SerializeField, Min(0.05f)] private float trackSpacing = 0.45f;
        [SerializeField, Min(0.01f)] private float trackSize = 0.12f;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField, Min(0.02f)] private float maximumGroundGap = 0.25f;

        private Renderer[] sourceRenderers;
        private PreyController prey;
        private Collider preyBody;
        private PlayerScent playerScent;
        private ScentOutline outline;
        private ScentHuntTint huntTint;
        private readonly RaycastHit[] groundHits = new RaycastHit[24];
        private bool huntHighlighted;
        private bool scentVisible;
        private bool hasStarted;
        private bool hasTrackPosition;
        private bool wasEmerging;
        private bool leftFoot;
        private Vector3 lastTrackPosition;

        public PreyTrackStyle TrackStyle => trackStyle;

        public bool CanLeaveTracks
        {
            get
            {
                if (!HasLiveTrailSource || !HasVisibleRenderer())
                    return false;

                // Mouse is protected when exiting burrow.
                if (prey.IsEmerging)
                    return true;

                // Fleeing prey can leave tracks while protected.
                return !prey.IsHiding && preyBody != null && preyBody.enabled &&
                    preyBody.gameObject.activeInHierarchy;
            }
        }

        internal bool HasLiveTrailSource => isActiveAndEnabled && scentKind == ScentKind.Prey &&
            prey != null && prey.isActiveAndEnabled;

        public bool CanRevealOutline => isActiveAndEnabled &&
            scentKind != ScentKind.Prey && scentKind != ScentKind.Neutral && HasVisibleRenderer();

        public bool IsHighlighted() { return huntHighlighted || scentVisible; }

        private void Awake()
        {
            sourceRenderers = GetComponentsInChildren<Renderer>(true);
            
            prey = GetComponentInParent<PreyController>();
            preyBody = prey != null ? prey.GetComponent<Collider>() : null;
            
            if (targetRenderer != null && !targetRenderer.transform.IsChildOf(transform))
            {
                Debug.LogError("ScentTarget: Target Renderer must belong to this prefab object or one of its children.", this);
                
                targetRenderer = null;
            }
            if (targetRenderer == null)
                targetRenderer = GetComponent<Renderer>();

            // Create rendering objects during initialization.
            huntTint = new ScentHuntTint(targetRenderer != null ? new[] { targetRenderer } : sourceRenderers);
        }

        private void Start()
        {
            hasStarted = true;
            
            BindToPlayer();
        }

        private void OnEnable()
        {
            hasTrackPosition = false;
            
            wasEmerging = false;
            
            if (hasStarted)
                BindToPlayer();
        }

        private void BindToPlayer()
        {
            if (SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out PlayerScent found))
            {
                if (playerScent != null && playerScent != found)
                    playerScent.Unregister(this);
                
                playerScent = found;
                
                playerScent.Register(this);
            }
        }

        private bool HasVisibleRenderer()
        {
            if (sourceRenderers == null)
                return false;
            foreach (Renderer source in sourceRenderers)
                if (source != null && source.enabled && source.gameObject.activeInHierarchy &&
                    (source is MeshRenderer || source is SkinnedMeshRenderer))
                    return true;
            
            return false;
        }

        public float DistanceSquaredFrom(Vector3 position)
        {
            float shortest = float.PositiveInfinity;
            
            foreach (Renderer source in sourceRenderers)
                if (source != null && source.enabled && source.gameObject.activeInHierarchy)
                    shortest = Mathf.Min(shortest, (source.bounds.ClosestPoint(position) - position).sqrMagnitude);
            return shortest;
        }

        // Hunting highlights separet from scent effects.
        public void ShowHighlight()
        {
            if (huntHighlighted || !isActiveAndEnabled)
                return;
            
            huntHighlighted = true;
            
            if (huntTint != null)
                huntTint.Show(highlightColor);
        }

        public void HideHighlight()
        {
            huntHighlighted = false;
            
            if (huntTint != null)
                huntTint.Hide();
        }

        internal void SetScentVisible(bool visible, Material material, float alpha)
        {
            scentVisible = visible && CanRevealOutline && material != null;
            
            if (scentVisible && outline == null)
                outline = new ScentOutline(sourceRenderers, material);
            
            if (outline != null)
                outline.Update(scentVisible, outlineColor, outlineWidth, alpha);
        }

        private void LateUpdate()
        {
            bool emerging = prey != null && prey.IsEmerging;
            
            if (emerging != wasEmerging)
            {
                // Reset tracking when mouse leaves burrow.
                hasTrackPosition = false;
                
                wasEmerging = emerging;
            }

            if (!CanLeaveTracks || playerScent == null || !playerScent.isActiveAndEnabled || Time.deltaTime <= 0f)
            {
                hasTrackPosition = false;
                
                return;
            }

            Vector3 position = transform.position;
            Vector3 movement = position - lastTrackPosition;
            
            movement.y = 0f;
            
            // Smaller spacing for tracks while leaving burrow.
            float spacing = emerging ? Mathf.Min(trackSpacing, Mathf.Max(0.05f, trackSize)) : trackSpacing;
            
            if (hasTrackPosition && movement.sqrMagnitude < spacing * spacing)
                return;

            if (!TryGetGround(out RaycastHit ground))
                return;

            Vector3 forward = hasTrackPosition ? movement : transform.forward;
            
            forward = Vector3.ProjectOnPlane(forward, ground.normal);
            
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.ProjectOnPlane(Vector3.forward, ground.normal);
            if (forward.sqrMagnitude < 0.0001f)
                return;
            
            forward.Normalize();

            // Place paw tracks alternately on both sides.
            Vector3 side = Vector3.Cross(ground.normal, forward).normalized;
            Vector3 point = ground.point + side * (leftFoot ? -trackSize * 0.3f : trackSize * 0.3f);
            
            playerScent.RecordTrack(this, point, ground.normal, forward, trackSize);
            
            leftFoot = !leftFoot;
            
            lastTrackPosition = position;
            
            hasTrackPosition = true;
        }

        private bool TryGetGround(out RaycastHit nearest)
        {
            nearest = default;
            
            if (!TryGetVisibleBounds(out Bounds bounds))
                return false;
            
            Vector3 origin = new Vector3(bounds.center.x, bounds.min.y + 0.5f, bounds.center.z);
            
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits,
                0.5f + maximumGroundGap, groundLayers, QueryTriggerInteraction.Ignore);
            
            if (count >= groundHits.Length)
                return false;

            float shortest = float.PositiveInfinity;
            
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                
                float groundGap = bounds.min.y - hit.point.y;
                
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform) ||
                    (prey != null && hit.collider.transform.IsChildOf(prey.transform)) ||
                    hit.collider.GetComponentInParent<PreyController>() != null ||
                    hit.collider.GetComponentInParent<PlayerController>() != null || hit.normal.y < 0.4f ||
                    Mathf.Abs(groundGap) > maximumGroundGap ||
                    (prey != null && prey.IsEmerging && groundGap < -0.02f))
                    continue;
                if (hit.distance < shortest)
                {
                    shortest = hit.distance;
                    
                    nearest = hit;
                }
            }
            
            return shortest < float.PositiveInfinity;
        }

        private bool TryGetVisibleBounds(out Bounds bounds)
        {
            bounds = default;
            
            bool found = false;
            
            foreach (Renderer source in sourceRenderers)
            {
                if (source == null || !source.enabled || !source.gameObject.activeInHierarchy ||
                    !(source is MeshRenderer || source is SkinnedMeshRenderer))
                    continue;
                if (!found) bounds = source.bounds;
                else bounds.Encapsulate(source.bounds);
                found = true;
            }
            
            return found;
        }

        private void OnDisable()
        {
            HideHighlight();
            SetScentVisible(false, null, 0f);
            
            hasTrackPosition = false;
            wasEmerging = false;
            
            if (playerScent != null)
                playerScent.Unregister(this);
        }

        private void OnDestroy()
        {
            if (outline != null)
                outline.Dispose();
            
            if (huntTint != null)
                huntTint.Hide();
        }
    }
}