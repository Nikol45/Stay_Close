// definuje obsah a úlohy herného dňa

using System;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "DayData", menuName = "Stay Close/Data/Day Data")]
    public class DayData : ScriptableObject
    {
        [SerializeField, Min(1)] private int day = 1;
        [SerializeField] private DayTask[] tasks = new DayTask[0];

        public int Day => day;
        public IReadOnlyList<DayTask> Tasks => tasks;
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
        BuildDenUpgrade = 8
    }

    [Serializable]
    public class DayTask
    {
        [SerializeField] private string id;
        [SerializeField] private string title;
        [SerializeField, TextArea] private string description;
        [SerializeField] private TaskGoal goal;
        [SerializeField] private DenUpgradeType denUpgrade;
        [SerializeField] private bool savesProgress;

        public string Id => id;
        public string Title => title;
        public string Description => description;
        public TaskGoal Goal => goal;
        public DenUpgradeType DenUpgrade => denUpgrade;
        public bool SavesProgress => savesProgress;
    }
}
