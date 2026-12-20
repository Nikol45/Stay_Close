// Lets the mother send the cub through the gap in the chicken fence.

using UnityEngine;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Interaction;
using StayClose.Game.Player;
using StayClose.Game.Story;
using StayClose.Game.UI;

namespace StayClose.Game.Hunter
{
    [DisallowMultipleComponent]
    public class CoopHole : Interactable
    {
        [Tooltip("Where the cub stops in front of the hole, outside the yard. In this object's space.")]
        [SerializeField] private Vector3 outsidePoint = new(7.4f, 0f, -6.23f);
        [Tooltip("Where the cub stands right behind the hole, inside the yard. In this object's space.")]
        [SerializeField] private Vector3 insidePoint = new(5.9f, 0f, -6.23f);
        [Tooltip("Seconds the cub calms down after stealing a chicken.")]
        [SerializeField, Min(0f)] private float cooldown = 60f;
        [Tooltip("How far from the hole the following cub can be sent.")]
        [SerializeField, Min(1f)] private float sendRange = 8f;
        [Tooltip("Invisible wall in the hole that stops the mother. Width along the fence and height in metres.")]
        [SerializeField, HideInInspector] private Vector2 motherWallSize = new(1.6f, 0.8f);

        private CubController cub;
        private CubCare cubCare;
        private HunterController hunter;
        private CoopDefenses defenses;
        private StoryController story;
        private GameHUD hud;
        private BoxCollider motherWall;
        private BoxCollider openingTarget;
        private PlayerController escapingMother;
        private Collider escapingBody;
        private uint escapeTeleportVersion;
        private float calmAt;

        internal Vector3 Outside => transform.TransformPoint(outsidePoint);
        internal Vector3 Inside => transform.TransformPoint(insidePoint);
        internal bool IsNetCovered => defenses != null && defenses.IsNetCovered;
        private float CooldownLeft => Mathf.Max(0f, calmAt - Time.time);

        private void Start()
        {
            if (SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cub, false))
                cubCare = cub.GetComponent<CubCare>();
            hunter = GetComponentInParent<HunterController>();
            defenses = GetComponentInParent<CoopDefenses>();
            openingTarget = GetComponent<BoxCollider>();
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false);
            hud = FindFirstObjectByType<GameHUD>();
            CreateMotherWall();
            SetOpeningRepaired(defenses != null && defenses.IsOpeningRepaired);
        }

        // Only the cub fits through the hole. The wall ignores raycasts, so the cub's own path checks do not see it.
        private void CreateMotherWall()
        {
            Vector3 across = Outside - Inside;
            across.y = 0f;
            if (across.sqrMagnitude < 0.0001f)
                return;

            var wall = new GameObject("MotherWall") { layer = 2 };
            wall.transform.SetParent(transform, false);
            wall.transform.SetPositionAndRotation((Outside + Inside) * 0.5f + Vector3.up * motherWallSize.y * 0.5f,
                Quaternion.LookRotation(across.normalized, Vector3.up));
            wall.transform.localScale = Vector3.one;
            var box = wall.AddComponent<BoxCollider>();
            motherWall = box;
            Vector3 scale = wall.transform.lossyScale;
            box.size = new Vector3(motherWallSize.x / Mathf.Max(scale.x, 0.0001f), motherWallSize.y / Mathf.Max(scale.y, 0.0001f),
                0.3f / Mathf.Max(scale.z, 0.0001f));

            if (cub != null)
                foreach (Collider part in cub.GetComponentsInChildren<Collider>(true))
                    Physics.IgnoreCollision(box, part);
        }

        internal void SetOpeningRepaired(bool repaired)
        {
            if (motherWall != null) motherWall.enabled = !repaired && escapingMother == null;
            if (defenses != null && !defenses.IsNetCovered) CloseEscapeGate(false);
        }

        // the hint stays visible, when the cub cannot go it is grey and says why
        public override bool CanInteract(PlayerInteraction player) => player != null && isActiveAndEnabled
            && escapingMother == null && (defenses == null || !defenses.IsOpeningRepaired || CanEscape(player));
        public override string GetPrompt(PlayerInteraction player) => string.Empty;

        public override void Interact(PlayerInteraction player)
        {
            if (CanEscape(player) && player.TryGetComponent(out escapingMother))
            {
                escapingBody = escapingMother.GetComponent<Collider>();
                escapeTeleportVersion = escapingMother.TeleportVersion;
                defenses.SetEscapeOpen(true);
                if (motherWall != null) motherWall.enabled = false;
                hud?.ShowSubtitle("Ty nemehlo!");
                story?.SetCoopEscapeObjective(true);
                return;
            }
            if (defenses != null && defenses.IsOpeningRepaired) return;

            string refusal = GetRefusal();
            if (refusal == null && !cub.TryStealChicken(this))
                refusal = "Mláďa sa k diere nedostane.";
            if (refusal != null && cubCare != null)
                cubCare.ShowMessage(refusal.Replace("\n", " "));
        }

        internal string GetHintCaption(PlayerInteraction player, out bool ready)
        {
            if (CanEscape(player))
            {
                ready = true;
                return "Otvor bráničku";
            }
            string refusal = GetRefusal();
            ready = refusal == null;
            if (!ready) return refusal;

            const string caption = "Nech mláďa podlezie\na ukradne sliepku";
            return (story?.CurrentWeek is 2 or 3) && !IsNetCovered
                ? caption + "\n(alebo nájdi iný spôsob)"
                : caption;
        }

        private bool CanEscape(PlayerInteraction player) => player != null && escapingMother == null
            && defenses != null && defenses.IsNetCovered && (!defenses.IsOpeningRepaired || defenses.HasEscapeGate)
            && defenses.IsInsideYard(player.transform.position)
            && Vector3.Dot(player.transform.position - (Inside + Outside) * 0.5f, Outside - Inside) < 0f;

        private void Update()
        {
            if (escapingMother == null || escapingMother.TeleportVersion != escapeTeleportVersion
                || !escapingMother.GetComponent<PlayerStats>().IsAlive())
            {
                CloseEscapeGate(false);
                return;
            }

            Vector3 position = escapingMother.transform.position;
            if (defenses.IsInsideYard(position) || (escapingBody != null && openingTarget.bounds.Intersects(escapingBody.bounds)))
                return;

            Vector3 local = openingTarget.transform.InverseTransformPoint(position) - openingTarget.center;
            bool throughGate = Mathf.Abs(local.z) <= openingTarget.size.z * 0.5f
                && Mathf.Abs(local.y) <= openingTarget.size.y * 0.5f
                && Vector3.Dot(position - (Inside + Outside) * 0.5f, Outside - Inside) > 0f;
            CloseEscapeGate(throughGate);
        }

        private void CloseEscapeGate(bool completed)
        {
            if (ReferenceEquals(escapingMother, null)) return;
            escapingMother = null;
            escapingBody = null;
            if (defenses != null)
            {
                defenses.SetEscapeOpen(false);
                if (motherWall != null) motherWall.enabled = !defenses.IsOpeningRepaired;
            }
            story?.SetCoopEscapeObjective(false, completed);
        }

        private void OnDisable() => CloseEscapeGate(false);

        private string GetRefusal()
        {
            if (cub == null || cubCare == null || !cub.GetStats().IsAlive() || cub.GetStage() < CubStage.WaterTrips)
                return "Na toto potrebuješ mláďa";
            if (cub.IsStealingChicken)
                return "Mláďa práve kradne sliepku";
            if (FindChicken(Inside) == null)
                return "Vo dvore už nie je čo uloviť";
            float wait = CooldownLeft;
            if (wait > 0f)
                return $"Mláďa je ešte vyčerpané\n{(int)wait / 60}:{(int)wait % 60:00}";
            // the hole object sits at the house pivot, so the distance is measured from the hole itself
            if (!cub.IsFollowing || Vector3.Distance(cub.transform.position, Outside) > sendRange)
                return "Mláďa musí ísť s tebou";
            return null;
        }

        internal PreyController FindChicken(Vector3 from)
        {
            if (hunter == null || hunter.Chickens == null)
                return null;

            PreyController nearest = null;
            float best = float.PositiveInfinity;
            foreach (PreyController chicken in hunter.Chickens)
            {
                if (chicken == null || !chicken.CanBeCaught())
                    continue;
                float distance = (chicken.transform.position - from).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = chicken;
                }
            }
            return nearest;
        }

        internal void ReportStolen() => calmAt = Time.time + cooldown;

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(Outside, 0.15f);
            Gizmos.DrawWireSphere(Inside, 0.15f);
            Gizmos.DrawLine(Outside, Inside);
        }
    }
}
