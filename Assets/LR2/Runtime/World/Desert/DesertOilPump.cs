using LR2.FX;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>Moves cranks, pitman arms and bridles of the pump jacks in step with the beams of <see cref="DesertMotion"/>, shows the
    /// small things of the field only near the eye and starts the smoke of the downed helicopter. No allocation per frame.</summary>
    public sealed class DesertOilPump : MonoBehaviour
    {
        public const float AxleY = 1.2f, AxleZ = -2.35f, CrankR = 0.52f, RearZ = -2.15f, RearY = -0.24f, PivotY = 3.85f, PivotZ = 0f, HeadR = 2.82f, BarY = 1.85f;

        public struct Jack { public Transform root, crank, armL, armR, bridle; }

        public Jack[] jacks;
        public Renderer[] near;
        public Vector3 smokeAt;
        private Camera _eye;
        private float _next;

        private void Start()
        {
            if (smokeAt != Vector3.zero && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && LR2SmokeColumns.Enabled)
                LR2SmokeColumns.Add(transform, smokeAt, 22f, false, 0.55f, 0.6f, 8713);
        }

        /// <summary>Where the parts are when the crank stands at <paramref name="phi"/> radians.</summary>
        public static void Pose(in Jack j, float phi)
        {
            float pitch = Mathf.Sin(phi) * 14f;
            if (j.crank != null) j.crank.localRotation = Quaternion.Euler(-phi * Mathf.Rad2Deg, 0f, 0f);
            var turn = Quaternion.Euler(pitch, 0f, 0f);
            Vector3 rear = new Vector3(0f, PivotY, PivotZ) + turn * new Vector3(0f, RearY, RearZ);
            Vector3 pin = new Vector3(0f, AxleY + Mathf.Sin(phi) * CrankR, AxleZ + Mathf.Cos(phi) * CrankR);
            Arm(j.armL, pin, rear, -0.66f);
            Arm(j.armR, pin, rear, 0.66f);
            if (j.bridle != null) j.bridle.localPosition = new Vector3(0f, BarY - HeadR * pitch * Mathf.Deg2Rad, HeadR);
        }

        private static void Arm(Transform arm, Vector3 from, Vector3 to, float x)
        {
            if (arm == null) return;
            from.x = x; to.x = x;
            Vector3 d = to - from;
            float len = d.magnitude;
            arm.localPosition = from;
            arm.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
            arm.localScale = new Vector3(1f, len, 1f);
        }

        private void Update()
        {
            float t = Time.time;
            if (jacks != null)
                for (int i = 0; i < jacks.Length; i++) Pose(jacks[i], t * 0.85f + i * 2.1f);
            if (near == null || t < _next) return;
            _next = t + 0.2f;
            if (_eye == null || !_eye.isActiveAndEnabled) _eye = Camera.main;
            if (_eye == null) return;
            Vector3 at = _eye.transform.position;
            for (int i = 0; i < near.Length; i++)
                if (near[i] != null) near[i].forceRenderingOff = near[i].bounds.SqrDistance(at) > 31f * 31f;
        }
    }
}
