using StayClose.Game.Player;
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.Story
{
    public partial class BridgeSequence
    {
        [Header("Záver rokliny")]
        [SerializeField] private EndingSequence ending;
        [SerializeField] private TerrainCollider farBank;
        [SerializeField] private MeshRenderer hunterVisual;
        [SerializeField] private AudioClip hunterCall, hunterShot;
        [SerializeField, Range(0.6f, 0.98f)] private float hunterProgress = 0.73f;

        [Header("Shot Warning UI")]
        [SerializeField] private RectTransform shotWarningFrame;
        [SerializeField] private Animation shotWarningFlight;

        private void RefreshShotWarning(int side, float progress = 0f)
        {
            if (shotWarningFrame == null) return;
            bool visible = side != 0 && shotWarningFlight != null && shotWarningFlight.clip != null;
            if (shotWarningFrame.gameObject.activeSelf != visible)
                shotWarningFrame.gameObject.SetActive(visible);
            if (!visible) return;

            shotWarningFrame.anchorMin = shotWarningFrame.anchorMax =
                new Vector2(side > 0 ? 1f : 0f, shotWarningFrame.anchorMin.y);
            shotWarningFrame.localScale = new Vector3(-side, 1f, 1f);
            AnimationClip clip = shotWarningFlight.clip;
            clip.SampleAnimation(shotWarningFlight.gameObject, Mathf.Clamp01(progress) * clip.length);
        }

        private const float HunterViewDuration = 1.2f;
        private const float ShotSlowScale = 0.6f;
        private const float HunterShotDelay = 1.2f * ShotSlowScale;
        private float shotPreviousScale, impactSlipTime;
        private float ShotWarningStart => HunterViewDuration + bridgeShotsFired * (HunterShotDelay + HunterShotGap);
        private float ShotWarningProgress => Mathf.Clamp01((shotTime - ShotWarningStart) / HunterShotDelay);
        private const float HunterShotGap = 2.1f;
        private const float JumpShotTime = 0.32f;
        [SerializeField, Range(1, 99)] private int shotZoneWidthPercent = 30;
        private Vector2 shotZone;
        private int shotZoneSide;

        private int bridgeShotsFired;
        private int ShotWarningSide => progress < 1f && shotTime >= ShotWarningStart
            ? shotZoneSide : 0;

        private bool IsHunterView => shotTime >= 0f && shotTime < HunterViewDuration;
        private bool IsHunterRecovery => shotTime >= HunterViewDuration && dropRecoveryTime > 0f;

        private PlayerCamera finaleCamera;
        private GameObject hunterActor;
        private AudioSource hunterAudio;
        private Transform hunterAimProp;
        private Quaternion hunterAimRotation;
        private bool takeoffReady, jumpingToBank, jumpRequested, reachedBank;
        private float shotTime = -1f, jumpTime, takeoffTimeScale;
        private Vector3 jumpStart, jumpLanding;
        private Quaternion jumpRotation;

        private bool AdvanceFinale(float dt)
        {
            if (reachedBank) return true;
            if (jumpingToBank)
            {
                AdvanceBankJump(dt);
                return true;
            }
            if (!dropStarted || dropping || aligning) return false;

            if (progress < 1f && progress >= hunterProgress)
            {
                if (shotTime < 0f) BeginHunterShot();
                bool wasHunterView = IsHunterView;
                shotTime += dt;
                if (IsHunterView)
                {
                    if (hunterAimProp != null)
                        hunterAimProp.rotation = hunterAimRotation * Quaternion.AngleAxis(
                            Mathf.Lerp(30f, 0f, Mathf.SmoothStep(0f, 1f, shotTime / 0.75f)), Vector3.right);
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
                    shotPreviousScale = Time.timeScale;
                    Time.timeScale *= ShotSlowScale;
                    PlayHunterCue(hunterShot);
                }
                if (warningSide != 0 && ShotWarningProgress >= 0.9999f)
                {
                    EndShotSlowMotion();
                    FireBridgeShot(warningSide);
                }
            }

            if (progress < 1f) return false;
            EndShotSlowMotion();
            if (!takeoffReady)
            {
                takeoffReady = true;
                ClearBalanceInput();
                SaveCheckpoint(RavineCheckpoint.Takeoff);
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
                    EndTakeoffSlowMotion();
                    jumpStart = body.position;
                    jumpRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(jumpLanding - jumpStart, Vector3.up));
                    jumpingToBank = true;
                    jumpTime = 0f;
                    RefreshShotWarning(1, 0f);
                    PlayHunterCue(hunterShot);
                    return true;
                }
            }
            float direction = Balance < 0f ? -1f : 1f;
            Balance = Mathf.Clamp(Balance + direction * 0.72f * dt, -1f, 1f);
            mother.GuidedLeanAngle = GetBodyLeanAngle(Balance);
            mother.MoveGuided(body.position, body.rotation, 0f, false);
            if (Mathf.Abs(Balance) >= 1f) StartFall(direction);
            return true;
        }

        private void BeginHunterShot()
        {
            shotTime = 0f;
            RollShotZone();
            ClearBalanceInput();
            mother.MoveGuided(body.position, body.rotation, 0f, false);
            finaleCamera = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            Vector3 position = FindHunterGround();
            position += Vector3.up;
            Vector3 target = body.position + Vector3.up * 0.25f;
            Quaternion aim = Quaternion.LookRotation(target - position);
            hunterActor = new GameObject("Ravine Hunter");
            hunterActor.transform.SetPositionAndRotation(position, Quaternion.LookRotation(
                Vector3.ProjectOnPlane(target - position, Vector3.up)));
            hunterActor.transform.SetParent(logCollider.transform.parent, true);
            if (hunterVisual != null)
            {
                MeshFilter mesh = hunterVisual.GetComponent<MeshFilter>();
                if (mesh != null) hunterActor.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                hunterActor.AddComponent<MeshRenderer>().sharedMaterials = hunterVisual.sharedMaterials;
                GameObject prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
                prop.GetComponent<Collider>().enabled = false;
                prop.transform.SetParent(hunterActor.transform);
                prop.transform.SetPositionAndRotation(position + aim * new Vector3(0.35f, 0.35f, 0.55f), aim);
                prop.transform.localScale = new Vector3(0.09f, 0.10f, 1.1f);
                prop.GetComponent<MeshRenderer>().sharedMaterial = pebbleMaterial;
                hunterAimProp = prop.transform;
                hunterAimRotation = aim;
            }
            Vector3 cameraPosition = position + aim * new Vector3(1.45f, 0.6f, 2.5f);
            finaleCamera?.ShowStoryView(cameraPosition, Quaternion.LookRotation(position + Vector3.up * 0.25f - cameraPosition));
            PlayHunterCue(hunterCall);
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

        private void RollShotZone(int requiredSide = 0)
        {
            int width = Mathf.Clamp(shotZoneWidthPercent, 1, 99);
            int firstRightStart = Mathf.CeilToInt(50f - width * 0.5f);
            int min = requiredSide > 0 ? firstRightStart : 0;
            int max = requiredSide < 0 ? firstRightStart - 1 : 100 - width;
            int start = Random.Range(min, max + 1);
            shotZone = new Vector2(start / 100f, (start + width) / 100f);
            shotZoneSide = start >= firstRightStart ? 1 : -1;
        }

        private void FireBridgeShot(int incomingSide)
        {
            bridgeShotsFired++;
            float cursor = Mathf.InverseLerp(-1f, 1f, Balance);
            bool hit = cursor >= shotZone.x && cursor <= shotZone.y;
            RollShotZone(bridgeShotsFired == 1 ? -incomingSide : 0);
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

        private void PlayHunterCue(AudioClip clip)
        {
            if (clip == null) return;
            if (hunterAudio == null) hunterAudio = (hunterActor != null ? hunterActor : gameObject).AddComponent<AudioSource>();
            hunterAudio.clip = clip;
            hunterAudio.Play();
        }

        private bool TryGetLanding(out Vector3 landing)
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

                landing = hit.point + Vector3.up * (surfaceOffset - mother.GuidedFootOffset);
                return true;
            }
            landing = default;
            return false;
        }

        private bool TryGetBankGround(Vector3 point, out RaycastHit hit)
        {
            hit = default;
            return farBank != null && farBank.Raycast(new Ray(point + Vector3.up * 7f, Vector3.down), out hit, 15f);
        }

        private void AdvanceBankJump(float dt)
        {
            float previousTime = jumpTime;
            jumpTime += dt;
            if (previousTime < JumpShotTime && jumpTime >= JumpShotTime)
            {
                RefreshShotWarning(0);
                motherStats.ApplyRavineInjury(lethalEnding: true);
                hud?.SetBloodVignette(0.95f);
            }
            float t = Mathf.Clamp01(jumpTime / 0.85f);
            float release = Mathf.Clamp01(jumpTime / 0.55f);
            float shake = 0.18f * Mathf.Sin(release * Mathf.PI * 4f) * (1f - release);
            SetLogLift(shake - 15f * release * release);
            Vector3 position = Vector3.Lerp(jumpStart, jumpLanding, t) + Vector3.up * (1.4f * 4f * t * (1f - t));
            mother.GuidedLeanAngle = 0f;
            mother.MoveGuided(position, jumpRotation, 0f, false);
            if (t < 1f) return;

            reachedBank = true;
            takeoffReady = false;
            balanceHUD?.Refresh(false, Balance);
            finaleCamera = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            if (ending != null) ending.Play(gameController, mother, cubStats, finaleCamera, farBank, jumpLanding, jumpRotation, hud);
        }

        private void EndTakeoffSlowMotion()
        {
            if (takeoffTimeScale == 0f) return;
            if (Time.timeScale > 0f) Time.timeScale = takeoffTimeScale;
            takeoffTimeScale = 0f;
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
            RefreshShotWarning(0);
            EndTakeoffSlowMotion();
            EndShotSlowMotion();
            impactSlipTime = 0f;
            finaleCamera?.ClearStoryView();
            if (hunterActor != null) Destroy(hunterActor);
            hunterActor = null;
            if (hunterAudio != null) Destroy(hunterAudio);
            hunterAudio = null;
            hud?.SetBloodVignette(0f);
            bridgeShotsFired = 0;
            hunterAimProp = null;
            shotTime = -1f;
            takeoffReady = jumpRequested = jumpingToBank = reachedBank = false;
        }
    }
}
