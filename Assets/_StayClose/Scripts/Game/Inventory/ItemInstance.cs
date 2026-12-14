// predstavuje konkretny kus predmetu s vlastnou cerstvostou

using System;
using StayClose.Game.Data;
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.Inventory
{
    public class ItemInstance
    {
        private readonly ItemData definition;
        private float remainingFreshness;
        private string instanceId = Guid.NewGuid().ToString("N");

        public event Action Changed;

        public ItemInstance(ItemData definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));

            this.definition = definition;
            remainingFreshness = definition.FreshnessDuration;
        }

        public static ItemInstance FromSaveData(ItemSaveData data, ItemData definition)
        {
            ItemInstance item = new ItemInstance(definition);
            if (!string.IsNullOrEmpty(data.instanceId)) item.instanceId = data.instanceId;
            item.remainingFreshness = Mathf.Clamp(data.remainingFreshness, 0f, definition.FreshnessDuration);
            return item;
        }

        public ItemSaveData CaptureState()
        {
            return new ItemSaveData { instanceId = instanceId, itemId = definition.Id, remainingFreshness = remainingFreshness };
        }

        public ItemData GetDefinition() => definition;

        public bool IsFood() => definition.IsEdible;

        public bool IsSpoiled() => IsFood() && remainingFreshness <= 0f;

        public float GetRemainingFreshness() => remainingFreshness;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void DebugSetFreshness(float fraction)
        {
            remainingFreshness = definition.FreshnessDuration * fraction;
            Changed?.Invoke();
        }
#endif

        public float GetFreshness01()
        {
            if (!IsFood())
                return 0f;

            return Mathf.Clamp01(remainingFreshness / definition.FreshnessDuration);
        }

        public void AdvanceFreshness(float elapsedTime, float decayRate)
        {
            if (!IsFood() || elapsedTime <= 0f || decayRate <= 0f)
                return;

            float freshness = Mathf.Max(0f, remainingFreshness - elapsedTime * decayRate);
            if (freshness == remainingFreshness)
                return;

            remainingFreshness = freshness;
            Changed?.Invoke();
        }
    }
}
