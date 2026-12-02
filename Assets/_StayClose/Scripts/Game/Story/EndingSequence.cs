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
            TerrainCollider terrain, Vector3 landing, Quaternion facing, GameHUD hud)
        {
            game.BeginDemoEnding();
            StartCoroutine(Farewell(game, mother, cub, camera, terrain, landing, facing, hud));
        }

        private IEnumerator Farewell(GameController game, PlayerController mother, CubStats cub, PlayerCamera camera,
            TerrainCollider terrain, Vector3 landing, Quaternion facing, GameHUD hud)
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

            Vector3 position = landing;
            if (cub != null) cub.transform.SetPositionAndRotation(GroundAt(terrain, position + cubOffset), facing);

            if (rig != null)
            {
                Quaternion restingRotation = rig.localRotation;
                const float shakeDuration = 0.38f;
                for (float elapsed = 0f; elapsed < shakeDuration; elapsed += Time.deltaTime)
                {
                    float phase = elapsed / shakeDuration;
                    float roll = 6f * Mathf.Sin(phase * 4f * Mathf.PI) * (1f - phase);
                    rig.localRotation = Quaternion.AngleAxis(roll, Vector3.forward) * restingRotation;
                    yield return null;
                }
                rig.localRotation = restingRotation;
            }

            const float stepDuration = 0.94f;
            const float stepDistance = 0.24f;
            cubMovement?.SetWalking(true);
            for (int step = 0; step < 3; step++)
            {
                for (float elapsed = 0f; elapsed < stepDuration; elapsed += Time.deltaTime)
                {
                    float t = elapsed / stepDuration;
                    float stride = Mathf.SmoothStep(0f, 1f, t);
                    position = GroundAt(terrain, landing + forward * ((step + stride) * stepDistance));
                    mother.MoveGuided(position, facing, stepDistance / stepDuration, true);
                    if (cub != null) cub.transform.SetPositionAndRotation(GroundAt(terrain, position + cubOffset), facing);
                    yield return null;
                }
            }
            position = GroundAt(terrain, landing + forward * (3 * stepDistance));
            if (cub != null) cub.transform.SetPositionAndRotation(GroundAt(terrain, position + cubOffset), facing);
            mother.MoveGuided(position, facing, 0f, false);
            if (cubMovement != null) cubMovement.SetWalking(false);

            if (rig != null)
            {
                Quaternion initial = rig.localRotation;
                Vector3 initialPosition = rig.localPosition;
                for (float elapsed = 0f; elapsed < 0.55f; elapsed += Time.deltaTime)
                {
                    float t = Mathf.SmoothStep(0f, 1f, elapsed / 0.55f);
                    rig.SetLocalPositionAndRotation(initialPosition + Vector3.up * (0.1f * t),
                        Quaternion.AngleAxis(88f * t, Vector3.forward) * initial);
                    yield return null;
                }
                rig.SetLocalPositionAndRotation(initialPosition + Vector3.up * 0.1f,
                    Quaternion.AngleAxis(88f, Vector3.forward) * initial);
            }

            Vector3 eye = position + forward * 0.36f + Vector3.up * 0.19f;
            if (cub != null)
            {
                Vector3 close = position + facing * new Vector3(0.16f, 0f, 0.92f);
                yield return BringCubCloser(cub.transform, cubMovement, camera, terrain, eye, close);
                motherEye = eye;
                gazeWeight = 0f;
                Animator cubAnimator = cub.GetComponentInChildren<Animator>();
                cubHead = cubAnimator != null ? cubAnimator.transform.Find("FoxRig/RootBone/Pelvis/Chest/Neck/Head") : null;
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
                RectTransform upper = UIFactory.Overlay("Upper Eyelid", overlay, Color.black);
                RectTransform lower = UIFactory.Overlay("Lower Eyelid", overlay, Color.black);
                overlay.SetAsLastSibling();
                yield return AnimateEyes(upper, lower, 0f, 1f, 0.55f, accelerate: true);
                yield return AnimateEyes(upper, lower, 1f, 0f, 0.13f);
                yield return new WaitForSeconds(0.45f);
                cubMovement?.PlayFarewellPose(tiltHead: true);
                yield return AnimateEyes(upper, lower, 0f, 1f, 1.2f);
                cubHead = null;
                hud?.SetBloodVignette(0f);
                Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                var line = UIFactory.Label(overlay, font, "Bola si dobrou matkou", Vector2.zero, new Vector2(540f, 60f), 32);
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

            AddSection("DESIGN & STORY",
                "Game Design · Svetlana Pivarčiová",
                "Story · Nikol Maljarová, Svetlana Pivarčiová",
                "Level Design · Yana Ishchenko");
            AddSection("ART & ANIMATION",
                "Environment Art & UI Art · Yana Ishchenko",
                "Character Art & Animation · Ingrid Lányiová");
            AddSection("PROGRAMMING",
                "Gameplay Programming & Integration · Nikol Maljarová",
                "Gameplay & UI Programming · Svetlana Pivarčiová",
                "AI Programming · Jakub Petrík",
                "Windows Build · Nikol Maljarová");
            AddSection("PLAYTESTING", "Yana Ishchenko", "Ingrid Lányiová", "Nikol Maljarová",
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
                camera?.ShowStoryView(eye, Quaternion.LookRotation(point + Vector3.up * 0.18f - eye));
                yield return null;
            }

            Vector3 end = GroundAt(terrain, destination);
            cub.SetPositionAndRotation(end, towardMother);
            camera?.ShowStoryView(eye, Quaternion.LookRotation(end + Vector3.up * 0.18f - eye));
            movement?.SetWalking(false);
            movement?.PlayFarewellPose(tiltHead: false);
        }

        private static IEnumerator AnimateEyes(RectTransform upper, RectTransform lower, float from, float to, float duration, bool accelerate = false)
        {
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float t = elapsed / duration;
                CloseEyes(upper, lower, accelerate ? Mathf.Lerp(from, to, t * t) : Mathf.SmoothStep(from, to, t));
                yield return null;
            }
            CloseEyes(upper, lower, to);
        }

        private static void CloseEyes(RectTransform upper, RectTransform lower, float progress)
        {
            upper.anchorMin = new Vector2(0f, 1f - progress * 0.5f);
            lower.anchorMax = new Vector2(1f, progress * 0.5f);
        }

        private static Vector3 GroundAt(TerrainCollider terrain, Vector3 point)
        {
            if (terrain != null && terrain.Raycast(new Ray(point + Vector3.up * 2f, Vector3.down), out RaycastHit hit, 4f))
                return hit.point + Vector3.up * 0.005f;
            return point;
        }
    }
}
