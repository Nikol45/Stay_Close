using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Story;

namespace StayClose.Game.Hunter
{
    [DisallowMultipleComponent]
    public class CoopClosure : MonoBehaviour
    {
        [SerializeField, Min(1)] private int closedFromDay = 10;
        [SerializeField] private GameObject closedModel;

        private StoryController story;
        private HunterController hunter;

        private void Start()
        {
            hunter = HunterController.Find(this);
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
            bool closed = story.CurrentDay >= closedFromDay;

            if (closedModel != null)
                closedModel.SetActive(closed);

            if (hunter != null)
                hunter.SetCoopClosed(closed);
        }
    }
}
