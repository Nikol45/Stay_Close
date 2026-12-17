// riadi záverečnú sekvenciu a rozlúčku

using System.Collections;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.UI;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.Story
{
    public class EndingSequence : MonoBehaviour
    {
        internal const float InjuryVignette = 0.4f;
        private const int LastStepCount = 3;
        private static readonly Vector3 CubFaceHeight = Vector3.up * 0.27f;

        private const float FaintingBlur = 0.024f;
        private const float FaintingDuration = 10f;
        private static readonly int OpenProperty = Shader.PropertyToID("_Open");

        [SerializeField] private Material bloodMaterial;
        [SerializeField] private Material eyelidMaterial;
        [SerializeField] private Material blurMaterial;

        private Material eyelids;
        private BlurredVision vision;

        private Transform cubHead;
        private Vector3 motherEye;
        private float gazeWeight;

        private void LateUpdate()
        {
            if (cubHead == null || Time.deltaTime <= 0f) return;
            Vector3 towardMother = Vector3.ProjectOnPlane(motherEye - cubHead.position, Vector3.up);
            if (towardMother.sqrMagnitude < 0.0001f) return;

            gazeWeight = Mathf.MoveTowards(gazeWeight, 1f, Time.deltaTime / 0.3f);
            Vector3 gaze = (towardMother.normalized + Vector3.down * Mathf.Tan(50f * Mathf.Deg2Rad)).normalized;
            // The rig's head bone points toward the muzzle along local Y.
            Quaternion aim = Quaternion.FromToRotation(cubHead.up, gaze);
            cubHead.rotation = Quaternion.Slerp(Quaternion.identity, aim, gazeWeight) * cubHead.rotation;
        }

        internal void Play(GameController game, PlayerController mother, CubStats cub, PlayerCamera camera,
            TerrainCollider terrain, Vector3 landing, Quaternion facing, GameHUD hud, bool cubWaiting = false)
        {
            game.BeginDemoEnding();
            StartCoroutine(Farewell(game, mother, cub, camera, terrain, landing, facing, hud, cubWaiting));
        }

        private IEnumerator Farewell(GameController game, PlayerController mother, CubStats cub, PlayerCamera camera,
            TerrainCollider terrain, Vector3 landing, Quaternion facing, GameHUD hud, bool cubWaiting)
        {
            Vector3 forward = facing * Vector3.forward;
            Vector3 cubOffset = facing * new Vector3(0.26f, 0f, 1.4f);
            CubController cubMovement = cub != null ? cub.GetComponent<CubController>() : null;
            Rigidbody cubBody = cub != null ? cub.GetComponent<Rigidbody>() : null;
            if (cubMovement != null)
            {
                cubMovement.StopFollowing();
                cubMovement.enabled = false;
            }
            if (cubBody != null) cubBody.isKinematic = true;
            GroundTilt tilt = mother.GetComponent<GroundTilt>();
            if (tilt != null) tilt.enabled = false;
            Animator motherAnimator = mother.GetComponentInChildren<Animator>();
            Transform rig = motherAnimator != null ? motherAnimator.transform.Find("FoxRig") : null;
            Quaternion rigRotation = rig != null ? rig.localRotation : Quaternion.identity;

            Vector3 position = landing;

            if (rig != null)
            {
                const float shakeDuration = 0.38f;
                for (float elapsed = 0f; elapsed < shakeDuration; elapsed += Time.deltaTime)
                {
                    float phase = elapsed / shakeDuration;
                    float roll = 6f * Mathf.Sin(phase * 4f * Mathf.PI) * (1f - phase);
                    rig.localRotation = Quaternion.AngleAxis(roll, Vector3.forward) * rigRotation;
                    yield return null;
                }
                rig.localRotation = rigRotation;
            }

            if (cub != null)
            {
                if (!cubWaiting)
                    yield return CubJumpsAcross(cub.transform, cubMovement, terrain, landing, facing);
                yield return CubRunsTo(cub.transform, cubMovement, terrain, GroundAt(terrain, position + cubOffset), facing);
            }

            cubMovement?.SetWalking(true);
            for (int step = 0; step < LastStepCount; step++)
            {
                float weakness = step / (LastStepCount - 1f);
                Vector3 start = position;
                Vector3 end = GroundAt(terrain, start + forward * Mathf.Lerp(0.26f, 0.16f, weakness));
                float duration = Mathf.Lerp(1.3f, 2.1f, weakness);
                float covered = 0f;
                DropBlood(terrain, start);
                for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
                {
                    float next = Limp(elapsed / duration);
                    float speed = (next - covered) * Vector3.Distance(start, end) / Mathf.Max(Time.deltaTime, 0.001f);
                    covered = next;
                    position = GroundAt(terrain, Vector3.Lerp(start, end, covered));
                    mother.MoveGuided(position, facing, speed, true);
                    if (rig != null)
                        rig.localRotation = Quaternion.AngleAxis(Stagger(elapsed / duration, step), Vector3.forward) * rigRotation;
                    if (cub != null) cub.transform.SetPositionAndRotation(GroundAt(terrain, position + cubOffset), facing);
                    yield return null;
                }
                position = end;
                DropBlood(terrain, Vector3.Lerp(start, end, 0.6f));
            }
            mother.MoveGuided(position, facing, 0f, false);
            if (cubMovement != null) cubMovement.SetWalking(false);

            if (motherAnimator != null)
                yield return Collapse(motherAnimator, rig, rigRotation);
            DropBlood(terrain, position);

            Vector3 eye = position + forward * 0.36f + Vector3.up * 0.19f;
            if (cub != null)
            {
                Vector3 close = position + facing * new Vector3(0.12f, 0f, 1.3f);
                yield return BringCubCloser(cub.transform, cubMovement, camera, terrain, eye, close);
                motherEye = eye;
                gazeWeight = 0f;
                cubHead = cubMovement != null ? cubMovement.Head : null;
            }
            else
            {
                camera?.ShowStoryView(eye, facing);
            }
            yield return new WaitForSeconds(0.95f);

            Image skipFill = null;
            RectTransform creditList = null;
            float creditTravel = 0f;
            Canvas canvas = UIFactory.FindScreenCanvas(this);
            if (canvas != null)
            {
                RectTransform overlay = UIFactory.Overlay("Demo Ending", canvas.rootCanvas.transform, Color.clear);
                CreateEyes(overlay, canvas.rootCanvas);
                overlay.SetAsLastSibling();
                StartCoroutine(LoseFocus());
                yield return new WaitForSeconds(1f);
                yield return AnimateEyes(1f, 0f, 0.8f);
                yield return AnimateEyes(0f, 1f, 0.6f);
                yield return new WaitForSeconds(1.4f);
                cubMovement?.PlayFarewellPose(tiltHead: true);
                yield return AnimateEyes(1f, 0f, 1.1f);
                yield return new WaitForSeconds(0.35f);
                yield return AnimateEyes(0f, 0.85f, 0.9f);
                yield return new WaitForSeconds(1.4f);
                yield return AnimateEyes(0.85f, 0f, 2.6f);
                cubHead = null;
                if (vision != null) Destroy(vision.gameObject);
                hud?.SetBloodVignette(0f);
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var line = UIFactory.Label(overlay, font, "Bola si dobrou matkou.", Vector2.zero, new Vector2(540f, 60f), 32);
                yield return new WaitForSeconds(2.8f);
                line.gameObject.SetActive(false);
                skipFill = ShowCredits(overlay, font, out creditList, out creditTravel);
            }

            Time.timeScale = 0f;
            float held = 0f;
            while (held < 0.8f)
            {
                held = GameInput.IsEscapeHeld() ? held + Time.unscaledDeltaTime : 0f;
                if (creditList != null)
                    creditList.anchoredPosition = Vector2.MoveTowards(creditList.anchoredPosition,
                        Vector2.up * creditTravel, 30f * Time.unscaledDeltaTime);
                if (skipFill != null) skipFill.fillAmount = held / 0.8f;
                yield return null;
            }
            if (skipFill != null)
            {
                Destroy(skipFill.sprite.texture);
                Destroy(skipFill.sprite);
            }
            game.ReturnToMenu();
        }

        private static Image ShowCredits(RectTransform overlay, Font font, out RectTransform creditList, out float travel)
        {
            RectTransform viewport = UIFactory.Overlay("Credits Viewport", overlay, Color.clear);
            viewport.offsetMin = new Vector2(0f, 100f);
            viewport.offsetMax = new Vector2(0f, -42f);
            viewport.gameObject.AddComponent<RectMask2D>();
            RectTransform panel = UIFactory.Box("Credits", viewport, Vector2.zero, new Vector2(840f, 0f), Color.clear, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
            panel.localScale = Vector3.one * Mathf.Min(1f, overlay.rect.width / 900f);
            creditList = panel;
            Text AddLine(string text, float y, int size, FontStyle style = FontStyle.Normal)
            {
                return UIFactory.Label(panel, font, text, new Vector2(0f, y), new Vector2(840f, size + 6),
                    size, TextAnchor.MiddleCenter, style);
            }

            AddLine("STAY CLOSE", -44f, 54, FontStyle.Bold);
            float y = -126f;
            void AddSection(string heading, params string[] lines)
            {
                AddLine(heading, y, 23, FontStyle.Bold).color = new Color(1f, 0.74f, 0.31f);
                y -= 43f;
                foreach (string credit in lines)
                {
                    AddLine(credit, y, 20);
                    y -= 38f;
                }
                y -= 27f;
            }

            AddSection("DIZAJN A PRÍBEH",
                "Herný dizajn · Svetlana Pivarčiová",
                "Príbeh · Nikol Maljarová, Svetlana Pivarčiová",
                "Dizajn sveta · Yana Ishchenko");
            AddSection("GRAFIKA A ANIMÁCIE",
                "Grafika prostredia a rozhrania · Yana Ishchenko",
                "Grafika postáv a animácie · Ingrid Lányiová");
            AddSection("PROGRAMOVANIE",
                "Programovanie pohybu, spánku, vylepšení a mláďaťa · Nikol Maljarová",
                "Programovanie inventára, lovu, kamery a rozhrania · Svetlana Pivarčiová",
                "Programovanie umelej inteligencie, pascí a príbehu · Jakub Petrík");
            AddSection("TESTOVANIE", "Yana Ishchenko", "Ingrid Lányiová", "Nikol Maljarová",
                "Jakub Petrík", "Svetlana Pivarčiová");
            AddLine("FIIT STU · VŠMU", y - 6f, 21, FontStyle.Bold);

            travel = Mathf.Max(0f, (-y + 36f) * panel.localScale.y - viewport.rect.height);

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

        private static IEnumerator CubJumpsAcross(Transform cub, CubController movement, TerrainCollider terrain,
            Vector3 landing, Quaternion facing)
        {
            Vector3 start = cub.position;
            Vector3 touchdown = GroundAt(terrain, landing + facing * new Vector3(0.45f, 0f, -0.25f));
            Vector3 flight = Vector3.ProjectOnPlane(touchdown - start, Vector3.up);
            if (flight.sqrMagnitude > 36f || flight.sqrMagnitude < 0.01f)
            {
                cub.SetPositionAndRotation(touchdown, facing);
                yield break;
            }

            Quaternion jumpFacing = Quaternion.LookRotation(flight);
            const float jumpDuration = 0.7f;
            movement?.BeginLeapPose();
            for (float elapsed = 0f; elapsed < jumpDuration; elapsed += Time.deltaTime)
            {
                float t = elapsed / jumpDuration;
                cub.SetPositionAndRotation(Vector3.Lerp(start, touchdown, t) + Vector3.up * (0.6f * 4f * t * (1f - t)), jumpFacing);
                movement?.PlayLeapFlight(t);
                yield return null;
            }
            cub.SetPositionAndRotation(touchdown, jumpFacing);
        }

        private static IEnumerator CubRunsTo(Transform cub, CubController movement, TerrainCollider terrain,
            Vector3 destination, Quaternion facing)
        {
            Vector3 start = cub.position;
            Vector3 way = Vector3.ProjectOnPlane(destination - start, Vector3.up);
            Quaternion runFacing = way.sqrMagnitude > 0.01f ? Quaternion.LookRotation(way) : facing;
            const float runDuration = 0.6f;
            movement?.PlayRunning();
            for (float elapsed = 0f; elapsed < runDuration; elapsed += Time.deltaTime)
            {
                float t = elapsed / runDuration;
                Vector3 point = GroundAt(terrain, Vector3.Lerp(start, destination, Mathf.SmoothStep(0f, 1f, t)));
                cub.SetPositionAndRotation(point, Quaternion.Slerp(runFacing, facing, t * t));
                yield return null;
            }
            cub.SetPositionAndRotation(destination, facing);
        }

        private static float Limp(float progress) => progress < 0.35f
            ? Mathf.SmoothStep(0f, 0.6f, progress / 0.35f)
            : Mathf.SmoothStep(0.6f, 1f, (progress - 0.65f) / 0.35f);

        private static float Stagger(float progress, int step)
        {
            float side = step % 2 == 0 ? 1f : -1f;
            return side * (3f + step * 2f) * Mathf.Sin(progress * Mathf.PI) + 0.8f * Mathf.Sin(progress * 14f * Mathf.PI);
        }

        private static IEnumerator Collapse(Animator animator, Transform rig, Quaternion rigRotation)
        {
            const float duration = 4.2f;
            ActorAnimation.BlendToAction(animator, ActorAnimation.LayDownState, 0.35f);
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float progress = elapsed / duration;
                animator.speed = Mathf.Lerp(0.35f, 1.7f, Mathf.PerlinNoise1D(elapsed * 2.2f));
                if (rig != null)
                    rig.localRotation = Quaternion.AngleAxis(2.5f * Mathf.Sin(elapsed * 11f) * (1f - progress), Vector3.forward) * rigRotation;
                yield return null;
            }
            animator.speed = 1f;
            if (rig != null)
                rig.localRotation = rigRotation;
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

        private static IEnumerator BringCubCloser(Transform cub, CubController movement, PlayerCamera camera,
            TerrainCollider terrain, Vector3 eye, Vector3 destination)
        {
            Vector3 start = cub.position;
            Quaternion initialFacing = cub.rotation;
            Quaternion towardMother = Quaternion.LookRotation(Vector3.ProjectOnPlane(eye - destination, Vector3.up));
            const float duration = 1.25f;
            movement?.SetWalking(true);
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float progress = elapsed / duration;
                Vector3 point = GroundAt(terrain, Vector3.Lerp(start, destination, Mathf.SmoothStep(0f, 1f, progress)));
                Quaternion facing = Quaternion.Slerp(initialFacing, towardMother, Mathf.Clamp01(elapsed / 0.35f));
                cub.SetPositionAndRotation(point, facing);
                camera?.ShowStoryView(eye, Quaternion.LookRotation(point + CubFaceHeight - eye));
                yield return null;
            }

            Vector3 end = GroundAt(terrain, destination);
            cub.SetPositionAndRotation(end, towardMother);
            camera?.ShowStoryView(eye, Quaternion.LookRotation(end + CubFaceHeight - eye));
            movement?.SetWalking(false);
            movement?.PlayFarewellPose(tiltHead: false);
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
