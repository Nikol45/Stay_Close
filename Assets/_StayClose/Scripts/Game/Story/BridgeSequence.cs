// Vedie matku po pevnom kmeni a riadi jej rovnovahu aj bocny smyk.
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using StayClose.Game.UI;
using UnityEngine;
using UnityEngine.Serialization;

namespace StayClose.Game.Story
{
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public partial class BridgeSequence : MonoBehaviour
    {
        private const float GreenBalanceLimit = 0.05f;
        private const float FallWarningBalance = 0.75f;
        private const float LeanAtOrangeStart = 1f;
        private const float LeanAtRedStart = 14f;

        [Header("Trasa na kmeni")]
        [SerializeField] private Collider logCollider;
        [SerializeField] private BridgeLogSurface logSurface;
        [SerializeField] private Transform entry;
        [SerializeField] private Transform exit;

        [Header("Príchod ku kmeňu počas búrky")]
        [SerializeField] private TerrainCollider stormApproachGround;
        [Tooltip("Svetový bod po stmavnutí. Výšku určí terén.")]
        [SerializeField] private Vector3 stormArrivalPoint;

        [Header("Strom pred pádom")]
        [Tooltip("Stojí, kým kmeň cez rokľu nie je viditeľný.")]
        [SerializeField] private GameObject standingTree;
        [Tooltip("Zobrazí sa spolu so spadnutým kmeňom.")]
        [SerializeField] private GameObject fallenTreeStump;

        [Header("Spolocne systemy, prazdne referencie sa vyhladaju pri starte")]
        [SerializeField] private PlayerController mother;
        [SerializeField] private CubStats cubStats;
        [SerializeField] private GameController gameController;
        [SerializeField] private GameInput gameInput;
        [SerializeField] private GameHUD hud;
        [SerializeField] private InventoryPanel inventory;

        [Header("Pohyb")]
        [SerializeField, Min(0.05f)] private float alignmentDuration = 0.8f;
        [SerializeField, Min(0f)] private float surfaceOffset = 0.005f;

        [Header("Pokles kmeňa")]
        [Tooltip("O koľko stupňov je vzdialený koniec pred poklesom vyššie oproti polohe uloženej v scéne.")]
        [SerializeField, Range(0f, 12f)] private float raisedAngle = 5f;
        [SerializeField, Range(0.51f, 0.98f)] private float dropProgress = 0.56f;
        [SerializeField, Min(0f)] private float crackDelay = 0.45f;
        [SerializeField, Min(0.05f)] private float dropDuration = 0.55f;
        [SerializeField] private AudioClip bankCrack;
        [SerializeField] private Mesh pebbleMesh;
        [SerializeField] private Material pebbleMaterial;

        [Header("Rovnováha matky")]
        [FormerlySerializedAs("maxBalanceAngle")]
        [SerializeField, InspectorName("Náklon trupu na kraji červenej (stupne)"), Range(LeanAtRedStart, 45f)]
        private float maxMotherLeanAngle = 20f;
        [SerializeField, InspectorName("Oneskorenie vstupu (s)"), Min(0f)] private float balanceInputDelay = 0.1f;
        [SerializeField, InspectorName("Čas nábehu (s)"), Min(0.01f)] private float balanceRampDuration = 0.4f;
        [SerializeField, InspectorName("Základný limit zmeny Balance za sekundu"), Min(0f)] private float maxBalanceSpeed = 1.5f;
        [SerializeField, InspectorName("Násobiteľ rýchlosti náklonu"), Min(0f)] private float balanceSpeedMultiplier = 2f;
        [SerializeField, InspectorName("Čas utlmenia (s)"), Min(0.01f)] private float balanceDampingDuration = 0.12f;

        [Header("Samovoľná strata rovnováhy")]
        [SerializeField, Range(0f, 0.5f)] private float tapCorrectionSpeed = 0.32f;
        [SerializeField, Min(0f)] private float centerSettleTime = 0.4f;
        [SerializeField, Range(0.01f, 0.2f)] private float centerBand = 0.065f;
        [SerializeField, Min(0f)] private float centerSettleSpeed = 0.12f;
        [Tooltip("Zrýchlenie v Balance/s² na začiatku a konci každej zóny.")]
        [SerializeField] private Vector2 greenDriftAcceleration = new Vector2(0.35f, 0.5f);
        [SerializeField] private Vector2 orangeDriftAcceleration = new Vector2(0.6f, 1.3f);
        [SerializeField] private Vector2 redDriftAcceleration = new Vector2(1.3f, 1.4f);
        [SerializeField, Min(0f)] private float counterDriftBraking = 2.1375f;
        [SerializeField, Min(0f)] private float centerDriftDamping = 0.95f;
        [Tooltip("Podiel z maximálnej rýchlosti ovládania. Zvyšok ostáva hráčovi na korekciu.")]
        [SerializeField, Range(0f, 0.85f)] private float driftSpeedFraction = 1.25f / 3f;
        [SerializeField, Range(0f, 0.85f)] private float mossDriftSpeedFraction = 2.35f / 3f;

        [Header("Šmýkanie podľa vychýlenia matky")]
        [SerializeField] private AnimationCurve slipCurve = CreatePowerCurve();
        private static AnimationCurve CreatePowerCurve() => new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(0.25f, 0.125f, 0.75f, 0.75f),
            new Keyframe(0.5f, 0.354f, 1.06f, 1.06f),
            new Keyframe(0.75f, 0.65f, 1.3f, 1.3f),
            new Keyframe(1f, 1f, 1.5f, 1.5f));
        [SerializeField, Min(0f)] private float maxSlipSpeed = 0.1f;
        [SerializeField, Min(0.01f)] private float slipAcceleration = 0.48f;
        [SerializeField, Min(0.01f)] private float slipBraking = 0.55f;
        [Tooltip("Polovica sirky rovnej hornej plochy v lokalnych jednotkach kmena.")]
        [SerializeField, Min(0f)] private float topHalfWidth = 0.6f;

        [Header("Mokrý mach")]
        [SerializeField, Min(1f)] private float mossDriftMultiplier = 4f;
        [SerializeField, Min(1f)] private float mossSlipMultiplier = 4f;
        [Tooltip("Dodatočné zrýchlenie samovoľného náklonu a šmyku na mokrom machu.")]
        [SerializeField, Min(1f)] private float mossAccelerationBoost = 1.5f;
        [Tooltip("Náhodný odstup medzi vychýleniami na plne mokrom machu v sekundách.")]
        [SerializeField] private Vector2 mossJoltInterval = new Vector2(0.15f, 0.35f);
        [Tooltip("Rozsah náhodného impulzu pridaného k rýchlosti náklonu.")]
        [SerializeField] private Vector2 mossJoltSpeed = new Vector2(0.10f, 0.19f);

        [Header("Nastup z brehu, vzdialenosti v metroch")]
        [SerializeField, Min(0.01f)] private float entryHalfWidth = 0.28f;
        [SerializeField, Min(0.01f)] private float entryHeightTolerance = 0.3f;
        [Tooltip("Checkpoint pred kmeňom sa uloží raz, keď je matka na brehu v tomto okruhu od vstupu na kmeň.")]
        [SerializeField, Min(0.5f)] private float approachCheckpointRadius = 5f;

        private Rigidbody body;
        private bool initialized;
        private Vector3 loweredLogPosition, logPivot;
        private Quaternion loweredLogRotation;
        private Vector3 beforePositionCorrection;
        private Quaternion beforeRotationCorrection = Quaternion.identity;
        private bool dropStarted, dropping;
        private float dropTime, dropRecoveryTime;
        private AudioSource dropAudio;
        private const float BankCrackStart = 1.55f;
        private ParticleSystem pebbles;
        private Transform dropEffects;
        private SaveManager saveManager;
        private PlayerStatsSaveData entryPlayerStats;
        private CubStatsSaveData entryCubStats;
        private bool falling;
        private float fallTime;
        private PlayerStats motherStats;
        private ActorAnimation actorAnimation;
        private bool aligning;
        private float alignmentTime;
        private Vector3 alignmentStartPosition;
        private Quaternion alignmentStartRotation;
        private float progress;
        private bool hudWasVisible;
        private bool inventoryWasVisible;
        private BridgeBalanceHUD balanceHUD;
        private Matrix4x4 supportMatrix;
        private int heldBalanceDirection;
        private float balanceHoldTime;
        private float balanceVelocity;
        private float holdVelocity;
        private float tapVelocity;
        private float driftVelocity;
        private float settledTime;
        private int centerDriftDirection;
        private int pendingTap;
        private float mossJoltCooldown;
        private bool onMoss;
        private float lateralOffset;
        private float slipSpeed;
        private float approachSaveRetry;

        public bool IsActive { get; private set; }
        // Negative leans left, positive leans right, relative to the direction of crossing.
        public float Balance { get; private set; }
        internal Transform TrailEntry => entry;

        internal Vector3 StormArrivalPoint => stormArrivalPoint;

        internal bool TryGetStormGround(Vector3 point, out RaycastHit ground)
        {
            ground = default;
            return stormApproachGround != null && stormApproachGround.Raycast(
                new Ray(point + Vector3.up * 12f, Vector3.down), out ground, 24f);
        }
        private bool storyAllowsBoarding = true;
        private Renderer[] logRenderers;
        private Collider[] logColliders;
        private bool? storyLogVisible;

        internal void SetStoryAccess(bool logVisible, bool canBoard)
        {
            Initialize();
            if (!initialized) return;

            storyAllowsBoarding = canBoard;
            if (storyLogVisible == logVisible) return;

            if (logRenderers == null)
            {
                logRenderers = System.Array.FindAll(logCollider.GetComponentsInChildren<Renderer>(), renderer => renderer.enabled);
                logColliders = System.Array.FindAll(logCollider.GetComponentsInChildren<Collider>(), collider => collider.enabled);
            }

            foreach (Renderer renderer in logRenderers) renderer.enabled = logVisible;
            foreach (Collider collider in logColliders) collider.enabled = logVisible;
            if (standingTree != null) standingTree.SetActive(!logVisible);
            if (fallenTreeStump != null) fallenTreeStump.SetActive(logVisible);
            Physics.SyncTransforms();
            storyLogVisible = logVisible;
        }

        private void Start() => Initialize();

        private void Initialize()
        {
            if (initialized || !enabled) return;
            BoxCollider entranceTrigger = GetComponent<BoxCollider>();
            if (mother == null) SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out mother);
            if (cubStats == null) SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cubStats, false);
            if (gameController == null) SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController);
            if (gameInput == null) SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameInput);
            if (inventory == null) SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out inventory, false);
            if (hud == null) hud = FindFirstObjectByType<GameHUD>();
            if (!logCollider || !entry || !exit || !mother || !gameController || !gameInput
                || !entranceTrigger.isTrigger || logCollider.isTrigger || !logCollider.enabled
                || (entry.position - exit.position).sqrMagnitude < 0.0001f
                || !entry.IsChildOf(logCollider.transform) || !exit.IsChildOf(logCollider.transform))
            {
                Debug.LogError("BridgeSequence potrebuje kmen, jeho body Entry/Exit, matku, spolocne riadenie a vstupny trigger.", this);
                enabled = false;
                return;
            }
            body = mother.GetComponent<Rigidbody>();
            motherStats = mother.GetComponent<PlayerStats>();
            actorAnimation = mother.GetComponent<ActorAnimation>();
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saveManager);
            Transform log = logCollider.transform;
            Vector3 beforePosition = log.position;
            Quaternion beforeRotation = log.rotation;
            Transform afterDrop = logSurface != null ? logSurface.AfterDrop : null;
            if (afterDrop != null) log.SetPositionAndRotation(afterDrop.position, afterDrop.rotation);
            loweredLogPosition = log.position;
            loweredLogRotation = log.rotation;
            logPivot = PathPoint(0f);
            if (afterDrop != null)
            {
                GetRaisedPose(loweredLogPosition, loweredLogRotation, logPivot, raisedAngle, out Vector3 defaultPosition, out Quaternion defaultRotation);
                beforePositionCorrection = beforePosition - defaultPosition;
                beforeRotationCorrection = beforeRotation * Quaternion.Inverse(defaultRotation);
            }
            SetLogLift(raisedAngle, 1f);
            Bounds boarding = BoardingTriggerBounds();
            entranceTrigger.center = boarding.center;
            entranceTrigger.size = boarding.size;
            initialized = true;
        }

        private bool IsMotherBody(Collider other) => mother != null
            && other == mother.GetComponent<BoxCollider>();

        private const float BoardingEnd = 0.5f;
        private const int BoardingSegments = 24;

        private void OnTriggerEnter(Collider other) => OnTriggerStay(other);

        private void OnTriggerStay(Collider other)
        {
            if (!enabled || !storyAllowsBoarding || IsActive || !IsMotherBody(other)) return;
            bool valid = gameInput.GameplayEnabled && !gameController.IsPaused && !gameController.IsWeekTransitionOpen
                && !gameController.IsDenMenuOpen && !gameController.IsInventoryOpen && !gameController.IsTraversalActive
                && mother.IsGrounded && !mother.IsMovementLocked && !mother.IsFlying && !mother.IsPouncing()
                && motherStats != null && motherStats.IsAlive() && (cubStats == null || cubStats.IsAlive())
                && (actorAnimation == null || !actorAnimation.IsBusy);
            if (!valid) return;

            Vector3 position = body.position;
            if (Vector3.Dot(position - PathPoint(0f), PathHeading(0f)) < 0f
                || Vector3.Dot(position - PathPoint(BoardingEnd), PathHeading(BoardingEnd)) > 0f) return;
            float start = NearestBoardingProgress(position);
            if (!TryGetSupport(position, out RaycastHit support) || !TryGetSupport(PathPoint(start), out _)) return;
            if (Mathf.Abs(position.y + mother.GuidedFootOffset - support.point.y) > entryHeightTolerance) return;
            BeginCrossing(start);
        }

        private float NearestBoardingProgress(Vector3 position)
        {
            float bestProgress = 0f;
            float bestDistance = float.PositiveInfinity;
            Vector3 previous = PathPoint(0f);
            for (int i = 1; i <= BoardingSegments; i++)
            {
                Vector3 point = PathPoint(BoardingEnd * i / BoardingSegments);
                Vector3 segment = Vector3.ProjectOnPlane(point - previous, Vector3.up);
                Vector3 offset = Vector3.ProjectOnPlane(position - previous, Vector3.up);
                float fraction = segment.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(offset, segment) / segment.sqrMagnitude) : 0f;
                float distance = (offset - segment * fraction).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestProgress = BoardingEnd * (i - 1 + fraction) / BoardingSegments;
                }
                previous = point;
            }
            return bestProgress;
        }

        private Bounds BoardingTriggerBounds()
        {
            Bounds bounds = new Bounds(transform.InverseTransformPoint(PathPoint(0f)), Vector3.zero);
            for (int i = 0; i <= BoardingSegments; i++)
            {
                float t = BoardingEnd * i / BoardingSegments;
                Vector3 point = PathPoint(t);
                Vector3 right = Vector3.Cross(Vector3.up, PathHeading(t));
                float width = Mathf.Max(entryHalfWidth, GetSlipLimit(logCollider.transform,
                    logCollider.transform.InverseTransformPoint(point).z, true) / 0.75f);
                bounds.Encapsulate(transform.InverseTransformPoint(point - right * width - Vector3.up * entryHeightTolerance));
                bounds.Encapsulate(transform.InverseTransformPoint(point + right * width + Vector3.up * (1f + entryHeightTolerance)));
                bounds.Encapsulate(transform.InverseTransformPoint(point + right * width - Vector3.up * entryHeightTolerance));
                bounds.Encapsulate(transform.InverseTransformPoint(point - right * width + Vector3.up * (1f + entryHeightTolerance)));
            }
            return bounds;
        }

        private Vector3 PathPoint(float t)
        {
            Vector3 straight = Vector3.Lerp(entry.position, exit.position, t);
            if (logSurface == null || !logSurface.isActiveAndEnabled) return straight;
            Transform log = logSurface.transform;
            return log.TransformPoint(logSurface.WarpLocalPoint(log.InverseTransformPoint(straight)));
        }

        private Vector3 PathTangent(float t)
        {
            const float sample = 0.004f;
            float from = Mathf.Max(0f, t - sample);
            float to = Mathf.Min(1f, t + sample);
            return (PathPoint(to) - PathPoint(from)) / (to - from);
        }

        private Vector3 PathHeading(float t) => Vector3.ProjectOnPlane(PathTangent(t), Vector3.up).normalized;

        private float MossAtPathPoint(Vector3 point)
        {
            if (logSurface == null || !logSurface.isActiveAndEnabled) return 0f;
            return BridgeLogSurface.MossWetness(logSurface.transform.InverseTransformPoint(point).z);
        }

        private void BeginCrossing(float start)
        {
            RavineCheckpoint checkpoint = start >= MidpointProgress ? RavineCheckpoint.Midpoint : RavineCheckpoint.Entrance;
            if (!StartCrossing(checkpoint, true, start)) return;
            // the entrance checkpoint is already saved a few steps before the log
            if (checkpoint == RavineCheckpoint.Midpoint) SaveCheckpoint(checkpoint);
        }

        // Saves the entrance checkpoint once, when the mother walks near the log on the bank.
        // The mother keeps her own position, so loading puts her back where she stood.
        private void UpdateApproachCheckpoint()
        {
            approachSaveRetry -= Time.deltaTime;
            if (!initialized || IsActive || !storyAllowsBoarding || storyLogVisible == false || approachSaveRetry > 0f
                || saveManager == null || saveManager.HasRavineCheckpoint) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugCrossing) return;
#endif
            if (!gameInput.GameplayEnabled || gameController.IsPaused || gameController.HasFailed
                || !mother.IsGrounded || mother.IsFlying || motherStats == null || !motherStats.IsAlive()
                || (cubStats != null && !cubStats.IsAlive())) return;

            Vector3 entrance = PathPoint(0f);
            Vector3 position = body.position;
            // only on the bank in front of the log, not on the log itself
            if (Vector3.Dot(position - entrance, PathHeading(0f)) > 0f) return;
            if ((position - entrance).sqrMagnitude > approachCheckpointRadius * approachCheckpointRadius) return;
            if (!saveManager.TryCreateRavineApproachCheckpoint()) approachSaveRetry = 1f;
        }

        private bool StartCrossing(RavineCheckpoint checkpoint, bool align, float? start = null, bool refillNeeds = true)
        {
            if (IsActive || !mother.BeginGuidedMovement(logCollider)) return false;
            IsActive = true;
            aligning = align;
            progress = start ?? ProgressAt(checkpoint);
            alignmentTime = 0f;
            alignmentStartPosition = body.position;
            alignmentStartRotation = body.rotation;
            mother.GetComponent<PlayerHunt>()?.CancelHunt();
            mother.GetComponent<PlayerScent>()?.StopScent();
            gameController.SetTraversalActive(true);
            entryPlayerStats = motherStats.CaptureState();
            entryCubStats = cubStats != null ? cubStats.CaptureState() : null;
            motherStats.SetSequenceNeedsFrozen(true, refillNeeds && checkpoint != RavineCheckpoint.Takeoff);
            if (cubStats != null) cubStats.SetSequenceNeedsFrozen(true, refillNeeds);
            hudWasVisible = hud != null && hud.gameObject.activeSelf;
            inventoryWasVisible = inventory != null && inventory.IsHUDVisible;
            if (hud != null) hud.SetVisible(false);
            if (inventory != null) inventory.SetVisible(false);

            Canvas canvas = inventory != null ? inventory.GetComponentInParent<Canvas>() : null;
            if (canvas == null && hud != null) canvas = hud.GetComponentInParent<Canvas>(true);
            if (canvas != null && balanceHUD == null)
                balanceHUD = new BridgeBalanceHUD(canvas.rootCanvas, inventory != null ? inventory.UIFont : null);
            BeginCubCrossing(checkpoint == RavineCheckpoint.Takeoff);
            return true;
        }

        private const float MidpointProgress = 0.45f;

        private float ProgressAt(RavineCheckpoint checkpoint) => checkpoint switch
        {
            RavineCheckpoint.Midpoint => MidpointProgress,
            RavineCheckpoint.Takeoff => MotherTakeoffProgress,
            _ => 0f
        };

        internal bool TryGetCheckpointPose(RavineCheckpoint checkpoint, out PlayerMovementSaveData pose)
        {
            pose = null;
            if (!isActiveAndEnabled || !mother || !entry || !exit || !logCollider
                || (checkpoint != RavineCheckpoint.Entrance && checkpoint != RavineCheckpoint.Midpoint
                    && checkpoint != RavineCheckpoint.Takeoff))
                return false;
            float t = ProgressAt(checkpoint);
            bool logHidden = !logCollider.enabled;
            if (logHidden) logCollider.enabled = true;
            bool supported = TryGetSupport(PathPoint(t), out RaycastHit support);
            if (logHidden) logCollider.enabled = false;
            if (!supported) return false;
            pose = new PlayerMovementSaveData
            {
                position = support.point + Vector3.up * (surfaceOffset - mother.GuidedFootOffset),
                rotation = Quaternion.LookRotation(PathHeading(t), Vector3.up)
            };
            return true;
        }

        private void SaveCheckpoint(RavineCheckpoint checkpoint)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugCrossing) return;
#endif
            if (saveManager != null && TryGetCheckpointPose(checkpoint, out PlayerMovementSaveData pose))
                saveManager.TryCreateRavineCheckpoint(checkpoint, pose, entryPlayerStats, entryCubStats);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool debugCrossing;

        internal bool DebugStartPhase(string phase)
        {
            if (phase is not ("midpoint" or "drop" or "jump" or "ending")) return false;
            Initialize();
            if (!initialized) return false;
            if (phase == "ending" && ending == null) return false;
            if (IsActive) ResetCrossing(true);
            debugCrossing = true;
            var point = phase is "midpoint" or "drop" ? RavineCheckpoint.Midpoint : RavineCheckpoint.Takeoff;
            ResumeCheckpoint(point, null, null, refillNeeds: true);
            if (!IsActive) { debugCrossing = false; return false; }
            if (phase == "drop") BeginLogDrop();
            if (phase == "ending")
            {
                if (!TryGetLanding(out jumpLanding))
                {
                    ResetCrossing(true);
                    return false;
                }
                jumpRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(jumpLanding - body.position, Vector3.up));
                reachedBank = true;
                takeoffReady = false;
                var camera = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
                if (crossingCub != null)
                    crossingCub.PlaceAt(GetCubLanding(jumpLanding), jumpRotation);
                mother.MoveGuided(jumpLanding, jumpRotation, 0f, false);
                PlayBankEnding(camera);
            }
            return true;
        }
#endif

        internal void ResumeCheckpoint(RavineCheckpoint checkpoint, PlayerStatsSaveData savedEntryPlayerStats,
            CubStatsSaveData savedEntryCubStats, bool refillNeeds = false)
        {
            Initialize();
            if (!initialized) return;

            bool atTakeoff = checkpoint == RavineCheckpoint.Takeoff;
            SetLogLift(atTakeoff ? 0f : raisedAngle, atTakeoff ? 0f : 1f);
            if (!TryGetCheckpointPose(checkpoint, out PlayerMovementSaveData pose)) return;
            mother.SetMovementLocked(false);
            mother.Teleport(pose.position, pose.rotation);
            if (!StartCrossing(checkpoint, false, refillNeeds: refillNeeds)) return;
            if (atTakeoff)
            {
                dropStarted = true;
                PlaceSequenceHunter(FindHunterGround(), body.position);
            }
            if (savedEntryPlayerStats != null) entryPlayerStats = savedEntryPlayerStats;
            if (savedEntryCubStats != null) entryCubStats = savedEntryCubStats;
            if (TryGetSupport(PathPoint(progress), out RaycastHit support))
                mother.MoveGuided(pose.position, pose.rotation, support, 0f, false);
        }

        private void StartFall(float side)
        {
            EndTakeoffSlowMotion();
            EndShotSlowMotion();
            falling = true;
            fallTime = 0f;
            balanceHUD?.Refresh(false, Balance);
            Vector3 outward = Vector3.Cross(Vector3.up, PathHeading(progress)) * side;
            mother.BeginRavineFall(logCollider, outward * 1.25f);
        }

        private void FixedUpdate()
        {
            if (!IsActive) return;
            if (falling)
            {
                if (!gameController || !motherStats || gameController.HasFailed || !motherStats.IsAlive()) return;
                if (progress < ProgressAt(RavineCheckpoint.Midpoint) && mother.HasLandedOnRavineBank())
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (!debugCrossing)
#endif
                    ResetCrossing(true);
                    return;
                }
                fallTime += Time.fixedDeltaTime;
                if (fallTime >= 0.85f) motherStats.DieInRavine();
                return;
            }
            if (!mother || !mother.isActiveAndEnabled || !mother.IsGuidedMovement || !logCollider
                || !entry || !exit)
            {
                enabled = false;
                return;
            }
            if (Time.timeScale <= 0f || !gameInput.TraversalEnabled) return;

            float dt = Time.fixedDeltaTime;
            UpdateCrossingCub(dt);
            if (AdvanceFinale(dt)) return;
            if (!aligning && !dropStarted && progress >= dropProgress) BeginLogDrop();
            if (dropping)
            {
                AdvanceLogDrop(dt);
                return;
            }
            float nextProgress = NextPathProgress(dt);
            Vector3 pathPoint = PathPoint(nextProgress);
            Vector3 heading = PathHeading(nextProgress);
            float moss = IsHunterRecovery ? 0f : MossAtPathPoint(pathPoint);
            UpdateBalance(GameInput.ReadTraversalBalanceDirection(), pendingTap, shotPreviousScale > 0f ? dt / ShotSlowScale : dt, moss);
            pendingTap = 0;
            mother.GuidedLeanAngle = GetBodyLeanAngle(Balance);
            if (!aligning && Mathf.Abs(Balance) >= 1f)
            {
                StartFall(Mathf.Sign(Balance));
                return;
            }

            // Query this collider directly. Terrain and neighbouring colliders cannot become support.
            if (!TryGetSupport(pathPoint, out RaycastHit support)
                || (!aligning && !TryUpdateSlip(pathPoint, heading, dt, moss, ref support)))
            {
                if (!falling) mother.MoveGuided(body.position, body.rotation, 0f, aligning);
                return;
            }

            Vector3 target = support.point + Vector3.up * (surfaceOffset - mother.GuidedFootOffset);
            Quaternion rotation = Quaternion.LookRotation(heading, Vector3.up);
            float speed;
            if (aligning)
            {
                float previousBlend = Mathf.SmoothStep(0f, 1f, alignmentTime / alignmentDuration);
                alignmentTime = Mathf.Min(alignmentDuration, alignmentTime + Time.fixedDeltaTime);
                float blend = Mathf.SmoothStep(0f, 1f, alignmentTime / alignmentDuration);
                speed = Vector3.Distance(alignmentStartPosition, target) * (blend - previousBlend) / Time.fixedDeltaTime;
                target = Vector3.Lerp(alignmentStartPosition, target, blend);
                rotation = Quaternion.Slerp(alignmentStartRotation, rotation, blend);
                aligning = alignmentTime < alignmentDuration;
            }
            else
            {
                speed = nextProgress > progress ? Vector3.Distance(PathPoint(progress), pathPoint) / dt : 0f;
            }
            bool reachedMidpoint = progress < MidpointProgress && nextProgress >= MidpointProgress;
            progress = nextProgress;
            mother.MoveGuided(target, rotation, support, speed, aligning);
            if (reachedMidpoint) SaveCheckpoint(RavineCheckpoint.Midpoint);
        }

        private void BeginLogDrop()
        {
            dropStarted = dropping = true;
            dropTime = 0f;
            ClearBalanceInput();
            PlayDropEffects();
            PlayCubSlip();
        }

        private static void GetRaisedPose(Vector3 position, Quaternion rotation, Vector3 pivot, float degrees,
            out Vector3 raisedPosition, out Quaternion raisedRotation)
        {
            Quaternion lift = Quaternion.AngleAxis(-degrees, rotation * Vector3.right);
            raisedPosition = pivot + lift * (position - pivot);
            raisedRotation = lift * rotation;
        }

        private void SetLogLift(float degrees, float beforeBlend = 0f)
        {
            GetRaisedPose(loweredLogPosition, loweredLogRotation, logPivot, degrees, out Vector3 position, out Quaternion rotation);
            logCollider.transform.SetPositionAndRotation(position + beforePositionCorrection * beforeBlend,
                Quaternion.Slerp(Quaternion.identity, beforeRotationCorrection, beforeBlend) * rotation);
        }

        private void AdvanceLogDrop(float dt)
        {
            const float bounceDuration = 0.22f;
            dropTime += dt;
            float impactTime = crackDelay + dropDuration;
            float t = Mathf.InverseLerp(crackDelay, impactTime, dropTime);
            float bounce = Mathf.Clamp01((dropTime - impactTime) / bounceDuration);
            float shake = 0.09f * Mathf.Sin(t * 6f * Mathf.PI) * Mathf.Sin(t * Mathf.PI);
            float rebound = bounce < 1f ? 0.18f * Mathf.Sin(bounce * Mathf.PI) : 0f;
            float beforeBlend = 1f - t * t;
            SetLogLift(raisedAngle * beforeBlend + shake + rebound, beforeBlend);

            Vector3 point = PathPoint(progress);
            Vector3 heading = PathHeading(progress);
            if (TryGetSupport(point, out RaycastHit support))
            {
                Vector3 right = Vector3.Cross(support.normal, heading).normalized;
                if (lateralOffset != 0f && TryGetSupport(point + right * lateralOffset, out RaycastHit shifted))
                    support = shifted;
                Vector3 position = support.point + Vector3.up * (surfaceOffset - mother.GuidedFootOffset);
                mother.MoveGuided(position, Quaternion.LookRotation(heading, Vector3.up), support, 0f, false);
            }
            if (bounce >= 1f)
            {
                dropping = false;
                driftVelocity = 0f;
                dropRecoveryTime = 1f;
            }
        }

        private void PlayDropEffects()
        {
            if (dropEffects == null)
            {
                dropEffects = new GameObject("Ravine Drop Effects").transform;
                dropEffects.SetParent(logCollider.transform.parent, false);
                dropAudio = dropEffects.gameObject.AddComponent<AudioSource>();
                dropAudio.playOnAwake = false;
                dropAudio.spatialBlend = 1f;
                dropAudio.minDistance = 3f;
                dropAudio.maxDistance = 28f;
                dropAudio.clip = bankCrack;
                if (pebbleMesh != null && pebbleMaterial != null)
                {
                    pebbles = dropEffects.gameObject.AddComponent<ParticleSystem>();
                    pebbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    var main = pebbles.main;
                    main.playOnAwake = false;
                    main.loop = false;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    main.startLifetime = 1.1f;
                    main.gravityModifier = 1f;
                    var emission = pebbles.emission;
                    emission.enabled = false;
                    var renderer = pebbles.GetComponent<ParticleSystemRenderer>();
                    renderer.renderMode = ParticleSystemRenderMode.Mesh;
                    renderer.mesh = pebbleMesh;
                    renderer.sharedMaterial = pebbleMaterial;
                }
            }

            Transform log = logCollider.transform;
            dropEffects.position = log.TransformPoint(new Vector3(0f, 0.65f, 0.49f));
            if (bankCrack != null)
            {
                // only the second, louder crack of the recording
                dropAudio.time = Mathf.Min(BankCrackStart, bankCrack.length - 0.05f);
                dropAudio.Play();
            }
            if (pebbles == null) return;
            pebbles.Play();
            for (int i = 0; i < 7; i++)
            {
                var particle = new ParticleSystem.EmitParams
                {
                    position = dropEffects.position + log.right * Random.Range(-0.24f, 0.24f),
                    velocity = -PathHeading(1f) * Random.Range(0.3f, 1.25f)
                        + log.right * Random.Range(-0.65f, 0.65f) + Vector3.up * Random.Range(0f, 0.6f),
                    startSize = Random.Range(0.08f, 0.17f),
                    rotation3D = Random.insideUnitSphere * 360f
                };
                pebbles.Emit(particle, 1);
            }
        }

        private float GetBodyLeanAngle(float balance)
        {
            float lean = Mathf.Abs(balance);
            float angle;
            if (lean <= GreenBalanceLimit)
                angle = Mathf.Lerp(0f, LeanAtOrangeStart, Mathf.InverseLerp(0f, GreenBalanceLimit, lean));
            else if (lean <= FallWarningBalance)
                angle = Mathf.Lerp(LeanAtOrangeStart, LeanAtRedStart, Mathf.InverseLerp(GreenBalanceLimit, FallWarningBalance, lean));
            else
                angle = Mathf.Lerp(LeanAtRedStart, maxMotherLeanAngle, Mathf.InverseLerp(FallWarningBalance, 1f, lean));
            return Mathf.Sign(balance) * angle;
        }

        private float NextPathProgress(float dt)
        {
            if (aligning || !GameInput.IsTraversalForwardHeld()) return progress;
            float takeoffProgress = MotherTakeoffProgress;
            if (progress >= takeoffProgress) return progress;
            float metersPerProgress = PathTangent(progress).magnitude;
            if (metersPerProgress <= 0.001f) return progress;

            float step = mother.StealthSpeed * dt / metersPerProgress;
            return Mathf.MoveTowards(progress, takeoffProgress, step);
        }

        private bool TryUpdateSlip(Vector3 pathPoint, Vector3 heading, float dt, float moss,
            ref RaycastHit support)
        {
            Transform log = logCollider.transform;
            Vector3 right = Vector3.Cross(support.normal, heading).normalized;
            float lean = Mathf.Abs(Balance);
            float strength = EvaluateLeanCurve(slipCurve, IsHunterRecovery ? Mathf.Min(lean, GreenBalanceLimit) : lean);
            float surfaceMultiplier = Mathf.Lerp(1f, mossSlipMultiplier, moss);
            float targetSpeed = lean < 0.0001f ? 0f : Mathf.Sign(Balance) * strength * maxSlipSpeed
                * surfaceMultiplier;

            // Brake through zero before accelerating in the new direction.
            if (slipSpeed * targetSpeed < 0f)
                targetSpeed = 0f;
            float acceleration = slipAcceleration * surfaceMultiplier * Mathf.Lerp(1f, mossAccelerationBoost, moss);
            float response = Mathf.Abs(targetSpeed) > Mathf.Abs(slipSpeed) ? acceleration : slipBraking;
            slipSpeed = Mathf.MoveTowards(slipSpeed, targetSpeed, response * dt);

            float previousOffset = lateralOffset;
            float localZ = log.InverseTransformPoint(support.point).z;
            bool impactSliding = impactSlipTime > 0f;
            impactSlipTime = Mathf.Max(0f, impactSlipTime - dt);
            float requestedOffset = previousOffset + slipSpeed * dt;
            float limit = GetSlipLimit(log, localZ, impactSliding);
            if (impactSliding && Mathf.Abs(requestedOffset) >= limit)
            {
                StartFall(Mathf.Sign(slipSpeed));
                return false;
            }
            float nextOffset = LimitSlipOffset(requestedOffset, Mathf.Max(limit, Mathf.Abs(previousOffset)));
            if (nextOffset != 0f)
            {
                if (!TryGetSupport(pathPoint + right * nextOffset, out RaycastHit shiftedSupport)
                    || Vector3.Dot(shiftedSupport.normal, support.normal) < 0.95f)
                {
                    if (impactSliding && Mathf.Abs(nextOffset) > Mathf.Abs(previousOffset))
                    {
                        StartFall(Mathf.Sign(slipSpeed));
                        return false;
                    }
                    // Keep the previous contact if we encounter an unsupported part of the top.
                    nextOffset = previousOffset;
                    slipSpeed = 0f;
                    if (nextOffset != 0f && (!TryGetSupport(pathPoint + right * nextOffset, out shiftedSupport)
                        || Vector3.Dot(shiftedSupport.normal, support.normal) < 0.95f))
                        return false;
                }
                if (nextOffset != 0f) support = shiftedSupport;
            }
            lateralOffset = nextOffset;
            return true;
        }

        // Temporary boundary until leaving the usable top triggers a fall.
        private float GetSlipLimit(Transform log, float localZ, bool impactSliding)
        {
            float usableWidth = logSurface != null && logSurface.isActiveAndEnabled
                ? logSurface.WorldTopHalfWidth(localZ, topHalfWidth)
                : log.TransformVector(Vector3.right * topHalfWidth).magnitude;
            return usableWidth * (impactSliding ? 0.75f : 0.15f);
        }

        private float LimitSlipOffset(float requestedOffset, float limit)
        {
            float offset = Mathf.Clamp(requestedOffset, -limit, limit);
            if ((offset >= limit && slipSpeed > 0f) || (offset <= -limit && slipSpeed < 0f))
                slipSpeed = 0f;
            return offset;
        }

        private void Update()
        {
            UpdateApproachCheckpoint();
            if (takeoffReady && !jumpingToBank && !falling && gameInput && gameInput.TraversalEnabled
                && GameInput.WasJumpPressed())
                jumpRequested = true;
            if (IsActive && !reachedBank && !falling && Time.timeScale > 0f)
            {
                AdvanceCubBankJump(Time.unscaledDeltaTime);
                if (jumpingToBank) AdvanceBankJump(Time.deltaTime);
            }
            if (!IsActive || falling || dropping || IsHunterView || Time.timeScale <= 0f || !gameInput || !gameInput.TraversalEnabled) return;
            // Read presses in the input frame so a tap between physics ticks is still seen.
            int tap = GameInput.ReadTraversalBalanceTap();
            if (tap != 0 || GameInput.AreBothTraversalBalanceKeysHeld()) pendingTap = tap;
        }

        private void UpdateBalance(int direction, int tap, float dt, float moss)
        {
            if (direction != heldBalanceDirection)
            {
                heldBalanceDirection = direction;
                balanceHoldTime = 0f;
            }

            balanceHoldTime = Mathf.Min(balanceHoldTime + dt, balanceInputDelay + balanceRampDuration);
            float ramp = Mathf.Clamp01((balanceHoldTime - balanceInputDelay) / balanceRampDuration);
            float targetHold = direction * maxBalanceSpeed * Mathf.SmoothStep(0f, 1f, ramp);
            holdVelocity = Mathf.MoveTowards(holdVelocity, targetHold, maxBalanceSpeed / balanceDampingDuration * dt);
            float tapSpeed = Mathf.Min(tapCorrectionSpeed, maxBalanceSpeed);
            if (tap != 0)
                tapVelocity = tap * tapSpeed;
            else if (direction * tapVelocity <= 0f || direction * holdVelocity >= tapSpeed)
                tapVelocity = Mathf.MoveTowards(tapVelocity, 0f, tapSpeed / balanceDampingDuration * dt);

            if (!aligning)
            {
                float surfaceMultiplier = Mathf.Lerp(1f, mossDriftMultiplier, moss);
                float accelerationMultiplier = surfaceMultiplier * Mathf.Lerp(1f, mossAccelerationBoost, moss);
                UpdateDrift(direction == 0 && tap == 0, dt, surfaceMultiplier, accelerationMultiplier);
                if (direction * driftVelocity < 0f)
                    driftVelocity = Mathf.MoveTowards(driftVelocity, 0f, counterDriftBraking * accelerationMultiplier * dt);
                if (dropRecoveryTime <= 0f) UpdateMossJolt(moss, dt);
                dropRecoveryTime = Mathf.Max(0f, dropRecoveryTime - dt);
            }

            float driftFraction = Mathf.Lerp(driftSpeedFraction, mossDriftSpeedFraction, moss);
            float driftLimit = maxBalanceSpeed * Mathf.Clamp(driftFraction, 0f, 0.85f);
            driftVelocity = Mathf.Clamp(driftVelocity, -driftLimit, driftLimit);
            // A held key takes over from its initial tap without stacking the two speeds.
            float correction = holdVelocity * tapVelocity <= 0f ? holdVelocity + tapVelocity
                : Mathf.Abs(holdVelocity) >= Mathf.Abs(tapVelocity) ? holdVelocity : tapVelocity;
            balanceVelocity = Mathf.Clamp(correction + driftVelocity, -maxBalanceSpeed, maxBalanceSpeed) * balanceSpeedMultiplier;
            Balance = Mathf.Clamp(Balance + balanceVelocity * dt, -1f, 1f);
        }

        private void UpdateMossJolt(float moss, float dt)
        {
            if (moss <= 0.02f)
            {
                onMoss = false;
                return;
            }

            if (!onMoss)
            {
                onMoss = true;
                mossJoltCooldown = NextMossJoltInterval();
            }
            mossJoltCooldown -= dt * moss;
            if (mossJoltCooldown > 0f) return;

            mossJoltCooldown = NextMossJoltInterval();
            int side = Balance == 0f ? RandomSide() : (int)Mathf.Sign(Balance);
            if (Balance != 0f && Random.value < 0.1f)
                side = -side;
            float minSpeed = Mathf.Max(0f, mossJoltSpeed.x);
            float impulse = Random.Range(minSpeed, Mathf.Max(minSpeed, mossJoltSpeed.y));
            driftVelocity += side * impulse * moss;
        }

        private float NextMossJoltInterval()
        {
            float minimum = Mathf.Max(0.05f, mossJoltInterval.x);
            return Random.Range(minimum, Mathf.Max(minimum, mossJoltInterval.y));
        }

        private void UpdateDrift(bool noInput, float dt, float surfaceMultiplier, float accelerationMultiplier)
        {
            float lean = Mathf.Abs(Balance);
            float acceleration = GetDriftAcceleration(dropRecoveryTime > 0f ? Mathf.Min(lean, GreenBalanceLimit) : lean)
                * accelerationMultiplier;
            if (lean <= centerBand)
            {
                if (!noInput) centerDriftDirection = 0;
                if (noInput && centerDriftDirection == 0 && Mathf.Abs(balanceVelocity) <= centerSettleSpeed * balanceSpeedMultiplier)
                {
                    settledTime += dt;
                    if (settledTime * surfaceMultiplier >= centerSettleTime) centerDriftDirection = RandomSide();
                }
                else
                    settledTime = 0f;

                if (centerDriftDirection == 0)
                    driftVelocity = Mathf.MoveTowards(driftVelocity, 0f, centerDriftDamping * dt);
                else
                    driftVelocity += centerDriftDirection * acceleration * dt;
                return;
            }

            settledTime = 0f;
            centerDriftDirection = 0;
            driftVelocity += Mathf.Sign(Balance) * acceleration * dt;
        }

        private float GetDriftAcceleration(float lean)
        {
            if (lean <= GreenBalanceLimit)
                return Mathf.Lerp(greenDriftAcceleration.x, greenDriftAcceleration.y,
                    Mathf.InverseLerp(0f, GreenBalanceLimit, lean));
            if (lean <= FallWarningBalance)
                return Mathf.Lerp(orangeDriftAcceleration.x, orangeDriftAcceleration.y,
                    Mathf.InverseLerp(GreenBalanceLimit, FallWarningBalance, lean));

            return Mathf.Lerp(redDriftAcceleration.x, redDriftAcceleration.y,
                Mathf.InverseLerp(FallWarningBalance, 1f, lean));
        }

        private static int RandomSide() => Random.value < 0.5f ? -1 : 1;

        // FixedUpdate does not run while paused. Clear the hold even if the key stays down.
        private void LateUpdate()
        {
            if (!IsActive || falling) return;
            if (jumpingToBank && !reachedBank && Time.timeScale > 0f)
                sequenceHunter?.AimRavineShot(PredictFinalShotTarget(), Time.unscaledDeltaTime);
            bool inputEnabled = Time.timeScale > 0f && gameInput && gameInput.TraversalEnabled;
            if (!inputEnabled) ClearBalanceInput();
            if (dropAudio != null)
            {
                if (Time.timeScale <= 0f) dropAudio.Pause();
                else dropAudio.UnPause();
            }
            if (hunterAudio != null)
            {
                if (Time.timeScale <= 0f) hunterAudio.Pause();
                else hunterAudio.UnPause();
            }
            if (shotAudio != null)
            {
                if (Time.timeScale <= 0f) shotAudio.Pause();
                else shotAudio.UnPause();
            }
            bool visible = inputEnabled && !jumpingToBank && !reachedBank && !IsHunterView;
            balanceHUD?.Refresh(visible, Balance, takeoffReady, ShotWarningSide != 0 ? shotZone : Vector2.zero);
        }

        private void ClearBalanceInput()
        {
            heldBalanceDirection = pendingTap = 0;
            balanceHoldTime = balanceVelocity = holdVelocity = tapVelocity = 0f;
        }

        private static float EvaluateLeanCurve(AnimationCurve curve, float lean) =>
            Mathf.Clamp01(curve == null ? Mathf.Pow(lean, 1.5f) : curve.Evaluate(lean));

        private bool TryGetSupport(Vector3 point, out RaycastHit hit)
        {
            hit = default;
            if (!logCollider || !logCollider.enabled || !entry || !exit) return false;
            Matrix4x4 matrix = logCollider.transform.localToWorldMatrix;
            if (matrix != supportMatrix)
            {
                // Also support a log moved through its Transform when automatic sync is off.
                Physics.SyncTransforms();
                supportMatrix = matrix;
            }
            Bounds bounds = logCollider.bounds;
            Vector3 origin = new Vector3(point.x, bounds.max.y + 0.5f, point.z);
            return logCollider.Raycast(new Ray(origin, Vector3.down), out hit, bounds.size.y + 1f)
                && hit.normal.y >= 0.35f;
        }

        private void OnDisable() => ResetCrossing();

        internal void ResetCrossing(bool restoreEntryStats = false)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            debugCrossing = false;
#endif
            if (!IsActive) return;
            ResetFinale();
            IsActive = aligning = falling = onMoss = false;
            dropStarted = dropping = false;
            dropTime = dropRecoveryTime = 0f;
            if (logCollider != null) SetLogLift(raisedAngle, 1f);
            if (dropAudio != null) dropAudio.Stop();
            if (pebbles != null) pebbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Balance = lateralOffset = slipSpeed = 0f;
            ClearBalanceInput();
            driftVelocity = settledTime = mossJoltCooldown = 0f;
            centerDriftDirection = 0;
            balanceHUD?.Refresh(false, Balance);
            if (mother != null)
            {
                mother.EndRavineFall();
                mother.EndGuidedMovement();
            }
            if (motherStats != null) motherStats.SetSequenceNeedsFrozen(false);
            if (cubStats != null) cubStats.SetSequenceNeedsFrozen(false);
            ReleaseCrossingCub();
            if (restoreEntryStats)
            {
                if (motherStats != null && entryPlayerStats != null) motherStats.RestoreState(entryPlayerStats);
                if (cubStats != null && entryCubStats != null) cubStats.RestoreState(entryCubStats);
            }
            entryPlayerStats = null;
            entryCubStats = null;
            if (gameController != null) gameController.SetTraversalActive(false);
            if (hud != null && hudWasVisible) hud.SetVisible(true);
            if (inventory != null) inventory.SetVisible(inventoryWasVisible);
        }

        private void OnDestroy()
        {
            balanceHUD?.Destroy();
            if (dropEffects != null) Destroy(dropEffects.gameObject);
        }

        private void OnDrawGizmos()
        {
            if (!entry || !exit || (entry.position - exit.position).sqrMagnitude < 0.0001f) return;
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(entry.position, 0.15f);
            const int segments = 64;
            Vector3 previous = PathPoint(0f);
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 point = PathPoint(t);
                Gizmos.color = Color.Lerp(Color.cyan, new Color(0.5f, 0.84f, 0.2f), MossAtPathPoint(point));
                Gizmos.DrawLine(previous, point);
                previous = point;
            }
            Gizmos.color = Color.cyan;
            Vector3 forward = PathTangent(MidpointProgress).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 middle = PathPoint(MidpointProgress);
            Gizmos.DrawLine(middle, middle - forward * 0.4f + right * 0.2f);
            Gizmos.DrawLine(middle, middle - forward * 0.4f - right * 0.2f);
            Gizmos.color = new Color(1f, 0.55f, 0.2f);
            Gizmos.DrawWireSphere(PathPoint(dropProgress), 0.12f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(exit.position, 0.15f);
            BoxCollider trigger = GetComponent<BoxCollider>();
            if (trigger == null) return;
            Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.6f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Bounds boarding = logCollider != null && !Application.isPlaying ? BoardingTriggerBounds() : new Bounds(trigger.center, trigger.size);
            Gizmos.DrawWireCube(boarding.center, boarding.size);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
