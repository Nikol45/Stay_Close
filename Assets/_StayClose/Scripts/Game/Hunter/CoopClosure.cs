using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Story;

namespace StayClose.Game.Hunter
{
    // An early theft adds a net the next week, and the final week closes the fence gap.
    [DisallowMultipleComponent]
    public class CoopClosure : MonoBehaviour
    {
        [SerializeField, Min(1)] private int closedFromWeek = 4;
        [Tooltip("Optional older closure model, shown only when the coop is fully closed.")]
        [SerializeField] private GameObject closedModel;
        [Tooltip("Net and fence opening of the hunter's house. Found in the scene when empty.")]
        [SerializeField] private CoopDefenses defenses;

        private StoryController story;
        private HunterController hunter;

        internal bool IsClosed => story != null && story.CurrentWeek >= closedFromWeek;
        internal CoopDefenses Defenses => defenses;

        private void Start()
        {
            hunter = HunterController.Find(this);
            if (defenses == null)
                defenses = FindFirstObjectByType<CoopDefenses>();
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
            bool closed = IsClosed;
            bool netCovered = closed || story.ChickenStolenInEarlierWeek();

            if (closedModel != null)
                closedModel.SetActive(closed);
            if (defenses != null)
                defenses.Apply(netCovered, closed);

            if (hunter != null)
                hunter.SetCoopClosed(closed);
        }
    }
}
