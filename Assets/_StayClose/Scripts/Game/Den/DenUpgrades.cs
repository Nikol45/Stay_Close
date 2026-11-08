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

        private readonly HashSet<DenUpgradeType> built = new HashSet<DenUpgradeType>();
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

        public bool CanBuild(UpgradeData recipe)
        {
            return IsKnownRecipe(recipe) && !IsBuilt(recipe.DenUpgrade) && den.CanOpenMenu()
                && HasRequiredMaterials(recipe);
        }

        public bool TryBuild(UpgradeData recipe)
        {
            if (!CanBuild(recipe))
                return false;

            ConsumeMaterials(recipe);
            built.Add(recipe.DenUpgrade);
            ApplyBuiltUpgrades();
            return true;
        }

        // Pocet kusov dostupnych na stavbu: najprv v sklade, potom v papuli.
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

        private bool IsKnownRecipe(UpgradeData recipe)
        {
            return recipe != null && recipe.IsDenUpgrade && System.Array.IndexOf(recipes, recipe) >= 0;
        }

        private bool HasRequiredMaterials(UpgradeData recipe)
        {
            foreach (ItemCost cost in recipe.Materials)
            {
                if (cost.Item == null || CountAvailable(cost.Item) < cost.Amount)
                    return false;
            }

            return true;
        }

        private void ConsumeMaterials(UpgradeData recipe)
        {
            var fromStorage = new List<ItemInstance>();
            var fromInventory = new List<ItemInstance>();
            foreach (ItemCost cost in recipe.Materials)
            {
                int missing = Collect(den.GetStorage(), cost.Item, cost.Amount, fromStorage);
                if (missing > 0 && inventory != null)
                    Collect(inventory.GetContainer(), cost.Item, missing, fromInventory);
            }

            den.GetStorage().TryRemoveRange(fromStorage);
            if (inventory != null)
                inventory.GetContainer().TryRemoveRange(fromInventory);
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

                if (item.GetDefinition() == material && !selection.Contains(item))
                {
                    selection.Add(item);
                    amount--;
                }
            }

            return amount;
        }
    }
}
