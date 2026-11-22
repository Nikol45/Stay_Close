// koordinuje príbehové udalosti a sekvencie

using System;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Save;
using StayClose.Game.World;

namespace StayClose.Game.Story
{
    [DisallowMultipleComponent]
    public class StoryController : MonoBehaviour
    {
        [SerializeField] private DayData[] days = new DayData[0];

        private readonly HashSet<string> completedEvents = new HashSet<string>();
        private readonly HashSet<string> completedObjectives = new HashSet<string>();
        private DayProgression dayProgression;

        public event Action ProgressChanged;
        public event Action<string> SubtitleRequested;

        public int CurrentDay => dayProgression != null ? dayProgression.GetCurrentDay() : 1;

        public DayTask CurrentObjective
        {
            get
            {
                foreach (DayData day in days)
                {
                    if (day != null && day.Day == CurrentDay)
                        return day.Task;
                }

                return null;
            }
        }

        private void Awake()
        {
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression);
        }

        private void OnEnable()
        {
            if (dayProgression != null)
                dayProgression.DayStarted += HandleDayStarted;
        }

        private void OnDisable()
        {
            if (dayProgression != null)
                dayProgression.DayStarted -= HandleDayStarted;
        }

        public bool IsEventCompleted(string eventId) => completedEvents.Contains(eventId);

        public bool IsObjectiveCompleted(DayTask task) => task != null && completedObjectives.Contains(task.Id);

        public bool TryCompleteEvent(string eventId, string subtitle = null)
        {
            if (string.IsNullOrEmpty(eventId) || !completedEvents.Add(eventId))
                return false;

            if (!string.IsNullOrEmpty(subtitle))
                SubtitleRequested?.Invoke(subtitle);

            ProgressChanged?.Invoke();
            return true;
        }

        public void CompleteObjective(string objectiveId)
        {
            DayTask current = CurrentObjective;
            if (string.IsNullOrEmpty(objectiveId) || current == null || current.Id != objectiveId)
                return;

            if (completedObjectives.Add(objectiveId))
                ProgressChanged?.Invoke();
        }

        public StorySaveData CaptureState()
        {
            return new StorySaveData
            {
                completedEvents = new List<string>(completedEvents),
                completedObjectives = new List<string>(completedObjectives)
            };
        }

        public void RestoreState(StorySaveData data)
        {
            completedEvents.Clear();
            completedObjectives.Clear();

            if (data != null)
            {
                if (data.completedEvents != null)
                    completedEvents.UnionWith(data.completedEvents);
                if (data.completedObjectives != null)
                    completedObjectives.UnionWith(data.completedObjectives);
            }

            ProgressChanged?.Invoke();
        }

        private void HandleDayStarted(int day)
        {
            ProgressChanged?.Invoke();
        }
    }
}
