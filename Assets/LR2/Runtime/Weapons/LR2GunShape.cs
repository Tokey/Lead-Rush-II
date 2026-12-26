using System.Collections.Generic;
using System.IO;
using LR2.Core;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// Realism: the optics came with seven-sided tubes, five-sided screws and square lugs, which fill the screen when aiming.
    /// For the eye only, once per source mesh (kept for the whole run, so nothing grows from match to match): the tube is
    /// rounded (its own corners are pushed onto a circle, textures stay), and each small screw and lug becomes a round head
    /// with a hex socket. Optical axis, lens and aim points do not move; no colliders. Off: <c>-lr2NoGunShape</c>.
    /// Test aids: <c>-lr2GunTry folder</c> puts other surface textures on the guns; <c>-lr2GunDump folder</c> writes the
    /// gun meshes in gun space, for baking those outside the editor.
    /// </summary>
    public static partial class LR2GunShape
    {
        public const string OffFlag = "-lr2NoGunShape";
        private static readonly Dictionary<Mesh, Mesh> s_made = new Dictionary<Mesh, Mesh>();
        private static readonly List<MeshFilter> s_filters = new List<MeshFilter>(32);
        private static bool? s_on;
        private static readonly Dictionary<Material, Material> s_steel = new Dictionary<Material, Material>();

        private static readonly Dictionary<Mesh, Mesh> s_heads = new Dictionary<Mesh, Mesh>();

        /// <summary>The new heads are a part of their own, so that no code that sets the optic's materials can lose them.</summary>
        private static void AddHeads(MeshFilter part, Mesh heads)
        {
            if (!part.TryGetComponent<MeshRenderer>(out var r)) return;
            var like = System.Array.Find(r.sharedMaterials, x => x != null);
            if (like == null) return;
            var go = new GameObject("Screw Heads") { layer = part.gameObject.layer };
            go.transform.SetParent(part.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = heads;
            var hr = go.AddComponent<MeshRenderer>();
            hr.sharedMaterial = Steel(like);
            hr.renderingLayerMask = r.renderingLayerMask;
            hr.shadowCastingMode = r.shadowCastingMode;
        }

        /// <summary>The screws' own finish: dark satin steel, on the optic's shader, without its pictures.</summary>
        private static Material Steel(Material like)
        {
            if (s_steel.TryGetValue(like, out var m) && m != null) return m;
            m = new Material(like) { name = "M_ScrewSteel (made)", hideFlags = HideFlags.HideAndDontSave };
            foreach (string map in new[] { "_BaseColorMap", "_MaskMap", "_NormalMap" }) if (m.HasProperty(map)) m.SetTexture(map, null);
            m.SetColor("_BaseColor", new Color(0.23f, 0.23f, 0.235f, 1f));
            m.SetFloat("_Metallic", 0.75f); m.SetFloat("_Smoothness", 0.45f);
            m.SetFloat("_MetallicRemapMax", 0.75f); m.SetFloat("_SmoothnessRemapMin", 0.45f); m.SetFloat("_SmoothnessRemapMax", 0.45f);
            return s_steel[like] = m;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_on = null; }

        public static void Apply(Transform gun)
        {
            if (gun == null) return;
            if (s_on ??= !LR2RunFlags.HasFlag(OffFlag))
            {
                gun.GetComponentsInChildren(true, s_filters);
                for (int i = 0; i < s_filters.Count; i++)
                {
                    Mesh m = s_filters[i].sharedMesh;
                    if (m == null || !m.isReadable || (m.name != "ACOG" && m.name != "EXPS2")) continue;
                    if (!s_made.TryGetValue(m, out Mesh made) || made == null)
                    {
                        // a gun must be equipped whatever its mesh holds
                        try { made = Build(m); } catch (System.Exception e) { Debug.LogWarning($"[LR2] gun shape {m.name}: {e.Message}"); made = m; }
                        s_made[m] = made;
                    }
                    s_filters[i].sharedMesh = made;
                    if (made != m && s_heads.TryGetValue(m, out Mesh heads) && heads != null) AddHeads(s_filters[i], heads);
                }
                s_filters.Clear();
            }
            try { TestAids(gun); } catch (System.Exception e) { Debug.LogWarning("[LR2] gun test aid: " + e); }
        }

        // ------------------------------------------------------------------ building

        private sealed class Soup
        {
            public readonly List<Vector3> p = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector4> t = new List<Vector4>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public int Add(Vector3 pos, Vector3 nor, Vector4 tan, Vector2 u) { p.Add(pos); n.Add(nor); t.Add(tan); uv.Add(u); return p.Count - 1; }
        }

        // azimuths of the ACOG's seven corners about its optical axis (+y), measured from +z toward +x
        private static readonly float[] Corners = { 0f, 53f, 105f, 155f, 205f, 255f, 307f, 360f };

        private static Mesh Build(Mesh src)
        {
            bool acog = src.name == "ACOG";
            // one millimetre in mesh units, from the known length of the part (the files are stored at different scales)
            float mm = src.bounds.size.y / (acog ? 137.3f : 71.7f);
            var s = new Soup();
            Vector3[] p = src.vertices, n = src.normals; Vector4[] t = src.tangents; Vector2[] uv = src.uv;
            for (int i = 0; i < p.Length; i++) s.Add(p[i], n.Length > i ? n[i] : Vector3.up, t.Length > i ? t[i] : new Vector4(1, 0, 0, 1), uv.Length > i ? uv[i] : Vector2.zero);
            var subs = new List<List<int>>();
            for (int i = 0; i < src.subMeshCount; i++) subs.Add(new List<int>(src.GetTriangles(i)));

            var heads = new List<int>();
            Screws(s, subs, heads, acog, mm);
            if (acog) Round(s, subs, new Vector3(0f, 0f, 34.07f * mm), mm);

            var mesh = new Mesh { name = src.name + " (round)", hideFlags = HideFlags.HideAndDontSave };
            if (s.p.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(s.p); mesh.SetNormals(s.n); mesh.SetTangents(s.t); mesh.SetUVs(0, s.uv);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
            mesh.RecalculateBounds();
            if (heads.Count > 0)
            {
                // the heads' corners are the last of the list: only those go into their own mesh
                int from = int.MaxValue;
                foreach (int i in heads) from = Mathf.Min(from, i);
                int to = 0;
                foreach (int i in heads) to = Mathf.Max(to, i);
                var at = new List<Vector3>(s.p.GetRange(from, to - from + 1));
                var h = new Mesh { name = src.name + " (heads)", hideFlags = HideFlags.HideAndDontSave };
                h.SetVertices(at); h.SetNormals(s.n.GetRange(from, at.Count)); h.SetTangents(s.t.GetRange(from, at.Count)); h.SetUVs(0, s.uv.GetRange(from, at.Count));
                var tris = new int[heads.Count];
                for (int i = 0; i < tris.Length; i++) tris[i] = heads[i] - from;
                h.triangles = tris;
                h.RecalculateBounds();
                s_heads[src] = h;
            }
            return mesh;
        }

        private static Vector3Int Key(Vector3 v, float mm) => Vector3Int.RoundToInt(v / (0.02f * mm));

        /// <summary>Finds the little loose parts that are screws or lugs and puts a round head in each one's place.</summary>
        private static void Screws(Soup s, List<List<int>> subs, List<int> heads, bool acog, float mm)
        {
            var ids = new Dictionary<Vector3Int, int>();
            var vid = new int[s.p.Count];
            for (int i = 0; i < vid.Length; i++) { var k = Key(s.p[i], mm); if (!ids.TryGetValue(k, out int v)) ids[k] = v = ids.Count; vid[i] = v; }
            var par = new int[ids.Count];
            for (int i = 0; i < par.Length; i++) par[i] = i;
            int Find(int i) { while (par[i] != i) i = par[i] = par[par[i]]; return i; }
            foreach (var tri in subs)
                for (int i = 0; i + 2 < tri.Count; i += 3) { par[Find(vid[tri[i]])] = Find(vid[tri[i + 1]]); par[Find(vid[tri[i + 1]])] = Find(vid[tri[i + 2]]); }
            var members = new Dictionary<int, HashSet<int>>();
            for (int i = 0; i < vid.Length; i++) { int r = Find(vid[i]); if (!members.TryGetValue(r, out var set)) members[r] = set = new HashSet<int>(); set.Add(vid[i]); }
            var centre = s.p.Count > 0 ? new Bounds(s.p[0], Vector3.zero) : default;
            foreach (var v in s.p) centre.Encapsulate(v);

            foreach (var kv in members)
            {
                int count = kv.Value.Count;
                if (acog ? count != 16 : count != 10) continue;
                for (int sub = 0; sub < subs.Count; sub++)
                {
                    var tri = subs[sub];
                    var mine = new List<int>();
                    for (int i = 0; i + 2 < tri.Count; i += 3) if (tri[i] < vid.Length && Find(vid[tri[i]]) == kv.Key) mine.Add(i);
                    if (mine.Count == 0) continue;
                    var box = new Bounds(s.p[tri[mine[0]]], Vector3.zero);
                    foreach (int i in mine) for (int c = 0; c < 3; c++) box.Encapsulate(s.p[tri[i + c]]);
                    Vector3 size = box.size / mm;
                    if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > 7.5f) continue;
                    // the lugs of the ACOG sit round the front of its body; its other loose bits stay
                    if (acog && (box.center.y / mm > -60f || box.center.y / mm < -80f)) continue;
                    // the screws of both optics lie along the line of sight (y); some are tilted a little, which a round head hides
                    Vector3 axis = Vector3.up;
                    if (Vector3.Dot(box.center - centre.center, axis) < 0f) axis = -axis;
                    float lo = 1e9f, hi = -1e9f, radius = 0f, most = 0f; Vector2 uvc = s.uv[tri[mine[0]]];
                    Vector3 mid = Vector3.zero;
                    foreach (int i in mine) for (int c = 0; c < 3; c++) mid += s.p[tri[i + c]];
                    mid /= mine.Count * 3;
                    foreach (int i in mine)
                    {
                        // the colour of the head: the middle of the largest triangle of the old face, surely inside its piece of texture
                        Vector3 face = Face(s, tri, i);
                        if (Vector3.Dot(face.normalized, axis) > 0.9f && face.magnitude > most) { most = face.magnitude; uvc = (s.uv[tri[i]] + s.uv[tri[i + 1]] + s.uv[tri[i + 2]]) / 3f; }
                        for (int c = 0; c < 3; c++)
                        {
                            Vector3 d = s.p[tri[i + c]] - mid; float h = Vector3.Dot(d, axis);
                            lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h);
                            radius = Mathf.Max(radius, (d - axis * h).magnitude);
                        }
                    }
                    for (int k = mine.Count - 1; k >= 0; k--) tri.RemoveRange(mine[k], 3);
                    Head(s, heads, mid, axis, lo, hi, radius * 0.93f, uvc, mm);
                }
            }
        }

        private static Vector3 Face(Soup s, List<int> tri, int i) => Vector3.Cross(s.p[tri[i + 1]] - s.p[tri[i]], s.p[tri[i + 2]] - s.p[tri[i]]);

        /// <summary>A screw head: round side, small chamfer, flat face with a hex socket.</summary>
        private static void Head(Soup s, List<int> tri, Vector3 mid, Vector3 axis, float lo, float hi, float r, Vector2 uv, float mm)
        {
            const int N = 24;
            Vector3 x = Vector3.Cross(axis, Mathf.Abs(axis.z) < 0.9f ? Vector3.forward : Vector3.right).normalized, y = Vector3.Cross(axis, x);
            float chamfer = Mathf.Min(0.45f * mm, r * 0.2f), socket = r * 0.42f, depth = Mathf.Min(0.9f * mm, (hi - lo) * 0.6f);
            Vector3 Dir(float a) => x * Mathf.Cos(a) + y * Mathf.Sin(a);
            // the outline of the socket: a hexagon, met by the round of the head
            Vector3 Hex(float a) { float u = Mathf.Repeat(a, Mathf.PI / 3f) - Mathf.PI / 6f; return Dir(a) * (socket * Mathf.Cos(Mathf.PI / 6f) / Mathf.Cos(u)); }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
            {
                int i0 = s.Add(a, na, new Vector4(x.x, x.y, x.z, 1), uv), i1 = s.Add(b, nb, new Vector4(x.x, x.y, x.z, 1), uv),
                    i2 = s.Add(c, nc, new Vector4(x.x, x.y, x.z, 1), uv), i3 = s.Add(d, nd, new Vector4(x.x, x.y, x.z, 1), uv);
                // wound so that the face looks the way its normals do
                if (Vector3.Dot(Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a), na + nc) >= 0f) { tri.Add(i0); tri.Add(i1); tri.Add(i2); tri.Add(i0); tri.Add(i2); tri.Add(i3); }
                else { tri.Add(i0); tri.Add(i2); tri.Add(i1); tri.Add(i0); tri.Add(i3); tri.Add(i2); }
            }
            Vector3 bot = mid + axis * lo, top = mid + axis * hi, shoulder = top - axis * chamfer, floor = top - axis * depth;
            for (int k = 0; k < N; k++)
            {
                float a = k * 2f * Mathf.PI / N, b = (k + 1) * 2f * Mathf.PI / N;
                Vector3 da = Dir(a), db = Dir(b), ca = (da + axis).normalized, cb = (db + axis).normalized;
                Quad(bot + da * r, bot + db * r, shoulder + db * r, shoulder + da * r, da, db, db, da);
                Quad(shoulder + da * r, shoulder + db * r, top + db * (r - chamfer), top + da * (r - chamfer), ca, cb, cb, ca);
                Quad(top + da * (r - chamfer), top + db * (r - chamfer), top + Hex(b), top + Hex(a), axis, axis, axis, axis);
                Quad(top + Hex(a), top + Hex(b), floor + Hex(b), floor + Hex(a), -da, -db, -db, -da);
                Quad(floor + Hex(a), floor + Hex(b), floor, floor, axis, axis, axis, axis);
            }
        }

        private static float Azimuth(Vector3 v, Vector3 axisAt) => Mathf.Repeat(Mathf.Atan2(v.x - axisAt.x, v.z - axisAt.z) * Mathf.Rad2Deg, 360f);
        private static float Radius(Vector3 v, Vector3 axisAt) => new Vector2(v.x - axisAt.x, v.z - axisAt.z).magnitude;

        /// <summary>How much of the rounding a point takes: the tube and its rings, not the mount under them nor what stands further out.</summary>
        private static float Weight(Vector3 v, Vector3 at, float mm)
        {
            float r = Radius(v, at) / mm, under = Mathf.Abs(Azimuth(v, at) - 180f);
            float w = Mathf.InverseLerp(25.5f, 23f, r);
            if (under < 35f) w *= Mathf.InverseLerp(21f, 18.5f, r);
            return w;
        }

        private static void Round(Soup s, List<List<int>> subs, Vector3 at, float mm)
        {
            // cut long edges first, so that a flat side has points to bend; decided by the edge alone, so no cracks
            var made = new Dictionary<long, int>();
            bool Long(int a, int b)
            {
                if (Radius(s.p[a], at) < 3f * mm || Radius(s.p[b], at) < 3f * mm) return false;
                if (Weight(s.p[a], at, mm) <= 0f && Weight(s.p[b], at, mm) <= 0f) return false;
                // how far the straight edge would stay inside the circle: cut only where that shows (a sixth of a millimetre)
                float span = Mathf.Abs(Mathf.DeltaAngle(Azimuth(s.p[a], at), Azimuth(s.p[b], at)));
                float r = 0.5f * (Radius(s.p[a], at) + Radius(s.p[b], at));
                return r * (1f - Mathf.Cos(span * 0.5f * Mathf.Deg2Rad)) > 0.16f * mm && (s.p[a] - s.p[b]).sqrMagnitude > 2.25f * mm * mm;
            }
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (made.TryGetValue(key, out int m)) return m;
                Vector4 ta = s.t[a], tb = s.t[b];
                Vector3 tv = ((Vector3)ta + (Vector3)tb).normalized;
                return made[key] = s.Add((s.p[a] + s.p[b]) * 0.5f, (s.n[a] + s.n[b]).normalized, new Vector4(tv.x, tv.y, tv.z, ta.w), (s.uv[a] + s.uv[b]) * 0.5f);
            }
            foreach (var tri in subs)
            {
                var todo = new Stack<Vector3Int>();
                for (int i = 0; i + 2 < tri.Count; i += 3) todo.Push(new Vector3Int(tri[i], tri[i + 1], tri[i + 2]));
                tri.Clear();
                while (todo.Count > 0)
                {
                    var q = todo.Pop();
                    int a = q.x, b = q.y, c = q.z;
                    bool ab = Long(a, b), bc = Long(b, c), ca = Long(c, a);
                    int cuts = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0);
                    // never drop a triangle: past a generous size the rest stays as it is
                    if (cuts == 0 || tri.Count > 120000) { tri.Add(a); tri.Add(b); tri.Add(c); continue; }
                    // turn it so that ab is cut, and with two cuts bc as well
                    for (int k = 0; k < 2 && (!ab || (cuts == 2 && !bc)); k++)
                    {
                        int h = a; a = b; b = c; c = h;
                        bool f = ab; ab = bc; bc = ca; ca = f;
                    }
                    if (cuts == 1) { int m = Mid(a, b); todo.Push(new Vector3Int(a, m, c)); todo.Push(new Vector3Int(m, b, c)); }
                    else if (cuts == 2) { int m = Mid(a, b), o = Mid(b, c); todo.Push(new Vector3Int(m, b, o)); todo.Push(new Vector3Int(a, m, o)); todo.Push(new Vector3Int(a, o, c)); }
                    else
                    {
                        int m = Mid(a, b), o = Mid(b, c), u = Mid(c, a);
                        todo.Push(new Vector3Int(a, m, u)); todo.Push(new Vector3Int(m, b, o)); todo.Push(new Vector3Int(u, o, c)); todo.Push(new Vector3Int(m, o, u));
                    }
                }
            }
            var pos = s.p.ToArray();
            for (int i = 0; i < pos.Length; i++)
            {
                float w = Weight(pos[i], at, mm);
                if (w <= 0f || Radius(pos[i], at) < 0.5f * mm) continue;
                float th = Azimuth(pos[i], at);
                int k = 0;
                while (k < Corners.Length - 2 && th >= Corners[k + 1]) k++;
                float half = (Corners[k + 1] - Corners[k]) * 0.5f, mid = Corners[k] + half;
                float scale = Mathf.Cos((th - mid) * Mathf.Deg2Rad) / Mathf.Cos(half * Mathf.Deg2Rad) * (1f + Mathf.Cos(half * Mathf.Deg2Rad)) * 0.5f;
                scale = Mathf.Lerp(1f, scale, w);
                s.p[i] = new Vector3(at.x + (pos[i].x - at.x) * scale, pos[i].y, at.z + (pos[i].z - at.z) * scale);
                // the normal of a flat side turns with the point, so the round side shades as round
                Vector3 nor = s.n[i];
                if (new Vector2(nor.x, nor.z).magnitude < 0.3f) continue;
                float na = Mathf.Atan2(nor.x, nor.z) * Mathf.Rad2Deg, turn = 0f, near = 14f;
                for (int c = 0; c < Corners.Length - 1; c++)
                {
                    float m = (Corners[c] + Corners[c + 1]) * 0.5f;
                    float off = Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(na, m)), Mathf.Abs(Mathf.DeltaAngle(na, m + 180f)));
                    if (off < near && Mathf.Abs(Mathf.DeltaAngle(th, m)) <= half + 6f) { near = off; turn = Mathf.DeltaAngle(m, th); }
                }
                if (turn == 0f) continue;
                Quaternion rot = Quaternion.AngleAxis(turn * w, Vector3.up);
                s.n[i] = rot * nor;
                Vector3 tv = rot * (Vector3)s.t[i];
                s.t[i] = new Vector4(tv.x, tv.y, tv.z, s.t[i].w);
            }
        }
    }
}
