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
        [Tooltip("Nasobok kazenia v chladenom sklade. 0.25 = stvrtinova rychlost.")]
        [SerializeField, Range(0f, 1f)] private float cooledDecayRate = 0.25f;

        private readonly HashSet<DenUpgradeType> built = new();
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

        public bool CanBuild(UpgradeData recipe) => CanBuild(recipe, CountAvailable);

        internal bool CanBuild(UpgradeData recipe, System.Func<ItemData, int> countAvailable)
        {
            return CanStartBuild(recipe) && HasMaterials(recipe, countAvailable);
        }

        public bool HasMaterialsFor(DenUpgradeType upgrade)
        {
            foreach (UpgradeData recipe in recipes)
            {
                if (recipe != null && recipe.DenUpgrade == upgrade)
                    return HasMaterials(recipe, CountAvailable);
            }

            return false;
        }

        private static bool HasMaterials(UpgradeData recipe, System.Func<ItemData, int> countAvailable)
        {
            foreach (var requirement in GetRequiredMaterials(recipe))
                if (requirement.Key == null || countAvailable(requirement.Key) < requirement.Value) return false;
            return true;
        }

        public bool TryBuild(UpgradeData recipe)
        {
            if (!CanStartBuild(recipe)) return false;
            if (!TryConsumeMaterials(recipe)) return false;

            built.Add(recipe.DenUpgrade);
            ApplyBuiltUpgrades();
            return true;
        }

        // count building materials in both storage and the mouth
        public int CountAvailable(ItemData material)
        {
            return CountIn(den.GetStorage(), material) + (inventory != null ? CountIn(inventory.GetContainer(), material) : 0);
        }

        public DenUpgradesSaveData CaptureState() => new DenUpgradesSaveData
        {
            softBed = IsBuilt(DenUpgradeType.SoftBed),
            expandedStorage = IsBuilt(DenUpgradeType.LargerStorage),
            cooledStorage = IsBuilt(DenUpgradeType.CooledStorage)
        };

        public void RestoreState(DenUpgradesSaveData data)
        {
            built.Clear();
            if (data.softBed) built.Add(DenUpgradeType.SoftBed);
            if (data.expandedStorage) built.Add(DenUpgradeType.LargerStorage);
            if (data.cooledStorage) built.Add(DenUpgradeType.CooledStorage);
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
            foreach (var requirement in GetRequiredMaterials(recipe))
            {
                if (requirement.Key == null || requirement.Value > int.MaxValue) return false;
                int missing = Collect(storage, requirement.Key, (int)requirement.Value, fromStorage);
                if (missing > 0 && (mouth == null || Collect(mouth, requirement.Key, missing, fromMouth) > 0))
                    return false;
            }
            return storage.TryRemoveTogether(fromStorage, mouth, fromMouth);
        }

        private void ApplyBuiltUpgrades()
        {
            den.GetStorage().SetCapacity(Capacity);
            den.UpdateFreshness();
            den.SetStorageDecayRate(DecayRate);
        }

        private static int CountIn(ItemContainer container, ItemData material)
        {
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
