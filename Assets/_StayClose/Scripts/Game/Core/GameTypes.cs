// definuje spoločné herné typy a pomocné údaje

namespace StayClose.Game.Core
{
    public enum GameState
    {
    }

    public enum GameAction
    {
    }

    public enum GameEvent
    {
    }

    internal enum FootstepDetection { None, Delayed, Immediate }

    public enum CubStage
    {
        Newborn = 0,
        Weaning = 1,
        WaterTrips = 2,
        Companion = 3
    }

    public enum CubMode
    {
    }

    public enum HunterState
    {
    }

    public enum PreyState
    {
    }

    public enum AlarmLevel
    {
    }

    public enum ItemType
    {
        Food = 1,
        Material = 2
    }

    public enum PlayerUpgradeType
    {
        None = 0,
        QuietStep = 1,
        LongerLeap = 2,
        Endurance = 3
    }

    public enum DenUpgradeType
    {
        None = 0,
        SoftBed = 1,
        LargerStorage = 2,
        CooledStorage = 3
    }

    public enum StoryEvent
    {
    }

    public enum ScentType
    {
    }

    public enum NoiseType
    {
    }

    public enum InteractionAction
    {
    }

    internal static class NeedRules
    {
        internal static float EmptyNeedsDamage(float satiety, float hydration)
        {
            if (satiety <= 0f && hydration <= 0f) return 1f;
            if (satiety <= 0f || hydration <= 0f) return 0.2f;
            return 0f;
        }
    }

    public struct GameEventData
    {
    }

    public struct NoiseInfo
    {
    }
}
