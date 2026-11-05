// Spravuje existujuci loot, bezpecne polozenie a obnovu sveta.
using System;
using System.Collections.Generic;
using StayClose.Game.Data;
using StayClose.Game.Den;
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
        [SerializeField, Min(0.2f)] private float dropDistance = 1.2f;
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

        public bool TrySpawnLoot(ItemInstance piece, Transform prey, out WorldItem loot)
        {
            loot = null;
            UpdateFreshness();
            if (piece == null || piece.IsSpoiled() || prey == null || config == null)
                return false;
            WorldItem prefab = config.FindItemPrefab(piece.GetDefinition().Id);
            if (prefab == null || prefab.Shape == null)
            {
                Debug.LogWarning("Loot nema zaregistrovany prefab v GameConfig.", this);
                return false;
            }

            RaycastHit[] hits = Physics.RaycastAll(prey.position + Vector3.up * 1.5f,
                Vector3.down, 4.5f, groundLayers, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (first, second) => first.distance.CompareTo(second.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(prey) || hit.normal.y < 0.5f
                    || hit.collider.GetComponentInParent<WorldItem>() != null)
                    continue;

                Quaternion rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
                Vector3 scale = prefab.transform.localScale;
                Vector3 half = Vector3.Scale(prefab.Shape.size * 0.5f, scale);
                Vector3 center = Vector3.Scale(prefab.Shape.center, scale);
                Vector3 position = hit.point + rotation * (Vector3.up * half.y - center);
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
            Debug.LogWarning("Pod koristou sa nenasiel povrch pre loot.", this);
            return false;
        }

        public bool TryDrop(ItemContainer source, int slot, int quantity, Transform player, Transform dropOrigin = null)
        {
            UpdateFreshness();
            if (source == null || player == null || config == null) return false;
            List<ItemInstance> selection = source.GetSelection(slot, quantity);
            if (selection == null || selection.Count != quantity || quantity < 1) return false;
            var pending = new List<WorldItem>();
            try
            {
                foreach (ItemInstance item in selection)
                {
                    WorldItem prefab = config.FindItemPrefab(item.GetDefinition().Id);
                    if (prefab == null || !FindDropPosition(prefab, player, dropOrigin, pending, out Vector3 position))
                    { DiscardPrepared(pending); return false; }
                    WorldItem dropped = Instantiate(prefab, position, Quaternion.identity, LootRoot);
                    dropped.gameObject.SetActive(false);
                    dropped.Initialize(item, Guid.NewGuid().ToString("N"));
                    pending.Add(dropped);
                }
            }
            catch (Exception exception)
            {
                DiscardPrepared(pending);
                Debug.LogWarning("Loot could not be created: " + exception.Message, this);
                return false;
            }
            // Svet je pripraveny; az teraz odoberieme povodne kusy.
            if (!source.TryRemoveRange(selection)) { DiscardPrepared(pending); return false; }
            foreach (WorldItem item in pending)
            {
                item.gameObject.SetActive(true);
                RegisterItem(item);
                item.PlayDropAnimation();
            }
            return true;
        }

        private bool FindDropPosition(WorldItem prefab, Transform player, Transform dropOrigin, List<WorldItem> pending, out Vector3 position)
        {
            position = default;
            BoxCollider shape = prefab.Shape;
            if (shape == null) return false;
            Vector3 scale = prefab.transform.localScale;
            Vector3 half = Vector3.Scale(shape.size * 0.5f, scale);
            Vector3 center = Vector3.Scale(shape.center, scale);
            Vector3 forward = Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                Vector3 direction = Quaternion.Euler(0f, (attempt % 8) * 45f, 0f) * forward;
                Vector3 origin = (dropOrigin != null ? dropOrigin.position : player.position) + direction * (dropDistance + (attempt / 8) * 0.5f) + Vector3.up * 1.5f;
                if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 3f, groundLayers, QueryTriggerInteraction.Ignore)
                    || hit.normal.y < 0.85f || hit.collider.transform.IsChildOf(player)
                    || hit.collider.GetComponentInParent<DenStorageInteractable>() != null) continue;
                Vector3 candidate = hit.point + Vector3.up * (half.y - center.y);
                Bounds bounds = new Bounds(candidate + center, half * 2f);
                // Mala tolerancia odstrani dotyk s podlahou, nie skutocne prekazky.
                if (Physics.CheckBox(bounds.center + Vector3.up * 0.003f, half * 0.96f,
                    Quaternion.identity, groundLayers, QueryTriggerInteraction.Ignore)) continue;
                bool blocked = false;
                foreach (WorldItem existing in items)
                    if (existing != null && existing.Shape != null && bounds.Intersects(existing.GetRestingBounds())) { blocked = true; break; }
                foreach (WorldItem staged in pending)
                {
                    BoxCollider box = staged.Shape;
                    Bounds other = new Bounds(staged.transform.TransformPoint(box.center), Vector3.Scale(box.size, staged.transform.lossyScale));
                    if (bounds.Intersects(other)) { blocked = true; break; }
                }
                if (blocked) continue;
                position = candidate;
                return true;
            }
            return false;
        }

        public WorldSaveData CaptureState()
        {
            UpdateFreshness();
            var data = new WorldSaveData();
            foreach (WorldItem item in items)
                if (item != null && item.gameObject.activeInHierarchy && item.GetItem() != null) data.items.Add(item.CaptureState());
            return data;
        }

        public bool CanRestoreState(WorldSaveData data)
        {
            if (data?.items == null || config == null) return false;
            var objectIds = new HashSet<string>();
            var pieceIds = new HashSet<string>();
            foreach (WorldItemSaveData entry in data.items)
            {
                ItemData definition = entry?.item != null ? config.FindItem(entry.item.itemId) : null;
                WorldItem prefab = definition != null ? config.FindItemPrefab(definition.Id) : null;
                if (prefab == null || string.IsNullOrEmpty(entry.objectId) || !objectIds.Add(entry.objectId)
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
            if (!CanRestoreState(data)) return false;
            try
            {
                foreach (WorldItemSaveData entry in data.items)
                {
                    ItemData definition = config.FindItem(entry.item.itemId);
                    WorldItem prefab = config.FindItemPrefab(definition.Id);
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
