// Previews the cub's hiding pose while aiming a distraction.

using UnityEngine;
using UnityEngine.Rendering;
using StayClose.Game.Presentation;

namespace StayClose.Game.Cub
{
    internal sealed class CubHidingSilhouette
    {
        private static readonly Color ValidColor = new Color(0.7f, 1f, 0.7f, 0.45f);
        private static readonly Color InvalidColor = new Color(1f, 0.35f, 0.3f, 0.35f);
        private static readonly Color RingColor = new Color(0.3f, 1f, 0.45f, 1f);
        private const int RingSegments = 32;
        private const float RingRadius = 0.75f;
        private const float RingHeight = 0.04f;

        private readonly Vector3[] ringPoints = new Vector3[RingSegments];
        private GameObject root;
        private Material material;
        private LineRenderer ring;

        public bool IsShown => root != null && root.activeSelf;

        // Copies only the cub's model, so the silhouette has the cub's current size.
        public void Create(Transform cub, Animator model)
        {
            Destroy();
            if (cub == null || model == null)
                return;

            root = new GameObject("CubHidingSilhouette");
            root.SetActive(false);
            GameObject copy = Object.Instantiate(model.gameObject, root.transform);
            copy.transform.localPosition = Quaternion.Inverse(cub.rotation) * (model.transform.position - cub.position);
            copy.transform.localRotation = Quaternion.Inverse(cub.rotation) * model.transform.rotation;
            copy.transform.localScale = model.transform.lossyScale;
            StripBehaviour(copy);

            material = CreateMaterial();
            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(true))
            {
                var materials = new Material[renderer.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            CreateRing();
            root.SetActive(true);
            if (copy.TryGetComponent(out Animator animator) && animator.runtimeAnimatorController != null)
            {
                // the last frame of lying down is the pose the cub takes in the hiding spot
                animator.Play("Base Layer." + ActorAnimation.LayDownState, 0, 1f);
                animator.Update(0f);
                animator.enabled = false;
            }
            root.SetActive(false);
        }

        public void Show(Vector3 position, Quaternion rotation, bool valid)
        {
            if (root == null)
                return;

            root.transform.SetPositionAndRotation(position, rotation);
            Color color = valid ? ValidColor : InvalidColor;
            material.color = color;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (ring != null)
            {
                ring.enabled = valid;
                if (valid) PositionRing(position);
            }
            root.SetActive(true);
        }

        private void CreateRing()
        {
            Material ringMaterial = Resources.Load<Material>("PounceIndicator");
            if (ringMaterial == null) return;

            ring = new GameObject("Cub hiding spot ring").AddComponent<LineRenderer>();
            ring.transform.SetParent(root.transform, false);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.sharedMaterial = ringMaterial;
            ring.alignment = LineAlignment.TransformZ;
            ring.useWorldSpace = true;
            ring.loop = true;
            ring.positionCount = RingSegments;
            ring.widthMultiplier = 0.07f;
            ring.startColor = ring.endColor = RingColor;
            ring.shadowCastingMode = ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ring.enabled = false;
        }

        private void PositionRing(Vector3 center)
        {
            Terrain terrain = Terrain.activeTerrain;
            float centerHeight = terrain != null ? terrain.SampleHeight(center) : 0f;
            for (int i = 0; i < ringPoints.Length; i++)
            {
                float angle = i * 2f * Mathf.PI / ringPoints.Length;
                Vector3 point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * RingRadius;
                // Follow the slope so the ring stays visible around the hiding spot.
                point.y += RingHeight + (terrain != null ? terrain.SampleHeight(point) - centerHeight : 0f);
                ringPoints[i] = point;
            }
            ring.SetPositions(ringPoints);
        }

        public void Hide()
        {
            if (root != null)
                root.SetActive(false);
        }

        public void Destroy()
        {
            if (root != null) Object.Destroy(root);
            if (material != null) Object.Destroy(material);
            root = null;
            material = null;
            ring = null;
        }

        // the copy keeps only its transforms, renderers and the animator for the pose
        private static void StripBehaviour(GameObject copy)
        {
            foreach (MonoBehaviour script in copy.GetComponentsInChildren<MonoBehaviour>(true))
                Object.DestroyImmediate(script);
            foreach (Component component in copy.GetComponentsInChildren<Component>(true))
            {
                if (component is Transform or Animator or Renderer or MeshFilter)
                    continue;
                Object.DestroyImmediate(component);
            }
        }

        private static Material CreateMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return new Material(Shader.Find("Sprites/Default")) { name = "Cub Silhouette" };

            var silhouette = new Material(shader) { name = "Cub Silhouette" };
            silhouette.SetFloat("_Surface", 1f);
            silhouette.SetFloat("_Blend", 0f);
            silhouette.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            silhouette.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            silhouette.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            silhouette.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            silhouette.SetFloat("_ZWrite", 0f);
            silhouette.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            silhouette.renderQueue = (int)RenderQueue.Transparent;
            return silhouette;
        }
    }
}
