// stavia vylepšenia brloha z materiálov v sklade a papuli a uplatňuje ich účinky
using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Inventory;
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.Den
{
    [DisallowMultipleComponent, RequireComponent(typeof(DenController))]
    public class DenUpgrades : MonoBehaviour
    {
        public const int BaseCapacity = 4;
        public const int ExpandedCapacity = 8;

        [Tooltip("Recepty vylepseni brloha, ktore sa daju postavit.")]
        [SerializeField] private UpgradeData[] recipes = new UpgradeData[0];
        [Tooltip("Nasobok liecenia pri odpocinku (spanku) v brlohu s makkym lozkom.")]
        [SerializeField, Min(1f)] private float softBedRestMultiplier = 2f;
        [Tooltip("Nasobok kazenia v chladenom sklade. 0.5 = polovicna rychlost.")]
        [SerializeField, Range(0f, 1f)] private float cooledDecayRate = 0.5f;

        private readonly HashSet<DenUpgradeType> built = new();
        private readonly Dictionary<(DenUpgradeType upgrade, string materialId), int> contributions = new();
        private DenController den;
        private PlayerInventory inventory;

        public IReadOnlyList<UpgradeData> Recipes => recipes;
        public int Capacity => IsBuilt(DenUpgradeType.LargerStorage) ? ExpandedCapacity : BaseCapacity;
        public float DecayRate => IsBuilt(DenUpgradeType.CooledStorage) ? cooledDecayRate : 1f;
        public float RestRecoveryMultiplier => IsBuilt(DenUpgradeType.SoftBed) ? softBedRestMultiplier : 1f;

        private void Awake() => den = GetComponent<DenController>();

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out inventory);
        }

        public bool IsBuilt(DenUpgradeType upgrade) => built.Contains(upgrade);
        public bool HasAnyBuilt => built.Count > 0;
        internal event System.Action<UpgradeData> Built;

        internal int GetContributed(DenUpgradeType upgrade, ItemData material)
        {
            return contributions.TryGetValue((upgrade, material.Id), out int amount) ? amount : 0;
        }

        internal bool CanContribute(UpgradeData recipe)
        {
            if (!CanStartBuild(recipe)) return false;
            bool available = false;
            foreach (var requirement in GetRequiredMaterials(recipe))
            {
                if (requirement.Key == null || requirement.Value > int.MaxValue) return false;
                if (GetContributed(recipe.DenUpgrade, requirement.Key) < requirement.Value && CountAvailable(requirement.Key) > 0)
                    available = true;
            }
            return available;
        }

        public bool HasMaterialsFor(DenUpgradeType upgrade, bool includeCub = false)
        {
            foreach (UpgradeData recipe in recipes)
            {
                if (recipe != null && recipe.DenUpgrade == upgrade)
                    return HasMaterials(recipe, includeCub);
            }

            return false;
        }

        private bool HasMaterials(UpgradeData recipe, bool includeCub)
        {
            foreach (var requirement in GetRequiredMaterials(recipe))
                if (requirement.Key == null || CountCollected(recipe.DenUpgrade, requirement.Key, includeCub) < requirement.Value)
                    return false;
            return true;
        }

        internal long CountCollected(DenUpgradeType upgrade, ItemData material, bool includeCub = true)
        {
            long count = (long)CountAvailable(material) + GetContributed(upgrade, material);
            return includeCub ? count + CountIn(den.CubInventory, material) : count;
        }

        internal bool TryContribute(UpgradeData recipe)
        {
            if (!CanStartBuild(recipe)) return false;
            return TryConsumeMaterials(recipe);
        }

        // count building materials in both storage and the mouth
        public int CountAvailable(ItemData material)
        {
            return CountIn(den.GetStorage(), material) + (inventory != null ? CountIn(inventory.GetContainer(), material) : 0);
        }

        public DenUpgradesSaveData CaptureState()
        {
            var data = new DenUpgradesSaveData
            {
                softBed = IsBuilt(DenUpgradeType.SoftBed),
                expandedStorage = IsBuilt(DenUpgradeType.LargerStorage),
                cooledStorage = IsBuilt(DenUpgradeType.CooledStorage),
                contributions = new List<DenContributionSaveData>()
            };
            foreach (var entry in contributions)
                data.contributions.Add(new DenContributionSaveData
                { upgrade = entry.Key.upgrade, materialId = entry.Key.materialId, amount = entry.Value });
            return data;
        }

        public void RestoreState(DenUpgradesSaveData data)
        {
            built.Clear();
            if (data.softBed) built.Add(DenUpgradeType.SoftBed);
            if (data.expandedStorage) built.Add(DenUpgradeType.LargerStorage);
            if (data.cooledStorage) built.Add(DenUpgradeType.CooledStorage);
            contributions.Clear();
            if (data.contributions != null)
                foreach (UpgradeData recipe in recipes)
                {
                    if (recipe == null || IsBuilt(recipe.DenUpgrade)) continue;
                    foreach (var requirement in GetRequiredMaterials(recipe))
                    {
                        if (requirement.Key == null || requirement.Value > int.MaxValue) continue;
                        var entry = data.contributions.Find(value => value != null && value.upgrade == recipe.DenUpgrade
                            && value.materialId == requirement.Key.Id);
                        if (entry != null && entry.amount > 0)
                            contributions[(recipe.DenUpgrade, requirement.Key.Id)] = Mathf.Min(entry.amount, (int)requirement.Value);
                    }
                }
            ApplyBuiltUpgrades();
        }

        private bool CanStartBuild(UpgradeData recipe) =>
            recipe != null && recipe.IsDenUpgrade && System.Array.IndexOf(recipes, recipe) >= 0
            && !IsBuilt(recipe.DenUpgrade) && den.CanOpenMenu();

        internal static IEnumerable<KeyValuePair<ItemData, long>> GetRequiredMaterials(UpgradeData recipe)
        {
            var required = new Dictionary<ItemData, long>();
            foreach (ItemCost cost in recipe.Materials)
            {
                ItemData item = cost.Item;
                if (item == null)
                {
                    yield return new(null, cost.Amount);
                    continue;
                }
                required.TryGetValue(item, out long amount);
                required[item] = amount + cost.Amount;
            }
            foreach (var requirement in required) yield return requirement;
        }

        private bool TryConsumeMaterials(UpgradeData recipe)
        {
            ItemContainer storage = den.GetStorage();
            ItemContainer mouth = inventory != null ? inventory.GetContainer() : null;
            var fromStorage = new List<ItemInstance>();
            var fromMouth = new List<ItemInstance>();
            var updated = new Dictionary<ItemData, int>();
            bool complete = true;
            foreach (var requirement in GetRequiredMaterials(recipe))
            {
                if (requirement.Key == null || requirement.Value > int.MaxValue) return false;
                int remaining = (int)requirement.Value - GetContributed(recipe.DenUpgrade, requirement.Key);
                int missing = Collect(storage, requirement.Key, remaining, fromStorage);
                if (mouth != null) missing = Collect(mouth, requirement.Key, missing, fromMouth);
                updated[requirement.Key] = (int)requirement.Value - missing;
                complete &= missing == 0;
            }
            if (fromStorage.Count == 0 && fromMouth.Count == 0) return false;
            if (!storage.TryRemoveTogether(fromStorage, mouth, fromMouth)) return false;
            foreach (var entry in updated)
            {
                var key = (recipe.DenUpgrade, entry.Key.Id);
                if (complete) contributions.Remove(key);
                else if (entry.Value > 0) contributions[key] = entry.Value;
            }
            if (complete)
            {
                built.Add(recipe.DenUpgrade);
                ApplyBuiltUpgrades();
                Built?.Invoke(recipe);
            }
            return true;
        }

        private void ApplyBuiltUpgrades()
        {
            den.GetStorage().SetCapacity(Capacity);
            den.UpdateFreshness();
            den.SetStorageDecayRate(DecayRate);
        }

        private static int CountIn(ItemContainer container, ItemData material)
        {
            if (container == null) return 0;
            int count = 0;
            foreach (ItemInstance item in container.GetItems())
            {
                if (item.GetDefinition() == material)
                    count++;
            }

            return count;
        }

        private static int Collect(ItemContainer container, ItemData material, int amount, List<ItemInstance> selection)
        {
            foreach (ItemInstance item in container.GetItems())
            {
                if (amount == 0)
                    break;

                if (item.GetDefinition() == material)
                {
                    selection.Add(item);
                    amount--;
                }
            }

            return amount;
        }
    }
}
