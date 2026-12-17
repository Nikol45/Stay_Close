using UnityEngine;
using UnityEngine.AI;

namespace StayClose.Game.Presentation
{
    internal sealed class AgentGrounding
    {
        private const float MaxCorrection = 0.5f;

        private readonly NavMeshAgent agent;
        private readonly float authoredOffset;

        public AgentGrounding(NavMeshAgent agent)
        {
            this.agent = agent;
            authoredOffset = agent.baseOffset;
        }

        public void Fit()
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh || !agent.updatePosition)
                return;

            Vector3 position = agent.transform.position;
            float scale = agent.transform.lossyScale.y;
            float navigationHeight = position.y - agent.baseOffset * scale;
            float reach = agent.baseOffset * scale + MaxCorrection;
            float ground = Physics.Raycast(position, Vector3.down, out RaycastHit hit, reach,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<NavMeshAgent>() == null
                ? hit.point.y
                : terrain.SampleHeight(position) + terrain.transform.position.y;
            float gap = navigationHeight - ground;
            agent.baseOffset = Mathf.Abs(gap) <= MaxCorrection ? authoredOffset - gap / scale : authoredOffset;
        }
    }
}
