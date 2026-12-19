using System.Collections;
using StayClose.Game.Player;
using StayClose.Game.Hunter;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.Story
{
    public partial class BridgeSequence
    {
        [Header("Záver rokliny")]
        [SerializeField] private EndingSequence ending;
        [SerializeField] private TerrainCollider farBank;
        [SerializeField] private HunterController hunter;
        private HunterController sequenceHunter;
        [SerializeField] private AudioClip hunterCall, hunterShot;
        [Tooltip("Bolt click that warns about the next shot.")]
        [SerializeField] private AudioClip hunterWarning;
        [SerializeField, Range(0.6f, 0.98f)] private float hunterProgress = 0.73f;

        private const float HunterViewDuration = 1.2f;
        private const float ShotSlowScale = 0.6f;
        private const float HunterShotDelay = 1.2f * ShotSlowScale;
        private float shotPreviousScale, impactSlipTime;
        private float ShotWarningStart => HunterViewDuration + bridgeShotsFired * (HunterShotDelay + HunterShotGap);
        private float ShotWarningProgress => Mathf.Clamp01((shotTime - ShotWarningStart) / HunterShotDelay);
        private const float HunterShotGap = 2.1f;
        // The last jump is a fully charged pounce in slow motion. Its times are parts of the flight:
        // 0 is the takeoff, 1 the landing. The time curve is relative to the normal game speed.
        [System.Serializable]
        private class FinalShotSettings
        {
            [Tooltip("Rýchlosť času počas letu (0 odraz, 1 dopad). Hodnota 1 je normálna rýchlosť. Prípravu pred odrazom riadi hodnota v čase 0.")]
            public AnimationCurve timeScale = new AnimationCurve(
                new Keyframe(0f, 0.7f), new Keyframe(0.15f, 0.45f), new Keyframe(0.3f, 0.16f), new Keyframe(0.36f, 0.1f),
                new Keyframe(0.45f, 0.06f), new Keyframe(0.52f, 0.03f), new Keyframe(0.56f, 0.03f), new Keyframe(0.62f, 0.08f),
                new Keyframe(0.72f, 0.3f), new Keyframe(0.86f, 0.7f), new Keyframe(1f, 1f));
            [Tooltip("Kedy poľovník vystrelí a kamera prejde za guľku.")]
            [Range(0f, 1f)] public float fireAt = 0.36f;
            [Tooltip("Kedy guľka zasiahne matku.")]
            [Range(0f, 1f)] public float hitAt = 0.56f;
            [Tooltip("Kedy sa kamera vráti do očí matky, aby bolo vidieť dopad.")]
            [Range(0f, 1f)] public float cameraBackAt = 0.68f;
            [Tooltip("Kamera za guľkou: vzdialenosť za ňou a výška nad ňou v metroch.")]
            public float cameraBehind = 0.28f, cameraAbove = 0.05f;
            [Tooltip("Koľko metrov pred zásahom sa kamera začne otáčať doľava na matku.")]
            [Min(0.1f)] public float turnDistance = 1f;
            [Tooltip("O koľko stupňov sa kamera otočí a v akej vzdialenosti a výške od matky skončí.")]
            public float turnAngle = 80f, turnRadius = 1.5f, turnLift = 0.18f;
        }

        [Header("Posledný výstrel")]
        [SerializeField] private FinalShotSettings finalShot = new FinalShotSettings();
        private const float TakeoffDriftSpeed = 0.64f;
        private const float MotherTakeoffGap = 0.2f;
        private float MotherTakeoffProgress => Mathf.Clamp01(1f - MotherTakeoffGap
            / Mathf.Max(Vector3.ProjectOnPlane(PathTangent(1f), Vector3.up).magnitude, 0.01f));
        [SerializeField, Range(1, 99)] private int shotZoneWidthPercent = 30;
        private Vector2 shotZone;
        private int shotZoneSide;

        private int bridgeShotsFired;
        private int ShotWarningSide => progress < MotherTakeoffProgress && shotTime >= ShotWarningStart
            ? shotZoneSide : 0;

        private bool IsHunterView => shotTime >= 0f && shotTime < HunterViewDuration;
        private bool IsHunterRecovery => shotTime >= HunterViewDuration && dropRecoveryTime > 0f;

        private PlayerCamera finaleCamera;
        private GameObject hunterActor;
        private AudioSource hunterAudio;
        private AudioSource shotAudio;
        // the shot recording starts with a short extra shot, only the second one plays
        private const float HunterShotStart = 0.62f;
        private bool takeoffReady, jumpingToBank, jumpRequested, reachedBank;
        private float shotTime = -1f, jumpTime, jumpFlight, takeoffTimeScale;
        private Vector3 jumpLanding;
        private Quaternion jumpRotation;
        private PlayerController.PouncePlan jumpPlan;
        private Animator motherAnimator;
        private Transform motherHead, motherLeftEar, motherRightEar;
        private RigidbodyInterpolation jumpInterpolation;

        private static float JumpWindup => PlayerController.PounceTakeoffFrame / PlayerController.PounceClipFrameRate;

        private bool AdvanceFinale(float dt)
        {
            if (reachedBank) return true;
            // the jump itself moves in Update, so it stays smooth even when time almost stops
            if (jumpingToBank) return true;
            if (!dropStarted || dropping || aligning) return false;

            float takeoffProgress = MotherTakeoffProgress;
            if (progress < takeoffProgress && progress >= hunterProgress)
            {
                if (shotTime < 0f) BeginHunterShot();
                bool wasHunterView = IsHunterView;
                shotTime += dt;
                if (IsHunterView)
                {
                    return true;
                }
                if (wasHunterView)
                {
                    Balance = slipSpeed = driftVelocity = settledTime = 0f;
                    centerDriftDirection = 0;
                    ClearBalanceInput();
                    mother.GuidedLeanAngle = GetBodyLeanAngle(Balance);
                    dropRecoveryTime = HunterShotDelay * 2f + HunterShotGap + dt;
                    finaleCamera?.ClearStoryView();
                }
                int warningSide = ShotWarningSide;
                if (warningSide != 0 && shotPreviousScale == 0f)
                {
                    AimShotZone();
                    warningSide = shotZoneSide;
                    shotPreviousScale = Time.timeScale;
                    Time.timeScale *= ShotSlowScale;
                    PlayHunterCue(hunterWarning);
                }
                if (warningSide != 0 && ShotWarningProgress >= 0.9999f)
                {
                    EndShotSlowMotion();
                    FireBridgeShot(warningSide);
                }
            }

            if (progress < takeoffProgress) return false;
            EndShotSlowMotion();
            if (crossingCub != null && !cubReachedBank)
            {
                mother.MoveGuided(body.position, body.rotation, 0f, false);
                return true;
            }
            if (!takeoffReady)
            {
                takeoffReady = true;
                ClearBalanceInput();
            }

            if (takeoffTimeScale == 0f)
            {
                takeoffTimeScale = Time.timeScale;
                Time.timeScale *= 0.4f;
            }
            if (jumpRequested)
            {
                jumpRequested = false;
                if (TryGetLanding(out jumpLanding))
                {
                    BeginBankJump();
                    return true;
                }
            }
            float direction = Balance < 0f ? -1f : 1f;
            Balance = Mathf.Clamp(Balance + direction * TakeoffDriftSpeed * dt, -1f, 1f);
            mother.GuidedLeanAngle = GetBodyLeanAngle(Balance);
            mother.MoveGuided(body.position, body.rotation, 0f, false);
            if (Mathf.Abs(Balance) >= 1f) StartFall(direction);
            return true;
        }

        private void BeginHunterShot()
        {
            shotTime = 0f;
            shotZoneSide = 1;
            ClearBalanceInput();
            mother.MoveGuided(body.position, body.rotation, 0f, false);
            finaleCamera = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            Vector3 position = FindHunterGround();
            position += Vector3.up;
            Vector3 target = body.position + Vector3.up * 0.25f;
            Quaternion aim = Quaternion.LookRotation(target - position);
            PlaceSequenceHunter(position - Vector3.up, target);
            Vector3 cameraPosition = position + aim * new Vector3(1.45f, 0.6f, 2.5f);
            finaleCamera?.ShowStoryView(cameraPosition, Quaternion.LookRotation(position + Vector3.up * 0.25f - cameraPosition));
            PlayHunterCue(hunterCall);
        }

        private void PlaceSequenceHunter(Vector3 position, Vector3 target)
        {
            sequenceHunter = hunter != null ? hunter : HunterController.Find(this);
            if (sequenceHunter != null)
                hunterActor = sequenceHunter.BeginRavineSequence(position,
                    Quaternion.LookRotation(Vector3.ProjectOnPlane(target - position, Vector3.up)));
        }

        private Vector3 FindHunterGround()
        {
            Vector3 entrance = PathPoint(0f);
            Vector3 heading = PathHeading(0f);
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            for (float distance = 3.7f; distance <= 8f; distance += 0.5f)
            {
                Vector3 behindEntrance = entrance - heading * distance;
                if (TryGetBankGround(behindEntrance + right * 1.6f, out RaycastHit ground)
                    || TryGetBankGround(behindEntrance, out ground))
                {
                    if (ground.normal.y >= 0.68f && ground.point.y >= entrance.y - 1f)
                        return ground.point;
                }
            }
            return entrance - heading * 3.7f;
        }

        // the hunter aims where the balance cursor is when the red zone appears, the cursor is its middle
        private void AimShotZone()
        {
            float half = Mathf.Clamp(shotZoneWidthPercent, 1, 99) / 200f;
            float cursor = Mathf.InverseLerp(-1f, 1f, Balance);
            float middle = Mathf.Clamp(cursor, half, 1f - half);
            shotZone = new Vector2(middle - half, middle + half);
            shotZoneSide = cursor >= 0.5f ? 1 : -1;
        }

        private void FireBridgeShot(int incomingSide)
        {
            bridgeShotsFired++;
            PlayHunterShot();
            float cursor = Mathf.InverseLerp(-1f, 1f, Balance);
            bool hit = cursor >= shotZone.x && cursor <= shotZone.y;
            Vector3 passing = body.rotation * Vector3.right * (incomingSide * 0.5f);
            ShowShot(hit ? body.worldCenterOfMass : body.worldCenterOfMass + passing, hit);
            if (!hit) return;

            motherStats.ApplyRavineInjury();
            float slipSide = Mathf.Abs(Balance) > 0.001f ? Mathf.Sign(Balance) : incomingSide;
            slipSpeed = slipSide * 1.1f;
            impactSlipTime = 0.32f;
            Balance = Mathf.Clamp(Balance + slipSide * 0.32f, -0.82f, 0.82f);
            ClearBalanceInput();
            driftVelocity = 0f;
            dropRecoveryTime = Mathf.Max(dropRecoveryTime, 0.8f);
        }

        private void ShowShot(Vector3 target, bool hits)
        {
            if (sequenceHunter != null)
                sequenceHunter.ShowShot(target, hits);
        }

        private void PlayHunterShot()
        {
            if (hunterShot == null) return;
            if (shotAudio == null) shotAudio = (hunterActor != null ? hunterActor : gameObject).AddComponent<AudioSource>();
            shotAudio.Stop();
            shotAudio.clip = hunterShot;
            shotAudio.time = Mathf.Min(HunterShotStart, hunterShot.length - 0.05f);
            shotAudio.Play();
        }

        private void PlayHunterCue(AudioClip clip)
        {
            if (clip == null) return;
            if (hunterAudio == null) hunterAudio = (hunterActor != null ? hunterActor : gameObject).AddComponent<AudioSource>();
            // one-shots so the shot does not cut off the warning
            hunterAudio.PlayOneShot(clip);
        }

        private bool TryGetLanding(out Vector3 landing)
        {
            bool found = TryFindBankEdge(out landing);
            landing += Vector3.up * (surfaceOffset - mother.GuidedFootOffset);
            return found;
        }

        private bool TryFindBankEdge(out Vector3 ground)
        {
            Vector3 edge = PathPoint(1f);
            Vector3 heading = PathHeading(1f);
            for (float distance = 0.5f; distance <= 8f; distance += 0.15f)
            {
                if (!TryGetBankGround(edge + heading * distance, out RaycastHit hit)
                    || hit.normal.y < 0.68f || hit.point.y < edge.y - 0.75f
                    || !TryGetBankGround(hit.point + heading * 0.6f, out RaycastHit inland)
                    || Mathf.Abs(inland.point.y - hit.point.y) > 0.4f)
                    continue;

                ground = hit.point;
                return true;
            }
            ground = default;
            return false;
        }

        private bool TryGetBankGround(Vector3 point, out RaycastHit hit)
        {
            hit = default;
            return farBank != null && farBank.Raycast(new Ray(point + Vector3.up * 7f, Vector3.down), out hit, 15f);
        }

        // a fully charged pounce: the windup on the log, then the pounce arc onto the bank
        private void BeginBankJump()
        {
            Vector3 start = body.position;
            jumpRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(jumpLanding - start, Vector3.up));
            jumpPlan = new PlayerController.PouncePlan
            {
                Start = start,
                Landing = jumpLanding,
                Rotation = jumpRotation,
                Height = mother.PounceHeight,
                Duration = Mathf.Max(0.01f, mother.PounceDuration),
                HasGround = true,
                IsClear = true
            };
            jumpingToBank = true;
            jumpTime = jumpFlight = 0f;
            // the body is moved every frame, physics interpolation would lag behind in the slow motion
            jumpInterpolation = body.interpolation;
            body.interpolation = RigidbodyInterpolation.None;
            mother.GuidedLeanAngle = 0f;
            motherAnimator = mother.GetComponentInChildren<Animator>();
            motherHead = ActorAnimation.FindFoxHead(motherAnimator);
            motherLeftEar = motherHead != null ? motherHead.Find("Ear_L") : null;
            motherRightEar = motherHead != null ? motherHead.Find("Ear_R") : null;
            if (motherAnimator != null)
            {
                motherAnimator.SetFloat(ActorAnimation.PounceProgress, 0f);
                ActorAnimation.BlendToAction(motherAnimator, ActorAnimation.PounceState, 0.1f);
            }
            SetSlowMotion(takeoffTimeScale * JumpTimeScale(0f));
        }

        private float JumpTimeScale(float flight)
        {
            float scale = finalShot.timeScale != null && finalShot.timeScale.length > 0 ? finalShot.timeScale.Evaluate(flight) : 1f;
            return Mathf.Clamp(scale, 0.005f, 1f);
        }

        private void AdvanceBankJump(float dt)
        {
            jumpTime += dt;
            float windup = JumpWindup;
            bool flying = jumpTime >= windup;
            float previousFlight = jumpFlight;
            jumpFlight = flying ? Mathf.Clamp01((jumpTime - windup) / jumpPlan.Duration) : 0f;
            float frame = flying
                ? Mathf.Lerp(PlayerController.PounceTakeoffFrame, PlayerController.PounceContactFrame, jumpFlight)
                : jumpTime * PlayerController.PounceClipFrameRate;
            if (motherAnimator != null) motherAnimator.SetFloat(ActorAnimation.PounceProgress, frame / PlayerController.PounceLastFrame);
            SetSlowMotion(takeoffTimeScale * JumpTimeScale(jumpFlight));

            // the log springs up when her weight leaves it
            float release = flying ? Mathf.Clamp01((jumpTime - windup) / 0.55f) : 0f;
            float shake = 0.18f * Mathf.Sin(release * Mathf.PI * 4f) * (1f - release);
            SetLogLift(shake - 15f * release * release);

            Vector3 position = PlayerController.GetPouncePosition(jumpPlan, jumpFlight);
            mother.transform.SetPositionAndRotation(position, jumpRotation);
            body.position = position;
            body.rotation = jumpRotation;

            if (previousFlight < finalShot.fireAt && jumpFlight >= finalShot.fireAt) FireFinalBullet();
            UpdateFinalBullet();
            if (jumpFlight < 1f) return;

            reachedBank = true;
            takeoffReady = false;
            body.interpolation = jumpInterpolation;
            mother.MoveGuided(position, jumpRotation, 0f, false);
            EndTakeoffSlowMotion();
            AudioController.Instance?.PlayLanding(0.4f);
            balanceHUD?.Refresh(false, Balance);
            if (bulletPhase != BulletDone) FinishFinalBullet();
            finaleCamera = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            PlayBankEnding(finaleCamera);
        }

        private void PlayBankEnding(PlayerCamera camera)
        {
            var cub = crossingCub;
            ReleaseCrossingCub();
            if (ending != null) ending.Play(gameController, mother, cub, camera, farBank, jumpLanding, jumpRotation);
        }

        private void EndTakeoffSlowMotion()
        {
            if (takeoffTimeScale == 0f) return;
            SetSlowMotion(takeoffTimeScale);
            takeoffTimeScale = 0f;
        }

        // a paused game gets the new scale back when it resumes
        private void SetSlowMotion(float scale)
        {
            if (scale <= 0f) return;
            if (Time.timeScale > 0f) Time.timeScale = scale;
            else gameController?.RestorePausedTimeScale(scale);
        }

        private const int BulletNone = 0, BulletFlying = 1, BulletClosing = 2, BulletHit = 3, BulletDone = 4;
        private int bulletPhase;
        private Transform finalBullet;
        private Vector3 bulletStart, bulletEnd, cameraOffset;

        private Vector3 MotherHitPoint
        {
            get
            {
                if (motherLeftEar != null && motherRightEar != null)
                    return (motherLeftEar.position + motherRightEar.position) * 0.5f;
                if (motherHead != null) return motherHead.position + Vector3.up * 0.05f;
                return body.position + Vector3.up * 0.48f;
            }
        }

        private Vector3 PredictFinalShotTarget()
        {
            float hitAt = Mathf.Max(finalShot.hitAt, finalShot.fireAt);
            if (jumpFlight >= hitAt) return MotherHitPoint;
            return PlayerController.GetPouncePosition(jumpPlan, hitAt) + (MotherHitPoint - body.position);
        }

        private void FireFinalBullet()
        {
            PlayHunterShot();
            finaleCamera = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            bulletEnd = PredictFinalShotTarget();
            sequenceHunter?.AimRavineShot(bulletEnd, Time.unscaledDeltaTime);
            finalBullet = sequenceHunter != null ? sequenceHunter.CreateSequenceBullet() : null;
            bulletStart = finalBullet != null ? finalBullet.position : MotherHitPoint;
            if (finalBullet == null) ShowShot(bulletEnd, true);
            bulletPhase = BulletFlying;
        }

        private void UpdateFinalBullet()
        {
            if (bulletPhase == BulletNone || bulletPhase == BulletDone) return;
            Vector3 target = MotherHitPoint;
            if (bulletPhase != BulletHit) bulletEnd = PredictFinalShotTarget();
            Vector3 path = bulletEnd - bulletStart;
            Vector3 direction = path.sqrMagnitude > 0.0001f ? path.normalized : body.transform.forward;
            float turn = 1f;
            if (bulletPhase != BulletHit)
            {
                float travel = Mathf.InverseLerp(finalShot.fireAt, Mathf.Max(finalShot.hitAt, finalShot.fireAt + 0.001f), jumpFlight);
                Vector3 bulletPosition = Vector3.Lerp(bulletStart, bulletEnd, travel);
                if (finalBullet != null) finalBullet.position = bulletPosition;
                float remaining = Vector3.Distance(bulletPosition, bulletEnd);
                if (bulletPhase == BulletFlying)
                {
                    Vector3 behind = bulletPosition - direction * finalShot.cameraBehind + Vector3.up * finalShot.cameraAbove;
                    if (remaining > finalShot.turnDistance && travel < 1f)
                    {
                        finaleCamera?.ShowStoryView(behind, Quaternion.LookRotation(target - behind));
                        return;
                    }
                    bulletPhase = BulletClosing;
                    cameraOffset = behind - target;
                }
                turn = Mathf.SmoothStep(0f, 1f, 1f - remaining / finalShot.turnDistance);
                if (travel >= 1f)
                {
                    HitMother(direction);
                    if (finalBullet != null) Destroy(finalBullet.gameObject);
                    finalBullet = null;
                    bulletPhase = BulletHit;
                    turn = 1f;
                }
            }

            // the camera turns from behind the bullet to the left, onto the mother's side, and stays with her
            Vector3 offset = Quaternion.AngleAxis(-finalShot.turnAngle * turn, Vector3.up) * cameraOffset;
            offset = offset.normalized * Mathf.Lerp(cameraOffset.magnitude, finalShot.turnRadius, turn) + Vector3.up * (finalShot.turnLift * turn);
            Vector3 position = target + offset;
            finaleCamera?.ShowStoryView(position, Quaternion.LookRotation(target - position));
            if (bulletPhase == BulletHit && jumpFlight >= finalShot.cameraBackAt) FinishFinalBullet();
        }

        // also used when the jump lands before the shot finished, so the mother is always hit
        private void FinishFinalBullet()
        {
            if (bulletPhase == BulletFlying || bulletPhase == BulletClosing)
                HitMother(bulletEnd - bulletStart);
            else if (bulletPhase == BulletNone)
            {
                PlayHunterShot();
                ShowShot(MotherHitPoint, true);
                HitMother(body.transform.forward);
            }
            if (finalBullet != null) Destroy(finalBullet.gameObject);
            finalBullet = null;
            bulletPhase = BulletDone;
            finaleCamera?.ClearStoryView();
        }

        private void HitMother(Vector3 direction)
        {
            motherStats.ApplyRavineInjury(lethalEnding: true);
            hud?.HideBloodVignette(true);
            if (ending == null) return;
            ending.StartSongAfterShot();
            Material blood = ending.BloodMaterial;
            float effectEndsAt = Time.unscaledTime;
            if (blood != null)
            {
                effectEndsAt += BloodSprayDuration;
                StartCoroutine(SprayBlood(MotherHitPoint, direction.normalized, blood, effectEndsAt));
            }
            ending.AllowCubTurnAfter(effectEndsAt);
        }

        private const float BloodSprayDuration = 0.9f;

        // a few drops fly out where the bullet hit, so the wound is seen in the slow motion
        private IEnumerator SprayBlood(Vector3 point, Vector3 direction, Material material, float endsAt)
        {
            var drops = new Transform[10];
            var velocities = new Vector3[drops.Length];
            var sizes = new float[drops.Length];
            for (int i = 0; i < drops.Length; i++)
            {
                GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                drop.name = "Blood Spray";
                Destroy(drop.GetComponent<Collider>());
                drop.GetComponent<Renderer>().sharedMaterial = material;
                drop.transform.position = point;
                sizes[i] = Random.Range(0.015f, 0.03f);
                drop.transform.localScale = Vector3.one * sizes[i];
                drops[i] = drop.transform;
                velocities[i] = (direction * 0.6f + Random.insideUnitSphere * 0.45f + Vector3.up * 0.2f) * 0.5f;
            }
            while (Time.unscaledTime < endsAt)
            {
                float fade = Mathf.Clamp01((endsAt - Time.unscaledTime) / BloodSprayDuration);
                for (int i = 0; i < drops.Length; i++)
                {
                    if (drops[i] == null) continue;
                    drops[i].position += velocities[i] * Time.unscaledDeltaTime;
                    drops[i].localScale = Vector3.one * (sizes[i] * fade);
                }
                yield return null;
            }
            foreach (Transform drop in drops)
                if (drop != null) Destroy(drop.gameObject);
        }

        private void EndShotSlowMotion()
        {
            if (shotPreviousScale == 0f) return;
            if (Time.timeScale > 0f) Time.timeScale = shotPreviousScale;
            else gameController?.RestorePausedTimeScale(shotPreviousScale);
            shotPreviousScale = 0f;
        }

        private void ResetFinale()
        {
            EndTakeoffSlowMotion();
            EndShotSlowMotion();
            impactSlipTime = 0f;
            if (finaleCamera != null) finaleCamera.ClearStoryView();
            if (sequenceHunter != null) sequenceHunter.EndRavineSequence();
            sequenceHunter = null;
            hunterActor = null;
            if (hunterAudio != null) Destroy(hunterAudio);
            hunterAudio = null;
            if (shotAudio != null) Destroy(shotAudio);
            shotAudio = null;
            if (finalBullet != null) Destroy(finalBullet.gameObject);
            finalBullet = null;
            bulletPhase = BulletNone;
            ending?.ResetCubTurnTime();
            if (jumpingToBank && !reachedBank && body != null) body.interpolation = jumpInterpolation;
            if (hud != null) hud.HideBloodVignette(false);
            bridgeShotsFired = 0;
            shotTime = -1f;
            takeoffReady = jumpRequested = jumpingToBank = reachedBank = false;
        }
    }
}
