// definuje obsah a úlohy herného dňa

using System;
using UnityEngine;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "DayData", menuName = "Stay Close/Data/Day Data")]
    public class DayData : ScriptableObject
    {
        [SerializeField, Min(1)] private int day = 1;
        [SerializeField] private DayTask task = new DayTask();

        public int Day => day;
        public DayTask Task => task;
    }

    [Serializable]
    public class DayTask
    {
        [SerializeField] private string id;
        [SerializeField] private string title;
        [SerializeField, TextArea] private string description;

        public string Id => id;
        public string Title => title;
        public string Description => description;
    }
}
