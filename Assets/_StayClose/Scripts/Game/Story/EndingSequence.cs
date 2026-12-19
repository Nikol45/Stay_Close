// riadi záverečnú sekvenciu a rozlúčku

using System.Collections;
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
    public class EndingSequence : MonoBehaviour
    {
        private static readonly Vector3 CubFaceHeight = Vector3.up * 0.27f;
        // Horizontal distance from the mother's head.
        private const float CubFarewellDistance = 0.6f;
        private static readonly Quaternion LyingTilt = Quaternion.AngleAxis(-30f, Vector3.forward);
        private const float CubRunAfterImpact = 1.5f;
        private const float CubStepsAfterImpact = 0.5f;

        private const float FaintingBlur = 0.024f;
        private const float FaintingDuration = 10f;
        private static readonly int OpenProperty = Shader.PropertyToID("_Open");
        // slow enough to read every credit, in canvas pixels per second
        private const float CreditSpeed = 50f;

        [SerializeField] private Material bloodMaterial;
        [SerializeField] private Material eyelidMaterial;
        [SerializeField] private Material blurMaterial;
        [SerializeField] private AudioClip endingSong;
        [SerializeField, Range(0f, 1f)] private float songVolume = 0.8f;
        [Tooltip("Seconds after the hunter's last shot before the song quietly starts.")]
        [SerializeField, Min(0f)] private float songDelayAfterShot = 1f;
        [Tooltip("How long the song slowly fades in.")]
        [SerializeField, Min(0.1f)] private float songFadeIn = 12f;

        [Header("Cub route on the far bank")]
        [Tooltip("Where the cub runs right after landing on the far bank.")]
        [SerializeField, FormerlySerializedAs("cubRunPoint")] private Transform cubTurnPoint;
        [Tooltip("Where the cub stops by the mother: degrees to the right of the way she walked.")]
        [SerializeField, Range(0f, 90f)] private float cubFarewellAngle = 30f;

        [Header("Death")]
        [Tooltip("Seconds of blending from the last steps into the FoxDeath clip.")]
        [SerializeField, Min(0f)] private float deathBlend = 0.25f;
        [Tooltip("Part of the FoxDeath clip (0 to 1) when the body hits the ground and the thud sounds.")]
        [SerializeField, Range(0f, 1f)] private float deathThudMoment = 0.6f;
        [Tooltip("Seconds she lies still after the fall before the last view.")]
        [SerializeField, Min(0f)] private float lyingAfterDeath = 1.5f;

        internal Material BloodMaterial => bloodMaterial;

        private Material eyelids;
        private AudioSource music;
        private BlurredVision vision;

        private Coroutine cubRun;
        private float cubTurnAt = float.PositiveInfinity;
        private bool motherSettled;
        private Transform cubHead;
        private Animator mirroredMother;
        private bool motherWasMirrored;
        private TerrainCollider deathGround;
        private Transform motherVisual, motherHead, motherJaw, motherLeftEar, motherRightEar;
        private bool keepHeadAboveGround;
        private float headLift;
        private Vector3 motherEye;
        private float gazeWeight;

        private void LateUpdate()
        {
            if (keepHeadAboveGround && Time.deltaTime > 0f) KeepHeadAboveGround();
            if (cubHead == null || Time.deltaTime <= 0f) return;
            Vector3 towardMother = Vector3.ProjectOnPlane(motherEye - cubHead.position, Vector3.up);
            if (towardMother.sqrMagnitude < 0.0001f) return;

            gazeWeight = Mathf.MoveTowards(gazeWeight, 1f, Time.deltaTime / 0.3f);
            Vector3 gaze = (towardMother.normalized + Vector3.down * Mathf.Tan(50f * Mathf.Deg2Rad)).normalized;
            // The rig's head bone points toward the muzzle along local Y.
            Quaternion aim = Quaternion.FromToRotation(cubHead.up, gaze);
            cubHead.rotation = Quaternion.Slerp(Quaternion.identity, aim, gazeWeight) * cubHead.rotation;
        }

        internal void Play(GameController game, PlayerController mother, CubController cub, PlayerCamera camera,
            TerrainCollider terrain, Vector3 landing, Quaternion facing)
        {
            game.BeginDemoEnding();
            StartCoroutine(Farewell(game, mother, cub, camera, terrain, landing, facing));
        }

        private IEnumerator Farewell(GameController game, PlayerController mother, CubController cub, PlayerCamera camera,
            TerrainCollider terrain, Vector3 landing, Quaternion facing)
        {
            Vector3 forward = facing * Vector3.forward;
            GroundTilt tilt = mother.GetComponent<GroundTilt>();
            if (tilt != null) tilt.enabled = false;
            Animator motherAnimator = mother.GetComponentInChildren<Animator>();
            motherHead = ActorAnimation.FindFoxHead(motherAnimator);
            deathGround = terrain;
            if (motherAnimator != null && motherAnimator.transform.parent != null)
            {
                mirroredMother = motherAnimator;
                motherVisual = motherAnimator.transform.parent;
                motherWasMirrored = motherVisual.localScale.x < 0f;
                ActorAnimation.SetVisualMirror(motherAnimator, false);
            }
            if (motherHead != null)
            {
                motherJaw = motherHead.Find("Jaw");
                motherLeftEar = motherHead.Find("Ear_L");
                motherRightEar = motherHead.Find("Ear_R");
            }

            Vector3 position = landing;
            bool canAnimate = motherAnimator != null
                && ActorAnimation.HasActionState(motherAnimator, ActorAnimation.EndingState);

            // If the cub lands late, it starts here and still observes the impact timing.
            if (cub != null && cubRun == null) BeginCubRun(cub, mother.transform);

            if (canAnimate)
            {
                // The FoxEnding clip plays the landing, getting up and the steps. At its Fall event the fox
                // switches to the FoxDeath clip, the old fall at the end of FoxEnding is only a fallback.
                // Its EndingTravel curve says how far she walked, its events start the song and the blood.
                bool hasDeath = ActorAnimation.HasActionState(motherAnimator, ActorAnimation.DeathState);
                bool falling = false;
                EndingAnimationEvents events = motherAnimator.GetComponent<EndingAnimationEvents>();
                if (events == null) events = motherAnimator.gameObject.AddComponent<EndingAnimationEvents>();
                events.Fired = name =>
                {
                    if (falling) return;
                    if (name == "Fall")
                    {
                        keepHeadAboveGround = true;
                        falling = hasDeath;
                    }
                    OnEndingEvent(name, terrain, mother.transform.position);
                };
                ActorAnimation.BlendToAction(motherAnimator, ActorAnimation.EndingState, 0.2f);
                yield return null;

                while (!falling)
                {
                    AnimatorStateInfo state = motherAnimator.GetCurrentAnimatorStateInfo(0);
                    if (state.IsName(ActorAnimation.EndingState) && !motherAnimator.IsInTransition(0) && state.normalizedTime >= 1f)
                        break;
                    float travel = motherAnimator.GetFloat(ActorAnimation.EndingTravel);
                    position = GroundAt(terrain, landing + forward * travel);
                    mother.MoveGuided(position, facing, 0f, false);
                    yield return null;
                }
                events.Fired = null;
                if (falling) yield return Collapse(mother, motherAnimator, terrain, position, facing);
            }
            else
            {
                StartMusic();
                AudioController.Instance?.PlayCollapse();
                keepHeadAboveGround = true;
                if (motherAnimator != null) ActorAnimation.BlendToAction(motherAnimator, ActorAnimation.LayDownState, 0.35f);
                yield return new WaitForSeconds(3f);
            }
            motherSettled = true;
            yield return new WaitUntil(() => cubRun == null);

            Vector3 eye = motherHead != null
                ? motherHead.position + forward * 0.06f + Vector3.up * 0.05f
                : position + forward * 0.36f + Vector3.up * 0.19f;
            if (cub != null)
            {
                Vector3 gaze = cub.transform.position + CubFaceHeight - eye;
                camera?.ShowStoryView(eye, Quaternion.LookRotation(gaze) * LyingTilt);
                motherEye = eye;
                gazeWeight = 0f;
                cubHead = cub.Head;
                cub.PlayFarewellPose(tiltHead: false);
            }
            else
            {
                camera?.ShowStoryView(eye, facing * LyingTilt);
            }
            yield return new WaitForSeconds(0.95f);

            EndingScreen screen = game.EndingScreen;
            if (screen != null)
            {
                CreateEyes(screen);
                screen.Show();
                StartCoroutine(LoseFocus());
                yield return new WaitForSeconds(1f);
                // every closing of the eyes takes the world further away, the song stays
                StartCoroutine(FadeWorld(0.7f, 0.8f));
                yield return AnimateEyes(1f, 0f, 0.8f);
                yield return AnimateEyes(0f, 1f, 0.6f);
                yield return new WaitForSeconds(1.4f);
                // the eyes stay open while the cub tilts its head, they only grow heavy
                cub?.PlayFarewellPose(tiltHead: true);
                StartCoroutine(FadeWorld(0.4f, 1.1f));
                yield return AnimateEyes(1f, 0.85f, 1.8f);
                StartCoroutine(FadeWorld(0f, 2.6f));
                yield return AnimateEyes(0.85f, 0f, 2.6f);
                cubHead = null;
                if (vision != null) Destroy(vision.gameObject);
                screen.ShowFarewell(true);
                yield return new WaitForSeconds(2.8f);
                screen.ShowFarewell(false);
                screen.StartCredits();
                // the game is finished, Continue no longer offers this checkpoint
                SaveManager.MarkCheckpointCompleted();
            }

            Time.timeScale = 0f;
            float held = 0f;
            bool finished = false;
            while (held < 0.8f && !finished)
            {
                held = GameInput.IsEscapeHeld() ? held + Time.unscaledDeltaTime : 0f;
                // first the credits leave the top, then the title stops in the middle and the game returns to the menu
                if (screen != null)
                {
                    finished = screen.ScrollCredits(CreditSpeed * Time.unscaledDeltaTime);
                    screen.SetSkipProgress(held / 0.8f);
                }
                yield return null;
            }
            // the song fades out and the title slowly sinks into the dark before the menu
            const float closingFade = 2f;
            float startVolume = music != null ? music.volume : 0f;
            for (float elapsed = 0f; elapsed < closingFade; elapsed += Time.unscaledDeltaTime)
            {
                float left = 1f - elapsed / closingFade;
                if (music != null) music.volume = startVolume * left;
                if (screen != null) screen.FadeTitle(left * left);
                yield return null;
            }
            if (music != null) music.volume = 0f;
            if (screen != null) screen.FadeTitle(0f);
            yield return new WaitForSecondsRealtime(0.3f);
            AudioListener.volume = 1f;
            game.ReturnToMenu();
        }

        // The FoxDeath clip replaces the old fall of FoxEnding: she collapses, the thud and blood follow,
        // and she lies still for a moment before her eyes begin to close.
        private IEnumerator Collapse(PlayerController mother, Animator animator, TerrainCollider terrain,
            Vector3 position, Quaternion facing)
        {
            ActorAnimation.BlendToAction(animator, ActorAnimation.DeathState, deathBlend);
            yield return null;

            bool landed = false;
            while (true)
            {
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
                bool dying = state.IsName(ActorAnimation.DeathState) && !animator.IsInTransition(0);
                if (dying && !landed && state.normalizedTime >= deathThudMoment)
                {
                    landed = true;
                    AudioController.Instance?.PlayCollapse();
                    DropBlood(terrain, position);
                }
                if (dying && state.normalizedTime >= 1f) break;
                mother.MoveGuided(position, facing, 0f, false);
                yield return null;
            }
            yield return new WaitForSeconds(lyingAfterDeath);
            DropBlood(terrain, position);
        }

        private void KeepHeadAboveGround()
        {
            if (motherVisual == null || motherHead == null || deathGround == null) return;

            float needed = Mathf.Max(0f, HeadGroundCorrection(motherHead.position, 0.08f));
            needed = Mathf.Max(needed, HeadGroundCorrection(motherHead.position + motherHead.up * 0.1f, 0.05f));
            if (motherJaw != null) needed = Mathf.Max(needed, HeadGroundCorrection(motherJaw.position, 0.05f));
            if (motherLeftEar != null) needed = Mathf.Max(needed, HeadGroundCorrection(motherLeftEar.position, 0.06f));
            if (motherRightEar != null) needed = Mathf.Max(needed, HeadGroundCorrection(motherRightEar.position, 0.06f));

            float lift = Mathf.Max(needed, Mathf.MoveTowards(headLift, needed, 0.35f * Time.deltaTime));
            motherVisual.position += Vector3.up * (lift - headLift);
            headLift = lift;
        }

        private float HeadGroundCorrection(Vector3 probe, float clearance)
        {
            // Remove the previous frame's lift to measure the current animated pose.
            probe.y -= headLift;
            return deathGround.Raycast(new Ray(probe + Vector3.up * 2f, Vector3.down), out RaycastHit ground, 4f)
                ? ground.point.y + clearance - probe.y : 0f;
        }

        // The song quietly starts a second after the hunter's shot in the last jump and plays on into the credits.
        internal void StartSongAfterShot() => StartCoroutine(StartMusicLater());

        private IEnumerator StartMusicLater()
        {
            yield return new WaitForSeconds(songDelayAfterShot);
            StartMusic();
        }

        private void StartMusic()
        {
            if (endingSong == null || (music != null && music.isPlaying)) return;
            if (music == null)
            {
                music = AudioController.CreateSource(gameObject, 0f, 25f);
                // the song is not muted with the world or by the paused time
                music.ignoreListenerVolume = true;
                music.ignoreListenerPause = true;
            }
            music.clip = endingSong;
            music.volume = 0f;
            music.Play();
            StartCoroutine(FadeMusic(songVolume, songFadeIn));
        }

        private IEnumerator FadeMusic(float target, float duration)
        {
            float start = music.volume;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                // slow at first, so the song is barely heard in the beginning
                float progress = elapsed / duration;
                music.volume = Mathf.Lerp(start, target, progress * progress);
                yield return null;
            }
            music.volume = target;
        }

        private static IEnumerator FadeWorld(float target, float duration)
        {
            float start = AudioListener.volume;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
            {
                AudioListener.volume = Mathf.Lerp(start, target, elapsed / duration);
                yield return null;
            }
            AudioListener.volume = target;
        }

        // The run can start before or after the final impact.
        internal void BeginCubRun(CubController cub, Transform mother)
        {
            if (cubRun != null) StopCoroutine(cubRun);
            cubRun = StartCoroutine(CubRun(cub, mother));
        }

        internal void AllowCubTurnAfter(float time) => cubTurnAt = time;

        internal void ResetCubTurnTime() => cubTurnAt = float.PositiveInfinity;

        internal void CancelCubRun()
        {
            if (cubRun != null) StopCoroutine(cubRun);
            cubRun = null;
            motherSettled = false;
        }

        // After the impact effect, the cub keeps running a little farther and finishes a few steps,
        // then turns back and sneaks for the second half of the return.
        private IEnumerator CubRun(CubController cub, Transform mother)
        {
            yield return null;
            bool running = false;
            if (cubTurnPoint != null)
                running = cub.TryMoveToPoint(cubTurnPoint.position, true, null, _ => running = false);

            yield return new WaitUntil(() => Time.unscaledTime >= cubTurnAt);
            Vector3 impactPosition = cub.transform.position;
            while (running && FlatDistance(cub.transform.position, impactPosition) < CubRunAfterImpact)
                yield return null;

            Vector3 stop = cub.transform.position;
            if (running)
            {
                Vector3 direction = Vector3.ProjectOnPlane(cubTurnPoint.position - stop, Vector3.up);
                if (direction.sqrMagnitude < 0.0001f) direction = cub.transform.forward;
                cub.CancelPointTrip();
                stop += direction.normalized * CubStepsAfterImpact;
            }
            // a trip to the same spot only turns the cub toward the mother
            yield return MoveCub(cub, stop, false, false, mother);
            yield return ReturnToMother(cub, mother);

            // the cub only sits down when the view moves to the mother's eyes
            cub.enabled = false;
            if (cub.TryGetComponent(out Rigidbody body)) body.isKinematic = true;
            cubRun = null;
        }

        // The spot in front of the mother's head follows her animation until she lies still:
        // the first half of the way it runs, the second half it sneaks.
        private IEnumerator ReturnToMother(CubController cub, Transform mother)
        {
            const float Near = 0.08f;
            float halfway = FlatDistance(cub.transform.position, FarewellSpot(mother)) * 0.5f;
            bool moving = false, blocked = false, sneaking = false, tripSneaks = false;
            Vector3 target = Vector3.zero;
            while (true)
            {
                Vector3 spot = FarewellSpot(mother);
                float left = FlatDistance(cub.transform.position, spot);
                sneaking |= left <= halfway;
                if (moving && tripSneaks != sneaking)
                {
                    cub.CancelPointTrip();
                    moving = false;
                }

                if (moving)
                {
                    if (FlatDistance(spot, target) > 0.1f)
                    {
                        target = spot;
                        cub.RetargetPointTrip(spot);
                    }
                }
                else if (left > Near && !(blocked && motherSettled))
                {
                    target = spot;
                    tripSneaks = sneaking;
                    moving = cub.TryMoveToPoint(spot, !sneaking, motherHead != null ? motherHead : mother, arrived =>
                    {
                        moving = false;
                        blocked = !arrived;
                    }, sneak: sneaking);
                    if (!moving) yield break;
                }
                else if (motherSettled)
                {
                    yield break;
                }
                yield return null;
            }
        }

        private Vector3 FarewellSpot(Transform mother)
        {
            Vector3 forward = Vector3.ProjectOnPlane(mother.forward, Vector3.up).normalized;
            Vector3 headPosition = motherHead != null ? motherHead.position : mother.position + forward * 0.36f;
            headPosition.y = mother.position.y;
            return headPosition + Quaternion.AngleAxis(cubFarewellAngle, Vector3.up) * forward * CubFarewellDistance;
        }

        private static float FlatDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

        private static IEnumerator MoveCub(CubController cub, Vector3 point, bool run, bool sneak, Transform faceOnArrival)
        {
            bool moving = true;
            if (!cub.TryMoveToPoint(point, run, faceOnArrival, _ => moving = false, sneak: sneak)) yield break;
            while (moving) yield return null;
        }

        private void OnEndingEvent(string name, TerrainCollider terrain, Vector3 position)
        {
            switch (name)
            {
                // normally the song already plays since the shot, the debug ending starts it here
                case "Fall": StartMusic(); break;
                case "Thud": AudioController.Instance?.PlayCollapse(); break;
                case "Blood": DropBlood(terrain, position); break;
            }
        }

        private void DropBlood(TerrainCollider terrain, Vector3 point)
        {
            if (bloodMaterial == null || terrain == null)
                return;

            for (int i = 0; i < 3; i++)
            {
                Vector2 offset = Random.insideUnitCircle * 0.14f;
                var ray = new Ray(point + new Vector3(offset.x, 2f, offset.y), Vector3.down);
                if (!terrain.Raycast(ray, out RaycastHit ground, 4f))
                    continue;

                GameObject drop = GameObject.CreatePrimitive(PrimitiveType.Quad);
                drop.name = "Blood Drop";
                Destroy(drop.GetComponent<Collider>());
                drop.transform.SetPositionAndRotation(ground.point + ground.normal * 0.012f,
                    Quaternion.LookRotation(-ground.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
                drop.transform.localScale = Vector3.one * Random.Range(0.025f, 0.075f);
                drop.GetComponent<MeshRenderer>().sharedMaterial = bloodMaterial;
            }
        }

        private void CreateEyes(EndingScreen screen)
        {
            eyelids = new Material(eyelidMaterial);
            screen.Eyelids.material = eyelids;
            eyelids.SetFloat(OpenProperty, 1f);
            if (Camera.main != null)
                vision = BlurredVision.Create(Camera.main, screen.transform.parent, blurMaterial);
        }

        private IEnumerator LoseFocus()
        {
            for (float elapsed = 0f; elapsed < FaintingDuration && vision != null; elapsed += Time.deltaTime)
            {
                vision.SetBlur(FaintingBlur * elapsed / FaintingDuration);
                yield return null;
            }
        }

        private IEnumerator AnimateEyes(float from, float to, float duration)
        {
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                eyelids.SetFloat(OpenProperty, Mathf.SmoothStep(from, to, elapsed / duration));
                yield return null;
            }
            eyelids.SetFloat(OpenProperty, to);
        }

        private void OnDestroy()
        {
            if (motherVisual != null) motherVisual.position -= Vector3.up * headLift;
            if (mirroredMother != null && mirroredMother.transform.parent != null)
                ActorAnimation.SetVisualMirror(mirroredMother, motherWasMirrored);
            // the listener volume is global and would stay quiet in the next scene
            AudioListener.volume = 1f;
            if (eyelids != null)
                Destroy(eyelids);
            if (vision != null)
                Destroy(vision.gameObject);
        }

        private static Vector3 GroundAt(TerrainCollider terrain, Vector3 point)
        {
            if (terrain != null && terrain.Raycast(new Ray(point + Vector3.up * 2f, Vector3.down), out RaycastHit hit, 4f))
                return hit.point + Vector3.up * 0.005f;
            return point;
        }
    }
}
