// Evaluates the player's hunting attempts

using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using StayClose.Game.Animals;
using StayClose.Game.Presentation;

namespace StayClose.Game.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController))]
    public class PlayerHunt : MonoBehaviour
    {
        [Header("Hunt Settings")]
        [SerializeField, Min(0.1f)]
        private float defaultPounceRange = 6f;

        [SerializeField, Range(0f, 180f)]
        private float lockOnAngle = 45f;

        [SerializeField, Min(0.1f)]
        private float maxChargeTime = 2f;

        [SerializeField]
        private LayerMask preyLayer = ~0;

        [Header("UI Indicator")]
        [SerializeField]
        private Gradient chargeGradient;

        private PlayerController playerController;

        private Slider chargeBarSlider;
        private Image chargeBarFill;
        private CanvasGroup chargeBarGroup;

        private PreyController currentTarget;
        private ScentTarget currentScentTarget;

        private bool isAiming;
        private float currentPounceRange;
        private float chargeTimer;
        private float detectionLevel;
        private float uiLookupTimer;

        private string uiIssue;

        private void Awake()
        {
            playerController = GetComponent<PlayerController>();
            currentPounceRange = defaultPounceRange;
        }

        private void Update()
        {
            uiLookupTimer -= Time.unscaledDeltaTime;

            if (uiLookupTimer <= 0f)
            {
                uiLookupTimer = 1f;
                BindChargeBar();
            }

            if (Input.GetMouseButtonDown(1))
            {
                SetAiming(true);
            }
            else if (Input.GetMouseButtonUp(1) && isAiming)
            {
                TryPounce();
            }

            if (!isAiming)
                return;

            UpdateTarget();

            chargeTimer += Time.deltaTime;
            UpdateChargeBar();

            if (Input.GetMouseButtonDown(0) || chargeTimer >= maxChargeTime)
            {
                TryPounce();
            }
        }

        private void BindChargeBar()
        {
            string issue = null;
            Slider found = null;

            try
            {
                GameObject[] matches = GameObject.FindGameObjectsWithTag("HuntChargeBar");

                if (matches.Length == 1)
                {
                    found = matches[0].GetComponent<Slider>();

                    if (found == null)
                    {
                        issue = "The object tagged 'HuntChargeBar' needs a Slider component on the same object.";
                    }
                }
                else
                {
                    issue =
                        "Expected one active object tagged 'HuntChargeBar', found " +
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

            if (chargeBarSlider == found)
                return;

            if (chargeBarGroup != null)
                chargeBarGroup.alpha = 0f;

            chargeBarSlider = found;
            chargeBarFill = null;
            chargeBarGroup = null;

            if (found == null)
                return;

            chargeBarFill = found.fillRect != null ? found.fillRect.GetComponent<Image>() : null;

            chargeBarGroup = found.GetComponent<CanvasGroup>();

            if (chargeBarGroup == null)
            {
                chargeBarGroup = found.gameObject.AddComponent<CanvasGroup>();
            }

            chargeBarGroup.interactable = false;
            chargeBarGroup.blocksRaycasts = false;

            UpdateChargeBar();
        }

        private void UpdateChargeBar()
        {
            // Keep the tagged object active so it remains discoverable in other scenes.
            if (chargeBarGroup != null)
                chargeBarGroup.alpha = isAiming ? 1f : 0f;

            if (chargeBarSlider != null)
            {
                chargeBarSlider.normalizedValue = isAiming ? GetChargeProgress() : 0f;
            }

            if (chargeBarFill != null && chargeGradient != null)
            {
                chargeBarFill.color = chargeGradient.Evaluate(GetChargeProgress());
            }
        }

        public void SetAiming(bool aiming)
        {
            if (aiming && (!isActiveAndEnabled || playerController.IsPouncing()))
            {
                return;
            }

            isAiming = aiming;
            chargeTimer = 0f;

            if (!aiming)
            {
                ClearTargetHighlight();
                currentTarget = null;
                detectionLevel = 0f;
            }
            else
            {
                UpdateTarget();
            }

            UpdateChargeBar();
        }

        public bool IsAiming()
        {
            return isAiming;
        }

        public float GetChargeProgress()
        {
            return Mathf.Clamp01(chargeTimer / Mathf.Max(0.1f, maxChargeTime));
        }

        public void SetPounceRange(float range)
        {
            currentPounceRange = Mathf.Max(0.1f, range);
        }

        public PreyController GetTarget()
        {
            return currentTarget;
        }

        public float GetDetectionLevel()
        {
            return detectionLevel;
        }

        public bool TryPounce()
        {
            if (!isActiveAndEnabled || !isAiming || playerController.IsPouncing())
            {
                return false;
            }

            // Keep the target that was highlighted when the player pressed pounce.
            PreyController target = currentTarget;

            Vector3 point = target != null ? target.transform.position : transform.position + transform.forward * currentPounceRange;

            // Ask the movement controller exactly once, then resolve only an accepted jump.
            bool started = playerController.TryPounce(point, currentPounceRange);

            SetAiming(false);

            if (started)
                StartCoroutine(ResolvePounce(target));

            return started;
        }

        private void UpdateTarget()
        {
            Collider[] hits = Physics.OverlapSphere(
                transform.position,
                currentPounceRange,
                preyLayer,
                QueryTriggerInteraction.Ignore);

            PreyController best = null;
            float closest = Mathf.Infinity;

            foreach (Collider hit in hits)
            {
                PreyController prey = hit.GetComponentInParent<PreyController>();

                if (prey == null || !prey.CompareTag("Prey") || !prey.CanBeCaught())
                {
                    continue;
                }

                Vector3 direction = prey.transform.position - transform.position;

                float distance = direction.sqrMagnitude;

                if (distance > currentPounceRange * currentPounceRange)
                {
                    continue;
                }

                direction.y = 0f;

                Vector3 forward = transform.forward;
                forward.y = 0f;

                if (Vector3.Angle(forward, direction) <= lockOnAngle && distance < closest && prey.HasLineOfSightTo(transform))
                {
                    closest = distance;
                    best = prey;
                }
            }

            if (currentTarget != best)
            {
                ClearTargetHighlight();
                currentTarget = best;

                if (best != null)
                {
                    currentScentTarget = best.GetComponent<ScentTarget>();

                    if (currentScentTarget == null)
                    {
                        currentScentTarget = best.GetComponentInChildren<ScentTarget>(true);
                    }

                    if (currentScentTarget != null)
                        currentScentTarget.ShowHighlight();
                }
            }

            detectionLevel = best != null ? best.GetDetectionLevel() : 0f;
        }

        private IEnumerator ResolvePounce(PreyController target)
        {
            yield return new WaitForSeconds(0.3f);

            if (target != null)
            {
                Debug.Log("Pounce successfully hit target: " + target.name, this);

                target.gameObject.SetActive(false);
            }
            else
            {
                Debug.Log("Pounce missed target or executed into empty space.", this);
            }
        }

        private void ClearTargetHighlight()
        {
            if (currentScentTarget != null)
                currentScentTarget.HideHighlight();

            currentScentTarget = null;
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            SetAiming(false);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = isAiming ? Color.red : Color.yellow;

            Gizmos.DrawWireSphere(transform.position, Application.isPlaying ? currentPounceRange : defaultPounceRange);

            if (currentTarget != null)
            {
                Gizmos.color = Color.green;

                Gizmos.DrawLine(transform.position, currentTarget.transform.position);
            }
        }
    }
}