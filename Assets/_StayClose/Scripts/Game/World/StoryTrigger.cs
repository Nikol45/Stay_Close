// spúšťa príbehovú udalosť pri vstupe hráča

using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Player;
using StayClose.Game.Story;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public class StoryTrigger : MonoBehaviour
    {
        [SerializeField] private string eventId;
        [SerializeField] private string objectiveId;
        [SerializeField, Min(1)] private int fromWeek = 1;
        [SerializeField, TextArea] private string subtitle;
        [SerializeField] private bool requiresCub;
        [SerializeField, Min(0f)] private float cubRadius = 10f;
        [SerializeField] private bool requiresDrinking;
        [SerializeField] private string requiredEventId;

        internal string ObjectiveId => objectiveId;
        internal Vector3 Centre => transform.TransformPoint(GetComponent<BoxCollider>().center);

        private BoxCollider zone;
        private StoryController story;
        private PlayerStats player;
        private Transform cub;

        private void Awake()
        {
            zone = GetComponent<BoxCollider>();
            zone.isTrigger = true;
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story)
                || !SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out player))
            {
                enabled = false;
                return;
            }

            if (SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out Transform cubTransform, false))
                cub = cubTransform;

            if (requiresDrinking)
                player.Drank += HandleDrank;
        }

        private void OnDestroy()
        {
            if (player != null)
                player.Drank -= HandleDrank;
        }

        private void OnTriggerStay(Collider other)
        {
            if (requiresDrinking || other.GetComponentInParent<PlayerStats>() != player)
                return;

            TryComplete();
        }

        private void HandleDrank()
        {
            if (zone.bounds.Contains(player.transform.position))
                TryComplete();
        }

        private void TryComplete()
        {
            if (!enabled || !player.IsAlive() || story.CurrentWeek < fromWeek)
                return;

            if (!string.IsNullOrEmpty(requiredEventId) && !story.IsEventCompleted(requiredEventId))
                return;

            if (requiresCub && !IsCubNearby())
                return;

            story.TryCompleteEvent(eventId, subtitle);
            story.CompleteObjective(objectiveId);
        }

        private bool IsCubNearby()
        {
            return cub != null && (cub.position - player.transform.position).sqrMagnitude <= cubRadius * cubRadius;
        }
    }
}
