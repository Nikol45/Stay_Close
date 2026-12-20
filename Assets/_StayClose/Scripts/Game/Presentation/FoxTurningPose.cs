using StayClose.Game.Player;
using UnityEngine;

namespace StayClose.Game.Presentation
{
    [DefaultExecutionOrder(100), DisallowMultipleComponent]
    public sealed class FoxTurningPose : MonoBehaviour
    {
        [SerializeField, HideInInspector, Range(0f, 75f)] private float headLimit = 60f;
        [SerializeField, HideInInspector, Range(0f, 15f)] private float spineLimit = 8f;
        [SerializeField, HideInInspector, Range(0f, 10f)] private float bankLimit = 6f;
        private PlayerController player;
        private ActorAnimation animationState;
        private Transform head, chest, pelvis;
        private Quaternion headPose, chestPose, pelvisPose;
        private bool applied;
        private float headYaw, chestYaw, hipYaw, bank;

        private void Awake()
        {
            player = GetComponent<PlayerController>();
            animationState = GetComponent<ActorAnimation>();
            Animator animator = GetComponentInChildren<Animator>();
            pelvis = animator != null ? animator.transform.Find("FoxRig/RootBone/Pelvis") : null;
            chest = pelvis != null ? pelvis.Find("Chest") : null;
            head = chest != null ? chest.Find("Neck/Head") : null;
        }

        private void Update() => RestorePose();
        private void OnDisable() => RestorePose();

        private void RestorePose()
        {
            if (!applied) return;
            head.localRotation = headPose;
            chest.localRotation = chestPose;
            pelvis.localRotation = pelvisPose;
            applied = false;
        }

        private void LateUpdate()
        {
            if (!player || !head || !chest || !pelvis) return;
            bool active = player.isActiveAndEnabled && !player.IsGuidedMovement && !player.IsJumping
                && !player.IsFlying && !player.IsSwimming && !player.IsPouncing()
                && (animationState == null || !animationState.IsBusy);
            float angle = active ? player.TurnAngle : 0f;
            float velocity = active ? player.TurnVelocity : 0f;
            headYaw = Mathf.Lerp(headYaw, Mathf.Clamp(angle * 0.65f, -headLimit, headLimit), Response(0.12f));
            chestYaw = Mathf.Lerp(chestYaw, Mathf.Clamp(angle * 0.2f, -spineLimit, spineLimit), Response(0.22f));
            hipYaw = Mathf.Lerp(hipYaw, Mathf.Clamp(-velocity * 0.035f, -spineLimit, spineLimit), Response(0.3f));
            bank = Mathf.Lerp(bank, active && player.IsSprinting()
                ? Mathf.Clamp(-velocity * 0.045f, -bankLimit, bankLimit) : 0f, Response(0.2f));
            if (!active) return;

            headPose = head.localRotation;
            chestPose = chest.localRotation;
            pelvisPose = pelvis.localRotation;
            pelvis.rotation = Quaternion.AngleAxis(hipYaw, transform.up) * pelvis.rotation;
            chest.rotation = Quaternion.AngleAxis(chestYaw - hipYaw, transform.up)
                * Quaternion.AngleAxis(bank, transform.forward) * chest.rotation;
            head.rotation = Quaternion.AngleAxis(headYaw - chestYaw, transform.up) * head.rotation;
            applied = true;
        }

        private static float Response(float duration) => 1f - Mathf.Exp(-Time.deltaTime / duration);
    }
}
