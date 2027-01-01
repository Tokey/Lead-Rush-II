using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Carries the leaves and sticks on the river downstream along its bends; one small mesh, nothing allocated a frame.</summary>
    public sealed class JungleLandDrift : MonoBehaviour
    {
        private Mesh _mesh;
        private Vector4[] _at;
        private Vector3[] _v;
        private float _from, _to, _next;

        /// <param name="at">For each leaf: z, place across the river (-1..1), half length, turn.</param>
        public void Begin(Mesh mesh, Vector4[] at, float from, float to)
        {
            _mesh = mesh; _at = at; _from = from; _to = to;
            _v = new Vector3[at.Length * 4];
            var n = new Vector3[_v.Length];
            var uv = new Vector2[_v.Length];
            var t = new int[at.Length * 6];
            for (int i = 0; i < at.Length; i++)
            {
                int o = i * 4, k = i * 6;
                for (int j = 0; j < 4; j++) n[o + j] = Vector3.up;
                float u = (i % 7) * 0.13f;
                uv[o] = new Vector2(u, 0f); uv[o + 1] = new Vector2(u + 0.05f, 0.12f); uv[o + 2] = new Vector2(u, 0.25f); uv[o + 3] = new Vector2(u - 0.05f, 0.12f);
                t[k] = o; t[k + 1] = o + 2; t[k + 2] = o + 1; t[k + 3] = o; t[k + 4] = o + 3; t[k + 5] = o + 2;
            }
            Move(0f);
            _mesh.vertices = _v; _mesh.normals = n; _mesh.uv = uv; _mesh.triangles = t;
            _mesh.RecalculateTangents();
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(30f, 4f, 200f));
        }

        private void Move(float time)
        {
            float span = _to - _from;
            for (int i = 0; i < _at.Length; i++)
            {
                var q = _at[i];
                // faster in the middle than by the banks
                float z = _from + Mathf.Repeat(q.x - _from - time * (0.55f - 0.3f * q.y * q.y), span);
                float x = JunglePlan.RiverX(z) + q.y * JunglePlan.RiverHalfWidth(z) + Mathf.Sin(time * 0.7f + q.w) * 0.06f;
                float a = q.w + Mathf.Sin(time * 0.3f + q.w * 3f) * 0.5f, len = q.z, wide = Mathf.Min(0.035f, len * 0.5f);
                var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var s = new Vector3(d.z, 0f, -d.x);
                var p = new Vector3(x, JunglePlan.WaterY + 0.012f, z);
                int o = i * 4;
                _v[o] = p - d * len; _v[o + 1] = p + s * wide; _v[o + 2] = p + d * len; _v[o + 3] = p - s * wide;
            }
        }

        private void Update()
        {
            if (_mesh == null || Time.time < _next) return;
            _next = Time.time + 0.03f;
            Move(Time.time);
            _mesh.SetVertices(_v);
        }
    }
}
