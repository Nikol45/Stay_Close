using System.Collections;
using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Den;
using StayClose.Game.Hunter;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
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
        private const float TheftDepartureDistance = 6f;
        private const float EveningDuration = 120f;
        private const float EveningDarkness = 0.7f;
        private const float StormBuildUpDelay = 2f;
        private const float StormBuildUpDuration = 14f;
        private static readonly Vector3 TheftArrival = new Vector3(112.5f, 30.7f, 84.3f);
        internal const string ReturnToDen = "Week4_ReturnToDen";
        internal const string Shelter = "Week4_Shelter";
        private const string FindGorge = "Week4_ReachGorge";
        internal const string CrossLog = "Week4_CrossLog";

        [Tooltip("Thunder that strikes the tree at the ravine.")]
        [SerializeField] private AudioClip thunderStrike;
        [SerializeField] private AudioClip treeFall;

        private StoryController story;
        private DenController den;
        private GameController game;
        private GameInput input;
        private PlayerController mother;
        private PlayerStats motherStats;
        private GameHUD hud;
        private PlayerInventory inventory;
        private PlayerScent scent;
        private CubController cub;
        private BridgeSequence bridge;
        private NightLighting lighting;
        private HunterController hunter;
        private Coroutine strike;
        private AudioSource thunderAudio, treeFallAudio;
        private float stormTime;
        private float eveningTime;
        private bool cubJoined;
        private Coroutine approach;
        private bool arrivalMovementLocked;
        private bool approachUnavailable;
        private bool theftTravel;
        private Vector3? theftDeparture;
        private uint theftDepartureTeleportVersion;

        private bool IsFinalWeek => story != null && story.CurrentWeek == WeekProgression.WeekCount;
        private bool IsNight => story != null && story.IsEventCompleted(Sheltered);
        internal bool CanShelter => IsFinalWeek && HunterLoot.IsFullyStolen(story) && !IsNight;

        internal bool IsUnderway => isActiveAndEnabled && IsFinalWeek && (CanShelter || IsNight);

        private bool NeedsRavineApproach => IsNight && !story.IsEventCompleted(ApproachedLog) && !story.IsEventCompleted(ReachedGorge);
        private bool IsMotherAlive => motherStats != null && motherStats.IsAlive() && motherStats.GetHealth() > 0f;

        private bool CanTravelInStorm => IsFinalWeek && IsNight && !den.IsSleeping && IsMotherAlive && !game.HasFailed
            && !game.IsTraversalActive;

        private bool CanReturnFromTheft => CanShelter && !den.IsSleeping && IsMotherAlive && !game.HasFailed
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
            motherStats = inventory.GetComponent<PlayerStats>();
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
            StopStrike();
        }

        private void Update()
        {
            bool failed = (game != null && game.HasFailed) || !IsMotherAlive;
            if (!IsFinalWeek || failed)
            {
                theftDeparture = null;
                // The death screen already owns the fade once a fox dies.
                CancelApproach(clearFade: !failed);
                StopStrike();
                return;
            }

            if (story.IsEventCompleted(HunterLoot.FirstPortionEventId))
            {
                eveningTime = Mathf.Min(EveningDuration, eveningTime + Time.deltaTime);
                ApplyEvening();
            }

            if (CanShelter)
            {
                stormTime = Mathf.Min(StormBuildUpDelay + StormBuildUpDuration, stormTime + Time.deltaTime);
                ApplyBuildingStorm();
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
            // a cub that came along arrives right behind the mother
            Pose? cubArrival = IsCubAlong
                ? new Pose(arrival.position - arrival.rotation * Vector3.forward * 1.2f, arrival.rotation) : null;
            approach = StartCoroutine(Travel(arrival, cubArrival, ReturnedFromTheft));
        }

        // the cub follows the mother and is not left far behind
        internal bool IsCubAlong => cub != null && cub.IsFollowing && mother != null
            && Vector3.Distance(cub.transform.position, mother.transform.position) < 30f;

        private bool CanDepartForLog()
        {
            if (approachUnavailable || hud == null || mother == null || cub == null || input == null
                || !input.GameplayEnabled || !mother.IsGrounded || mother.IsMovementLocked || mother.IsPouncing()
                || !NeedsRavineApproach)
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
                // the cub is moved first, in the same frame, so both foxes appear together
                if (cubArrival.HasValue && cub != null)
                {
                    Pose arrival = cubArrival.Value;
                    if (theftTravel) cub.PlaceOnGround(arrival.position, arrival.rotation);
                    else cub.PlaceAt(arrival.position, arrival.rotation);
                }
                mother.Teleport(motherArrival.position, motherArrival.rotation);
                if (cubArrival.HasValue && cub != null)
                {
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

        private void CancelApproach(bool clearFade = true)
        {
            if (approach == null) return;
            StopCoroutine(approach);
            approach = null;
            theftTravel = false;
            ReleaseArrivalMovement();
            if (clearFade && hud != null) hud.ClearFade();
        }

        private void ApplyEvening() =>
            lighting.SetEvening(EveningDarkness * Mathf.SmoothStep(0f, 1f, eveningTime / EveningDuration));

        private void ApplyBuildingStorm() =>
            lighting.SetStorm(Mathf.SmoothStep(0f, 1f, (stormTime - StormBuildUpDelay) / StormBuildUpDuration), false);

        internal StormSaveData CaptureState() => new StormSaveData { eveningTime = eveningTime, stormTime = stormTime };

        internal void RestoreState(StormSaveData data)
        {
            CancelApproach(clearFade: false);
            StopStrike();
            theftDeparture = null;
            theftTravel = cubJoined = approachUnavailable = false;
            eveningTime = Mathf.Clamp(data?.eveningTime ?? 0f, 0f, EveningDuration);
            stormTime = Mathf.Clamp(data?.stormTime ?? 0f, 0f, StormBuildUpDelay + StormBuildUpDuration);
            if (lighting == null) return;

            lighting.ResetTransientLighting();
            ApplyEvening();
            if (CanShelter) ApplyBuildingStorm();
        }

        internal void BeginShelterStorm() => lighting.SetStorm(1f, false);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        string IDebugStoryTravel.RunDebugStoryPhase(string phase, WeekProgression weeks, GameClock clock, out bool started)
        {
            started = false;
            return phase switch
            {
                "cabin" => DebugStartTheft(weeks, clock, true, out started),
                "steal" => DebugStartTheft(weeks, clock, false, out started),
                "storm" => DebugWakeAfterTheft(weeks, clock, out started),
                "start" => DebugArriveAtRavine(weeks, clock, null, out started),
                "mid" => DebugArriveAtRavine(weeks, clock, RavineCheckpoint.Midpoint, out started),
                "jump" => DebugArriveAtRavine(weeks, clock, RavineCheckpoint.Takeoff, out started),
                _ => "Neznáma časť príbehu."
            };
        }

        // Every ravine phase starts like the real arrival: week 4, 22:00, storm night and the cub at the mother.
        // A crossing phase then resumes the log the same way as a loaded ravine checkpoint.
        private string DebugArriveAtRavine(WeekProgression weeks, GameClock clock, RavineCheckpoint? crossing, out bool started)
        {
            started = false;
            if (!isActiveAndEnabled || story == null || bridge == null || bridge.TrailEntry == null
                || game == null || den == null || mother == null || cub == null || weeks == null || clock == null)
                return "Príchod k rokline je dostupný v MainWorld.";
            if (game.HasFailed || den.IsSleeping || !IsMotherAlive || !cub.GetStats().IsAlive()
                || (mother.IsMovementLocked && !bridge.IsActive && !arrivalMovementLocked))
                return "Príchod k rokline spusti s oboma líškami nažive a mimo spánku.";
            if (!TryPrepareArrival(out Pose motherArrival, out Pose cubArrival))
                return "Na brehu chýba podklad pre obe líšky.";
            if (!IsFinalWeek && !weeks.DebugSetWeek(WeekProgression.WeekCount))
                return "V tejto scéne nie je nastavený 4. týždeň.";

            CancelApproach();
            bridge.ResetCrossing(restoreEntryStats: true);
            var progress = story.CaptureState();
            progress.completedEvents.Remove(ReachedGorge);
            progress.completedEvents.AddRange(new[] { HunterLoot.FirstPortionEventId, HunterLoot.StolenEventId,
                ReturnedFromTheft, Sheltered, ApproachedLog });
            progress.completedObjectives.RemoveAll(id => id is FindGorge or CrossLog);
            progress.completedObjectives.AddRange(new[] { HunterLoot.StealObjectiveId, ReturnToDen, Shelter });
            clock.SetTimeOfDay(22f);
            story.RestoreState(progress, onRavine: crossing.HasValue);

            cub.DebugStage = null;
            cub.RefreshGrowth();
            cub.RestoreState(new CubMovementSaveData
            {
                position = cubArrival.position,
                rotation = cubArrival.rotation,
                followMode = CubFollowSaveMode.Following
            });
            mother.Teleport(motherArrival.position, motherArrival.rotation);
            cubJoined = cub.IsFollowing;
            Physics.SyncTransforms();
            if (Camera.main != null && Camera.main.TryGetComponent(out PlayerCamera camera))
                camera.RefreshAfterRestore();

            if (crossing.HasValue && !bridge.DebugStartPhase(crossing.Value))
                return "Prechod po kmeni sa nepodarilo spustiť.";
            started = true;
            return crossing switch
            {
                RavineCheckpoint.Midpoint => "4. týždeň, 22:00. Obe líšky sú v strede kmeňa.",
                RavineCheckpoint.Takeoff => "4. týždeň, 22:00. Matka je pri odraze na konci kmeňa.",
                _ => "4. týždeň, 22:00. Obe líšky sú na brehu pred kmeňom."
            };
        }

        internal string DebugStartTheft(WeekProgression weeks, GameClock clock, bool atCabin, out bool started)
        {
            started = false;
            if (!isActiveAndEnabled || story == null || weeks == null || clock == null)
                return "Krádež mäsa je dostupná v MainWorld.";
            if (game.HasFailed || den.IsSleeping || game.IsTraversalActive
                || !inventory.TryGetComponent(out PlayerController mother) || mother.IsMovementLocked)
                return "Krádež spusti, keď sa matka môže voľne pohybovať.";

            var loot = FindFirstObjectByType<HunterLoot>();
            if (loot == null || !loot.DebugTryGetApproach(out Vector3 position, out Quaternion rotation))
                return "Pri visiacom mäse chýba bezpečný bod.";
            if (atCabin && !TryFindCabinApproach(loot.transform.position, out position, out rotation))
                return "Na ceste ku chatke chýba bezpečný bod.";
            if (!weeks.DebugSetWeek(WeekProgression.WeekCount)) return "V tejto scéne nie je nastavený 4. týždeň.";

            var progress = story.CaptureState();
            progress.completedEvents.RemoveAll(id => id is HunterLoot.FirstPortionEventId or HunterLoot.StolenEventId
                or HunterLoot.MotherAtePortionEventId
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
            return atCabin ? "4. týždeň. Matka prichádza ku chatke, mäso visí pred ňou."
                : "4. týždeň. Ukradni poľovníkov úlovok.";
        }

        // A point on the way from the den, some meters before the loot, facing it.
        private bool TryFindCabinApproach(Vector3 loot, out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            Vector3 toDen = Vector3.ProjectOnPlane(den.EntrancePosition - loot, Vector3.up).normalized;
            if (toDen == Vector3.zero) return false;

            foreach (float distance in new[] { 20f, 15f, 10f })
            {
                if (!SpawnPoint.TryFindNavMeshPosition(loot + toDen * distance, out position)) continue;
                Vector3 facing = Vector3.ProjectOnPlane(loot - position, Vector3.up);
                if (facing.sqrMagnitude < 1f) continue;
                rotation = Quaternion.LookRotation(facing);
                return true;
            }
            return false;
        }

        internal string DebugWakeAfterTheft(WeekProgression weeks, GameClock clock, out bool started)
        {
            started = false;
            if (!isActiveAndEnabled || story == null || game == null || den == null || inventory == null)
                return "Búrka nemá všetky prepojenia scény. Spusti MainWorld.";
            if (weeks == null || clock == null)
                return "V scéne chýba postup týždňov alebo herné hodiny.";
            if (den.CheckpointWakePose == null)
                return "Pri brlohu chýba bod zobudenia. Spusti MainWorld.";
            if (game.HasFailed || den.IsSleeping || game.IsTraversalActive)
                return "Búrku spusti počas bežného pohybu, mimo spánku a prechodu po kmeni.";
            if (!inventory.TryGetComponent(out PlayerController mother) || mother.IsMovementLocked)
                return "Búrka potrebuje matku s voľným pohybom.";
            if (!IsFinalWeek && !weeks.DebugSetWeek(WeekProgression.WeekCount))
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
            StrikeRavineTree();
            started = true;
            return "4. týždeň, 22:00. Nájdi spadnutý strom.";
        }
#endif

        internal void WakeDuringStorm()
        {
            story.CompleteObjective(ReturnToDen);
            story.TryCompleteEvent(Sheltered);
            story.CompleteObjective(Shelter);
        }

        // Called after the mother wakes up in the storm night: lightning, thunder and the falling tree.
        internal void StrikeRavineTree()
        {
            if (!IsFinalWeek || !NeedsRavineApproach) return;
            StopStrike();
            strike = StartCoroutine(Strike());
        }

        private IEnumerator Strike()
        {
            // The ravine is too far to hear, so the sound comes from its direction 40 m away.
            Vector3 listener = Camera.main != null ? Camera.main.transform.position : mother.transform.position;
            Vector3 ravine = bridge != null && bridge.TrailEntry != null ? bridge.TrailEntry.position : listener + Vector3.forward;
            Vector3 direction = Vector3.ProjectOnPlane(ravine - listener, Vector3.up).normalized;
            Vector3 source = listener + direction * 40f;
            lighting.FlashLightning(direction);
            yield return new WaitForSeconds(0.25f);
            thunderAudio = AudioController.PlayAt(thunderStrike, source + Vector3.up * 10f, 1f, 400f, 1f, 45f);
            // the tree starts falling one second before the thunder ends
            yield return new WaitForSeconds(thunderStrike != null ? Mathf.Max(0f, thunderStrike.length - 1f) : 0f);
            treeFallAudio = AudioController.PlayAt(treeFall, source, 1f, 400f, 1f, 45f);
            strike = null;
        }

        private void StopStrike()
        {
            if (strike != null) StopCoroutine(strike);
            strike = null;
            if (thunderAudio != null) thunderAudio.Stop();
            if (treeFallAudio != null) treeFallAudio.Stop();
            thunderAudio = treeFallAudio = null;
        }

        private void RefreshAccess()
        {
            cubJoined = false;
            bool night = IsNight;
            if (!IsFinalWeek || !story.IsEventCompleted(HunterLoot.FirstPortionEventId))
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
                StopStrike();
            }
        }

        internal static void RestoreRavineProgress(HashSet<string> events, HashSet<string> objectives)
        {
            events.UnionWith(new[] { HunterLoot.FirstPortionEventId, HunterLoot.StolenEventId, Sheltered, ApproachedLog, ReachedGorge });
            objectives.UnionWith(new[] { HunterLoot.StealObjectiveId, ReturnToDen, Shelter, FindGorge });
        }
    }
}
