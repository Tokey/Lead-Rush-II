using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>Collects flat-faced pieces into one mesh with a submesh per material. Its own random numbers only.</summary>
        internal sealed class Builder
        {
            private readonly List<Vector3> _v = new List<Vector3>(4096);
            private readonly List<Vector3> _n = new List<Vector3>(4096);
            private readonly List<Vector2> _uv = new List<Vector2>(4096);
            private readonly List<int>[] _t;
            public System.Random rng;
            private Vector3 _scale = Vector3.one;

            public Builder(int submeshes, int seed)
            {
                _t = new List<int>[submeshes];
                for (int i = 0; i < submeshes; i++) _t[i] = new List<int>();
                rng = new System.Random(seed);
            }

            /// <summary>Metres are divided by this (a mesh that lives in a scaled unit box).</summary>
            public Vector3 UnitBox { set => _scale = new Vector3(1f / value.x, 1f / value.y, 1f / value.z); }

            public float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();

            /// <summary>In metres, while set: what reaches past it is pressed back to within a few centimetres (a collider's faces).</summary>
            public Vector3? Limit;
            private static float Held(float v, float max) => Mathf.Abs(v) <= max ? v : Mathf.Sign(v) * (max + Mathf.Min(0.06f, (Mathf.Abs(v) - max) * 0.25f));
            public int Tris { get { int n = 0; foreach (var t in _t) n += t.Count; return n / 3; } }
            public int Verts => _v.Count;

            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) return;
                n.Normalize();
                int k = _v.Count;
                Add(a, n); Add(b, n); Add(c, n);
                var t = _t[sub]; t.Add(k); t.Add(k + 1); t.Add(k + 2);
            }

            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d)      // clockwise from outside
            {
                Vector3 n = Vector3.Cross(c - a, d - b);
                if (n.sqrMagnitude < 1e-12f) return;
                n.Normalize();
                int k = _v.Count;
                Add(a, n); Add(b, n); Add(c, n); Add(d, n);
                var t = _t[sub]; t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3);
            }

            private void Add(Vector3 p, Vector3 n)
            {
                Vector3 a = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                _uv.Add(a.y >= a.x && a.y >= a.z ? new Vector2(p.x, p.z) : a.x >= a.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y));
                if (Limit is Vector3 m) p = new Vector3(Held(p.x, m.x), p.y > m.y ? Held(p.y, m.y) : p.y, Held(p.z, m.z));
                _v.Add(Vector3.Scale(p, _scale));
                // normals follow the inverse of the squeeze
                _n.Add(new Vector3(n.x / _scale.x, n.y / _scale.y, n.z / _scale.z).normalized);
            }

            /// <summary>A box; corners knocked off it by up to <paramref name="jit"/> of its half size.</summary>
            public void Box(int sub, Vector3 c, Vector3 size, Quaternion q, float jit = 0f)
            {
                var p = new Vector3[8];
                Vector3 h = size * 0.5f;
                for (int i = 0; i < 8; i++)
                {
                    var l = new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
                    // over a fifth of the half size a box became a pointed crystal
                    if (jit > 0f) l += new Vector3(R(-1f, 1f) * h.x, R(-1f, 1f) * h.y, R(-1f, 1f) * h.z) * Mathf.Min(jit, 0.2f);
                    p[i] = c + q * l;
                }
                Quad(sub, p[0], p[1], p[5], p[4]);   // under
                Quad(sub, p[2], p[6], p[7], p[3]);   // top
                Quad(sub, p[0], p[2], p[3], p[1]);   // front
                Quad(sub, p[4], p[5], p[7], p[6]);   // back
                Quad(sub, p[0], p[4], p[6], p[2]);   // left
                Quad(sub, p[1], p[3], p[7], p[5]);   // right
            }

            private static readonly int[] s_ring = new int[8];

            /// <summary>A broken lump: a box with its eight corners knocked off unevenly and its faces dented, so that no edge
            /// runs straight from end to end.</summary>
            public void Chunk(int sub, Vector3 c, Vector3 size, Quaternion q, float chip)
            {
                Vector3 h = size * 0.5f;
                var p = new Vector3[24];      // corner * 3 + the axis along which the point was drawn back
                for (int i = 0; i < 8; i++)
                {
                    var s = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    float broken = rng.Next(6) == 0 ? 2.4f : 1f;
                    for (int a = 0; a < 3; a++)
                    {
                        Vector3 l = Vector3.Scale(s, h);
                        // no more than a third of the half size off: a corner taken nearly to the middle left long pointed tips
                        l[a] -= s[a] * Mathf.Min(h[a] * 0.34f, chip * R(0.3f, 1.3f) * broken);
                        l += new Vector3(R(-1f, 1f), R(-1f, 1f), R(-1f, 1f)) * (chip * 0.2f);
                        p[i * 3 + a] = c + q * l;
                    }
                }
                for (int axis = 0; axis < 3; axis++)
                    for (int end = 0; end < 2; end++)
                    {
                        // round the face: the four corners in turn, two points each
                        int u = (axis + 1) % 3, v = (axis + 2) % 3;
                        for (int k = 0; k < 4; k++)
                        {
                            int bu = k == 1 || k == 2 ? 1 : 0, bv = k >= 2 ? 1 : 0;
                            int corner = end << axis | bu << u | bv << v;
                            bool uFirst = (k & 1) == 1;
                            s_ring[k * 2] = corner * 3 + (uFirst ? u : v);
                            s_ring[k * 2 + 1] = corner * 3 + (uFirst ? v : u);
                        }
                        Vector3 mid = Vector3.zero;
                        for (int k = 0; k < 8; k++) mid += p[s_ring[k]] / 8f;
                        Vector3 outward = Vector3.zero; outward[axis] = end == 0 ? -1f : 1f;
                        outward = q * outward;
                        mid -= outward * R(0f, chip * 0.2f);
                        for (int k = 0; k < 8; k++) Out(sub, mid, p[s_ring[k]], p[s_ring[(k + 1) % 8]], outward);
                    }
                for (int i = 0; i < 8; i++) Out(sub, p[i * 3], p[i * 3 + 1], p[i * 3 + 2], (p[i * 3] + p[i * 3 + 1] + p[i * 3 + 2]) / 3f - c);
            }

            /// <summary>A triangle that faces the way of <paramref name="outward"/>.</summary>
            public void Out(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) Tri(sub, a, c, b);
                else Tri(sub, a, b, c);
            }

            /// <summary>A broken slab: an irregular many-cornered outline, thick, its faces not quite flat.</summary>
            public void Slab(int sub, Vector3 c, float w, float thick, float d, Quaternion q)
            {
                int n = 5 + rng.Next(3);
                var top = new Vector3[n];
                var low = new Vector3[n];
                float a0 = R(0f, 6.28f);
                for (int i = 0; i < n; i++)
                {
                    float a = a0 + (i + R(-0.3f, 0.3f)) * 6.2832f / n, r = R(0.72f, 1.12f);
                    var p = new Vector3(Mathf.Cos(a) * w * 0.5f * r, 0f, Mathf.Sin(a) * d * 0.5f * r);
                    top[i] = c + q * (p + Vector3.up * (thick * 0.5f + R(-0.18f, 0.18f) * thick));
                    // the break runs aslant through the thickness
                    low[i] = c + q * (p * R(0.82f, 1.05f) - Vector3.up * (thick * 0.5f));
                }
                Vector3 mt = c + q * (Vector3.up * thick * R(0.45f, 0.65f)), ml = c - q * (Vector3.up * thick * 0.5f);
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Tri(sub, mt, top[j], top[i]);
                    Tri(sub, ml, low[i], low[j]);
                    Quad(sub, top[i], top[j], low[j], low[i]);
                }
            }

            /// <summary>A broken piece of thin floor plate: a ragged outline with bites in it, its faces cracked and uneven,
            /// the break running aslant through it. The points of its edge come back in <paramref name="edge"/> (bars grow there).</summary>
            public void Plate(int sub, Vector3 c, float w, float thick, float d, Quaternion q, List<Vector3> edge = null, int broken = -1)
            {
                if (broken < 0) broken = sub;     // the material of the broken edge (the aggregate inside)
                const int N = 11;      // few corners: long straight breaks, not a round cake
                var top = new Vector3[N];
                var low = new Vector3[N];
                var mid = new Vector3[N];
                float a0 = R(0f, 6.28f), r = 1f;
                for (int i = 0; i < N; i++)
                {
                    float a = a0 + (i + R(-0.35f, 0.35f)) * 6.2832f / N;
                    // long straight-ish breaks with jags on them, here and there a bite
                    r = Mathf.Clamp(r + R(-0.42f, 0.42f), 0.6f, 1.2f);
                    float reach = r * (rng.Next(7) == 0 ? R(0.6f, 0.8f) : 1f);
                    var p = new Vector3(Mathf.Cos(a) * w * 0.5f * reach, R(-0.05f, 0.05f) * thick, Mathf.Sin(a) * d * 0.5f * reach);
                    top[i] = c + q * (p + Vector3.up * thick * 0.5f);
                    low[i] = c + q * (p * R(0.84f, 1.06f) - Vector3.up * thick * 0.5f);
                    mid[i] = c + q * (new Vector3(p.x * R(0.4f, 0.65f), thick * (0.5f + R(-0.07f, 0.08f)), p.z * R(0.4f, 0.65f)));
                    edge?.Add(c + q * p);
                }
                Vector3 up = q * Vector3.up, mt = c + q * (Vector3.up * thick * R(0.45f, 0.56f)), ml = c - up * (thick * 0.5f);
                for (int i = 0; i < N; i++)
                {
                    int j = (i + 1) % N;
                    Out(sub, mt, mid[i], mid[j], up);
                    Out(sub, mid[i], top[i], top[j], up);
                    Out(sub, mid[i], top[j], mid[j], up);
                    Out(sub, ml, low[i], low[j], -up);
                    Vector3 side = (top[i] + top[j]) * 0.5f - c;
                    Out(broken, top[i], low[i], low[j], side);
                    Out(broken, top[i], low[j], top[j], side);
                }
            }

            /// <summary>A bent steel bar: three-sided, through the given points.</summary>
            public void Bar(int sub, float radius, params Vector3[] pts)
            {
                var prev = new Vector3[3];
                var next = new Vector3[3];
                for (int s = 0; s < pts.Length; s++)
                {
                    Vector3 dir = (s < pts.Length - 1 ? pts[s + 1] - pts[s] : pts[s] - pts[s - 1]);
                    if (s > 0 && s < pts.Length - 1) dir = pts[s + 1] - pts[s - 1];
                    dir.Normalize();
                    Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized, up = Vector3.Cross(side, dir);
                    for (int i = 0; i < 3; i++)
                    {
                        float a = i * 2.0944f;
                        next[i] = pts[s] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
                    }
                    if (s > 0)
                        for (int i = 0; i < 3; i++) Quad(sub, prev[i], prev[(i + 1) % 3], next[(i + 1) % 3], next[i]);
                    for (int i = 0; i < 3; i++) prev[i] = next[i];
                }
                Tri(sub, prev[0], prev[1], prev[2]);
            }

            public Mesh Make(string name, bool keep = false)
            {
                var m = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = _v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetUVs(0, _uv);
                if (s_onePart)
                {
                    var whole = new List<int>();
                    foreach (var part in _t) whole.AddRange(part);
                    m.SetTriangles(whole, 0);
                }
                else
                {
                    m.subMeshCount = _t.Length;
                    for (int i = 0; i < _t.Length; i++) m.SetTriangles(_t[i], i);
                }
                m.RecalculateTangents();
                m.RecalculateBounds();
                if (!keep && !s_keepReadable && !RayTesting) Upload(m);
                return m;
            }
        }

        private static bool s_onePart;          // a body that only throws a shadow: one draw and one record in ray tracing
        private static bool s_keepReadable;     // meshes that are about to be merged

        /// <summary>Hundreds of still pieces round the map drawn as a few: one mesh for each side of the map (so that what is behind
        /// the eye is still dropped), one part for each material.</summary>
        private sealed class Merge
        {
            private const int Sides = 6;
            private readonly Dictionary<int, Dictionary<Material, List<CombineInstance>>> _by = new Dictionary<int, Dictionary<Material, List<CombineInstance>>>();

            public void Add(Vector3 from, Mesh mesh, Material[] mats, Matrix4x4 at, bool shadows)
            {
                Vector3 d = at.GetColumn(3);
                d -= from;
                int side = (int)((Mathf.Atan2(d.z, d.x) / 6.2832f + 0.5f) * Sides) % Sides;
                int key = side * 2 + (shadows ? 1 : 0);
                // what throws shadows is in the ray traced scene: a slice that reaches from the middle of the map outwards costs there
                if (shadows) key += 100 * SquareOf(d.x + from.x, d.z + from.z);
                if (!_by.TryGetValue(key, out var parts)) _by[key] = parts = new Dictionary<Material, List<CombineInstance>>();
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    if (mats[s] == null || mesh.GetIndexCount(s) == 0) continue;
                    if (!parts.TryGetValue(mats[s], out var list)) parts[mats[s]] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = at });
                }
            }

            /// <summary>One side of the map at a time, each on a frame of its own.</summary>
            public void Draw(Scene_ map, string name)
            {
                foreach (var pair in _by)
                {
                    int key = pair.Key;
                    // a quarter of a million points at most in a frame: a side of the hills with all its grass has three times that
                    var part = new Dictionary<Material, List<CombineInstance>>();
                    int points = 0;
                    void Flush()
                    {
                        if (part.Count == 0) return;
                        var now = part;
                        map.later.Add(() => DrawSide(map, name, key, now));
                        part = new Dictionary<Material, List<CombineInstance>>();
                        points = 0;
                    }
                    foreach (var one in pair.Value)
                        foreach (var c in one.Value)
                        {
                            if (!part.TryGetValue(one.Key, out var list)) part[one.Key] = list = new List<CombineInstance>();
                            list.Add(c);
                            if ((key & 1) == 0 && (points += c.mesh.vertexCount) > 250000) Flush();
                        }
                    Flush();
                }
            }

            private static void DrawSide(Scene_ map, string name, int key, Dictionary<Material, List<CombineInstance>> side)
            {
                var mats = new List<Material>();
                var parts = new List<CombineInstance>();
                foreach (var p in side)
                {
                    var one = new Mesh { indexFormat = IndexFormat.UInt32 };
                    one.CombineMeshes(p.Value.ToArray(), true, true);
                    mats.Add(p.Key);
                    parts.Add(new CombineInstance { mesh = one });
                }
                var mesh = new Mesh { name = "LR2 places " + name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(parts.ToArray(), false, false);
                mesh.RecalculateBounds();
                Upload(mesh);
                foreach (var p in parts) Object.Destroy(p.mesh);
                map.owned.Add(mesh);
                LR2Places.Draw(map.home, name, mesh, mats.ToArray(), (key & 1) == 1);
            }
        }

        // what was drawn for this map, for the cost check
        private static readonly List<Renderer> s_drawn = new List<Renderer>(2048);

        private static GameObject Draw(Transform parent, string name, Mesh mesh, Material[] mats, bool shadows)
        {
            var go = new GameObject(name) { layer = LR2.Core.LR2Layers.Debris };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            s_drawn.Add(r);
            r.sharedMaterials = mats;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            // what throws no shadow (far off, or grit) stays out of the ray traced structure too: thousands of pieces cost there
            if (!shadows) r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            return go;
        }
    }
}
