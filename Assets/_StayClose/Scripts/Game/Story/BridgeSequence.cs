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
    public class BridgeSequence : MonoBehaviour
    {
        internal const float GreenBalanceLimit = 0.05f;
        private const float FallWarningBalance = 0.75f;
        private const float LeanAtOrangeStart = 1f;
        private const float LeanAtRedStart = 14f;

        [Header("Trasa na kmeni")]
        [SerializeField] private Collider logCollider;
        [SerializeField] private BridgeLogSurface logSurface;
        [SerializeField] private Transform entry;
        [SerializeField] private Transform exit;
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
        [Tooltip("Maximálne dočasné vychýlenie Balance pri jemnom povolení labky v stoji.")]
        [SerializeField, InspectorName("Vychýlenie pri povolení labky"), Range(0f, 0.15f)]
        private float idlePawImbalance = 0.035f;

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
        [SerializeField, Min(0f)] private float pawSlipImpulse = 0.22f;
        [Tooltip("Minimálny a maximálny odstup medzi výraznými pošmyknutiami v sekundách.")]
        [SerializeField] private Vector2 pawSlipInterval = new Vector2(4f, 6f);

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
        [Tooltip("Rezerva pri okraji navyse k polovici sirky tela matky, v metroch.")]
        [SerializeField, Min(0f)] private float pawEdgeMargin = 0.045f;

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
        [SerializeField, Range(0f, 1f)] private float minimumApproachDot = 0.65f;

        private Rigidbody body;
        private Vector3 loweredLogPosition, logPivot;
        private Quaternion loweredLogRotation;
        private bool dropStarted, dropping;
        private float dropTime, dropRecoveryTime;
        private AudioSource dropAudio;
        private ParticleSystem pebbles;
        private Transform dropEffects;
        private SaveManager saveManager;
        private PlayerStatsSaveData entryPlayerStats;
        private CubStatsSaveData entryCubStats;
        private bool falling;
        private float fallTime;
        private PlayerStats motherStats;
        private ActorAnimation actorAnimation;
        private GroundTilt groundTilt;
        private BoxCollider entranceTrigger;
        private bool trackingApproach;
        private bool approachedFromBank;
        private Vector3 previousApproachPosition;
        private bool consumed;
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
        private float controlledBalance;
        private float settledTime;
        private int centerDriftDirection;
        private int pendingTap;
        private float pawSlipCooldown;
        private bool pawSlipRequested;
        private float mossJoltCooldown;
        private bool onMoss;
        private float lateralOffset;
        private float slipSpeed;

        public bool IsActive { get; private set; }
        public bool IsAtTakeoff => IsActive && !aligning && progress >= 1f;
        // Negative leans left, positive leans right, relative to the direction of crossing.
        public float Balance { get; private set; }

        private void Start()
        {
            entranceTrigger = GetComponent<BoxCollider>();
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
            groundTilt = mother.GetComponent<GroundTilt>();
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saveManager);
            Transform log = logCollider.transform;
            loweredLogPosition = log.position;
            loweredLogRotation = log.rotation;
            logPivot = PathPoint(0f);
            SetLogLift(raisedAngle);
        }

        private bool IsMotherBody(Collider other) => mother != null
            && other == mother.GetComponent<BoxCollider>();

        private void OnTriggerEnter(Collider other)
        {
            if (!enabled || consumed || !IsMotherBody(other)) return;
            previousApproachPosition = body.position;
            trackingApproach = true;
            approachedFromBank = SignedEntryDistance(body.position) < -0.02f;
        }

        private void OnTriggerExit(Collider other)
        {
            if (IsMotherBody(other)) trackingApproach = approachedFromBank = false;
        }

        private void OnTriggerStay(Collider other)
        {
            if (!enabled || consumed || !IsMotherBody(other)) return;
            if (!trackingApproach)
            {
                // Trigger stay can be the first callback after a script reload.
                OnTriggerEnter(other);
                return;
            }
            Vector3 position = body.position;
            float distance = SignedEntryDistance(position);
            Vector3 motion = Vector3.ProjectOnPlane(position - previousApproachPosition, Vector3.up);
            previousApproachPosition = position;
            if (distance < -0.02f) approachedFromBank = true;
            // Keep the bank approach until the fox has stepped onto the start of the log.
            // Ground contact and foot height may only become valid after crossing the gate.
            float boardingLength = Mathf.Max(0f, SignedEntryDistance(entry.position)) + 0.3f;
            if (!approachedFromBank || distance < 0f || distance > boardingLength || motion.sqrMagnitude < 0.000001f)
                return;

            Vector3 forward = PathHeading(0f);
            Vector3 lateral = Vector3.Cross(Vector3.up, forward);
            bool valid = gameInput.GameplayEnabled && !gameController.IsPaused && !gameController.IsDayTransitionOpen
                && !gameController.IsDenMenuOpen && !gameController.IsInventoryOpen && !gameController.IsTraversalActive
                && mother.IsGrounded && !mother.IsMovementLocked && !mother.IsFlying && !mother.IsPouncing()
                && motherStats != null && motherStats.IsAlive() && (cubStats == null || cubStats.IsAlive())
                && (actorAnimation == null || !actorAnimation.IsBusy)
                && Mathf.Abs(Vector3.Dot(position - transform.position, lateral)) <= entryHalfWidth
                && Vector3.Dot(motion.normalized, forward) >= minimumApproachDot;
            if (!valid || !TryGetSupport(PathPoint(0f), out RaycastHit support)) return;
            float footHeight = position.y + mother.GuidedFootOffset;
            if (Mathf.Abs(footHeight - support.point.y) > entryHeightTolerance) return;
            BeginCrossing();
        }

        private float SignedEntryDistance(Vector3 position) => Vector3.Dot(position - transform.position, PathHeading(0f));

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

        private void BeginCrossing()
        {
            if (!StartCrossing(RavineCheckpoint.Entrance, true)) return;
            SaveCheckpoint(RavineCheckpoint.Entrance);
        }

        private bool StartCrossing(RavineCheckpoint checkpoint, bool align)
        {
            if (consumed || !mother.BeginGuidedMovement(logCollider)) return false;
            consumed = IsActive = true;
            aligning = align;
            progress = ProgressAt(checkpoint);
            alignmentTime = 0f;
            pawSlipCooldown = NextPawSlipInterval();
            alignmentStartPosition = body.position;
            alignmentStartRotation = body.rotation;
            mother.GetComponent<PlayerHunt>()?.CancelHunt();
            mother.GetComponent<PlayerScent>()?.StopScent();
            gameController.SetTraversalActive(true);
            entryPlayerStats = motherStats.CaptureState();
            entryCubStats = cubStats != null ? cubStats.CaptureState() : null;
            motherStats.SetSequenceNeedsFrozen(true);
            if (cubStats != null) cubStats.SetSequenceNeedsFrozen(true);
            hudWasVisible = hud != null && hud.gameObject.activeSelf;
            inventoryWasVisible = inventory != null && inventory.IsHUDVisible;
            if (hud != null) hud.SetVisible(false);
            if (inventory != null) inventory.SetVisible(false);

            Canvas canvas = inventory != null ? inventory.GetComponentInParent<Canvas>() : null;
            if (canvas == null && hud != null) canvas = hud.GetComponentInParent<Canvas>(true);
            if (canvas != null && balanceHUD == null)
                balanceHUD = new BridgeBalanceHUD(canvas.rootCanvas, inventory != null ? inventory.UIFont : null);
            return true;
        }

        private static float ProgressAt(RavineCheckpoint checkpoint) =>
            checkpoint == RavineCheckpoint.Midpoint ? 0.5f : 0f;

        internal bool TryGetCheckpointPose(RavineCheckpoint checkpoint, out PlayerMovementSaveData pose)
        {
            pose = null;
            if (!isActiveAndEnabled || !mother || !entry || !exit || !logCollider
                || (checkpoint != RavineCheckpoint.Entrance && checkpoint != RavineCheckpoint.Midpoint))
                return false;
            float t = ProgressAt(checkpoint);
            if (!TryGetSupport(PathPoint(t), out RaycastHit support)) return false;
            pose = new PlayerMovementSaveData
            {
                position = support.point + Vector3.up * (surfaceOffset - mother.GuidedFootOffset),
                rotation = Quaternion.LookRotation(PathHeading(t), Vector3.up)
            };
            return true;
        }

        private void SaveCheckpoint(RavineCheckpoint checkpoint)
        {
            if (saveManager != null && TryGetCheckpointPose(checkpoint, out PlayerMovementSaveData pose))
                saveManager.TryCreateRavineCheckpoint(checkpoint, pose, entryPlayerStats, entryCubStats);
        }

        internal void ResumeCheckpoint(RavineCheckpoint checkpoint, PlayerStatsSaveData savedEntryPlayerStats,
            CubStatsSaveData savedEntryCubStats)
        {
            if (!TryGetCheckpointPose(checkpoint, out PlayerMovementSaveData pose)) return;
            mother.SetMovementLocked(false);
            mother.Teleport(pose.position, pose.rotation);
            if (!StartCrossing(checkpoint, false)) return;
            if (savedEntryPlayerStats != null) entryPlayerStats = savedEntryPlayerStats;
            if (savedEntryCubStats != null) entryCubStats = savedEntryCubStats;
            if (TryGetSupport(PathPoint(progress), out RaycastHit support))
                mother.MoveGuided(pose.position, pose.rotation, support, 0f, false, Vector3.zero);
        }

        private void StartFall(float side)
        {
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
                    if (saveManager != null) saveManager.CancelRavineEntranceCheckpoint();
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
            if (!aligning && !dropStarted && progress >= dropProgress) BeginLogDrop();
            if (dropping)
            {
                AdvanceLogDrop(dt);
                return;
            }
            float nextProgress = NextPathProgress(dt);
            Vector3 pathPoint = PathPoint(nextProgress);
            Vector3 heading = PathHeading(nextProgress);
            float moss = MossAtPathPoint(pathPoint);
            UpdateBalance(GameInput.ReadTraversalBalanceDirection(), pendingTap, dt, moss);
            pendingTap = 0;
            float pawGive = groundTilt != null ? groundTilt.IdlePawGive : 0f;
            Balance = Mathf.Clamp(controlledBalance + pawGive * idlePawImbalance, -1f, 1f);
            mother.GuidedBalance = Balance;
            mother.GuidedLeanAngle = GetBodyLeanAngle(Balance);
            if (!aligning && Mathf.Abs(Balance) >= 1f)
            {
                StartFall(Mathf.Sign(Balance));
                return;
            }

            Vector3 lateralVelocity = Vector3.zero;
            // Query this collider directly. Terrain and neighbouring colliders cannot become support.
            if (!TryGetSupport(pathPoint, out RaycastHit support)
                || (!aligning && !TryUpdateSlip(pathPoint, heading, dt, moss, ref support, out lateralVelocity)))
            {
                mother.MoveGuided(body.position, body.rotation, 0f, aligning, Vector3.zero);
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
            bool reachedMidpoint = progress < 0.5f && nextProgress >= 0.5f;
            progress = nextProgress;
            mother.MoveGuided(target, rotation, support, speed, aligning, lateralVelocity);
            if (reachedMidpoint) SaveCheckpoint(RavineCheckpoint.Midpoint);
        }

        private void BeginLogDrop()
        {
            dropStarted = dropping = true;
            dropTime = 0f;
            ClearBalanceInput();
            PlayDropEffects();
        }

        private void SetLogLift(float degrees)
        {
            Quaternion lift = Quaternion.AngleAxis(-degrees, loweredLogRotation * Vector3.right);
            logCollider.transform.SetPositionAndRotation(logPivot + lift * (loweredLogPosition - logPivot),
                lift * loweredLogRotation);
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
            SetLogLift(raisedAngle * (1f - t * t) + shake + rebound);

            Vector3 point = PathPoint(progress);
            Vector3 heading = PathHeading(progress);
            if (TryGetSupport(point, out RaycastHit support))
            {
                Vector3 right = Vector3.Cross(support.normal, heading).normalized;
                if (lateralOffset != 0f && TryGetSupport(point + right * lateralOffset, out RaycastHit shifted))
                    support = shifted;
                Vector3 position = support.point + Vector3.up * (surfaceOffset - mother.GuidedFootOffset);
                mother.MoveGuided(position, Quaternion.LookRotation(heading, Vector3.up), support, 0f, false, Vector3.zero);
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
            if (bankCrack != null) dropAudio.Play();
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
            if (aligning || progress >= 1f || !GameInput.IsTraversalForwardHeld()) return progress;
            float metersPerProgress = PathTangent(progress).magnitude;
            if (metersPerProgress <= 0.001f) return progress;

            float step = mother.StealthSpeed * dt / metersPerProgress;
            return Mathf.MoveTowards(progress, 1f, step);
        }

        private bool TryUpdateSlip(Vector3 pathPoint, Vector3 heading, float dt, float moss,
            ref RaycastHit support, out Vector3 lateralVelocity)
        {
            lateralVelocity = Vector3.zero;
            Transform log = logCollider.transform;
            Vector3 right = Vector3.Cross(support.normal, heading).normalized;
            float lean = Mathf.Abs(Balance);
            float strength = EvaluateLeanCurve(slipCurve, lean);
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
            float nextOffset = LimitSlipOffset(previousOffset + slipSpeed * dt, log, localZ);
            if (nextOffset != 0f)
            {
                if (!TryGetSupport(pathPoint + right * nextOffset, out RaycastHit shiftedSupport)
                    || Vector3.Dot(shiftedSupport.normal, support.normal) < 0.95f)
                {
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
            lateralVelocity = right * ((nextOffset - previousOffset) / dt);
            return true;
        }

        // Temporary boundary until leaving the usable top triggers a fall.
        private float LimitSlipOffset(float requestedOffset, Transform log, float localZ)
        {
            float usableWidth = logSurface != null && logSurface.isActiveAndEnabled
                ? logSurface.WorldTopHalfWidth(localZ, topHalfWidth)
                : log.TransformVector(Vector3.right * topHalfWidth).magnitude;
            // On narrow wood the collider and margin can take up the entire crown.
            // Allow a small shift of the center while the support ray still checks the actual top.
            float limit = Mathf.Max(usableWidth * 0.15f, usableWidth - mother.GuidedHalfWidth - pawEdgeMargin);
            float offset = Mathf.Clamp(requestedOffset, -limit, limit);
            if ((offset >= limit && slipSpeed > 0f) || (offset <= -limit && slipSpeed < 0f))
                slipSpeed = 0f;
            return offset;
        }

        private void Update()
        {
            if (!IsActive || falling || dropping || Time.timeScale <= 0f || !gameInput || !gameInput.TraversalEnabled) return;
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
                if (dropRecoveryTime <= 0f) UpdatePawSlip(dt);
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
            controlledBalance = Mathf.Clamp(controlledBalance + balanceVelocity * dt, -1f, 1f);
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
            float lean = Mathf.Abs(controlledBalance);
            float accelerationBalance = Mathf.Abs(Balance);
            if (dropRecoveryTime > 0f) accelerationBalance = Mathf.Min(accelerationBalance, GreenBalanceLimit);
            float acceleration = GetDriftAcceleration(accelerationBalance) * accelerationMultiplier;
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
            driftVelocity += Mathf.Sign(controlledBalance) * acceleration * dt;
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

        private void UpdatePawSlip(float dt)
        {
            if (groundTilt == null || pawSlipImpulse <= 0f) return;

            int slippedSide = groundTilt.TakePawSlip();
            if (slippedSide != 0)
            {
                int side = Mathf.Abs(Balance) <= centerBand ? slippedSide : (int)Mathf.Sign(Balance);
                driftVelocity += side * pawSlipImpulse;
                pawSlipRequested = false;
                pawSlipCooldown = NextPawSlipInterval();
                return;
            }

            pawSlipCooldown = Mathf.Max(0f, pawSlipCooldown - dt);
            if (pawSlipRequested)
            {
                // While waiting for a planted paw, follow the current side outside the center band.
                if (Mathf.Abs(Balance) > centerBand)
                    groundTilt.RequestPawSlip((int)Mathf.Sign(Balance));
            }
            else if (pawSlipCooldown <= 0f)
            {
                int side = Mathf.Abs(Balance) <= centerBand ? RandomSide() : (int)Mathf.Sign(Balance);
                groundTilt.RequestPawSlip(side);
                pawSlipRequested = true;
            }
        }

        private float NextPawSlipInterval() =>
            Random.Range(Mathf.Max(0.1f, pawSlipInterval.x), Mathf.Max(0.1f, pawSlipInterval.x, pawSlipInterval.y));

        private static int RandomSide() => Random.value < 0.5f ? -1 : 1;

        // FixedUpdate does not run while paused. Clear the hold even if the key stays down.
        private void LateUpdate()
        {
            if (!IsActive || falling) return;
            bool inputEnabled = Time.timeScale > 0f && gameInput && gameInput.TraversalEnabled;
            if (!inputEnabled) ClearBalanceInput();
            if (dropAudio != null)
            {
                if (Time.timeScale <= 0f) dropAudio.Pause();
                else dropAudio.UnPause();
            }
            balanceHUD?.Refresh(inputEnabled, Balance);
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
            trackingApproach = approachedFromBank = false;
            consumed = false;
            if (!IsActive) return;
            IsActive = aligning = falling = onMoss = pawSlipRequested = false;
            dropStarted = dropping = false;
            dropTime = dropRecoveryTime = 0f;
            if (logCollider != null) SetLogLift(raisedAngle);
            if (dropAudio != null) dropAudio.Stop();
            if (pebbles != null) pebbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Balance = controlledBalance = lateralOffset = slipSpeed = 0f;
            balanceVelocity = driftVelocity = holdVelocity = tapVelocity = 0f;
            balanceHoldTime = settledTime = mossJoltCooldown = 0f;
            heldBalanceDirection = pendingTap = centerDriftDirection = 0;
            balanceHUD?.Refresh(false, Balance);
            if (mother != null)
            {
                mother.EndRavineFall();
                mother.EndGuidedMovement();
            }
            if (groundTilt != null) groundTilt.ResetBridgeContacts();
            if (motherStats != null) motherStats.SetSequenceNeedsFrozen(false);
            if (cubStats != null) cubStats.SetSequenceNeedsFrozen(false);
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
            Vector3 forward = PathTangent(0.5f).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 middle = PathPoint(0.5f);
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
            Gizmos.DrawWireCube(trigger.center, trigger.size);
            Gizmos.matrix = Matrix4x4.identity;
            // The narrow gate is checked against the feet, not just collider overlap.
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.LookRotation(PathHeading(0f)), Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero,
                new Vector3(entryHalfWidth * 2f, entryHeightTolerance * 2f, 0.02f));
            Gizmos.matrix = Matrix4x4.identity;
        }
    }
}
