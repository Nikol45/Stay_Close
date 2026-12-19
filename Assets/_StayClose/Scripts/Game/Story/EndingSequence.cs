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
using UnityEngine.UI;

namespace StayClose.Game.Story
{
    public class EndingSequence : MonoBehaviour
    {
        private static readonly Vector3 CubFaceHeight = Vector3.up * 0.27f;
        private static readonly Quaternion LyingTilt = Quaternion.AngleAxis(30f, Vector3.forward);
        private const float CubPauseAfterTurning = 1f;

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
        [SerializeField, FormerlySerializedAs("cubRunPoint")] private Transform cubTurnPoint;
        [SerializeField] private Transform cubReturnPoint;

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
                ActorAnimation.SetVisualMirror(motherAnimator, !motherWasMirrored);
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

            Coroutine cubRoute = cub != null ? StartCoroutine(FollowCubRoute(cub, mother.transform)) : null;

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
            if (cubRoute != null) yield return cubRoute;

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
            }
            else
            {
                camera?.ShowStoryView(eye, facing * LyingTilt);
            }
            yield return new WaitForSeconds(0.95f);

            Image skipFill = null;
            RectTransform creditList = null;
            RectTransform endTitle = null;
            float creditTravel = 0f;
            Canvas canvas = UIFactory.FindScreenCanvas(this);
            if (canvas != null)
            {
                RectTransform overlay = UIFactory.Overlay("Demo Ending", canvas.rootCanvas.transform, Color.clear);
                CreateEyes(overlay, canvas.rootCanvas);
                overlay.SetAsLastSibling();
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
                Font font = UIFonts.Regular;
                var line = UIFactory.Label(overlay, UIFonts.Light, "Bola si dobrou matkou.", Vector2.zero, new Vector2(540f, 60f), 32);
                yield return new WaitForSeconds(2.8f);
                line.gameObject.SetActive(false);
                skipFill = ShowCredits(overlay, font, out creditList, out creditTravel, out endTitle);
                // the game is finished, Continue no longer offers this checkpoint
                SaveManager.MarkCheckpointCompleted();
            }

            Time.timeScale = 0f;
            float held = 0f;
            bool finished = false;
            while (held < 0.8f && !finished)
            {
                held = GameInput.IsEscapeHeld() ? held + Time.unscaledDeltaTime : 0f;
                float step = CreditSpeed * Time.unscaledDeltaTime;
                // first the credits leave the top, then the title stops in the middle and the game returns to the menu
                if (creditList != null && creditList.anchoredPosition.y < creditTravel)
                    creditList.anchoredPosition = Vector2.MoveTowards(creditList.anchoredPosition, Vector2.up * creditTravel, step);
                else if (endTitle != null)
                {
                    endTitle.anchoredPosition = Vector2.MoveTowards(endTitle.anchoredPosition, Vector2.zero, step);
                    finished = endTitle.anchoredPosition.y >= 0f;
                }
                if (skipFill != null) skipFill.fillAmount = held / 0.8f;
                yield return null;
            }
            if (skipFill != null)
            {
                Destroy(skipFill.sprite.texture);
                Destroy(skipFill.sprite);
            }
            // the song fades out and the title slowly sinks into the dark before the menu
            const float closingFade = 2f;
            float startVolume = music != null ? music.volume : 0f;
            CanvasGroup titleFade = endTitle != null ? endTitle.gameObject.AddComponent<CanvasGroup>() : null;
            for (float elapsed = 0f; elapsed < closingFade; elapsed += Time.unscaledDeltaTime)
            {
                float left = 1f - elapsed / closingFade;
                if (music != null) music.volume = startVolume * left;
                if (titleFade != null) titleFade.alpha = left * left;
                yield return null;
            }
            if (music != null) music.volume = 0f;
            if (titleFade != null) titleFade.alpha = 0f;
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

        // Each credit is the work in amber with the name below, the list rises from below the screen.
        private static Image ShowCredits(RectTransform overlay, Font font, out RectTransform creditList, out float travel,
            out RectTransform endTitle)
        {
            RectTransform viewport = UIFactory.Overlay("Credits Viewport", overlay, Color.clear);
            RectTransform panel = UIFactory.Box("Credits", viewport, Vector2.zero, new Vector2(960f, 0f), Color.clear, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
            float scale = Mathf.Min(1f, overlay.rect.width / 1020f);
            panel.localScale = Vector3.one * scale;
            creditList = panel;
            Text AddLine(string text, float y, int size, Font face = null)
            {
                return UIFactory.Label(panel, face != null ? face : font, text, new Vector2(0f, y), new Vector2(960f, size + 8),
                    size);
            }

            float y = 0f;
            void AddCredit(string work, params string[] names)
            {
                y -= 20f;
                AddLine(work, y, 22, UIFonts.Light).color = new Color(1f, 0.74f, 0.31f);
                y -= 44f;
                foreach (string name in names)
                {
                    AddLine(name, y, 30, UIFonts.Medium);
                    y -= 42f;
                }
                // a larger gap before the next credit
                y -= 110f;
            }

            AddCredit("Herný dizajn", "Svetlana Pivarčiová");
            AddCredit("Príbeh", "Nikol Maljarová", "Svetlana Pivarčiová");
            AddCredit("Dizajn sveta", "Yana Ishchenko");
            AddCredit("Grafika prostredia a rozhrania", "Yana Ishchenko");
            AddCredit("Grafika postáv a animácie", "Ingrid Lányiová");
            AddCredit("Programovanie pohybu, spánku, vylepšení a mláďaťa", "Nikol Maljarová");
            AddCredit("Programovanie inventára, lovu, kamery a rozhrania", "Svetlana Pivarčiová");
            AddCredit("Programovanie umelej inteligencie, pascí a príbehu", "Jakub Petrík");
            AddCredit("Testovanie", "Yana Ishchenko", "Ingrid Lányiová", "Nikol Maljarová", "Jakub Petrík",
                "Svetlana Pivarčiová");
            // at least three more empty lines before the schools
            y -= 3f * 46f;
            AddLine("FIIT STU · VŠMU", y, 28, UIFonts.Heading);
            y -= 40f;

            // the list starts below the screen and scrolls until its last line leaves the top
            float height = viewport.rect.height;
            panel.anchoredPosition = new Vector2(0f, -height);
            travel = -y * scale;

            // then the title rises from below and stops in the middle
            endTitle = UIFactory.Label(viewport, UIFonts.Heading, "Stay Close", Vector2.zero, new Vector2(960f, 80f), 64).rectTransform;
            endTitle.localScale = Vector3.one * scale;
            endTitle.anchoredPosition = new Vector2(0f, -(height * 0.5f + 60f));

            Sprite ring = CreateSkipRing();
            RectTransform skip = UIFactory.Box("Hold Escape", overlay, Vector2.zero, new Vector2(56f, 56f), Color.clear, false);
            skip.anchorMin = skip.anchorMax = Vector2.zero;
            skip.pivot = Vector2.zero;
            skip.anchoredPosition = new Vector2(24f, 24f);
            Image track = skip.GetComponent<Image>();
            track.sprite = ring;
            track.color = new Color(1f, 1f, 1f, 0.25f);
            Image fill = UIFactory.Box("Skip Progress", skip, Vector2.zero, skip.sizeDelta,
                new Color(1f, 0.74f, 0.31f), false).GetComponent<Image>();
            fill.sprite = ring;
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = (int)Image.Origin360.Top;
            fill.fillAmount = 0f;
            UIFactory.Label(skip, font, "Esc", Vector2.zero, skip.sizeDelta, 18, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIFactory.Label(skip, font, "Podrž pre preskočenie", new Vector2(40f, 0f), new Vector2(210f, 40f), 17,
                TextAnchor.MiddleLeft).rectTransform.pivot = new Vector2(0f, 0.5f);
            return fill;
        }

        private static Sprite CreateSkipRing()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float distance = new Vector2(x - 31.5f, y - 31.5f).magnitude;
                float alpha = Mathf.Clamp01(31f - distance) * Mathf.Clamp01(distance - 26f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * alpha));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f);
        }

        private IEnumerator FollowCubRoute(CubController cub, Transform mother)
        {
            cub.StopFollowing();
            bool? reachedTurn = null;
            if (cubTurnPoint != null && cub.TryMoveToPoint(cubTurnPoint.position, false, mother, arrived => reachedTurn = arrived,
                turnRightOnArrival: true))
                yield return new WaitUntil(() => reachedTurn.HasValue);

            if (reachedTurn == true) yield return new WaitForSeconds(CubPauseAfterTurning);

            bool finished = false;
            if (cubReturnPoint != null && cub.TryMoveToPoint(cubReturnPoint.position, false, mother, _ => finished = true, sneak: true))
                yield return new WaitUntil(() => finished);

            cub.enabled = false;
            if (cub.TryGetComponent(out Rigidbody body)) body.isKinematic = true;
            cub.PlayFarewellPose(tiltHead: false);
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

        private void CreateEyes(RectTransform overlay, Canvas canvas)
        {
            eyelids = new Material(eyelidMaterial);
            UIFactory.Overlay("Eyelids", overlay, Color.black).GetComponent<Image>().material = eyelids;
            eyelids.SetFloat(OpenProperty, 1f);
            if (Camera.main != null)
                vision = BlurredVision.Create(Camera.main, canvas.transform, blurMaterial);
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
