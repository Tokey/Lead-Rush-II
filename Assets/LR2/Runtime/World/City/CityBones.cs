using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World.City
{
    /// <summary>Triangles that were taken out of the city's own meshes, in the world.</summary>
    internal sealed class CityCut
    {
        public Material look;
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>(), dirt = new List<Vector2>();
        public readonly List<int> t = new List<int>();

        /// <summary>
        /// The triangles whose middle is <paramref name="mine"/>, out of the renderers below <paramref name="root"/> that touch the box.
        /// <paramref name="remove"/>: they are gone from there. A front, a car or a lamp is a part of a merged mesh; so an event can move what really stands there.
        /// </summary>
        /// <summary>A front is made of long quads: where it is to be torn they are first cut into pieces of at most <paramref name="most"/> metres.</summary>
        private static void Split(ref Mesh mesh, MeshFilter f, Matrix4x4 at, Bounds box, float most, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Vector2> dirt)
        {
            int subs = mesh.subMeshCount, before = v.Count;
            var all = new List<int>[subs];
            for (int s = 0; s < subs; s++) { if (mesh.GetTopology(s) != MeshTopology.Triangles) return; mesh.GetTriangles(all[s] = new List<int>(), s); }
            var local = new List<Vector3>(); var ln = new List<Vector3>(); var tan = new List<Vector4>(); var col = new List<Color>();
            mesh.GetVertices(local); mesh.GetNormals(ln); mesh.GetTangents(tan); mesh.GetColors(col);
            bool any = false;
            var halves = new Dictionary<long, int>();
            int Half(int a, int b)
            {
                long key = a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
                if (halves.TryGetValue(key, out int m)) return m;
                m = local.Count;
                local.Add((local[a] + local[b]) * 0.5f); v.Add((v[a] + v[b]) * 0.5f);
                if (ln.Count > 0) ln.Add((ln[a] + ln[b]).normalized);
                if (n.Count > 0 && n != ln) n.Add((n[a] + n[b]).normalized);
                if (uv.Count > 0) uv.Add((uv[a] + uv[b]) * 0.5f);
                if (dirt.Count > 0) dirt.Add((dirt[a] + dirt[b]) * 0.5f);
                if (tan.Count > 0) tan.Add(tan[a]);
                if (col.Count > 0) col.Add((col[a] + col[b]) * 0.5f);
                return halves[key] = m;
            }
            var stack = new Stack<(int, int, int)>();
            float most2 = most * most;
            for (int s = 0; s < subs; s++)
            {
                var o = new List<int>(all[s].Count);
                for (int i = 0; i < all[s].Count; i += 3)
                {
                    stack.Push((all[s][i], all[s][i + 1], all[s][i + 2]));
                    while (stack.Count > 0)
                    {
                        var (a, b, c) = stack.Pop();
                        float ab = (v[a] - v[b]).sqrMagnitude, bc = (v[b] - v[c]).sqrMagnitude, ca = (v[c] - v[a]).sqrMagnitude, l = Mathf.Max(ab, Mathf.Max(bc, ca));
                        var near = new Bounds(v[a], Vector3.zero); near.Encapsulate(v[b]); near.Encapsulate(v[c]);
                        if (l <= most2 || !near.Intersects(box) || local.Count - before > 60000) { o.Add(a); o.Add(b); o.Add(c); continue; }
                        any = true;
                        if (l == ab) { int m = Half(a, b); stack.Push((a, m, c)); stack.Push((m, b, c)); }
                        else if (l == bc) { int m = Half(b, c); stack.Push((a, b, m)); stack.Push((a, m, c)); }
                        else { int m = Half(c, a); stack.Push((a, b, m)); stack.Push((m, b, c)); }
                    }
                }
                all[s] = o;
            }
            if (!any) return;
            if (Application.isEditor) { mesh = UnityEngine.Object.Instantiate(mesh); mesh.hideFlags = HideFlags.DontSave; f.sharedMesh = mesh; }
            var bounds = mesh.bounds;
            if (local.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(local);
            if (ln.Count > 0) mesh.SetNormals(ln);
            if (uv.Count > 0) mesh.SetUVs(0, uv);
            if (dirt.Count > 0) mesh.SetUVs(1, dirt);
            if (tan.Count > 0) mesh.SetTangents(tan);
            if (col.Count > 0) mesh.SetColors(col);
            for (int s = 0; s < subs; s++) mesh.SetTriangles(all[s], s, false);
            mesh.bounds = bounds;
        }

        public static List<CityCut> Take(Transform root, Bounds box, Func<Vector3, bool> mine, bool remove, Predicate<MeshRenderer> of = null, float split = 0f)
        {
            var all = new List<CityCut>();
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var dirt = new List<Vector2>(); var t = new List<int>(); var stay = new List<int>();
            var map = new Dictionary<int, int>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (of != null && !of(r) || !r.bounds.Intersects(box) || r.isPartOfStaticBatch) continue;
                var f = r.GetComponent<MeshFilter>();
                var mesh = f != null ? f.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                var at = r.transform.localToWorldMatrix;
                mesh.GetVertices(v); mesh.GetNormals(n); mesh.GetUVs(0, uv); mesh.GetUVs(1, dirt);
                for (int i = 0; i < v.Count; i++) v[i] = at.MultiplyPoint3x4(v[i]);
                var mats = r.sharedMaterials;
                bool changed = false;
                if (split > 0f && remove) Split(ref mesh, f, at, box, split, v, n, uv, dirt);
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles || s >= mats.Length || mats[s] == null) continue;
                    mesh.GetTriangles(t, s);
                    stay.Clear(); map.Clear();
                    CityCut c = null;
                    for (int i = 0; i < t.Count; i += 3)
                    {
                        Vector3 mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                        if (!box.Contains(mid) || !mine(mid)) { if (remove) { stay.Add(t[i]); stay.Add(t[i + 1]); stay.Add(t[i + 2]); } continue; }
                        if (c == null)
                        {
                            var look = mats[s];
                            c = all.Find(o => o.look == look);
                            if (c == null) all.Add(c = new CityCut { look = look });
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            int q = t[i + k];
                            if (!map.TryGetValue(q, out int to))
                            {
                                map[q] = to = c.v.Count;
                                c.v.Add(v[q]); c.n.Add(q < n.Count ? at.MultiplyVector(n[q]).normalized : Vector3.up); c.uv.Add(q < uv.Count ? uv[q] : Vector2.zero); c.dirt.Add(q < dirt.Count ? dirt[q] : new Vector2(0.06f, 0.06f));
                            }
                            c.t.Add(to);
                        }
                    }
                    if (!remove || stay.Count == t.Count) continue;
                    if (!changed && Application.isEditor) { mesh = UnityEngine.Object.Instantiate(mesh); mesh.hideFlags = HideFlags.DontSave; f.sharedMesh = mesh; }
                    changed = true;
                    mesh.SetTriangles(stay, s, false);
                }
            }
            return all;
        }
    }

    /// <summary>
    /// Lane D, round 2: many pieces in one mesh, each hung on a bone of its own: a tower that comes apart into two hundred pieces is some ten draws for each
    /// section. Made once while the map starts; nothing of it is drawn until it is switched on.
    /// </summary>
    internal sealed class CityBones
    {
        private sealed class Part { public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(), dirt = new List<Vector2>(); public readonly List<int> bone = new List<int>(), t = new List<int>(); }
        private readonly Dictionary<Material, Part> _parts = new Dictionary<Material, Part>();
        private readonly List<Material> _order = new List<Material>();
        private readonly List<Vector3> _pivots = new List<Vector3>();
        private Transform[] _bones;
        private bool[] _shown;
        public SkinnedMeshRenderer Look { get; private set; }
        public int Count => _pivots.Count;
        public int Triangles { get; private set; }

        public int Bone(Vector3 pivot) { _pivots.Add(pivot); return _pivots.Count - 1; }
        public Vector3 Pivot(int i) => _pivots[i];

        private Part Of(Material m) { if (!_parts.TryGetValue(m, out var p)) { _parts[m] = p = new Part(); _order.Add(m); } return p; }

        /// <summary>Triangles of the city; <paramref name="bone"/> says for the middle of one in the world to which piece it goes, below 0: to none.</summary>
        public void Add(CityCut c, Matrix4x4 to, Func<Vector3, Vector3, float, int> bone)
        {
            var p = Of(c.look);
            var map = new Dictionary<long, int>();
            for (int i = 0; i < c.t.Count; i += 3)
            {
                Vector3 a = c.v[c.t[i]], b = c.v[c.t[i + 1]], d = c.v[c.t[i + 2]], cross = Vector3.Cross(b - a, d - a);
                int k = bone((a + b + d) / 3f, c.n[c.t[i]], cross.magnitude * 0.5f);
                if (k < 0) continue;
                for (int j = 0; j < 3; j++)
                {
                    int q = c.t[i + j];
                    long key = (long)q << 12 | (long)k;
                    if (!map.TryGetValue(key, out int at))
                    {
                        map[key] = at = p.v.Count;
                        p.v.Add(to.MultiplyPoint3x4(c.v[q])); p.n.Add(to.MultiplyVector(c.n[q]).normalized); p.uv.Add(c.uv[q]); p.dirt.Add(c.dirt[q]); p.bone.Add(k);
                    }
                    p.t.Add(at);
                }
            }
        }

        public void Add(CityShape s, Func<CityMat, Material> look, Matrix4x4 to, int bone)
        {
            s.Each((m, v, n, uv, t) =>
            {
                var p = Of(look(m));
                int first = p.v.Count;
                for (int i = 0; i < v.Count; i++) { p.v.Add(to.MultiplyPoint3x4(v[i])); p.n.Add(to.MultiplyVector(n[i]).normalized); p.uv.Add(uv[i]); p.dirt.Add(new Vector2(0.06f, 0.06f)); p.bone.Add(bone); }
                foreach (int i in t) p.t.Add(first + i);
            });
        }

        public void Make(string name, Transform home, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(home, false);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var dirt = new List<Vector2>(); var w = new List<BoneWeight>();
            var mats = new List<Material>();
            foreach (var m in _order)
            {
                var p = _parts[m];
                if (p.t.Count == 0) continue;
                mats.Add(m);
                v.AddRange(p.v); n.AddRange(p.n); uv.AddRange(p.uv); dirt.AddRange(p.dirt);
                foreach (int b in p.bone) w.Add(new BoneWeight { boneIndex0 = b, weight0 = 1f });
            }
            var mesh = new Mesh { name = "LR2 " + name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetUVs(1, dirt);
            mesh.boneWeights = w.ToArray();
            mesh.subMeshCount = mats.Count;
            int sub = 0, first = 0;
            foreach (var m in _order)
            {
                var p = _parts[m];
                if (p.t.Count == 0) continue;
                mesh.SetTriangles(p.t, sub++, false, first);
                first += p.v.Count;
                Triangles += p.t.Count / 3;
            }
            mesh.RecalculateTangents();
            _bones = new Transform[_pivots.Count];
            _shown = new bool[_pivots.Count];
            var bind = new Matrix4x4[_pivots.Count];
            for (int i = 0; i < _bones.Length; i++)
            {
                var b = new GameObject("p").transform;
                b.SetParent(go.transform, false);
                b.localPosition = _pivots[i];
                _bones[i] = b; _shown[i] = true;
                bind[i] = Matrix4x4.Translate(-_pivots[i]);
            }
            mesh.bindposes = bind;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 400f);
            mesh.UploadMeshData(true);
            var r = go.AddComponent<SkinnedMeshRenderer>();
            r.sharedMesh = mesh; r.bones = _bones; r.rootBone = go.transform;
            r.sharedMaterials = mats.ToArray();
            r.quality = SkinQuality.Bone1;
            r.updateWhenOffscreen = false;
            r.localBounds = new Bounds(Vector3.zero, Vector3.one * 400f);
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            Look = r;
            go.SetActive(false);
            _parts.Clear(); _order.Clear();
        }

        public bool On { get => Look != null && Look.gameObject.activeSelf; set { if (Look != null && Look.gameObject.activeSelf != value) Look.gameObject.SetActive(value); } }

        private static readonly int GlowId = Shader.PropertyToID("_EmissiveColor");
        private MaterialPropertyBlock _black;
        private bool _dark;
        /// <summary>The power is gone: no window of it is lit.</summary>
        public void Dark(bool dark)
        {
            if (Look == null || _dark == dark) return;
            _dark = dark;
            if (_black == null) { _black = new MaterialPropertyBlock(); _black.SetVector(GlowId, Vector4.zero); }
            var m = Look.sharedMaterials;
            for (int i = 0; i < m.Length; i++) if (m[i] != null && m[i].HasProperty(GlowId) && m[i].GetColor(GlowId).maxColorComponent > 0.01f) Look.SetPropertyBlock(dark ? _black : null, i);
        }

        public void Set(int i, Vector3 at, Quaternion turn, bool show = true)
        {
            if (_shown[i] != show) { _shown[i] = show; _bones[i].localScale = show ? Vector3.one : Vector3.zero; }
            if (show) _bones[i].SetPositionAndRotation(at, turn);
        }
    }
}
