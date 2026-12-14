// Evaluates charge, landing, and hits for the player's hunting pounce.

using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using StayClose.Game.Animals;
using StayClose.Game.Presentation;
using StayClose.Game.Core;

namespace StayClose.Game.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController), typeof(BoxCollider))]
    public class PlayerHunt : MonoBehaviour
    {
        [Header("Hunt Settings")]
        [SerializeField, Min(0.1f)] private float defaultPounceRange = 6f;
        [SerializeField, Min(0.01f)] private float maxChargeTime = 1.5f;
        [SerializeField, Range(0.01f, 1f)] private float minPounceStrength = 0.2f;
        [SerializeField] private LayerMask preyLayer = ~0;

        [Header("Landing Distance")]
        [SerializeField, Min(0.1f)] private float minimumAimDistance = 0.75f;
        [SerializeField, Min(0.1f)] private float aimScrollSpeed = 5f;

        [Header("Landing Assistance")]
        [SerializeField, Min(0.01f)] private float assistRadius = 0.3f;
        [SerializeField, Min(0.01f)] private float maxAssistRadius = 0.55f;
        [SerializeField, Min(1f)] private float previewRefreshRate = 15f;
        [SerializeField, Min(0f)] private float targetSwitchBias = 0.1f;

        [Header("UI Indicator")]
        [SerializeField] private Gradient chargeGradient;

        private Slider boundChargeBarSlider;
        private Image boundChargeBarFill;
        private CanvasGroup chargeBarGroup;
        private float uiLookupTimer;
        private string uiIssue;
        private ScentTarget currentScentTarget;
        private PreyController highlightedTarget;
        private float detectionLevel;

        private PlayerController playerController;
        private PlayerStats playerStats;
        private BoxCollider playerCollider;
        private GameInput gameInput;
        private PounceIndicator indicator;
        private PreyController currentTarget;
        private PreyController pounceTarget;
        private readonly RaycastHit[] contactHits = new RaycastHit[32];
        private readonly Collider[] preyHits = new Collider[32];
        private readonly System.Collections.Generic.HashSet<PreyController> seenPrey = new();
        private PlayerController.PouncePlan basePlan;
        private PlayerController.PouncePlan landingPlan;
        private bool isAiming;
        private float aimDistance;
        private int lastAimFrame = -1;
        private float currentPounceRange;
        private float chargeTimer;
        private float nextPreviewTime;

        private void Awake()
        {
            FindReferences();
            currentPounceRange = defaultPounceRange;
            BindChargeBar();
        }

        private void OnEnable()
        {
            FindReferences();
            uiLookupTimer = 0f;
            
            if (currentPounceRange <= 0f)
                currentPounceRange = defaultPounceRange;
        }

        private void FindReferences()
        {
            if (playerController == null)
                playerController = GetComponent<PlayerController>();

            if (playerStats == null)
                playerStats = GetComponent<PlayerStats>();

            if (playerCollider == null)
                playerCollider = GetComponent<BoxCollider>();
            
            if (gameInput == null)
                gameInput = FindGameInput();
            
            if (indicator == null)
            {
                indicator = GetComponent<PounceIndicator>();
                
                if (indicator == null && Application.isPlaying)
                    indicator = gameObject.AddComponent<PounceIndicator>();
            }
        }

        private GameInput FindGameInput()
        {
            try
            {
                GameObject[] systems = GameObject.FindGameObjectsWithTag("GameSystems");
                
                if (systems.Length == 1)
                {
                    GameInput input = systems[0].GetComponentInChildren<GameInput>(false);
                    
                    if (input != null)
                        return input;
                }
            }
            catch (UnityException)
            {
                // preserve main's automatic lookup in scenes without this tag
            }

            return FindFirstObjectByType<GameInput>();
        }

        private void Update()
        {
            uiLookupTimer -= Time.unscaledDeltaTime;
            
            if (uiLookupTimer <= 0f)
            {
                uiLookupTimer = 1f;
                FindReferences();
                BindChargeBar();
            }

            if (playerController == null || !playerController.isActiveAndEnabled)
            {
                SetAiming(false);
                return;
            }
            
            if (playerController.IsMovementLocked || playerController.IsFlying || Time.timeScale <= 0f
                || (gameInput != null && !gameInput.GameplayEnabled))
            {
                SetAiming(false);
                
                if (indicator != null)
                    indicator.Hide();
                
                return;
            }

            if (GameInput.WasPouncePressed())
                SetAiming(true);

            // cancellation takes priority even on the frame the right mouse button is released
            if (isAiming && GameInput.WasPounceCancelPressed())
            {
                SetAiming(false);
                return;
            }

            if (!isAiming)
                return;

            UpdateChargeTimer();
            AdjustAimDistance(GameInput.ReadPounceDistanceScroll());
            
            if (Time.time >= nextPreviewTime)
                RefreshPreview();

            // hold a full charge. Releasing the right mouse button starts the pounce
            if (GameInput.WasPounceReleased())
                TryPounce();
        }

        public void SetAiming(bool aiming)
        {
            if (aiming && (!isActiveAndEnabled || playerController == null ||
                !playerController.isActiveAndEnabled || playerController.IsMovementLocked ||
                playerController.IsPouncing() || playerController.IsSwimming || !HasPounceStamina()))
                return;
            
            if (isAiming == aiming)
                return;

            isAiming = aiming;
            lastAimFrame = Time.frameCount;
            aimDistance = minimumAimDistance;
            
            chargeTimer = 0f;
            nextPreviewTime = 0f;
            currentTarget = null;
            
            ClearTargetHighlight();
            detectionLevel = 0f;
            
            UpdateChargeBar();
            
            if (indicator != null)
                indicator.Hide();
        }

        public bool IsAiming() => isAiming;
        public bool UsesPounceScroll => isAiming || lastAimFrame == Time.frameCount;

        private void UpdateChargeTimer()
        {
            chargeTimer = Mathf.Min(chargeTimer + Time.deltaTime,
                Mathf.Max(0.01f, maxChargeTime) * GetMaximumChargeProgress());
            UpdateChargeBar();
        }

        private float GetPounceStrength()
        {
            return Mathf.Lerp(minPounceStrength, 1f, GetChargeProgress());
        }

        private float GetAssistRadius()
        {
            return Mathf.Lerp(assistRadius, Mathf.Max(assistRadius, maxAssistRadius), GetChargeProgress());
        }

        private float GetAimDistance()
        {
            float maxDistance = currentPounceRange * GetPounceStrength();
            return Mathf.Clamp(aimDistance, Mathf.Min(minimumAimDistance, maxDistance), maxDistance);
        }

        private void AdjustAimDistance(float scroll)
        {
            if (Mathf.Abs(scroll) < 0.0001f)
                return;

            float maxDistance = currentPounceRange * GetPounceStrength();
            
            // charging increases range. Only scrolling changes the landing circle position
            aimDistance = Mathf.Clamp(GetAimDistance() + scroll * aimScrollSpeed, Mathf.Min(minimumAimDistance, maxDistance), maxDistance);
            
            nextPreviewTime = 0f;
        }

        // select around the base landing point so assistance cannot push the target farther away
        private void RefreshPreview()
        {
            nextPreviewTime = Time.time + 1f / Mathf.Max(1f, previewRefreshRate);
            
            float strength = GetPounceStrength();
            float radius = GetAssistRadius();
           
            Vector3 aim = playerController.GetPounceAimPoint(GetAimDistance(), 1f);
            playerController.TryPlanPounce(aim, currentPounceRange, strength, out basePlan);
            
            landingPlan = basePlan;
            PreyController previousTarget = currentTarget;
            
            currentTarget = null;

            if (basePlan.HasGround)
                SelectLandingTarget(strength, previousTarget, radius);

            UpdateTargetHighlight();

            if (indicator != null)
                indicator.Show(playerController, basePlan, landingPlan, radius, currentTarget);
        }

        private void SelectLandingTarget(float strength, PreyController previousTarget, float radius)
        {
            Vector3 center = basePlan.GroundPoint;
            
            Collider[] hits = GetPreyInCircle(center, radius, out int count);
            float bestScore = Mathf.Infinity;
            
            float maxRange = currentPounceRange * strength;
            Vector3 aimForward = (playerController.GetPounceAimPoint(1f, 1f) - basePlan.Start).normalized;
            float minimumForwardDistance = Mathf.Min(minimumAimDistance, maxRange);
            
            for (int i = 0; i < count; i++)
            {
                if (!TryGetCirclePrey(hits[i], center, radius,
                    out PreyController prey, out Vector3 near))
                    continue;
                
                if (!prey.CanLockForPounce || !seenPrey.Add(prey)) continue;

                Vector2 offset = new Vector2(near.x - center.x, near.z - center.z);

                Vector3 target = new Vector3(near.x, basePlan.Start.y, near.z);
                Vector3 toTarget = target - basePlan.Start;
                
                toTarget.y = 0f;
                
                if (toTarget.sqrMagnitude > maxRange * maxRange + 0.0001f)
                    continue;
                if (Vector3.Dot(toTarget, aimForward) < minimumForwardDistance)
                    continue;
                float score = offset.magnitude - (prey == previousTarget ? targetSwitchBias : 0f);
                
                if (score > bestScore || (Mathf.Approximately(score, bestScore) && currentTarget != null
                    && prey.GetInstanceID() > currentTarget.GetInstanceID()))
                    continue;
                
                if (!playerController.TryPlanPounce(target, currentPounceRange, strength,
                    out PlayerController.PouncePlan candidate))
                    continue;
                
                Collider body = prey.GetBodyCollider();
                
                if (body == null)
                    body = hits[i];
                
                if (Mathf.Abs(candidate.GroundPoint.y - body.bounds.min.y) > 0.6f)
                    continue;

                bestScore = score;
                
                currentTarget = prey;
                landingPlan = candidate;
            }
            
            seenPrey.Clear();
        }

        public bool TryPounce()
        {
            if (!isActiveAndEnabled || !isAiming || playerController == null ||
                !playerController.isActiveAndEnabled || playerController.IsMovementLocked ||
                playerController.IsPouncing() || Time.timeScale <= 0f ||
                (gameInput != null && !gameInput.GameplayEnabled))
                
                return false;

            if (!HasPounceStamina())
            {
                SetAiming(false);
                return false;
            }

            float chargedStamina = GetChargeProgress() * playerStats.GetBaseMaximumStamina();
            if (chargedStamina <= 0f)
            {
                SetAiming(false);
                return false;
            }

            // recalculate on release so the pounce uses the current landing plan
            RefreshPreview();
            
            PreyController target = currentTarget;
            PlayerController.PouncePlan lockedBase = basePlan;
            PlayerController.PouncePlan lockedLanding = landingPlan;
            
            float radius = GetAssistRadius();
            
            // ask the movement controller exactly once, then resolve only an accepted jump
            bool result = playerController.TryPounce(lockedLanding);
            
            // reserve the confirmed catch while the prey keeps moving
            if (result && target != null && target.TryLockForPounce(playerController))
                pounceTarget = target;
            SetAiming(false);

            if (!result)
                lockedLanding.IsClear = false;
            
            if (indicator != null)
                indicator.Show(playerController, lockedBase, lockedLanding, radius, result ? pounceTarget : null, 0.2f);
            
            if (!result)
                return false;

            playerStats.SpendPounceStamina(chargedStamina);

            PlayerController.PouncePlan lootGround = lockedLanding.HasGround ? lockedLanding : lockedBase;
            StartCoroutine(ResolvePounce(radius, lootGround, playerController.TeleportVersion));

            return true;
        }

        private bool HasPounceStamina()
        {
            return playerStats != null && playerStats.CanChargePounce();
        }

        private float GetMaximumChargeProgress()
        {
            if (playerStats == null) return 0f;
            float available = Mathf.Min(playerStats.GetStamina(), playerStats.GetMaximumStamina());
            return Mathf.Clamp01(available / Mathf.Max(1f, playerStats.GetBaseMaximumStamina()));
        }

        public float GetChargeProgress()
        {
            return Mathf.Min(Mathf.Clamp01(chargeTimer / Mathf.Max(0.01f, maxChargeTime)), GetMaximumChargeProgress());
        }

        public void SetPounceRangeMultiplier(float multiplier)
        {
            currentPounceRange = defaultPounceRange * Mathf.Max(0f, multiplier);
        }

        public PreyController GetTarget() => currentTarget;
        public float GetDetectionLevel() => detectionLevel;

        private IEnumerator ResolvePounce(float radius, PlayerController.PouncePlan lootGround, uint teleportVersion)
        {
            yield return new WaitUntil(() => playerController == null || !playerController.IsPouncing()
                || playerController.IsPounceRecovering);

            if (playerController == null || !playerController.isActiveAndEnabled || playerController.IsMovementLocked
                || playerController.IsFlying || playerController.TeleportVersion != teleportVersion)
            {
                ReleasePounceTarget();
                yield break;
            }

            if (pounceTarget != null)
            {
                // a confirmed target can finish its escape before the fox lands
                pounceTarget.TryCatchConfirmed(playerController, lootGround.GroundPoint, lootGround.GroundNormal);
                ReleasePounceTarget();
            }
            else
            {
                FindContactPrey(radius)?.TryCatch();
            }
        }

        private void ReleasePounceTarget()
        {
            if (pounceTarget != null)
                pounceTarget.ReleasePounceLock();
            pounceTarget = null;
        }

        // use the same circle rules while charging and when landing
        private Collider[] GetPreyInCircle(Vector3 center, float radius, out int count)
        {
            Vector3 bottom = center + Vector3.up * 0.05f;
            Vector3 top = center + Vector3.up * 0.75f;
            count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, preyHits, preyLayer, QueryTriggerInteraction.Collide);
            if (count < preyHits.Length)
                return preyHits;

            var hits = Physics.OverlapCapsule(bottom, top, radius, preyLayer, QueryTriggerInteraction.Collide);
            count = hits.Length;
            return hits;
        }

        private bool TryGetCirclePrey(Collider hit, Vector3 center, float radius,
            out PreyController prey, out Vector3 near)
        {
            prey = hit != null ? hit.GetComponentInParent<PreyController>() : null;
            near = default;
            
            if (prey == null || !prey.CompareTag("Prey") || !prey.CanBeCaught()
                || (prey.IsPounceLocked && prey != pounceTarget))
                return false;

            Collider body = prey.GetBodyCollider();
            
            if (body == null)
                body = hit;
            near = body.ClosestPoint(new Vector3(center.x, body.bounds.center.y, center.z));
            
            Vector2 offset = new Vector2(near.x - center.x, near.z - center.z);
            
            return offset.sqrMagnitude <= radius * radius
                && Mathf.Abs(body.bounds.min.y - center.y) <= 0.6f;
        }

        private PreyController FindContactPrey(float radius)
        {
            if (!playerController.TryGetPounceGround(transform.position, out RaycastHit ground))
                return null;

            Vector3 center = ground.point;
            Collider[] hits = GetPreyInCircle(center, radius, out int count);
            
            PreyController nearest = null;
            float nearestDistance = Mathf.Infinity;
            
            for (int i = 0; i < count; i++)
            {
                if (!TryGetCirclePrey(hits[i], center, radius,
                    out PreyController prey, out Vector3 near) || !HasClearContactPath(prey))
                    continue;
                
                float distance = new Vector2(near.x - center.x, near.z - center.z).sqrMagnitude;
                
                if (distance < nearestDistance)
                {
                    nearest = prey;
                    nearestDistance = distance;
                }
            }
            return nearest;
        }

        private bool HasClearContactPath(PreyController target)
        {
            if (playerCollider == null || !playerCollider.enabled || target == null)
                return false;
            
            Collider targetCollider = target.GetBodyCollider();
            Vector3 targetCenter = targetCollider != null ? targetCollider.bounds.center : target.transform.position;
            Vector3 direction = targetCenter - playerCollider.bounds.center;
            
            float distance = direction.magnitude;
            
            if (distance < 0.001f)
                return true;
            
            int count = Physics.RaycastNonAlloc(playerCollider.bounds.center, direction / distance,
                contactHits, distance, ~0, QueryTriggerInteraction.Ignore);
            
            if (count == contactHits.Length)
                return false;
            
            for (int i = 0; i < count; i++)
            {
                Transform hit = contactHits[i].collider.transform;
                if (!hit.IsChildOf(transform) && !hit.IsChildOf(target.transform))
                    return false;
            }
            
            return true;
        }

        private void BindChargeBar()
        {
            string issue = null;
            Slider found = null;

            try
            {
                GameObject[] matches = GameObject.FindGameObjectsWithTag(SceneReferences.HuntChargeBarTag);
                if (matches.Length == 1)
                {
                    found = matches[0].GetComponent<Slider>();
                    
                    if (found == null)
                        issue = "The object tagged 'HuntChargeBar' needs a Slider component on the same object.";
                }
                else
                {
                    issue = "Expected one active object tagged 'HuntChargeBar', found " +
                        matches.Length + ". Hunting can continue without UI. Will retry.";
                }
            }
            catch (UnityException)
            {
                issue = "Define the 'HuntChargeBar' tag and assign it to the active hunt Slider object.";
            }

            if (issue != null && issue != uiIssue)
                Debug.LogWarning(name + ": " + issue, this);
            uiIssue = issue;

            if (boundChargeBarSlider == found && (found == null || chargeBarGroup != null))
                return;

            if (chargeBarGroup != null)
                chargeBarGroup.alpha = 0f;

            boundChargeBarSlider = found;
            boundChargeBarFill = null;
            chargeBarGroup = null;
            
            if (found == null)
                return;

            boundChargeBarFill = found.fillRect != null ? found.fillRect.GetComponent<Image>() : null;
            chargeBarGroup = found.GetComponent<CanvasGroup>();
            
            if (chargeBarGroup == null)
                chargeBarGroup = found.gameObject.AddComponent<CanvasGroup>();
            chargeBarGroup.interactable = false;
            chargeBarGroup.blocksRaycasts = false;
            
            UpdateChargeBar();
        }

        private void UpdateChargeBar()
        {
            // keep the tagged object active so it remains discoverable in other scenes
            if (chargeBarGroup != null)
                chargeBarGroup.alpha = isAiming ? 1f : 0f;
            
            if (boundChargeBarSlider != null)
                boundChargeBarSlider.normalizedValue = isAiming ? GetChargeProgress() : 0f;
            
            if (boundChargeBarFill != null && chargeGradient != null)
                boundChargeBarFill.color = chargeGradient.Evaluate(GetChargeProgress());
        }

        private void UpdateTargetHighlight()
        {
            if (highlightedTarget != currentTarget)
            {
                ClearTargetHighlight();
                highlightedTarget = currentTarget;
                
                if (currentTarget != null)
                {
                    currentScentTarget = currentTarget.GetComponent<ScentTarget>();
                    
                    if (currentScentTarget == null)
                        currentScentTarget = currentTarget.GetComponentInChildren<ScentTarget>(true);
                    
                    if (currentScentTarget != null)
                        currentScentTarget.ShowHighlight();
                }
            }

            detectionLevel = currentTarget != null ? currentTarget.GetDetectionLevel() : 0f;
        }

        private void ClearTargetHighlight()
        {
            if (currentScentTarget != null)
                currentScentTarget.HideHighlight();
            currentScentTarget = null;
            highlightedTarget = null;
        }

        public void CancelHunt()
        {
            StopAllCoroutines();
            
            ReleasePounceTarget();
            SetAiming(false);
            
            ClearTargetHighlight();
            currentTarget = null;
            detectionLevel = 0f;
            
            UpdateChargeBar();
            
            if (indicator != null)
                indicator.Hide();
        }

        private void OnDisable() => CancelHunt();

        private void OnDrawGizmosSelected()
        {
            if (!isAiming)
                return;
            
            Gizmos.color = currentTarget != null ? Color.green : Color.white;
            Gizmos.DrawWireSphere(basePlan.GroundPoint, GetAssistRadius());
        }
    }
}
