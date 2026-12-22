using System.Collections.Generic;
using LR2.Core;
using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// B220: what is left of a burst drum. The prop's own mesh, copied and crushed (bulged in the middle by the blast, dented,
    /// squashed, the top torn open into petals) when the mesh can be read, else squashed along its height; blackened when
    /// it burnt. Thrown up a little by the blast, it lies for 30 s, then shrinks away. At most four at a time.
    /// <para>Live play only, with the other break pieces: <c>-lr2BreakV2</c> turns them on in automated runs,
    /// <c>-lr2BreakOld</c> keeps the old five cubes everywhere.</para>
    /// </summary>
    public static class LR2BreakHull
    {
        /// <summary>Break pieces that fit the material (planks, shards, sheet and the crushed hull).</summary>
        public static bool Enabled => s_on ??= !LR2RunFlags.HasFlag("-lr2BreakOld") &&
                                               (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2BreakV2"));
        private static bool? s_on;

        private const int Max = 4;
        private const float Stay = 30f, Shrink = 1.5f;
        private static readonly List<Hull> s_hulls = new List<Hull>(Max);
        private static Transform s_root;
        private static uint s_seed = 7321u;

        /// <summary>Hulls left so far (checks).</summary>
        public static int Left { get; private set; }
        /// <summary>Whether the last hull was crushed from the mesh (true) or only squashed (false).</summary>
        public static bool LastCrushed { get; private set; }

        private struct Hull { public GameObject go; public Mesh mesh; public float until; public Vector3 scale; }

        private sealed class Runner : MonoBehaviour
        {
            private void LateUpdate() => Tick();
            private void OnDestroy() { while (s_hulls.Count > 0) Drop(s_hulls.Count - 1); }   // the map goes: the list would keep the meshes
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_on = null; s_hulls.Clear(); s_root = null; Left = 0; LastCrushed = false; }

        /// <summary>Leaves the crushed hull of <paramref name="prop"/> where it stood.</summary>
        public static void Leave(GameObject prop, bool burnt, Vector3 shot = default)
        {
            if (!Enabled || prop == null) return;
            var mf = prop.GetComponentInChildren<MeshFilter>(true);
            var mr = mf != null ? mf.GetComponent<MeshRenderer>() : null;
            if (mf == null || mf.sharedMesh == null || mr == null) return;
            if (s_root == null)
            {
                var r = new GameObject("[LR2 Break hulls]");
                r.AddComponent<Runner>();
                s_root = r.transform;
            }
            if (s_hulls.Count >= Max) Drop(0);

            // the drum's height axis: the local axis that points most nearly up
            Transform t = mf.transform;
            Vector3 upLocal = t.InverseTransformDirection(Vector3.up);
            int axis = Mathf.Abs(upLocal.x) > Mathf.Abs(upLocal.y) ? (Mathf.Abs(upLocal.x) > Mathf.Abs(upLocal.z) ? 0 : 2) : (Mathf.Abs(upLocal.y) > Mathf.Abs(upLocal.z) ? 1 : 2);
            float sign = upLocal[axis] >= 0f ? 1f : -1f;

            var go = new GameObject("Crushed " + prop.name) { layer = LR2Layers.Debris };
            go.transform.SetParent(s_root, false);
            go.transform.SetPositionAndRotation(t.position, t.rotation);
            Vector3 scale = t.lossyScale;
            Mesh crushed = Crush(mf.sharedMesh, axis, sign, Next(), burnt);
            LastCrushed = crushed != null;
            if (crushed == null) { var sq = Vector3.one * 1.06f; sq[axis] = 0.68f; scale = Vector3.Scale(scale, sq); }
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = crushed != null ? crushed : mf.sharedMesh;
            var rend = go.AddComponent<MeshRenderer>();
            rend.sharedMaterials = mr.sharedMaterials;
            if (burnt)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", new Color(0.2f, 0.18f, 0.17f, 1f));
                block.SetColor("_Color", new Color(0.2f, 0.18f, 0.17f, 1f));
                rend.SetPropertyBlock(block);
            }
            // hud62: a hull as big as the drum it came from overlapped the drums beside it, and the physics threw it 2 m up to free it.
            // A smaller box, and no more than 0.8 m/s to get out of an overlap.
            var box = go.AddComponent<BoxCollider>();
            box.size *= 0.85f;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 6f;
            rb.maxDepenetrationVelocity = 0.8f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            if (burnt)
            {
                // thrown up by its own blast
                float a = H01(Next()) * Mathf.PI * 2f;
                rb.linearVelocity = Vector3.up * (3f + 2f * H01(Next())) + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (1f + H01(Next()));
                rb.angularVelocity = new Vector3(H01(Next()) - 0.5f, H01(Next()) - 0.5f, H01(Next()) - 0.5f) * 8f;
            }
            else
            {
                // shot to pieces: it tips over along the shot
                Vector3 push = shot; push.y = 0f;
                push = push.sqrMagnitude > 1e-4f ? push.normalized : Vector3.forward;
                rb.linearVelocity = push * (0.6f + 0.8f * H01(Next())) + Vector3.up * 0.4f;
                rb.angularVelocity = Vector3.Cross(Vector3.up, push) * (2.5f + 1.5f * H01(Next()));
            }
            s_hulls.Add(new Hull { go = go, mesh = crushed, until = Time.time + Stay, scale = scale });
            Left++;
        }

        private static void Tick()
        {
            float now = Time.time;
            for (int i = s_hulls.Count - 1; i >= 0; i--)
            {
                var h = s_hulls[i];
                float left = h.until - now;
                if (h.go == null || left <= 0f) { Drop(i); continue; }
                if (left < Shrink) h.go.transform.localScale = h.scale * Mathf.Max(0.02f, left / Shrink);
            }
        }

        /// <summary>Takes a hull away, with the mesh that was made for it (none when it shows the prop's own mesh, only squashed).</summary>
        private static void Drop(int i)
        {
            var h = s_hulls[i];
            s_hulls.RemoveAt(i);
            if (h.go != null) Object.Destroy(h.go);
            if (h.mesh != null) Object.Destroy(h.mesh);
        }

        /// <summary>A crushed copy of <paramref name="src"/>, or null when its vertices cannot be read.</summary>
        private static Mesh Crush(Mesh src, int axis, float sign, uint seed, bool burst)
        {
            if (!src.isReadable) return null;
            var v = src.vertices;
            if (v.Length == 0) return null;
            Bounds b = src.bounds;
            Vector3 c = b.center;
            float lo = b.min[axis], hi = b.max[axis], height = Mathf.Max(1e-4f, hi - lo);
            int u = (axis + 1) % 3, w = (axis + 2) % 3;
            float radius = Mathf.Max(1e-4f, 0.5f * Mathf.Max(b.size[u], b.size[w]));
            float tilt = (H01(seed + 11u) - 0.5f) * 0.25f;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = v[i];
                float h = (p[axis] - lo) / height;
                if (sign < 0f) h = 1f - h;
                float du = p[u] - c[u], dw = p[w] - c[w];
                float r = Mathf.Sqrt(du * du + dw * dw);
                float ang = Mathf.Atan2(dw, du);
                // bulge from the blast, dents, the torn top opened into petals
                // hud61: a regular five-point star looked drawn. Petals only where the blast burst it, uneven in number and
                // size (noise round the rim), at most 40 % out and curled down; a drum that was only shot is dented and squashed
                float bulge = 1f + (burst ? 0.16f : 0.05f) * Mathf.Sin(Mathf.PI * h);
                float dent = 1f - (burst ? 0.22f : 0.3f) * Mathf.Max(0f, Noise(ang * 2.2f, h * 3.1f, seed) - 0.35f) / 0.65f;
                float tear = Smooth01((Noise(ang * 1.6f + 7f, 0.3f, seed + 3u) - 0.45f) / 0.3f);
                float petal = burst && h > 0.7f ? 1f + 0.4f * (h - 0.7f) / 0.3f * tear : 1f;
                float k = bulge * dent * petal;
                p[u] = c[u] + du * k;
                p[w] = c[w] + dw * k;
                // squashed and leaning: the top comes down more than the bottom, and tears lower where the petals open
                float squash = 0.72f + 0.12f * Noise(ang * 1.3f, 2.7f, seed + 5u);
                float drop = burst && h > 0.7f ? (h - 0.7f) * 1.2f * (petal - 1f) : 0f;
                float hh = h * squash - drop + tilt * (du / radius) * h;
                p[axis] = sign >= 0f ? lo + hh * height : hi - hh * height;
                v[i] = p;
            }
            var m = new Mesh { name = src.name + " crushed", indexFormat = src.indexFormat };
            m.vertices = v;
            m.uv = src.uv;
            m.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) m.SetTriangles(src.GetTriangles(s), s);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        private static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        // value noise on a small lattice, from a hash (the game's random numbers are not touched)
        private static float Noise(float x, float y, uint seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = H01(Hash((uint)xi, (uint)yi, seed)), b = H01(Hash((uint)xi + 1u, (uint)yi, seed));
            float c = H01(Hash((uint)xi, (uint)yi + 1u, seed)), d = H01(Hash((uint)xi + 1u, (uint)yi + 1u, seed));
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static uint Hash(uint x, uint y, uint s)
        {
            uint h = x * 374761393u + y * 668265263u + s * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }

        private static float H01(uint h) => (h & 0xFFFFFFu) / 16777216f;
        private static uint Next() { s_seed = s_seed * 1664525u + 1013904223u; return Hash(s_seed, 17u, 91u); }
    }
}
