// prepája správanie postáv s animáciami

using StayClose.Game.Player;
using System.Collections;
using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Presentation
{
    [DisallowMultipleComponent]
    public class ActorAnimation : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private PlayerController playerController;

        [Header("Locomotion")]
        [SerializeField, Min(0.1f)] private float walkReferenceSpeed = 1.8f;
        [SerializeField, Min(0.1f)] private float runReferenceSpeed = 4.5f;
        [SerializeField] private Vector2 playbackLimits = new Vector2(0.55f, 1.6f);
        private AudioController audioController;
        private int previousFootstep = int.MinValue;
        private int previousState;
        private bool runningAnimation;
        private PlayerHunt playerHunt;
        private bool wakingUp;

        public bool IsBusy { get; private set; }
        public bool IsSleeping { get; private set; }
        public bool IsResting => IsSleeping && animator != null
            && animator.GetCurrentAnimatorStateInfo(0).IsName("FoxSleep_80")
            && !animator.IsInTransition(0);

        private void Awake()
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
            if (playerController == null)
                playerController = GetComponent<PlayerController>();

            playerHunt = GetComponent<PlayerHunt>();
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out audioController, false);

            if (animator == null || playerController == null)
            {
                Debug.LogError("ActorAnimation potrebuje Animator a PlayerController.", this);
                enabled = false;
            }
        }

        private void LateUpdate()
        {
            float speed = playerController.GetHorizontalSpeed();
            bool moving = !IsBusy && playerController.isActiveAndEnabled && playerController.IsMoving();
            bool aiming = playerHunt != null && playerHunt.IsAiming();
            // Hysteréza zabrani prepinaniu klipov okolo hranice behu.
            runningAnimation = moving && !aiming && (runningAnimation ? speed > walkReferenceSpeed * 1.1f : speed > walkReferenceSpeed * 1.35f);
            float walkPlayback = Mathf.Clamp(speed / walkReferenceSpeed, playbackLimits.x, playbackLimits.y);
            float runPlayback = Mathf.Clamp(speed / runReferenceSpeed, playbackLimits.x, playbackLimits.y);
            float direction = moving && playerController.IsMovingBackwards() ? -1f : 1f;
            animator.SetFloat("WalkDirection", walkPlayback * direction);
            animator.SetFloat("RunPlaybackSpeed", runPlayback);
            animator.SetBool("Idle", !moving);
            animator.SetBool("Walk", moving && !runningAnimation);
            animator.SetBool("Run", runningAnimation);
            UpdateFootsteps(moving);
        }

        private void UpdateFootsteps(bool moving)
        {
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            bool walk = state.IsName("FoxWalk_40");
            bool run = state.IsName("FoxRun_17");
            if (!moving || (!walk && !run))
            {
                previousFootstep = int.MinValue;
                return;
            }
            int footstep = Mathf.FloorToInt(state.normalizedTime * (run ? 2f : 4f));
            if (previousState == state.shortNameHash && previousFootstep != int.MinValue
                && footstep != previousFootstep && audioController != null)
                audioController.PlayFootstep(transform.position, run);
            previousState = state.shortNameHash;
            previousFootstep = footstep;
        }

        public void Sniff()
        {
            if (!TryStartAction())
                return;

            animator.SetTrigger("Sniff");
            StartCoroutine(FinishAction("FoxSniffing_100"));
        }

        public void Sleep()
        {
            if (!TryStartAction())
                return;

            IsSleeping = true;
            // Animator po lahnuti sam prejde do opakovaneho spanku.
            animator.SetTrigger("LayDown");
        }

        public void WakeUp()
        {
            if (!isActiveAndEnabled || !IsSleeping || wakingUp)
                return;

            wakingUp = true;
            animator.SetTrigger("GetUp");
            StartCoroutine(FinishAction("FoxGetUp_80"));
        }

        private bool TryStartAction()
        {
            if (!isActiveAndEnabled || IsBusy || playerController.IsMovementLocked || playerController.IsPouncing())
                return false;

            IsBusy = true;
            if (playerHunt != null)
                playerHunt.SetAiming(false);

            playerController.SetMovementLocked(true);
            animator.SetBool("Idle", true);
            animator.SetBool("Walk", false);
            animator.SetBool("Run", false);
            return true;
        }

        private IEnumerator FinishAction(string animationName)
        {
            // Najprv pockame na zaciatok akcie, potom na navrat do Idle.
            yield return new WaitUntil(() => animator.GetCurrentAnimatorStateInfo(0).IsName(animationName));
            yield return new WaitUntil(() => animator.GetCurrentAnimatorStateInfo(0).IsName("FoxIdle_60")
                && !animator.IsInTransition(0));

            EndAction();
        }

        private void EndAction()
        {
            IsBusy = false;
            IsSleeping = false;
            wakingUp = false;
            if (playerController != null)
                playerController.SetMovementLocked(false);
        }

        public void CancelAction()
        {
            if (!IsBusy)
                return;

            StopAllCoroutines();
            animator.ResetTrigger("Sniff");
            animator.ResetTrigger("LayDown");
            animator.ResetTrigger("GetUp");
            if (animator.isActiveAndEnabled)
                animator.Play("FoxIdle_60");

            EndAction();
        }

        private void OnDisable() => CancelAction();
    }
}
