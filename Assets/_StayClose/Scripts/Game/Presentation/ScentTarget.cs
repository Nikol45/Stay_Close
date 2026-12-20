// Allows an object to be highlighted by scent.

using UnityEngine;
using UnityEngine.Rendering;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Player;

namespace StayClose.Game.Presentation
{
    [DisallowMultipleComponent]
    public class ScentTarget : MonoBehaviour
    {
        public enum ScentKind { Prey, Item, Trap, Water, Material, Hideout, Neutral }
        public enum PreyTrackStyle { Mouse = 0, Frog = 1, Rabbit = 2, Chicken = 3}

        // preserve existing prefab settings
        [SerializeField] private Renderer targetRenderer;
        [SerializeField, HideInInspector] private Color highlightColor = Color.green;
        [SerializeField] private ScentKind scentKind = ScentKind.Prey;

        [Header("Obrys predmetu")]
        [SerializeField] private BoxCollider outlineBounds;
        [SerializeField] private Material outlineMaterial;
        [SerializeField, HideInInspector] private Color interactionColor = new Color(1f, 0.95f, 0.7f, 1f);
        [SerializeField, HideInInspector, Min(0.001f)] private float outlineWidth = 0.006f;

        private LineRenderer interactionOutline;
        private readonly Vector3[] outlinePoints = new Vector3[16];
        // hrany kvadra v jednom tahu; opakovane zvisle hrany spajaju jednotlive steny
        private static readonly int[] EdgePath = { 0, 1, 3, 2, 0, 4, 5, 1, 5, 7, 3, 7, 6, 2, 6, 4 };

        [Header("Scent Outline")]
        [SerializeField, HideInInspector] private Color outlineColor = new Color(1f, 0.98f, 0.85f, 1f);
        [SerializeField, HideInInspector, Min(0.001f)] private float scentOutlineWidth = 0.025f;

        [Header("Prey Tracks")]
        [SerializeField] private PreyTrackStyle trackStyle = PreyTrackStyle.Mouse;
        [SerializeField, HideInInspector, Min(0.05f)] private float trackSpacing = 0.45f;
        [SerializeField, HideInInspector, Min(0.01f)] private float trackSize = 0.12f;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField, HideInInspector, Min(0.02f)] private float maximumGroundGap = 0.25f;

        private Renderer[] sourceRenderers;
        private PreyController prey;
        private Collider preyBody;
        private PlayerScent playerScent;
        private ScentOutline outline;
        private ScentHuntTint huntTint;
        private readonly RaycastHit[] groundHits = new RaycastHit[24];
        private bool interactionHighlighted;
        private bool huntHighlighted;
        private bool scentVisible;
        private float scentAlpha;
        private bool hasStarted;
        private bool hasTrackPosition;
        private bool wasEmerging;
        private bool leftFoot;
        private Vector3 lastTrackPosition;

        public PreyTrackStyle TrackStyle => trackStyle;

        internal PreyController Prey => scentKind == ScentKind.Prey ? prey : null;

        public bool CanLeaveTracks
        {
            get
            {
                if (!HasLiveTrailSource || !HasVisibleRenderer())
                    return false;

                // mouse is protected when exiting burrow
                if (prey.IsEmerging)
                    return true;

                // fleeing prey can leave tracks while protected
                return !prey.IsHiding && preyBody != null && preyBody.enabled &&
                    preyBody.gameObject.activeInHierarchy;
            }
        }

        internal bool HasLiveTrailSource => isActiveAndEnabled && scentKind == ScentKind.Prey &&
            prey != null && prey.isActiveAndEnabled;

        public bool CanRevealOutline => isActiveAndEnabled &&
            scentKind != ScentKind.Prey && scentKind != ScentKind.Neutral && HasVisibleRenderer();

        public bool IsHighlighted() { return huntHighlighted || scentVisible || interactionHighlighted; }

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

            // create rendering objects during initialization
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

        // hunting highlights separet from scent effects
        public void ShowHighlight()
        {
            if (huntHighlighted || !isActiveAndEnabled)
                return;
            
            huntHighlighted = true;
            
            if (outlineBounds != null)
                RefreshInteractionOutline();
            else if (huntTint != null)
                huntTint.Show(highlightColor);
        }

        public void HideHighlight()
        {
            huntHighlighted = false;
            RefreshInteractionOutline();
            
            if (huntTint != null)
                huntTint.Hide();
        }

        internal void SetScentVisible(bool visible, Material material, float alpha)
        {
            scentVisible = visible && CanRevealOutline && material != null;
            if (outlineBounds != null)
            {
                scentAlpha = alpha;
                RefreshInteractionOutline();
                return;
            }

            if (scentVisible && outline == null)
                outline = new ScentOutline(sourceRenderers, material);
            
            if (outline != null)
                outline.Update(scentVisible, outlineColor, scentOutlineWidth, alpha);
        }

        public void SetInteractionHighlight(bool highlighted) {
            interactionHighlighted = highlighted;
            RefreshInteractionOutline();
        }

        private void RefreshInteractionOutline() {
            if (outlineBounds == null)
                return;

            bool scentOnly = scentVisible && !interactionHighlighted && !huntHighlighted;
            bool visible = isActiveAndEnabled && (interactionHighlighted || huntHighlighted || scentVisible);
            if (visible && interactionOutline == null) {
                if (outlineMaterial == null) {
                    Debug.LogError("ScentTarget nema priradeny material obrysu.", this);
                    return;
                }

                GameObject visual = new GameObject("Loot Outline");
                visual.transform.SetParent(transform, false);
                visual.layer = 2; // ignore raycasts so the outline cannot become an interaction target
                interactionOutline = visual.AddComponent<LineRenderer>();
                interactionOutline.sharedMaterial = outlineMaterial;
                interactionOutline.useWorldSpace = true;
                interactionOutline.positionCount = outlinePoints.Length;
                interactionOutline.shadowCastingMode = ShadowCastingMode.Off;
                interactionOutline.receiveShadows = false;
                interactionOutline.lightProbeUsage = LightProbeUsage.Off;
                interactionOutline.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            if (interactionOutline == null)
                return;

            interactionOutline.enabled = visible;
            if (!visible)
                return;

            Color color = interactionHighlighted ? interactionColor : huntHighlighted ? highlightColor : outlineColor;
            if (scentOnly)
                color.a *= scentAlpha;
            interactionOutline.startColor = interactionOutline.endColor = color;
            interactionOutline.startWidth = interactionOutline.endWidth = scentOnly ? outlineWidth * 2.5f : outlineWidth;
            Vector3 half = outlineBounds.size * 0.5f + Vector3.one * 0.002f;
            for (int i = 0; i < EdgePath.Length; i++) {
                int corner = EdgePath[i];
                Vector3 offset = new Vector3((corner & 1) == 0 ? -half.x : half.x,
                    (corner & 4) == 0 ? -half.y : half.y,
                    (corner & 2) == 0 ? -half.z : half.z);
                outlinePoints[i] = outlineBounds.transform.TransformPoint(outlineBounds.center + offset);
            }
            interactionOutline.SetPositions(outlinePoints);
        }

        private void LateUpdate()
        {
            if (interactionOutline != null && interactionOutline.enabled)
                RefreshInteractionOutline();

            bool emerging = prey != null && prey.IsEmerging;
            
            if (emerging != wasEmerging)
            {
                // reset tracking when mouse leaves burrow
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
            
            // smaller spacing for tracks while leaving burrow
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

            // place paw tracks alternately on both sides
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
            interactionHighlighted = false;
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