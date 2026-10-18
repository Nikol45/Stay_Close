// vyhodnocuje lovecké pokusy hráča

using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using StayClose.Game.Animals;
using StayClose.Game.Presentation;

namespace StayClose.Game.Player
{
    [RequireComponent(typeof(PlayerController))]
    public class PlayerHunt : MonoBehaviour
    {
        [Header("Hunt Settings")]
        [SerializeField]
        private float defaultPounceRange = 6f;
        [SerializeField]
        private float lockOnAngle = 45f;
        [SerializeField]
        private float maxChargeTime = 2.0f;
        [SerializeField]
        private LayerMask preyLayer = ~0;

        [Header("UI Indicator")]
        [SerializeField]
        private Slider chargeBarSlider;
        [SerializeField]
        private Image chargeBarFill;
        [SerializeField]
        private Gradient chargeGradient;

        private PlayerController playerController;
        private PreyController currentTarget;
        private ScentTarget currentScentTarget;
        private bool isAiming;
        private float currentPounceRange;
        private float chargeTimer;
        private float detectionLevel;

        private void Awake() {
            playerController = GetComponent<PlayerController>();
            currentPounceRange = defaultPounceRange;

            if (chargeBarSlider != null) {
                chargeBarSlider.gameObject.SetActive(false);
            }
        }

        private void Update() {
            if (Input.GetMouseButtonDown(1)) {
                SetAiming(true);
            }
            else if (Input.GetMouseButtonUp(1)) {
                if (isAiming) {
                    TryPounce();
                }
            }

            if (isAiming) {
                UpdateTarget();
                UpdateChargeTimer();

                if (Input.GetMouseButtonDown(0)) {
                    TryPounce();
                }
            }
        }

        public void SetAiming(bool aiming) {
            isAiming = aiming;
            chargeTimer = 0f;

            if (!isAiming) {
                ClearTargetHighlight();
                currentTarget = null;
            }

            if (chargeBarSlider != null) {
                chargeBarSlider.gameObject.SetActive(isAiming);
                chargeBarSlider.value = 0f;
            }
        }

        public bool IsAiming() {
            return isAiming;
        }

        private void UpdateChargeTimer() {
            chargeTimer += Time.deltaTime;
            float progress = Mathf.Clamp01(chargeTimer / maxChargeTime);

            if (chargeBarSlider != null) {
                chargeBarSlider.value = progress;
            }

            if (chargeBarFill != null && chargeGradient != null) {
                chargeBarFill.color = chargeGradient.Evaluate(progress);
            }

            if (chargeTimer >= maxChargeTime) {
                TryPounce();
            }
        }

        public bool TryPounce() {
            if (!isAiming || playerController.IsPouncing())
                return false;

            Vector3 targetPosition = currentTarget != null ? currentTarget.transform.position : transform.position + transform.forward * currentPounceRange;

            StartCoroutine(ResolvePounce(currentTarget));
            bool result = playerController.TryPounce(targetPosition, currentPounceRange);
            SetAiming(false);
            return playerController.TryPounce(targetPosition, currentPounceRange);
        }

        public float GetChargeProgress() {
            return Mathf.Clamp01(chargeTimer / maxChargeTime);
        }

        public void SetPounceRange(float range) {
            currentPounceRange = range;
        }

        public PreyController GetTarget() {
            return currentTarget;
        }

        public float GetDetectionLevel() {
            return detectionLevel;
        }

        private void UpdateTarget() {
            Collider[] hits = Physics.OverlapSphere(transform.position, currentPounceRange, preyLayer);
            PreyController bestTarget = null;
            ScentTarget bestScent = null;
            float closestDistance = float.MaxValue;

            foreach (var hit in hits) {
                PreyController prey = hit.GetComponent<PreyController>();
                if (prey == null) continue;

                Vector3 dirToPrey = (prey.transform.position - transform.position).normalized;
                float angle = Vector3.Angle(transform.forward, dirToPrey);

                if (angle <= lockOnAngle) {
                    float dist = Vector3.Distance(transform.position, prey.transform.position);
                    if (dist < closestDistance) {
                        closestDistance = dist;
                        bestTarget = prey;
                        bestScent = hit.GetComponent<ScentTarget>();
                    }
                }
            }

            if (currentTarget != bestTarget) {
                ClearTargetHighlight();
                currentTarget = bestTarget;
                currentScentTarget = bestScent;

                if (currentScentTarget != null) {
                    currentScentTarget.ShowHighlight();
                }
            }
        }

        private void ClearTargetHighlight() {
            if (currentScentTarget != null) {
                currentScentTarget.HideHighlight();
                currentScentTarget = null;
            }
        }

        private IEnumerator ResolvePounce(PreyController target)
        {
            yield return new WaitForSeconds(0.3f);

            if (target != null)
            {
                Debug.Log($"Pounce successfully hit target: {target.name}");

                target.gameObject.SetActive(false);
            }
            else
            {
                Debug.Log("Pounce missed target or executed into empty space.");
            }
        }

        private void OnDrawGizmosSelected() {
           
            Gizmos.color = isAiming ? Color.red : Color.yellow;
            Gizmos.DrawWireSphere(transform.position, currentPounceRange);
            if (currentTarget != null) {
                Gizmos.color = Color.green;
                Gizmos.DrawLine(transform.position, currentTarget.transform.position);
            }
        }
    }
}
