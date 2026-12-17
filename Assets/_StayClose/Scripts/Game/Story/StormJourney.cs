using System.Collections;
using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Den;
using StayClose.Game.Hunter;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using StayClose.Game.UI;
using StayClose.Game.World;
using UnityEngine;

namespace StayClose.Game.Story
{
    [DisallowMultipleComponent, RequireComponent(typeof(NightLighting))]
    public class StormJourney : MonoBehaviour
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        , IDebugStoryTravel
#endif
    {
        private const string Sheltered = "StormNight";
        private const string ReachedGorge = "GorgeCrossing";
        private const string ApproachedLog = "StormApproachedLog";
        private const string ReturnedFromTheft = "HunterLootReturnTravel";
        private const float StormDepartureDistance = 10f;
        private const float TheftDepartureDistance = 10f;
        private const float EveningDuration = 120f;
        private const float EveningDarkness = 0.7f;
        private static readonly Vector3 TheftArrival = new Vector3(112.5f, 30.7f, 84.3f);
        internal const string ReturnToDen = "Day10_ReturnToDen";
        internal const string Shelter = "Day10_Shelter";
        private const string FindGorge = "Day10_ReachGorge";
        internal const string CrossLog = "Day10_CrossLog";

        [SerializeField] private AudioClip treeFall;

        private StoryController story;
        private DenController den;
        private GameController game;
        private GameInput input;
        private PlayerController mother;
        private GameHUD hud;
        private PlayerInventory inventory;
        private PlayerScent scent;
        private CubController cub;
        private BridgeSequence bridge;
        private NightLighting lighting;
        private HunterController hunter;
        private AudioSource treeAudio;
        private float stormTime;
        private float eveningTime;
        private bool cubJoined;
        private Coroutine approach;
        private bool arrivalMovementLocked;
        private bool approachUnavailable;
        private bool theftTravel;
        private Vector3? theftDeparture;
        private uint theftDepartureTeleportVersion;

        private bool IsFinalDay => story != null && story.CurrentDay == 10;
        private bool IsNight => story != null && story.IsEventCompleted(Sheltered);
        internal bool CanShelter => IsFinalDay && HunterLoot.IsFullyStolen(story) && !IsNight;

        internal bool IsUnderway => isActiveAndEnabled && IsFinalDay && (CanShelter || IsNight);

        private bool CanTravelInStorm => IsFinalDay && IsNight && !den.IsSleeping && !game.HasFailed
            && !game.IsTraversalActive;

        private bool CanReturnFromTheft => CanShelter && !den.IsSleeping && !game.HasFailed
            && !game.IsTraversalActive && hunter != null
            && story.IsEventCompleted(HunterLoot.FirstPortionEventId)
            && story.IsEventCompleted(HunterLoot.StolenEventId)
            && !story.IsEventCompleted(ReturnedFromTheft);

        private void Start()
        {
            bridge = FindFirstObjectByType<BridgeSequence>();
            lighting = GetComponent<NightLighting>();
            if (bridge == null || bridge.TrailEntry == null
                || !SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story)
                || !SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den)
                || !SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out game)
                || !SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out inventory))
            {
                enabled = false;
                return;
            }

            scent = inventory.GetComponent<PlayerScent>();
            mother = inventory.GetComponent<PlayerController>();
            input = game.GetComponent<GameInput>();
            hud = FindFirstObjectByType<GameHUD>();
            hunter = FindFirstObjectByType<HunterController>();
            if (scent != null) scent.Storm = this;
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cub, false);
            story.ProgressChanged += RefreshAccess;
            RefreshAccess();
        }

        private void OnDestroy()
        {
            if (story != null) story.ProgressChanged -= RefreshAccess;
            if (scent != null && scent.Storm == this) scent.Storm = null;
        }

        private void OnDisable()
        {
            theftDeparture = null;
            CancelApproach();
        }

        private void Update()
        {
            if (!IsFinalDay || game.HasFailed)
            {
                theftDeparture = null;
                CancelApproach();
                return;
            }

            if (story.IsEventCompleted(HunterLoot.FirstPortionEventId))
            {
                eveningTime += Time.deltaTime;
                lighting.SetEvening(EveningDarkness * Mathf.SmoothStep(0f, 1f, eveningTime / EveningDuration));
            }

            if (CanShelter)
            {
                stormTime += Time.deltaTime;
                lighting.SetStorm(Mathf.SmoothStep(0f, 1f, (stormTime - 2f) / 14f), false);
                if (den.IsPlayerInside())
                    story.CompleteObjective(ReturnToDen);
            }

            if (!CanTravelInStorm) return;

            if (!cubJoined && cub != null)
            {
                cub.StartFollowing();
                cubJoined = cub.IsFollowing;
            }

            if (approach == null && CanDepartForLog()
                && TryPrepareArrival(out Pose motherArrival, out Pose cubArrival))
                approach = StartCoroutine(Travel(motherArrival, cubArrival, ApproachedLog));

        }

        private void LateUpdate()
        {
            if (!CanReturnFromTheft || mother == null || hud == null || input == null || hunter.ShowsDetection)
            {
                theftDeparture = null;
                return;
            }
            if (approach != null || !input.GameplayEnabled) return;

            if (!theftDeparture.HasValue || theftDepartureTeleportVersion != mother.TeleportVersion)
            {
                theftDeparture = mother.transform.position;
                theftDepartureTeleportVersion = mother.TeleportVersion;
                return;
            }

            if (!mother.IsGrounded || mother.IsMovementLocked || mother.IsPouncing()
                || !HasDeparted(theftDeparture.Value, TheftDepartureDistance)) return;

            theftTravel = true;
            var arrival = new Pose(TheftArrival, Quaternion.Euler(0f, 190f, 0f));
            approach = StartCoroutine(Travel(arrival, null, ReturnedFromTheft));
        }

        private bool CanDepartForLog()
        {
            if (approachUnavailable || hud == null || mother == null || cub == null || input == null
                || !input.GameplayEnabled || !mother.IsGrounded || mother.IsMovementLocked || mother.IsPouncing()
                || story.IsEventCompleted(ApproachedLog) || story.IsEventCompleted(ReachedGorge))
                return false;

            return HasDeparted(den.EntrancePosition, StormDepartureDistance);
        }

        private bool HasDeparted(Vector3 origin, float distance)
        {
            Vector3 offset = Vector3.ProjectOnPlane(mother.transform.position - origin, Vector3.up);
            return offset.sqrMagnitude >= distance * distance;
        }

        private IEnumerator Travel(Pose motherArrival, Pose? cubArrival, string arrivalEvent)
        {
            yield return hud.FadeOut(0.8f);
            bool canArrive = theftTravel
                ? CanReturnFromTheft && theftDeparture.HasValue && !hunter.ShowsDetection
                    && theftDepartureTeleportVersion == mother.TeleportVersion
                : CanTravelInStorm;
            if (canArrive && input.GameplayEnabled && !mother.IsMovementLocked)
            {
                mother.SetMovementLocked(true);
                arrivalMovementLocked = true;
                mother.Teleport(motherArrival.position, motherArrival.rotation);
                if (cubArrival.HasValue && cub != null)
                {
                    Pose arrival = cubArrival.Value;
                    cub.PlaceAt(arrival.position, arrival.rotation);
                    cub.StartFollowing();
                    cubJoined = cub.IsFollowing;
                }
                Physics.SyncTransforms();
                if (Camera.main != null && Camera.main.TryGetComponent(out PlayerCamera camera))
                    camera.RefreshAfterRestore();
                story.TryCompleteEvent(arrivalEvent);
            }

            yield return hud.FadeIn(0.65f);
            ReleaseArrivalMovement();
            approach = null;
            theftTravel = false;
        }

        private bool TryPrepareArrival(out Pose motherArrival, out Pose cubArrival)
        {
            motherArrival = cubArrival = default;
            Vector3 point = bridge.StormArrivalPoint;
            Vector3 heading = Vector3.ProjectOnPlane(bridge.TrailEntry.position - point, Vector3.up).normalized;
            Vector3 cubPoint = point - heading * 1.2f - Vector3.Cross(Vector3.up, heading) * 0.5f;
            if (point == Vector3.zero || heading == Vector3.zero
                || !bridge.TryGetStormGround(point, out RaycastHit ground)
                || !bridge.TryGetStormGround(cubPoint, out RaycastHit cubGround))
            {
                approachUnavailable = true;
                Debug.LogWarning("Príchod po stmavnutí potrebuje bod a podklad pre obe líšky.", bridge);
                return false;
            }

            Quaternion rotation = Quaternion.LookRotation(heading);
            motherArrival = new Pose(ground.point - Vector3.up * mother.GuidedFootOffset, rotation);
            cubArrival = new Pose(cubGround.point + Vector3.up * cub.FeetOffset, rotation);
            return true;
        }

        private void ReleaseArrivalMovement()
        {
            if (!arrivalMovementLocked) return;
            arrivalMovementLocked = false;
            if (mother != null) mother.SetMovementLocked(false);
        }

        private void CancelApproach()
        {
            if (approach == null) return;
            StopCoroutine(approach);
            approach = null;
            theftTravel = false;
            ReleaseArrivalMovement();
            if (hud != null) hud.ClearFade();
        }

        internal void BeginShelterStorm() => lighting.SetStorm(1f, false);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        string IDebugStoryTravel.RunDebugStoryPhase(string phase, DayProgression day, GameClock clock, out bool started) =>
            phase == "steal" ? DebugStartTheft(day, clock, out started) : DebugWakeAfterTheft(day, clock, out started);

        void IDebugStoryTravel.PrepareDebugBridge()
        {
            if (bridge != null) bridge.SetStoryAccess(true, true);
        }

        internal string DebugStartTheft(DayProgression day, GameClock clock, out bool started)
        {
            started = false;
            if (!isActiveAndEnabled || story == null || day == null || clock == null)
                return "Krádež mäsa je dostupná v SharedWorld.";
            if (game.HasFailed || den.IsSleeping || game.IsTraversalActive
                || !inventory.TryGetComponent(out PlayerController mother) || mother.IsMovementLocked)
                return "Krádež spusti, keď sa matka môže voľne pohybovať.";

            var loot = FindFirstObjectByType<HunterLoot>();
            if (loot == null || !loot.DebugTryGetApproach(out Vector3 position, out Quaternion rotation))
                return "Pri visiacom mäse chýba bezpečný bod.";
            if (!day.DebugSetDay(10)) return "V tejto scéne nie je nastavený 4. týždeň.";

            var progress = story.CaptureState();
            progress.completedEvents.RemoveAll(id => id is HunterLoot.FirstPortionEventId or HunterLoot.StolenEventId
                or ReturnedFromTheft or Sheltered or ApproachedLog or ReachedGorge);
            progress.completedObjectives.RemoveAll(id => id is HunterLoot.StealObjectiveId or ReturnToDen
                or Shelter or FindGorge or CrossLog);
            story.RestoreState(progress);
            loot.RestorePullProgress(0f);
            clock.SetTimeOfDay(6f);
            mother.Teleport(position, rotation);
            if (cub != null)
            {
                cub.DebugStage = null;
                cub.ReturnToHome();
            }
            started = true;
            return "4. týždeň. Ukradni poľovníkov úlovok.";
        }

        internal string DebugWakeAfterTheft(DayProgression day, GameClock clock, out bool started)
        {
            started = false;
            if (!isActiveAndEnabled || story == null || game == null || den == null || inventory == null)
                return "Búrka nemá všetky prepojenia scény. Spusti SharedWorld.";
            if (day == null || clock == null)
                return "V scéne chýba postup týždňov alebo herné hodiny.";
            if (den.CheckpointWakePose == null)
                return "Pri brlohu chýba bod zobudenia. Spusti SharedWorld.";
            if (game.HasFailed || den.IsSleeping || game.IsTraversalActive)
                return "Búrku spusti počas bežného pohybu, mimo spánku a prechodu po kmeni.";
            if (!inventory.TryGetComponent(out PlayerController mother) || mother.IsMovementLocked)
                return "Búrka potrebuje matku s voľným pohybom.";
            if (!IsFinalDay && !day.DebugSetDay(10))
                return "V tejto scéne nie je nastavený 4. týždeň.";

            var progress = story.CaptureState();
            CancelApproach();
            approachUnavailable = false;
            progress.completedEvents.Remove(ApproachedLog);
            progress.completedEvents.Remove(ReachedGorge);
            progress.completedObjectives.Remove(FindGorge);
            progress.completedObjectives.Remove(CrossLog);
            if (!HunterLoot.IsFullyStolen(story))
                progress.completedEvents.Add(HunterLoot.StolenEventId);
            if (!progress.completedObjectives.Contains(HunterLoot.StealObjectiveId))
                progress.completedObjectives.Add(HunterLoot.StealObjectiveId);

            Transform wakePose = den.CheckpointWakePose;
            mother.Teleport(wakePose.position, wakePose.rotation);
            if (cub != null)
            {
                cub.DebugStage = null;
                cub.ReturnToHome();
            }
            clock.SetTimeOfDay(22f);
            story.RestoreState(progress);
            WakeDuringStorm();
            started = true;
            return "4. týždeň, 22:00. Nájdi spadnutý strom.";
        }
#endif

        internal void WakeDuringStorm()
        {
            story.CompleteObjective(ReturnToDen);
            story.TryCompleteEvent(Sheltered);
            story.CompleteObjective(Shelter);

            if (treeFall != null)
            {
                if (treeAudio == null)
                {
                    treeAudio = gameObject.AddComponent<AudioSource>();
                    treeAudio.playOnAwake = false;
                    treeAudio.spatialBlend = 0f;
                }
                treeAudio.PlayOneShot(treeFall, 0.7f);
            }
        }

        private void RefreshAccess()
        {
            cubJoined = false;
            bool night = IsNight;
            if (!IsFinalDay || !story.IsEventCompleted(HunterLoot.FirstPortionEventId))
            {
                eveningTime = 0f;
                lighting.SetEvening(0f);
            }
            if (theftTravel ? night : !night) CancelApproach();
            bridge.SetStoryAccess(night, night && story.IsEventCompleted(ReachedGorge));
            if (night)
                lighting.SetStorm(1f, true);
            else if (!CanShelter)
            {
                stormTime = 0f;
                lighting.ClearStorm();
                if (treeAudio != null) treeAudio.Stop();
            }
        }

        internal static void RestoreRavineProgress(HashSet<string> events, HashSet<string> objectives)
        {
            if (!events.Contains(HunterLoot.FirstPortionEventId))
                events.Add(HunterLoot.StolenEventId);
            events.UnionWith(new[] { Sheltered, ReachedGorge });
            objectives.UnionWith(new[] { HunterLoot.StealObjectiveId, ReturnToDen, Shelter, FindGorge });
        }
    }
}
