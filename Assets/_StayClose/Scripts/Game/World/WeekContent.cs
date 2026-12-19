using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Story;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent, DefaultExecutionOrder(150)]
    public class WeekContent : MonoBehaviour
    {
        [SerializeField] private string contentTag;
        [SerializeField, Min(1)] private int fromWeek = 1;

        private GameObject[] content = new GameObject[0];
        private StoryController story;

        private void Awake()
        {
            if (!string.IsNullOrEmpty(contentTag))
                content = SceneReferences.FindAllTagged(contentTag);
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story))
            {
                enabled = false;
                return;
            }

            story.ProgressChanged += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (story != null)
                story.ProgressChanged -= Refresh;
        }

        private void Refresh()
        {
            bool active = story.CurrentWeek >= fromWeek;
            foreach (GameObject item in content)
            {
                if (item != null)
                    item.SetActive(active);
            }
        }
    }
}
