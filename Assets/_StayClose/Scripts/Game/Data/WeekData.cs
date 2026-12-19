// definuje obsah a úlohy herného týždňa

using System;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "WeekData", menuName = "Stay Close/Data/Week Data")]
    public class WeekData : ScriptableObject
    {
        [SerializeField, Min(1)] private int week = 1;
        [SerializeField] private WeekTask[] tasks = new WeekTask[0];

        public int Week => week;
        public IReadOnlyList<WeekTask> Tasks => tasks;
    }

    public enum TaskGoal
    {
        Story = 0,
        Nurse = 1,
        CatchPrey = 2,
        FeedCub = 3,
        CubFollow = 4,
        StealChicken = 5,
        Scent = 6,
        CollectDenMaterials = 7,
        BuildDenUpgrade = 8,
        StockDen = 9,
        // done the moment the cub drinks water
        CubDrink = 10
    }

    [Serializable]
    public class WeekTask
    {
        [SerializeField] private string id;
        [SerializeField] private string title;
        [SerializeField, TextArea] private string description;
        [SerializeField] private TaskGoal goal;
        [SerializeField] private DenUpgradeType denUpgrade;
        [SerializeField] private bool savesProgress;
        [SerializeField, Min(0)] private int requiredFood;

        public WeekTask() { }

        internal WeekTask(string id, string title)
        {
            this.id = id;
            this.title = title;
            description = string.Empty;
        }

        public string Id => id;
        public string Title => title;
        public string Description => description;
        public TaskGoal Goal => goal;
        public DenUpgradeType DenUpgrade => denUpgrade;
        public bool SavesProgress => savesProgress;
        public int RequiredFood => requiredFood;
    }
}
