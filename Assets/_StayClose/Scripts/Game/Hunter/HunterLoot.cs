using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Presentation;
using StayClose.Game.Data;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
using StayClose.Game.Save;
using StayClose.Game.Story;
using StayClose.Game.World;

namespace StayClose.Game.Hunter
{
    [DisallowMultipleComponent]
    public class HunterLoot : Interactable
    {
        public const string StolenEventId = "HunterLootStolen";
        internal const string FirstPortionEventId = "HunterLootFirstPortionStolen";
        internal const string StealObjectiveId = "Week4_StealLoot";
        internal const int TheftWeek = 4;
        internal const float StealReach = 2f;
        // The mother may eat only one of the two stolen portions, the other one belongs to the cub.
        internal const string MotherAtePortionEventId = "HunterLootMotherAtePortion";
        private const string PortionItemId = "LargePreyPortion";

        internal static bool IsPortion(ItemData food) => food != null && food.Id == PortionItemId;

        internal static bool MotherAtePortion(StoryController story) =>
            story != null && story.IsEventCompleted(MotherAtePortionEventId);

        internal static string GetMotherEatRefusal(StoryController story, ItemData food) =>
            IsPortion(food) && MotherAtePortion(story) ? "Túto porciu mäsa nechaj mláďaťu." : null;

        internal static void ReportMotherAte(StoryController story, ItemData food)
        {
            if (IsPortion(food) && story != null) story.TryCompleteEvent(MotherAtePortionEventId);
        }
        private static readonly List<HunterLoot> activeLoot = new();
        private readonly List<WorldItem> fallenPortions = new();
        internal static IReadOnlyList<HunterLoot> ActiveLoot => activeLoot;

        [SerializeField, Min(1)] private int hangingFromWeek = TheftWeek;
        [SerializeField] private ItemData lootItem;
        [SerializeField, Range(1, 2)] private int portions = 2;
        [SerializeField] private string objectiveId = StealObjectiveId;
        [SerializeField, TextArea] private string stolenSubtitle = "Les je už prázdny. Je čas vrátiť sa do brloha.";
        [SerializeField] private GameObject hangingModel;
        [Tooltip("Upper piece tied to the rope. It falls as the last portion.")]
        [SerializeField] private Transform topPortion;
        [Tooltip("Lower piece hanging on the upper one. It falls as the first portion.")]
        [SerializeField] private Transform bottomPortion;
        [Tooltip("Sideways distance between the two fallen portions on the ground.")]
        [SerializeField, HideInInspector, Min(0f)] private float landingSpread = 0.35f;
        [SerializeField] private CapsuleCollider carcassCollider;
        [SerializeField, Min(0.1f)] private float pullDuration = 12f;
        [Tooltip("Seconds of pulling lost per second while the fox is not pulling.")]
        [SerializeField, HideInInspector, Min(0f)] private float progressLoss = 0.175f;
        [SerializeField, HideInInspector, Min(0f)] private float secondPortionProgressLoss = 0.245f;
        [Tooltip("Time to let go of the loot after the hunter wakes up.")]
        [SerializeField, HideInInspector, Min(0f)] private float releaseTolerance = 0.25f;

        private StoryController story;
        private WorldController world;
        private SaveManager saves;
        private HunterController hunter;
        private PlayerInteraction puller;
        private float pullProgress;
        private float watchedPullTime;
        private bool alertedDuringPull;
        private bool waitForRelease;
        // An earlier chase makes the first portion fall quietly, and a checkpoint restores that flag.
        private bool huntedDuringTheft;
        private bool nearEndSaved;
        private const float FirstPortionCheckpointShare = 0.99f;

        internal static bool IsBeingPulled => activeLoot.Exists(loot => loot.puller != null);

        internal static bool IsTheftUnderway => activeLoot.Exists(loot => loot.ShowsProgress);

        // a broken off portion still lies on the ground below the cabin
        internal static bool IsLootOnGround => activeLoot.Exists(loot =>
            loot.fallenPortions.Exists(piece => piece != null && piece.isActiveAndEnabled));

        internal static bool IsFullyStolen(StoryController story) => story.IsEventCompleted(StolenEventId);

        internal static bool IsPartlyStolen(StoryController story) =>
            story.IsEventCompleted(FirstPortionEventId) && !IsFullyStolen(story);

        private int RemainingPortions => story.IsEventCompleted(StolenEventId) ? 0
            : portions - (story.IsEventCompleted(FirstPortionEventId) ? 1 : 0);
        private bool IsHanging => story != null && story.CurrentWeek >= hangingFromWeek
            && RemainingPortions > 0;
        internal float PullProgress => pullProgress;
        internal bool HuntedDuringTheft => huntedDuringTheft;
        private bool StealsFirstPortion => IsHanging && CurrentPortion == 1;
        internal float PullShare => Mathf.Clamp01(pullProgress / pullDuration);
        internal bool ShowsProgress => IsHanging && (puller != null || pullProgress > 0f);
        internal bool CanShowPullMeter => IsHanging && isActiveAndEnabled;
        internal string HunterStatus => !IsHunterSleeping ? "Poľovník nechrápe a počuje ťa"
            : IsHunterAboutToWake
            ? "Poľovník prestáva chrápať" : "Poľovník chrápe a nepočuje ťa";

        private int CurrentPortion => portions - RemainingPortions + 1;

        private bool IsHunterSleeping => hunter == null || hunter.IsSleeping;

        internal bool IsHunterAboutToWake => hunter != null && hunter.IsSleeping && !hunter.IsSnoring;

        internal CapsuleCollider CarcassCollider => carcassCollider;

        internal bool DebugTryGetApproach(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (carcassCollider == null) return false;

            Transform carcass = carcassCollider.transform;
            Vector3 target = carcass.TransformPoint(carcassCollider.center);
            var directions = new[] { -transform.forward, transform.right, -transform.right, transform.forward };
            foreach (Vector3 direction in directions)
            {
                Vector3 point = target + Vector3.ProjectOnPlane(direction, Vector3.up).normalized * 1.6f;
                if (!SpawnPoint.TryFindNavMeshPosition(point, out Vector3 ground)) continue;
                Vector3 facing = Vector3.ProjectOnPlane(target - ground, Vector3.up);
                if (facing.sqrMagnitude < 0.64f || facing.sqrMagnitude > StealReach * StealReach) continue;
                position = ground;
                rotation = Quaternion.LookRotation(facing);
                return true;
            }
            return false;
        }

        private void OnEnable() => activeLoot.Add(this);

        private void OnDisable()
        {
            activeLoot.Remove(this);
            StopPulling();
        }

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out world);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saves, false);
            hunter = HunterController.Find(this);

            if (story != null)
                story.ProgressChanged += RefreshModel;

            RefreshModel();
        }

        private void OnDestroy()
        {
            if (story != null)
                story.ProgressChanged -= RefreshModel;
        }

        public override bool CanInteract(PlayerInteraction player) => IsHanging && world != null && lootItem != null;

        public override string GetPrompt(PlayerInteraction player)
        {
            if (!IsHanging)
                return string.Empty;
            if (waitForRelease)
                return "[E] Pusť a podrž znova.";

            return $"[E] Podrž na krádež porcie {CurrentPortion}/{portions}";
        }

        public override void Interact(PlayerInteraction player)
        {
            if (waitForRelease || !CanInteract(player))
                return;

            bool starting = puller == null && pullProgress <= 0f && CurrentPortion == 1;
            if (puller == null) AudioController.Instance?.StartMeatTear();
            puller = player;
            if (starting)
                SaveProgress();
        }

        // after loading a theft checkpoint the hunter always sleeps
        private void SaveProgress()
        {
            if (saves != null)
                saves.CreateCheckpointOutsideDen(hunterAsleep: true);
        }

        private void Update()
        {
            if (!GameInput.IsInteractHeld())
                waitForRelease = false;
            if (StealsFirstPortion && pullProgress > 0f && hunter != null && hunter.IsChasing)
                huntedDuringTheft = true;
            if (puller == null)
            {
                if (pullProgress > 0f)
                    LoseProgress();
                return;
            }

            if (!GameInput.IsInteractHeld() || puller.GetTarget() != this || !CanInteract(puller))
            {
                StopPulling();
                return;
            }

            watchedPullTime = IsHunterSleeping ? 0f : watchedPullTime + Time.deltaTime;
            if (watchedPullTime > releaseTolerance && !alertedDuringPull)
            {
                alertedDuringPull = true;
                hunter.InvestigateLoot(transform.position);
            }

            pullProgress += Time.deltaTime;
            if (pullProgress >= pullDuration)
            {
                TakePortion();
                return;
            }

            bool nearEnd = pullProgress >= pullDuration * FirstPortionCheckpointShare;
            if (StealsFirstPortion && nearEnd && !nearEndSaved)
            {
                nearEndSaved = true;
                SaveProgress();
            }
            else if (!nearEnd)
            {
                nearEndSaved = false;
            }
        }

        private void LoseProgress()
        {
            float loss = IsPartlyStolen(story) ? secondPortionProgressLoss : progressLoss;
            pullProgress = Mathf.Max(0f, pullProgress - loss * Time.deltaTime);
        }

        private void StopPulling()
        {
            if (puller != null) AudioController.Instance?.StopMeatTear();
            puller = null;
            watchedPullTime = 0f;
            alertedDuringPull = false;
        }

        internal void RestorePullProgress(float progress)
        {
            StopPulling();
            waitForRelease = GameInput.IsInteractHeld();
            pullProgress = WorldController.Finite(progress) ? Mathf.Clamp(progress, 0f, pullDuration) : 0f;
            nearEndSaved = pullProgress >= pullDuration * FirstPortionCheckpointShare;
        }

        internal void RestoreTheftState(float progress, bool hunted)
        {
            huntedDuringTheft = hunted;
            RestorePullProgress(progress);
        }

        // A debug restart clears the earlier attempt, so the first portion falls loudly again.
        internal void DebugResetTheft()
        {
            foreach (WorldItem piece in fallenPortions)
            {
                if (piece != null)
                    Destroy(piece.gameObject);
            }
            fallenPortions.Clear();
            RestoreTheftState(0f, false);
        }

        // Each portion breaks off and falls to the ground as a pickup.
        private void TakePortion()
        {
            StopPulling();
            waitForRelease = true;

            var item = new ItemInstance(lootItem);
            if (!world.TrySpawnLoot(item, transform, out WorldItem fallen))
                return;
            fallenPortions.Add(fallen);
            bool firstPortion = RemainingPortions > 1;
            bool loud = firstPortion && !huntedDuringTheft;
            DropFromRope(fallen, firstPortion ? bottomPortion : topPortion, loud ? OnLoudPortionLanded : null);

            pullProgress = 0f;
            nearEndSaved = false;
            if (firstPortion)
            {
                story.TryCompleteEvent(FirstPortionEventId, loud
                    ? "Korisť sa zlomila a polovica s buchotom spadla na zem. Poľovník sa zobudil, uteč!"
                    : "Korisť sa zlomila a polovica potichu spadla na zem. Zober ju.");
                return;
            }

            // the second half falls quietly and the hunter keeps sleeping
            story.TryCompleteEvent(StolenEventId, stolenSubtitle);
            story.CompleteObjective(objectiveId);
            SaveProgress();
        }

        private void OnLoudPortionLanded(Vector3 position)
        {
            AudioController.Instance?.PlayLootFall(position);
            if (hunter != null)
                hunter.WakeToChase();
        }

        // The pickup starts where the hanging piece was and falls to its place on the ground.
        private void DropFromRope(WorldItem fallen, Transform piece, System.Action<Vector3> onLanding)
        {
            MeshFilter hanging = piece != null ? piece.GetComponentInChildren<MeshFilter>() : null;
            MeshFilter model = FindSameMesh(fallen, hanging);
            if (model == null)
            {
                onLanding?.Invoke(fallen.transform.position);
                return;
            }

            // the bottom piece lands to one side, the top piece to the other
            Transform loot = fallen.transform;
            float side = piece == bottomPortion ? 0.5f : -0.5f;
            loot.SetPositionAndRotation(loot.position + transform.right * side * landingSpread,
                Quaternion.AngleAxis(Random.Range(0f, 360f), loot.up) * loot.rotation);

            Quaternion modelRotation = Quaternion.Inverse(loot.rotation) * model.transform.rotation;
            Vector3 modelOffset = Quaternion.Inverse(loot.rotation) * (model.transform.position - loot.position);
            Quaternion startRotation = hanging.transform.rotation * Quaternion.Inverse(modelRotation);
            fallen.PlayFallFrom(hanging.transform.position - startRotation * modelOffset, startRotation, onLanding);
        }

        private static MeshFilter FindSameMesh(WorldItem item, MeshFilter hanging)
        {
            if (hanging == null)
                return null;
            foreach (MeshFilter filter in item.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == hanging.sharedMesh)
                    return filter;
            }
            return null;
        }

        // Before the theft week nothing hangs. The pieces disappear one by one and the empty rope stays.
        private void RefreshModel()
        {
            bool shown = story != null && story.CurrentWeek >= hangingFromWeek;
            int remaining = story != null ? RemainingPortions : portions;
            if (hangingModel != null)
                hangingModel.SetActive(shown);
            if (topPortion != null)
                topPortion.gameObject.SetActive(remaining >= 1);
            if (bottomPortion != null)
                bottomPortion.gameObject.SetActive(remaining >= 2);
            FitCarcassCollider(shown && remaining > 0);
        }

        // the grab area covers only the pieces that still hang
        private void FitCarcassCollider(bool hanging)
        {
            if (carcassCollider == null)
                return;
            carcassCollider.enabled = hanging;
            if (!hanging || topPortion == null)
                return;

            Renderer[] pieces = topPortion.GetComponentsInChildren<Renderer>();
            if (pieces.Length == 0)
                return;
            Bounds bounds = pieces[0].bounds;
            foreach (Renderer piece in pieces)
                bounds.Encapsulate(piece.bounds);

            Transform area = carcassCollider.transform;
            Vector3 size = area.InverseTransformVector(bounds.size);
            float radius = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.z)) * 0.5f;
            carcassCollider.center = area.InverseTransformPoint(bounds.center);
            carcassCollider.radius = radius;
            carcassCollider.height = Mathf.Max(Mathf.Abs(size.y), radius * 2f);
        }
    }
}
