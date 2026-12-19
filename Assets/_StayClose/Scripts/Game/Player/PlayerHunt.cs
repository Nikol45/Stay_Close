// Evaluates charge, landing, and hits for the player's hunting pounce.

using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using StayClose.Game.Animals;
using StayClose.Game.Presentation;
using StayClose.Game.Core;
using StayClose.Game.Story;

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
        [Tooltip("Hidden catch circle on landing, its radius is this many times larger than the visible circle.")]
        [SerializeField, Min(1f)] private float hiddenCatchScale = 1.5f;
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
        private const float PounceReach = 1.2f;

        private PreyController currentTarget;
        private readonly RaycastHit[] contactHits = new RaycastHit[32];
        private readonly Collider[] preyHits = new Collider[32];
        private readonly System.Collections.Generic.HashSet<PreyController> seenPrey = new();
        private PlayerController.PouncePlan basePlan;
        private PlayerController.PouncePlan landingPlan;
        private bool isAiming;
        private StoryController story;
        private GameController gameController;
        private float aimDistance;
        private int lastAimFrame = -1;
        private float currentPounceRange;
        private float chargeTimer;
        private float nextPreviewTime;

        private enum HuntGuidePhase { None, BeforeWheel, Wheel, BeforeRelease, Release, Cancel }

        private const float WheelPromptDelay = 0.5f;
        private HuntGuidePhase huntGuidePhase;
        internal bool IsTeachingCancel => huntGuidePhase == HuntGuidePhase.Cancel;
        private float WheelPromptCharge => Mathf.Min(WheelPromptDelay, maxChargeTime * 0.6f);
        private float ReleasePromptCharge => Mathf.Lerp(WheelPromptCharge, maxChargeTime, 0.65f);

        private void Awake()
        {
            FindReferences();
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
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
            
            bool pausedForHint = gameController != null && gameController.IsHuntGuidePaused;
            if (playerController.IsMovementLocked || playerController.IsFlying || (Time.timeScale <= 0f && !pausedForHint)
                || (gameInput != null && !gameInput.GameplayEnabled))
            {
                SetAiming(false);
                
                if (indicator != null)
                    indicator.Hide();
                
                return;
            }

            if (GameInput.WasPouncePressed())
                SetAiming(true);

            if (!isAiming)
                return;

            if (huntGuidePhase != HuntGuidePhase.None && !story.IsFirstHuntActive)
            {
                SetAiming(false);
                return;
            }

            // Only the cancel lesson accepts left click while the guide is active.
            if (GameInput.WasPounceCancelPressed() && (huntGuidePhase == HuntGuidePhase.None || IsTeachingCancel))
            {
                if (IsTeachingCancel)
                    story.RecordHuntStep(StoryController.HuntCancelStep);
                SetAiming(false);
                return;
            }

            if (IsTeachingCancel)
            {
                if (nextPreviewTime == 0f) RefreshPreview();
                return;
            }

            UpdateChargeTimer();
            bool movedLandingCircle = huntGuidePhase != HuntGuidePhase.BeforeWheel
                && AdjustAimDistance(GameInput.ReadPounceDistanceScroll());
            if (Time.time >= nextPreviewTime)
                RefreshPreview();

            if (huntGuidePhase is HuntGuidePhase.BeforeWheel or HuntGuidePhase.Wheel)
            {
                if (huntGuidePhase == HuntGuidePhase.BeforeWheel && !GameInput.IsPounceHeld())
                    SetAiming(false);
                else
                    UpdateHuntGuide(movedLandingCircle);
                return;
            }

            if (GameInput.WasPounceReleased())
            {
                gameController?.ResumeFromHuntGuide();
                if (TryPounce())
                {
                    story?.RecordHuntStep(StoryController.HuntAimStep);
                    story?.RecordHuntStep(StoryController.HuntReleaseStep);
                }
                return;
            }

            // A lost focus or disconnected mouse may clear the hold without a release event.
            if (huntGuidePhase != HuntGuidePhase.None && !GameInput.IsPounceHeld())
            {
                SetAiming(false);
                return;
            }

            if (huntGuidePhase != HuntGuidePhase.None)
            {
                UpdateHuntGuide(movedLandingCircle);
                return;
            }

            // a full charge waits for the release, the pounce never starts on its own
        }

        public void SetAiming(bool aiming)
        {
            if (aiming && (!isActiveAndEnabled || playerController == null ||
                !playerController.isActiveAndEnabled || playerController.IsMovementLocked ||
                playerController.IsPouncing() || playerController.IsSwimming))
                return;
            if (aiming && !HasPounceStamina())
            {
                if (playerStats != null && playerStats.IsAlive() && Time.timeScale > 0f) playerStats.WarnLowStamina();
                return;
            }
            
            if (isAiming == aiming)
                return;

            isAiming = aiming;
            huntGuidePhase = HuntGuidePhase.None;
            if (aiming && story != null && story.IsFirstHuntActive)
            {
                if (gameController != null && !story.IsEventCompleted(StoryController.HuntReleaseStep))
                {
                    huntGuidePhase = story.IsEventCompleted(StoryController.HuntWheelStep)
                        ? HuntGuidePhase.BeforeRelease : HuntGuidePhase.BeforeWheel;
                }
                else if (gameController != null && !story.IsEventCompleted(StoryController.HuntCancelStep))
                {
                    huntGuidePhase = HuntGuidePhase.Cancel;
                    gameController.PauseForHuntGuide();
                }
                else
                {
                    story.RecordHuntStep(StoryController.HuntAimStep);
                }
            }
            if (!aiming)
                gameController?.ResumeFromHuntGuide();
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
            float limit = huntGuidePhase switch
            {
                HuntGuidePhase.BeforeWheel or HuntGuidePhase.Wheel => WheelPromptCharge,
                HuntGuidePhase.BeforeRelease or HuntGuidePhase.Release => ReleasePromptCharge,
                _ => maxChargeTime
            };
            chargeTimer = Mathf.Min(chargeTimer + Time.deltaTime, limit);
            UpdateChargeBar();
        }

        private void UpdateHuntGuide(bool movedLandingCircle)
        {
            switch (huntGuidePhase)
            {
                case HuntGuidePhase.BeforeWheel when chargeTimer >= WheelPromptCharge:
                    story.RecordHuntStep(StoryController.HuntAimStep);
                    huntGuidePhase = HuntGuidePhase.Wheel;
                    gameController.PauseForHuntGuide();
                    break;

                case HuntGuidePhase.Wheel when movedLandingCircle:
                    huntGuidePhase = HuntGuidePhase.BeforeRelease;
                    gameController.ResumeFromHuntGuide();
                    if (!GameInput.IsPounceHeld()) SetAiming(false);
                    break;

                case HuntGuidePhase.BeforeRelease when chargeTimer >= ReleasePromptCharge:
                    story.RecordHuntStep(StoryController.HuntReleasePrompt);
                    huntGuidePhase = HuntGuidePhase.Release;
                    gameController.PauseForHuntGuide();
                    break;
            }
        }

        private float GetPounceStrength()
        {
            return Mathf.Lerp(minPounceStrength, 1f, GetPoweredCharge());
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

        private bool AdjustAimDistance(float scroll)
        {
            if (Mathf.Abs(scroll) < 0.0001f)
                return false;

            float maxDistance = currentPounceRange * GetPounceStrength();
            
            // charging increases range. Only scrolling changes the landing circle position
            float previousDistance = GetAimDistance();
            aimDistance = Mathf.Clamp(previousDistance + scroll * aimScrollSpeed, Mathf.Min(minimumAimDistance, maxDistance), maxDistance);
            bool moved = !Mathf.Approximately(previousDistance, aimDistance);
            if (moved)
                story?.RecordHuntStep(StoryController.HuntWheelStep);

            nextPreviewTime = 0f;
            return moved;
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
                
                if (!seenPrey.Add(prey)) continue;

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
                if (playerStats != null) playerStats.WarnLowStamina();
                SetAiming(false);
                return false;
            }

            float chargedStamina = GetPoweredCharge() * playerStats.GetBaseMaximumStamina();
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
            
            SetAiming(false);

            if (!result)
                lockedLanding.IsClear = false;
            
            if (indicator != null)
                indicator.Show(playerController, lockedBase, lockedLanding, radius, result ? target : null, 0.2f);
            
            if (!result)
                return false;

            playerStats.SpendPounceStamina(chargedStamina);

            Vector3 circle = lockedBase.HasGround ? lockedBase.GroundPoint : lockedLanding.GroundPoint;
            StartCoroutine(ResolvePounce(circle, radius * hiddenCatchScale,playerController.TeleportVersion));

            return true;
        }

        private bool HasPounceStamina()
        {
            return playerStats != null && playerStats.CanChargePounce();
        }

        private float GetPoweredCharge() => Mathf.Min(GetChargeProgress(), GetAvailableStaminaShare());

        private float GetAvailableStaminaShare()
        {
            if (playerStats == null) return 0f;
            float available = Mathf.Min(playerStats.GetStamina(), playerStats.GetMaximumStamina());
            return Mathf.Clamp01(available / Mathf.Max(1f, playerStats.GetBaseMaximumStamina()));
        }

        public float GetChargeProgress()
        {
            return Mathf.Clamp01(chargeTimer / Mathf.Max(0.01f, maxChargeTime));
        }

        public void SetPounceRangeMultiplier(float multiplier)
        {
            currentPounceRange = defaultPounceRange * Mathf.Max(0f, multiplier);
        }

        public PreyController GetTarget() => currentTarget;
        public float GetDetectionLevel() => detectionLevel;

        private IEnumerator ResolvePounce(Vector3 circle, float radius, uint teleportVersion)
        {
            yield return new WaitUntil(() => playerController == null || !playerController.IsPouncing()
                || playerController.IsPounceRecovering);

            if (playerController == null || !playerController.isActiveAndEnabled || playerController.IsMovementLocked
                || playerController.IsFlying || playerController.TeleportVersion != teleportVersion)
                yield break;

            Vector3 landing = Vector3.ProjectOnPlane(circle - transform.position, Vector3.up);
            if (landing.magnitude <= radius + PounceReach)
            {
                PreyController prey = FindContactPrey(circle, radius);
                // a successful catch gives the view a short jolt
                if (prey != null && prey.TryCatch() && Camera.main != null
                    && Camera.main.TryGetComponent(out PlayerCamera view))
                    view.Shake(0.05f, 0.18f);
            }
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
            
            if (prey == null || !prey.CompareTag("Prey") || !prey.CanBeCaught())
                return false;

            Collider body = prey.GetBodyCollider();
            
            if (body == null)
                body = hit;
            near = body.ClosestPoint(new Vector3(center.x, body.bounds.center.y, center.z));
            
            Vector2 offset = new Vector2(near.x - center.x, near.z - center.z);
            
            return offset.sqrMagnitude <= radius * radius
                && Mathf.Abs(body.bounds.min.y - center.y) <= 0.6f;
        }

        private PreyController FindContactPrey(Vector3 center, float radius)
        {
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
            
            SetAiming(false);
            
            ClearTargetHighlight();
            currentTarget = null;
            detectionLevel = 0f;
            
            UpdateChargeBar();
            
            if (indicator != null)
                indicator.Hide();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && huntGuidePhase != HuntGuidePhase.None)
                SetAiming(false);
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
