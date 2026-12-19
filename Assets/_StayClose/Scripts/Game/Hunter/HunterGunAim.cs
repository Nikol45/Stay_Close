// natáča hornú časť tela poľovníka s rukami a puškou na cieľ, hlava sa pozerá na cieľ
// a pozná koniec hlavne, odkiaľ vyletí guľka

using System.Collections.Generic;
using UnityEngine;

namespace StayClose.Game.Hunter
{
    internal sealed class HunterGunAim
    {
        private const string GunBoneName = "Gun";
        private const float BlendTime = 0.4f;
        // the lower back turns less than the chest, together up to 70 degrees
        private const float LowerSpineShare = 0.4f;
        private const float MaxLowerSpineAngle = 30f;
        private const float MaxUpperSpineAngle = 40f;
        private const float HeadShare = 0.7f;
        private const float MaxHeadAngle = 30f;

        private readonly Transform gun;
        private readonly Transform lowerSpine;
        private readonly Transform upperSpine;
        private readonly Transform head;
        private Vector3 muzzleLocal;
        private Vector3 barrelLocal;
        private float weight;
        private Transform[] aimBones;
        private Quaternion[] animatedPose;
        private Quaternion[] aimedPose;
        private bool aimedLastFrame;

        internal bool IsReady { get; private set; }

        internal HunterGunAim(Animator animator)
        {
            if (animator == null) return;
            gun = FindChild(animator.transform, GunBoneName);
            lowerSpine = FindChild(animator.transform, "Spine2");
            upperSpine = FindChild(animator.transform, "Spine3");
            head = FindChild(animator.transform, "Head");
            SkinnedMeshRenderer skin = animator.GetComponentInChildren<SkinnedMeshRenderer>();
            // the gun sits in the right hand, so turning the spine moves the arms and the gun together
            if (gun == null || skin == null || lowerSpine == null || upperSpine == null
                || !gun.IsChildOf(upperSpine)) return;
            IsReady = FindMuzzle(skin);
            aimBones = head != null ? new[] { lowerSpine, upperSpine, head } : new[] { lowerSpine, upperSpine };
            animatedPose = new Quaternion[aimBones.Length];
            aimedPose = new Quaternion[aimBones.Length];
        }

        internal Vector3 Muzzle => gun.TransformPoint(muzzleLocal);

        // Runs after the animator. The aiming animation stays, only the back bends so the barrel
        // points at the target, the arms keep holding the gun and the head looks along it.
        internal void Aim(Vector3 target, bool aiming, float delta)
        {
            weight = Mathf.MoveTowards(weight, aiming ? 1f : 0f, delta / BlendTime);
            if (!IsReady) return;
            RestoreBonesNotAnimated();
            if (weight <= 0f) return;

            Quaternion lowerPose = lowerSpine.localRotation;
            Quaternion upperPose = upperSpine.localRotation;
            // turning around the spine also moves the muzzle, a second pass fixes the small error
            for (int pass = 0; pass < 2; pass++)
            {
                TurnBarrelTowards(lowerSpine, target, LowerSpineShare, MaxLowerSpineAngle);
                TurnBarrelTowards(upperSpine, target, 1f, MaxUpperSpineAngle);
            }
            lowerSpine.localRotation = Quaternion.Slerp(lowerPose, lowerSpine.localRotation, weight);
            upperSpine.localRotation = Quaternion.Slerp(upperPose, upperSpine.localRotation, weight);

            // the head turned with the chest, it only corrects the small angle between its eyes and the barrel
            Vector3 look = head != null ? target - head.position : Vector3.zero;
            if (look.sqrMagnitude > 0.0001f)
            {
                Quaternion headTurn = Limit(Quaternion.FromToRotation(gun.TransformDirection(barrelLocal), look), MaxHeadAngle);
                head.rotation = Quaternion.Slerp(Quaternion.identity, headTurn, HeadShare * weight) * head.rotation;
            }

            for (int i = 0; i < aimBones.Length; i++)
                aimedPose[i] = aimBones[i].localRotation;
            aimedLastFrame = true;
        }

        // A bone the animation does not move keeps last frame's aim, so the turn would add up.
        // Such a bone gets back its pose from before the aim.
        private void RestoreBonesNotAnimated()
        {
            for (int i = 0; i < aimBones.Length; i++)
            {
                if (aimedLastFrame && aimBones[i].localRotation == aimedPose[i])
                    aimBones[i].localRotation = animatedPose[i];
                animatedPose[i] = aimBones[i].localRotation;
            }
            aimedLastFrame = false;
        }

        private void TurnBarrelTowards(Transform bone, Vector3 target, float share, float maxAngle)
        {
            Vector3 wanted = target - Muzzle;
            if (wanted.sqrMagnitude < 0.0001f) return;
            Quaternion turn = Quaternion.FromToRotation(gun.TransformDirection(barrelLocal), wanted);
            turn = Limit(Quaternion.Slerp(Quaternion.identity, turn, share), maxAngle);
            bone.rotation = turn * bone.rotation;
        }

        private static Quaternion Limit(Quaternion turn, float maxAngle)
        {
            float angle = Quaternion.Angle(Quaternion.identity, turn);
            return angle > maxAngle ? Quaternion.Slerp(Quaternion.identity, turn, maxAngle / angle) : turn;
        }

        // The gun is its own material in the hunter mesh. Its longest side is the barrel
        // and the thinner end of that side is the muzzle, the wider end is the stock.
        private bool FindMuzzle(SkinnedMeshRenderer skin)
        {
            int submesh = -1;
            Material[] materials = skin.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] != null && materials[i].name.ToLowerInvariant().Contains("gun")) submesh = i;

            var baked = new Mesh();
            skin.BakeMesh(baked, true);
            if (submesh < 0 || submesh >= baked.subMeshCount)
            {
                Object.Destroy(baked);
                return false;
            }

            Vector3[] vertices = baked.vertices;
            Matrix4x4 toWorld = Matrix4x4.TRS(skin.transform.position, skin.transform.rotation, Vector3.one);
            var points = new List<Vector3>();
            foreach (int index in new HashSet<int>(baked.GetIndices(submesh)))
                points.Add(gun.InverseTransformPoint(toWorld.MultiplyPoint3x4(vertices[index])));
            Object.Destroy(baked);
            if (points.Count < 4) return false;

            Bounds bounds = new Bounds(points[0], Vector3.zero);
            foreach (Vector3 point in points) bounds.Encapsulate(point);
            int axis = bounds.size.x >= bounds.size.y && bounds.size.x >= bounds.size.z ? 0
                : bounds.size.y >= bounds.size.z ? 1 : 2;
            float min = bounds.min[axis];
            float max = bounds.max[axis];
            float slice = (max - min) * 0.08f;

            Bounds lowEnd = EndBounds(points, axis, min, min + slice);
            Bounds highEnd = EndBounds(points, axis, max - slice, max);
            bool muzzleAtMax = Thickness(highEnd, axis) <= Thickness(lowEnd, axis);
            Bounds muzzleEnd = muzzleAtMax ? highEnd : lowEnd;

            muzzleLocal = muzzleEnd.center;
            muzzleLocal[axis] = muzzleAtMax ? max : min;
            barrelLocal = Vector3.zero;
            barrelLocal[axis] = muzzleAtMax ? 1f : -1f;
            return true;
        }

        private static Bounds EndBounds(List<Vector3> points, int axis, float from, float to)
        {
            bool found = false;
            Bounds bounds = default;
            foreach (Vector3 point in points)
            {
                if (point[axis] < from || point[axis] > to) continue;
                if (!found) bounds = new Bounds(point, Vector3.zero);
                else bounds.Encapsulate(point);
                found = true;
            }
            return bounds;
        }

        private static float Thickness(Bounds bounds, int axis)
        {
            Vector3 size = bounds.size;
            size[axis] = 0f;
            return Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        }

        private static Transform FindChild(Transform parent, string name)
        {
            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }
    }
}
