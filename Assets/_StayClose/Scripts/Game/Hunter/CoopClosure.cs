using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Story;

namespace StayClose.Game.Hunter
{
    // The hunter protects his chickens: after an early theft the yard gets a net the next week,
    // in the last week the fence opening is repaired too and the chickens cannot be caught.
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
            bool closed = story.CurrentWeek >= closedFromWeek;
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
