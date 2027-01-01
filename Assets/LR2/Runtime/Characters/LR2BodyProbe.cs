using System;
using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.Characters
{
    /// <summary>
    /// For checks of what others see: <c>-lr2BodyProbe</c> writes <c>body.tsv</c> into <c>-lr2OutDir</c>, one row for every soldier and
    /// frame: where his root is and where he is drawn, how his legs and arms are bent, how low his gun hangs over the ground and
    /// whether its magazine is drawn. Reads only.
    /// </summary>
    [DefaultExecutionOrder(1500)]       // after the drawn body (550)
    public sealed class LR2BodyProbe : MonoBehaviour
    {
        private static bool? s_on;
        public static bool On => s_on ??= LR2Edition.Research && LR2RunFlags.HasFlag("-lr2BodyProbe");
        private static StreamWriter s_file;
        private static int s_next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_on = null; s_file?.Dispose(); s_file = null; s_next = 0; }

        private SoldierController _soldier;
        private GenericBoneMirror _mirror;
        private int _id;
        private Transform _mag, _magOf;

        private void Awake()
        {
            _soldier = GetComponent<SoldierController>();
            _mirror = GetComponent<GenericBoneMirror>();
            _id = s_next++;
            if (s_file != null) return;
            s_file = new StreamWriter(Path.Combine(LR2RunFlags.Text("-lr2OutDir", Application.persistentDataPath), "body.tsv")) { AutoFlush = true };
            s_file.WriteLine("t\tframe\tid\tlocal\tdead\tstate\tstance\tgrounded\tstepdown\tx\ty\tz\tvy\tedge\tlegs\tair\treach\thx\thy\thz\theady\tfl\tfr\tkneel\tkneer\thipl\thipr\tarml\tarmr\tturn\tgx\tgy\tgz\tgunlow\tmuzzle\tpitch\tmagout\tmagscale\tmaghand\treload\tprone\tfull");
        }

        private Vector3 At(HumanBodyBones b) { var t = _mirror.GetVisualBone(b); return t != null ? t.position : default; }

        private void LateUpdate()
        {
            if (_mirror == null || _soldier == null || _soldier.Movement == null || s_file == null) return;
            var m = _soldier.Movement;
            Vector3 p = transform.position, hips = At(HumanBodyBones.Hips), chest = At(HumanBodyBones.Neck);
            Vector3 trunk = hips - chest;
            float Bend(HumanBodyBones a, HumanBodyBones b, HumanBodyBones c) => Vector3.Angle(At(b) - At(a), At(c) - At(b));
            float Arm(HumanBodyBones a, HumanBodyBones b) => Vector3.Angle(At(b) - At(a), trunk);
            var gun = _soldier.ActiveFirearm;
            Vector3 g = gun != null ? gun.transform.position : default;
            float low = 9f, muzzle = 9f, pitch = 0f, magOut = -1f, magScale = -1f, magHand = -1f, reload = -1f;
            if (gun != null && !_soldier.IsDead)
            {
                if (_soldier.Movement.Stance == SoldierStance.Prone) low = LR2GunShape.Lowest(gun.transform, out Vector3 at) ? at.y - Ground(at) : 9f;
                muzzle = gun.Muzzle != null ? gun.Muzzle.position.y - Ground(gun.Muzzle.position) : 9f;
                pitch = gun.Muzzle != null ? Mathf.Asin(Mathf.Clamp(-gun.Muzzle.forward.y, -1f, 1f)) * Mathf.Rad2Deg : 0f;
                if (_magOf != gun.transform) { _magOf = gun.transform; _mag = Find(gun.transform, "Mag"); }
                if (_mag != null)
                {
                    magOut = gun.transform.InverseTransformPoint(_mag.position).magnitude;
                    magScale = _mag.lossyScale.x;
                    magHand = Vector3.Distance(_mag.position, At(HumanBodyBones.LeftMiddleProximal));
                }
                reload = gun.IsReloading ? gun.ReloadProgress : -1f;
            }
            var body = GetComponent<SoldierRagdoll>()?.Bones;
            float turn = 0f;
            if (_soldier.IsDead && body != null)
                foreach (var b in body) if (b != null && b.body != null && !b.body.isKinematic) turn = Mathf.Max(turn, b.body.angularVelocity.magnitude);
            var legs = _soldier.Legs; var falls = _soldier.Falls;
            s_file.WriteLine(FormattableString.Invariant($"{Time.time:0.0000}\t{Time.frameCount}\t{_id}\t{(_soldier.IsLocalPlayer ? 1 : 0)}\t{(_soldier.IsDead ? 1 : 0)}\t{m.State}\t{m.Stance}\t{(m.IsGrounded ? 1 : 0)}\t{(m.StepsDown ? 1 : 0)}\t{p.x:0.0000}\t{p.y:0.0000}\t{p.z:0.0000}\t{m.Velocity.y:0.00}\t{(legs != null ? legs.Edge : 0f):0.000}\t{(legs != null ? legs.Weight : 0f):0.00}\t{(falls != null ? falls.Air : 0f):0.00}\t{(falls != null ? falls.Reach : 0f):0.00}\t{hips.x:0.0000}\t{hips.y:0.0000}\t{hips.z:0.0000}\t{At(HumanBodyBones.Head).y:0.0000}\t{At(HumanBodyBones.LeftFoot).y:0.0000}\t{At(HumanBodyBones.RightFoot).y:0.0000}\t") +
                FormattableString.Invariant($"{Bend(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot):0.0}\t{Bend(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot):0.0}\t{Arm(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg):0.0}\t{Arm(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg):0.0}\t{Arm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm):0.0}\t{Arm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm):0.0}\t{turn:0.00}\t{g.x:0.0000}\t{g.y:0.0000}\t{g.z:0.0000}\t{low:0.000}\t{muzzle:0.000}\t{pitch:0.0}\t{magOut:0.0000}\t{magScale:0.0000}\t{magHand:0.000}\t{reload:0.000}\t{_soldier.ProneWeightEffective:0.00}\t{_soldier.FullBodyWeightEffective:0.00}"));
        }

        private static float Ground(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var hit, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.point.y : at.y - 9f;

        private static Transform Find(Transform root, string name)
        {
            if (!root.gameObject.activeSelf) return null;
            if (root.name == name) return root;
            foreach (Transform c in root) { var f = Find(c, name); if (f != null) return f; }
            return null;
        }
    }

    /// <summary>The outermost points of a gun as it is drawn, to tell how deep it would be in the ground. Measured once for each gun's mesh.</summary>
    internal static class LR2GunShape
    {
        private static readonly Dictionary<string, Vector3[]> s_points = new Dictionary<string, Vector3[]>();
        private static readonly List<Vector3> s_verts = new List<Vector3>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_points.Clear();

        /// <summary>The lowest point of the gun in the world. False = nothing of it can be measured.</summary>
        public static bool Lowest(Transform gun, out Vector3 at)
        {
            at = default;
            if (gun == null) return false;
            if (!s_points.TryGetValue(gun.name, out var points)) s_points[gun.name] = points = Measure(gun);
            if (points.Length == 0) return false;
            float low = float.MaxValue;
            Matrix4x4 m = gun.localToWorldMatrix;
            foreach (var p in points)
            {
                float y = m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13;
                if (y < low) { low = y; at = m.MultiplyPoint3x4(p); }
            }
            return true;
        }

        private static Vector3[] Measure(Transform gun)
        {
            // the farthest point each way, 26 ways
            var ways = new List<Vector3>();
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) if (x != 0 || y != 0 || z != 0) ways.Add(new Vector3(x, y, z).normalized);
            var best = new float[ways.Count]; var found = new Vector3[ways.Count];
            for (int i = 0; i < best.Length; i++) best[i] = float.MinValue;
            bool any = false;
            Matrix4x4 into = gun.worldToLocalMatrix;
            void Take(Vector3 p) { any = true; for (int i = 0; i < ways.Count; i++) { float d = Vector3.Dot(p, ways[i]); if (d > best[i]) { best[i] = d; found[i] = p; } } }
            void Box(Bounds b, Matrix4x4 m) { for (int i = 0; i < 8; i++) Take(m.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1)))); }
            foreach (var r in gun.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!r.enabled || r.sharedMesh == null) continue;
                var baked = new Mesh();
                r.BakeMesh(baked, true);
                baked.GetVertices(s_verts);
                Matrix4x4 m = into * r.transform.localToWorldMatrix;
                foreach (var v in s_verts) Take(m.MultiplyPoint3x4(v));
                UnityEngine.Object.Destroy(baked);
            }
            foreach (var r in gun.GetComponentsInChildren<MeshRenderer>(false))
                if (r.enabled && r.TryGetComponent(out MeshFilter f) && f.sharedMesh != null && f.sharedMesh.bounds.size.magnitude < 3f) Box(f.sharedMesh.bounds, into * r.transform.localToWorldMatrix);
            return any ? found : Array.Empty<Vector3>();
        }
    }
}
