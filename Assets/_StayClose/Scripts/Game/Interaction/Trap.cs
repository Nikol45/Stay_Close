using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Player;

namespace StayClose.Game.Interaction
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public class Trap : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float damage = 20f;

        private PlayerStats player;
        private bool used;

        private void Awake()
        {
            GetComponent<BoxCollider>().isTrigger = true;
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out player))
                enabled = false;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (used || player == null || !player.IsAlive() || player.GetHealth() <= 0f ||
                other.GetComponentInParent<PlayerStats>() != player)
                return;

            used = true;
            
            player.TakeDamage(damage);

            Debug.Log("Trap triggered.", this);
        }
    }
}