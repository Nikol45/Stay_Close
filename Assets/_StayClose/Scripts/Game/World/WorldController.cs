// Spravuje existujuci loot, bezpecne polozenie a obnovu sveta.
using System;
using System.Collections.Generic;
using StayClose.Game.Data;
using StayClose.Game.Inventory;
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent, RequireComponent(typeof(FoodDecay))]
    [DefaultExecutionOrder(-80)]
    public class WorldController : MonoBehaviour
    {
        [SerializeField] private GameConfig config;
        [SerializeField] private LayerMask groundLayers = ~(1 << 8);
        [Tooltip("Maximum horizontal distance to the aimed drop point before scatter.")]
        [SerializeField, Min(0.2f)] private float dropDistance = 1f;
        private const float MinDropOffset = 0.2f;
        private const float MaxDropOffset = 0.5f;
        internal const float DropFallDepth = 50f;
        private FoodDecay decay;
        private readonly HashSet<WorldItem> items = new HashSet<WorldItem>();
        private Transform lootRoot;

        private void Awake()
        {
            decay = GetComponent<FoodDecay>();
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                foreach (WorldItem item in root.GetComponentsInChildren<WorldItem>()) RegisterItem(item);
        }

        private Transform LootRoot
        {
            get
            {
                if (lootRoot == null)
                {
                    var root = new GameObject("Dropped_And_Restored_Loot");
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                    lootRoot = root.transform;
                }
                return lootRoot;
            }
        }

        public void UpdateFreshness() { if (decay != null) decay.UpdateFreshness(); }

        public void RegisterItem(WorldItem item)
        {
            if (item == null || !item.gameObject.activeInHierarchy || !items.Add(item)) return;
            item.BindWorld(this);
            decay.RegisterWorldItem(item);
        }
        public void UnregisterItem(WorldItem item)
        {
            if (decay != null) decay.UnregisterWorldItem(item);
            items.Remove(item);
        }

        internal bool TryFindNearestItem(ItemData definition, Vector3 point, out Vector3 position)
        {
            position = default;
            float nearest = float.PositiveInfinity;
            foreach (WorldItem item in items)
            {
                if (item == null || item.Definition != definition) continue;
                float distance = (item.transform.position - point).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                position = item.transform.position;
            }
            return nearest < float.PositiveInfinity;
        }

        public bool TrySpawnLoot(ItemInstance piece, Transform prey, out WorldItem loot) =>
            TrySpawnLoot(piece, prey, out loot, null, Vector3.up);

        internal bool TrySpawnLoot(ItemInstance piece, Transform prey, out WorldItem loot,
            Vector3? fallbackGround, Vector3 fallbackNormal)
        {
            loot = null;
            UpdateFreshness();
            if (piece == null || piece.IsSpoiled() || prey == null || config == null)
                return false;
            WorldItem prefab = config.FindItemPrefab(piece.GetDefinition().Id);
            BoxCollider shape = prefab != null ? prefab.Shape : null;
            if (shape == null)
            {
                Debug.LogWarning("Loot nema zaregistrovany prefab v GameConfig.", this);
                return false;
            }

            RaycastHit[] hits = Physics.RaycastAll(prey.position + Vector3.up * 1.5f,
                Vector3.down, 4.5f, groundLayers, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (first, second) => first.distance.CompareTo(second.distance));
            Vector3? ground = fallbackGround;
            Vector3 normal = fallbackNormal;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(prey) || hit.normal.y < 0.5f
                    || hit.collider.GetComponentInParent<WorldItem>() != null)
                    continue;

                ground = hit.point;
                normal = hit.normal;
                break;
            }
            if (ground is not Vector3 groundPoint)
            {
                Debug.LogWarning("Pod koristou sa nenasiel povrch pre loot.", this);
                return false;
            }

            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, normal);
            Vector3 scale = prefab.transform.localScale;
            Vector3 half = Vector3.Scale(shape.size * 0.5f, scale);
            Vector3 center = Vector3.Scale(shape.center, scale);
            Vector3 position = groundPoint + rotation * (Vector3.up * half.y - center);
            try
            {
                loot = Instantiate(prefab, position, rotation, LootRoot);
                loot.Initialize(piece, Guid.NewGuid().ToString("N"));
                RegisterItem(loot);
                return true;
            }
            catch (Exception exception)
            {
                if (loot != null) loot.RemoveFromWorld();
                loot = null;
                Debug.LogWarning("Loot could not be created: " + exception.Message, this);
                return false;
            }
        }

        public bool TryDrop(ItemContainer source, int slot, int quantity, Transform player)
        {
            UpdateFreshness();
            if (source == null || player == null || config == null) return false;
            List<ItemInstance> selection = source.GetSelection(slot, quantity);
            if (selection == null || selection.Count != quantity || quantity < 1) return false;
            return TryPlaceDrop(selection, player, source);
        }

        internal bool DebugDrop(ItemData definition, int count, Transform player)
        {
            var pieces = new List<ItemInstance>(count);
            for (int i = 0; i < count; i++) pieces.Add(new ItemInstance(definition));
            return TryPlaceDrop(pieces, player, null);
        }

        private bool TryPlaceDrop(List<ItemInstance> selection, Transform player, ItemContainer source)
        {
            if (config == null) return false;
            WorldItem prefab = config.FindItemPrefab(selection[0].GetDefinition().Id);
            BoxCollider shape = prefab != null ? prefab.Shape : null;
            if (shape == null) return false;
            Vector3 dropPoint = GetDropPoint(player);
            var pending = new List<WorldItem>();
            try
            {
                foreach (ItemInstance item in selection)
                {
                    var (position, rotation, landing) = GetDropPose(shape, player, dropPoint);
                    WorldItem dropped = Instantiate(prefab, position, rotation, LootRoot);
                    dropped.gameObject.SetActive(false);
                    dropped.Initialize(item, Guid.NewGuid().ToString("N"));
                    dropped.SetDropLanding(landing);
                    pending.Add(dropped);
                }
            }
            catch (Exception exception)
            {
                DiscardPrepared(pending);
                Debug.LogWarning("Loot could not be created: " + exception.Message, this);
                return false;
            }
            // remove the original items only after their world objects are ready
            if (source != null && !source.TryRemoveRange(selection)) { DiscardPrepared(pending); return false; }
            foreach (WorldItem item in pending)
            {
                item.gameObject.SetActive(true);
                RegisterItem(item);
                item.PlayDropAnimation();
            }
            return true;
        }

        private Vector3 GetDropPoint(Transform player)
        {
            Camera camera = Camera.main;
            if (camera == null)
                return player.position + Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized * dropDistance;

            Ray aim = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float rayLength = Vector3.Distance(aim.origin, player.position) + dropDistance + 1.5f;
            if (TryFindDropSurface(aim, rayLength, player, out RaycastHit hit))
            {
                Vector3 offset = Vector3.ProjectOnPlane(hit.point - player.position, Vector3.up);
                return player.position + Vector3.ClampMagnitude(offset, dropDistance);
            }

            Vector3 forward = Vector3.ProjectOnPlane(aim.direction, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.ProjectOnPlane(player.forward, Vector3.up);
            return player.position + forward.normalized * dropDistance;
        }

        private (Vector3 position, Quaternion rotation, Vector3? landing) GetDropPose(BoxCollider shape, Transform player, Vector3 dropPoint)
        {
            Vector3 scale = shape.transform.localScale;
            Vector3 half = Vector3.Scale(shape.size * 0.5f, scale);
            Vector3 center = Vector3.Scale(shape.center, scale);
            float angle = UnityEngine.Random.Range(0f, 360f);
            float radius = UnityEngine.Random.Range(MinDropOffset, MaxDropOffset);
            Vector3 point = dropPoint + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;
            point = KeepDropInFrontOfWall(player, point, Mathf.Max(half.x, half.z));

            const float probeHeight = 0.5f;
            var probe = new Ray(point + Vector3.up * probeHeight, Vector3.down);
            // probe higher only when the low probe misses, for terrain rising above the release point
            var upperProbe = new Ray(point + Vector3.up * 1.5f, Vector3.down);
            bool foundGround = TryFindDropSurface(probe, DropFallDepth + probeHeight, player, out RaycastHit hit)
                || TryFindDropSurface(upperProbe, 1.5f - probeHeight, player, out hit);
            if (!foundGround || hit.normal.y <= 0f)
                return (point, Quaternion.identity, null);

            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
            Vector3 landing = hit.point + rotation * (Vector3.up * half.y - center);
            Vector3 position = landing;
            position.y = Mathf.Max(point.y, landing.y);
            return (position, rotation, landing);
        }

        private Vector3 KeepDropInFrontOfWall(Transform player, Vector3 point, float clearance)
        {
            Vector3 offset = point - player.position;
            float distance = offset.magnitude;
            if (distance <= 0.001f)
                return point;

            Vector3 direction = offset / distance;
            Ray ray = new Ray(player.position + Vector3.up * 0.25f, direction);
            if (TryFindDropSurface(ray, distance + clearance, player, out RaycastHit hit) && hit.normal.y < 0.1f)
                return player.position + direction * Mathf.Clamp(hit.distance - clearance, 0f, distance);

            return point;
        }

        private bool TryFindDropSurface(Ray ray, float distance, Transform player, out RaycastHit surface)
        {
            if (!Physics.Raycast(ray, out surface, distance, groundLayers, QueryTriggerInteraction.Ignore))
                return false;
            if (!surface.collider.transform.IsChildOf(player) && surface.collider.GetComponentInParent<WorldItem>() == null)
                return true;

            float nearest = float.PositiveInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(ray, distance, groundLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= nearest || hit.collider.transform.IsChildOf(player)
                    || hit.collider.GetComponentInParent<WorldItem>() != null)
                    continue;
                surface = hit;
                nearest = hit.distance;
            }
            return nearest < float.PositiveInfinity;
        }

        public WorldSaveData CaptureState()
        {
            UpdateFreshness();
            var data = new WorldSaveData();
            foreach (WorldItem item in items)
                if (item != null && item.gameObject.activeInHierarchy && !item.IsFallingIntoVoid && item.GetItem() != null)
                    data.items.Add(item.CaptureState());
            return data;
        }

        public bool CanRestoreState(WorldSaveData data) => CanRestoreState(data, new());

        private bool CanRestoreState(WorldSaveData data, Dictionary<string, (ItemData definition, WorldItem prefab)> assets)
        {
            if (data?.items == null || config == null) return false;
            var objectIds = new HashSet<string>();
            var pieceIds = new HashSet<string>();
            foreach (WorldItemSaveData entry in data.items)
            {
                string id = entry?.item?.itemId;
                if (string.IsNullOrEmpty(id)) return false;
                if (!assets.ContainsKey(id))
                {
                    ItemData definition = config.FindItem(id);
                    WorldItem prefab = definition != null ? config.FindItemPrefab(id) : null;
                    if (prefab == null) return false;
                    assets.Add(id, (definition, prefab));
                }
                if (string.IsNullOrEmpty(entry.objectId) || !objectIds.Add(entry.objectId)
                    || string.IsNullOrEmpty(entry.item.instanceId) || !pieceIds.Add(entry.item.instanceId)
                    || !Finite(entry.item.remainingFreshness) || entry.item.remainingFreshness < 0f
                    || !Finite(entry.position) || !Finite(entry.scale) || !Finite(entry.rotation)
                    || entry.scale.x <= 0f || entry.scale.y <= 0f || entry.scale.z <= 0f) return false;
            }
            return true;
        }

        public bool TryPrepareRestore(WorldSaveData data, out List<WorldItem> prepared)
        {
            prepared = new List<WorldItem>();
            var assets = new Dictionary<string, (ItemData definition, WorldItem prefab)>();
            if (!CanRestoreState(data, assets)) return false;
            try
            {
                foreach (WorldItemSaveData entry in data.items)
                {
                    var (definition, prefab) = assets[entry.item.itemId];
                    WorldItem item = Instantiate(prefab, entry.position, entry.rotation, LootRoot);
                    item.gameObject.SetActive(false);
                    item.transform.localScale = entry.scale;
                    item.Initialize(ItemInstance.FromSaveData(entry.item, definition), entry.objectId);
                    prepared.Add(item);
                }
                return true;
            }
            catch (Exception exception)
            {
                DiscardPrepared(prepared);
                Debug.LogWarning("Saved loot could not be prepared: " + exception.Message, this);
                return false;
            }
        }
        public void CommitRestore(List<WorldItem> prepared)
        {
            foreach (WorldItem item in new List<WorldItem>(items)) if (item != null) item.RemoveFromWorld();
            foreach (WorldItem item in prepared) { item.gameObject.SetActive(true); RegisterItem(item); }
        }
        public static void DiscardPrepared(List<WorldItem> prepared)
        {
            foreach (WorldItem item in prepared) if (item != null) Destroy(item.gameObject);
            prepared.Clear();
        }
        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        public static bool Finite(Quaternion value) => Finite(value.x) && Finite(value.y) && Finite(value.z) && Finite(value.w)
            && value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w > 0.0001f;
    }
}
