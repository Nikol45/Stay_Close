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
        [Tooltip("Horizontal nursing position for the cub in the mother's local space.")]
        [SerializeField, HideInInspector] private Vector3 nursingCubOffset = new Vector3(-0.28f, 0f, 0.09f);

        [Header("Locomotion")]
        [Tooltip("Requested speed in m/s at which the walk clip plays at its authored rate.")]
        [SerializeField, HideInInspector, Min(0.1f)] private float walkReferenceSpeed = 0.51f;
        [SerializeField, HideInInspector, Min(0.1f)] private float stealthReferenceSpeed = 0.48f;
        [Tooltip("Requested speed in m/s at which the run clip plays at its authored rate.")]
        [SerializeField, HideInInspector, Min(0.1f)] private float runReferenceSpeed = 1.82f;
        [SerializeField, HideInInspector] private Vector2 playbackLimits = new Vector2(0.05f, 7f);
        private static readonly int WalkState = Animator.StringToHash("FoxWalk_40");
        private static readonly int RunState = Animator.StringToHash("FoxRun_17");
        [Header("Footsteps")]
        [Tooltip("Seconds between paw sounds while walking at Step Reference Speed. Running steps sound half as often.")]
        [SerializeField, HideInInspector, Min(0.05f)] private float walkStepInterval = 0.24f;
        [SerializeField, HideInInspector, Min(0.1f)] private float stepReferenceSpeed = 1f;
        private AudioController audioController;
        private float stepTimer;
        private float locomotionSpeed;
        private bool moving;
        private float walkDirection = 1f;
        private PlayerHunt playerHunt;
        private bool wakingUp;
        private bool nursing;
        private bool playingPounce;
        private float leapProgress;
        private const string WalkActionState = "FoxWalk_40";
        private const string RunActionState = "FoxRun_17";

        internal const string NursingLayDownState = "FoxNursingLayDown";
        internal const string NursingMotherState = "FoxNursingMother";
        internal const string NursingCubState = "FoxNursingCub";
        internal const string GetUpState = "FoxGetUp_80";
        internal const string IdleState = "FoxIdle_60";
        internal const string LayDownState = "FoxLayDown_108";
        internal const string PounceState = "FoxPounce";
        internal static readonly int PounceProgress = Animator.StringToHash("PounceProgress");
        // the whole ending from the landing to the fall, its curve EndingTravel says how far she walked
        internal const string EndingState = "FoxEnding";
        internal static readonly int EndingTravel = Animator.StringToHash("EndingTravel");
        // the fox collapses to the ground after a deadly shot
        internal const string DeathState = "FoxDeath";

        internal Vector3 NursingCubOffset => nursingCubOffset;
        internal bool IsLyingForNursing => nursing && (HasFinishedNursingLayDown(animator)
            || animator.GetCurrentAnimatorStateInfo(0).IsName(NursingMotherState));
        public bool IsBusy { get; private set; }
        public bool IsSleeping { get; private set; }
        internal bool IsSniffing { get; private set; }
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

        private void Update()
        {
            bool sprinting = false;
            float requested = !IsBusy && playerController.isActiveAndEnabled
                ? playerController.GetLocomotionInput(out sprinting) : 0f;
            float speed = Mathf.Abs(requested);
            locomotionSpeed = speed;
            moving = speed > 0f;
            bool stealth = !IsBusy && (playerController.IsGuidedMovement
                || playerController.IsCrouching() || (playerHunt != null && playerHunt.IsAiming()));
            float referenceSpeed = stealth ? stealthReferenceSpeed : walkReferenceSpeed;
            float walkPlayback = Mathf.Clamp(speed / referenceSpeed, playbackLimits.x, playbackLimits.y);
            float runPlayback = Mathf.Clamp(speed / runReferenceSpeed, playbackLimits.x, playbackLimits.y);
            if (moving)
                walkDirection = Mathf.Sign(requested);
            animator.SetFloat("WalkDirection", walkPlayback * walkDirection);
            animator.SetFloat("RunPlaybackSpeed", runPlayback);
            animator.SetBool("Idle", !moving);
            animator.SetBool("Walk", moving && !sprinting);
            animator.SetBool("Run", moving && sprinting);
            animator.SetFloat("Stealth", stealth ? 1f : 0f, 0.08f, Time.deltaTime);
            UpdateLeapAnimation(sprinting);
        }

        private void UpdateLeapAnimation(bool sprinting)
        {
            bool pouncing = playerController.IsPouncing();
            bool leaping = !IsBusy && (pouncing || playerController.IsJumping);
            if (leaping)
            {
                float progress = pouncing ? playerController.PounceAnimationProgress : playerController.JumpAnimationProgress;
                leapProgress = playingPounce ? Mathf.Max(leapProgress, progress) : progress;
                animator.SetFloat("PounceProgress", leapProgress);
                if (!playingPounce)
                    BlendToAction(animator, PounceState, 0.06f);
            }
            else if (playingPounce && !IsBusy)
            {
                BlendToAction(animator, !moving ? IdleState : sprinting ? RunActionState : WalkActionState, 0.18f);
            }

            playingPounce = leaping;
        }

        private void LateUpdate()
        {
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            bool walk = state.shortNameHash == WalkState;
            bool run = state.shortNameHash == RunState;
            if (!moving || !playerController.IsMoving() || (!walk && !run))
            {
                stepTimer = 0f;
                return;
            }
            // the fox takes small steps, so the sound follows time and speed, not every step of the clip
            float interval = run ? walkStepInterval * 2f
                : walkStepInterval * Mathf.Clamp(stepReferenceSpeed / Mathf.Max(locomotionSpeed, 0.01f), 0.75f, 2f);
            stepTimer += Time.deltaTime;
            if (stepTimer < interval) return;
            stepTimer -= interval;
            if (stepTimer > interval) stepTimer = 0f;
            if (audioController != null) audioController.PlayFootstep(transform.position, run);
        }

        // the fox stops at once, the drinking animation itself can start a little later
        public void Sniff(float delay = 0f)
        {
            if (!TryStartAction())
                return;

            IsSniffing = true;
            StartCoroutine(PlaySniff(delay));
        }

        private IEnumerator PlaySniff(float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            animator.SetTrigger("Sniff");
            yield return FinishAction("FoxSniffing_100");
        }

        public void Sleep()
        {
            if (!TryStartAction())
                return;

            IsSleeping = true;
            // after lying down, the animator transitions into looping sleep
            animator.SetTrigger("LayDown");
        }

        internal bool EnterSleepingPose()
        {
            if (!TryStartAction()) return false;
            IsSleeping = true;
            ShowSleepingPose(animator);
            playerController.SetRestFrozen(true);
            return true;
        }

        internal static void ShowSleepingPose(Animator target)
        {
            if (target == null || !target.isActiveAndEnabled || !HasActionState(target, "FoxSleep_80")) return;
            target.SetBool("Idle", true);
            target.SetBool("Walk", false);
            target.SetBool("Run", false);
            target.ResetTrigger("LayDown");
            target.ResetTrigger("GetUp");
            target.Play("Base Layer.FoxSleep_80", 0, 0f);
            target.Update(0f);
        }

        public void WakeUp()
        {
            if (!isActiveAndEnabled || !IsSleeping || wakingUp)
                return;

            wakingUp = true;
            animator.SetTrigger("GetUp");
            StartCoroutine(FinishAction("FoxGetUp_80"));
        }

        internal static bool HasFinishedNursingLayDown(Animator target)
        {
            AnimatorStateInfo state = target.GetCurrentAnimatorStateInfo(0);
            return state.IsName(NursingLayDownState) && state.normalizedTime >= 1f && !target.IsInTransition(0);
        }

        internal static bool HasActionState(Animator target, string state) =>
            target.HasState(0, Animator.StringToHash("Base Layer." + state));

        internal static void BlendToAction(Animator target, string state, float duration) =>
            target.CrossFadeInFixedTime("Base Layer." + state, duration, 0);

        internal static Transform FindFoxHead(Animator target) => target != null
            ? target.transform.Find("FoxRig/RootBone/Pelvis/Chest/Neck/Head")
            : null;

        internal bool TryStartNursing(bool mirrored)
        {
            if (!animator || !animator.isActiveAndEnabled
                || !HasActionState(animator, NursingLayDownState)
                || !HasActionState(animator, NursingMotherState) || !TryStartAction())
                return false;

            nursing = true;
            SetVisualMirror(animator, mirrored);
            BlendToAction(animator, NursingLayDownState, 0.15f);
            return true;
        }

        internal void SwitchToMirroredNursing()
        {
            SetVisualMirror(animator, true);
            animator.Play("Base Layer." + NursingLayDownState, 0, 0f);
        }

        // Reflect above the animator so clip curves cannot overwrite the scale.
        internal static void SetVisualMirror(Animator target, bool mirrored)
        {
            Transform visual = target.transform.parent;
            Vector3 scale = visual.localScale;
            scale.x = Mathf.Abs(scale.x) * (mirrored ? -1f : 1f);
            visual.localScale = scale;
        }

        internal void EnterNursingPose() => BlendToAction(animator, NursingMotherState, 0.18f);

        internal void FinishNursing(bool animate)
        {
            if (!nursing)
                return;

            if (animate && animator.isActiveAndEnabled && IsLyingForNursing)
            {
                BlendToAction(animator, GetUpState, 0.15f);
                StartCoroutine(FinishAction(GetUpState));
                return;
            }

            if (animate && animator.isActiveAndEnabled)
            {
                BlendToAction(animator, IdleState, 0.2f);
                EndAction();
            }
            else
            {
                CancelAction();
            }
        }

        // The fox falls and stays lying until the checkpoint is restored, which calls CancelAction.
        internal bool PlayDeath()
        {
            if (!isActiveAndEnabled || animator == null || !HasActionState(animator, DeathState))
                return false;

            StopAllCoroutines();
            IsBusy = true;
            IsSleeping = false;
            IsSniffing = false;
            wakingUp = false;
            playingPounce = false;
            if (nursing)
            {
                SetVisualMirror(animator, false);
                nursing = false;
            }
            if (playerHunt != null)
                playerHunt.SetAiming(false);
            animator.SetBool("Idle", true);
            animator.SetBool("Walk", false);
            animator.SetBool("Run", false);
            BlendToAction(animator, DeathState, 0.12f);
            return true;
        }

        private bool TryStartAction()
        {
            if (!isActiveAndEnabled || IsBusy || playerController.IsMovementLocked || playerController.IsPouncing())
                return false;

            if (playingPounce)
            {
                animator.Play("Base Layer." + IdleState, 0, 0f);
                playingPounce = false;
            }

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
            // wait for the action to start and then for the animator to return to idle
            yield return new WaitUntil(() => animator.GetCurrentAnimatorStateInfo(0).IsName(animationName));
            yield return new WaitUntil(() => animator.GetCurrentAnimatorStateInfo(0).IsName("FoxIdle_60")
                && !animator.IsInTransition(0));

            EndAction();
        }

        private void EndAction()
        {
            IsBusy = false;
            IsSleeping = false;
            IsSniffing = false;
            wakingUp = false;
            if (nursing)
            {
                SetVisualMirror(animator, false);
                nursing = false;
            }
            if (playerController != null)
            {
                playerController.SetRestFrozen(false);
                playerController.SetMovementLocked(false);
            }
        }

        public void CancelAction()
        {
            if (!IsBusy)
                return;

            StopAllCoroutines();
            // The Animator can lose its controller during a script reload or scene shutdown.
            if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            {
                animator.ResetTrigger("Sniff");
                animator.ResetTrigger("LayDown");
                animator.ResetTrigger("GetUp");
                animator.Play("FoxIdle_60");
            }

            EndAction();
        }

        private void OnDisable()
        {
            if (playingPounce && animator != null && animator.isActiveAndEnabled)
                animator.Play("Base Layer." + IdleState, 0, 0f);
            playingPounce = false;
            CancelAction();
        }
    }
}
