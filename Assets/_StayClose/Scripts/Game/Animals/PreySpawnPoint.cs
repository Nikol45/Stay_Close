using UnityEngine;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    public class PreySpawnPoint : MonoBehaviour
    {
        [SerializeField] private string spawnId;
        [SerializeField] private PreyController preyPrefab;
        [SerializeField, Min(1)] private int firstDay = 1;
        [SerializeField, Min(1)] private int lastDay = 7;

        public string SpawnId => spawnId;
        public PreyController PreyPrefab => preyPrefab;

        public bool IsActiveOnDay(int day) => day >= firstDay && day <= lastDay;

        private void OnValidate()
        {
            lastDay = Mathf.Max(firstDay, lastDay);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, 0.3f);
        }
    }
}
