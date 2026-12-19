using UnityEngine;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    public class PreySpawnPoint : MonoBehaviour
    {
        [SerializeField] private string spawnId;
        [SerializeField] private PreyController preyPrefab;
        [SerializeField, Min(1)] private int firstWeek = 1;
        [SerializeField, Min(1)] private int lastWeek = 3;

        public string SpawnId => spawnId;
        public PreyController PreyPrefab => preyPrefab;

        public int LastWeek => lastWeek;
        public bool IsActiveInWeek(int week) => week >= firstWeek && week <= lastWeek;

        private void OnValidate()
        {
            lastWeek = Mathf.Max(firstWeek, lastWeek);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, 0.3f);
        }
    }
}
