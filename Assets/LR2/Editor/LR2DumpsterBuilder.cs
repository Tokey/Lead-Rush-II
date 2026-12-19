using System.Collections.Generic;
using System.IO;
using LR2.Combat;
using LR2.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.EditorTools
{
    /// <summary>
    /// B335: cuts the pack's big dumpster (SM_Trashcan LOD0) into the parts of <see cref="LR2ModularDumpster"/>, in the mesh's
    /// own space so every part keeps its UVs and lines up with the original: four half sides (a long side is cut through the
    /// middle, triangles that cross get split), two ends, the floor and the top rim, plus four lumpy trash bag clumps that
    /// fill the box. Writes the meshes, a black plastic material and <c>Resources/LR2/LR2_DumpsterModular.prefab</c>.
    /// Batch: <c>-executeMethod LR2.EditorTools.LR2DumpsterBuilder.BuildBatch</c>.
    /// </summary>
    public static class LR2DumpsterBuilder
    {
        private const string SourcePrefab = "Assets/LeartesStudios/AbandonedFactory/HDRP/Art/Prefabs/SM_Trashcan.prefab";
        private const string OutDir = "Assets/LR2/Resources/LR2/Dumpster";
        private const string PrefabOut = "Assets/LR2/Resources/LR2/LR2_DumpsterModular.prefab";

        public static void BuildBatch()
        {
            bool ok = false;
            try { ok = Build(); }
            catch (System.Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        private struct V
        {
            public Vector3 p, n; public Vector4 t; public Vector4 uv0, uv1, uv2; public Color c;
            public static V Lerp(in V a, in V b, float k) => new V
            {
                p = Vector3.Lerp(a.p, b.p, k), n = Vector3.Lerp(a.n, b.n, k).normalized, t = Vector4.Lerp(a.t, b.t, k),
                uv0 = Vector4.Lerp(a.uv0, b.uv0, k), uv1 = Vector4.Lerp(a.uv1, b.uv1, k), uv2 = Vector4.Lerp(a.uv2, b.uv2, k), c = Color.Lerp(a.c, b.c, k),
            };
        }

        private sealed class PartMesh
        {
            public string name; public LR2DumpsterPart.Kind kind;
            public readonly List<V> verts = new List<V>();
            public readonly List<int> tris = new List<int>();
            public void Tri(in V a, in V b, in V c) { int i = verts.Count; verts.Add(a); verts.Add(b); verts.Add(c); tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); }
        }

        [MenuItem("LR2/Build/Modular dumpster", priority = 60)]
        public static bool Build()
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePrefab);
            if (src == null) { Debug.LogError("[LR2] Dumpster: source prefab missing"); return false; }
            MeshFilter lod0 = null;
            foreach (var mf in src.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && mf.sharedMesh.name.Contains("LOD0")) { lod0 = mf; break; }
            if (lod0 == null) { Debug.LogError("[LR2] Dumpster: no LOD0 mesh"); return false; }
            var mesh = lod0.sharedMesh;
            if (!mesh.isReadable) Debug.LogWarning("[LR2] Dumpster: mesh not marked readable; the editor still holds its data");

            // axes of the box in mesh space: up from the prefab, long and wide from the bounds
            Vector3 up = (Quaternion.Inverse(lod0.transform.rotation) * Vector3.up);
            up = Snap(up);
            Bounds mb = mesh.bounds;
            Vector3 ext = mb.extents;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            Vector3 longA = Vector3.zero, wideA = Vector3.zero; float longE = 0f, wideE = 0f;
            foreach (var a in axes)
            {
                if (Mathf.Abs(Vector3.Dot(a, up)) > 0.5f) continue;
                float e = Mathf.Abs(Vector3.Dot(ext, a));
                if (e > longE) { wideA = longA; wideE = longE; longA = a; longE = e; }
                else { wideA = a; wideE = e; }
            }
            float upE = Mathf.Abs(Vector3.Dot(ext, up));
            Vector3 c0 = mb.center;
            Debug.Log($"[LR2] Dumpster: mesh {mesh.name}, {mesh.vertexCount} verts, up {up}, long {longA} {longE * 2:0.###}, wide {wideA} {wideE * 2:0.###}, high {upE * 2:0.###} (mesh units)");

            // read the vertices
            var pos = mesh.vertices; var nrm = mesh.normals; var tan = mesh.tangents; var col = mesh.colors;
            var uv0 = new List<Vector4>(); var uv1 = new List<Vector4>(); var uv2 = new List<Vector4>();
            mesh.GetUVs(0, uv0); mesh.GetUVs(1, uv1); mesh.GetUVs(2, uv2);
            V Vert(int i) => new V
            {
                p = pos[i], n = nrm.Length > i ? nrm[i] : Vector3.up, t = tan.Length > i ? tan[i] : new Vector4(1, 0, 0, 1),
                uv0 = uv0.Count > i ? uv0[i] : Vector4.zero, uv1 = uv1.Count > i ? uv1[i] : Vector4.zero, uv2 = uv2.Count > i ? uv2[i] : Vector4.zero,
                c = col.Length > i ? col[i] : Color.white,
            };

            var parts = new Dictionary<string, PartMesh>();
            PartMesh P(string n, LR2DumpsterPart.Kind k) { if (!parts.TryGetValue(n, out var pm)) parts[n] = pm = new PartMesh { name = n, kind = k }; return pm; }
            float H(Vector3 p) => (Vector3.Dot(p - c0, up) / upE + 1f) * 0.5f;      // 0 floor .. 1 top
            float L(Vector3 p) => Vector3.Dot(p - c0, longA) / longE;               // -1 .. 1
            float W(Vector3 p) => Vector3.Dot(p - c0, wideA) / wideE;               // -1 .. 1

            var tris = mesh.triangles;
            int[] count = new int[6];
            for (int t = 0; t < tris.Length; t += 3)
            {
                V a = Vert(tris[t]), b = Vert(tris[t + 1]), c = Vert(tris[t + 2]);
                Vector3 cen = (a.p + b.p + c.p) / 3f;
                Vector3 fn = Vector3.Cross(b.p - a.p, c.p - a.p).normalized;
                float h = H(cen), l = L(cen), w = W(cen);
                string kind;
                if (h > 0.90f) kind = "rim";
                else if (h < 0.07f) kind = "floor";
                else if (Mathf.Abs(l) > 0.93f) kind = "end";
                else if (Mathf.Abs(w) > 0.80f) kind = "side";
                else
                {
                    float dw = Mathf.Abs(Vector3.Dot(fn, wideA)), dl = Mathf.Abs(Vector3.Dot(fn, longA)), dh = Mathf.Abs(Vector3.Dot(fn, up));
                    kind = dw >= dl && dw >= dh ? "side" : dl >= dh ? "end" : h < 0.5f ? "floor" : "rim";
                }
                switch (kind)
                {
                    case "rim": P("Rim", LR2DumpsterPart.Kind.Rim).Tri(a, b, c); count[0]++; break;
                    case "floor": P("Floor", LR2DumpsterPart.Kind.Floor).Tri(a, b, c); count[1]++; break;
                    case "end": P(l >= 0f ? "EndA" : "EndB", LR2DumpsterPart.Kind.End).Tri(a, b, c); count[2]++; break;
                    default:
                        string side = w >= 0f ? "SideR" : "SideL";
                        SplitByLong(a, b, c, L, P(side + "1", LR2DumpsterPart.Kind.Side), P(side + "2", LR2DumpsterPart.Kind.Side));
                        count[3]++;
                        break;
                }
            }
            Debug.Log($"[LR2] Dumpster: triangles rim {count[0]}, floor {count[1]}, ends {count[2]}, sides {count[3]}");

            Directory.CreateDirectory(OutDir);
            var bagMat = BagMaterial();
            var root = new GameObject("LR2_DumpsterModular");
            root.AddComponent<LR2ModularDumpster>();
            foreach (var pm in parts.Values)
            {
                if (pm.tris.Count == 0) continue;
                var m = ToMesh(pm, "SM_Dumpster_" + pm.name);
                var go = AddPart(root.transform, pm.name, pm.kind, m, null);
                ConfigurePart(go, pm.kind, m.bounds);
            }

            // the trash: four parts of two lumpy bag clumps each (left and right, different sizes), filling the box to about
            // 70 % of its height; one clump per part read as one long caterpillar in the picture check
            // a bag presses against the walls instead of going through them (the room along the box shrinks towards the floor)
            Vector3 Inside(Vector3 p)
            {
                float h = Mathf.Clamp01(H(p)), l = L(p), w = W(p);
                // measured on the side render: the ends stand straight above half height (0.92 of the half length inside) and
                // slope in to 0.66 at the floor; the inner faces of the long sides sit at 0.85 of the half width (ribs outside)
                float maxL = (h >= 0.5f ? 0.92f : Mathf.Lerp(0.66f, 0.92f, h / 0.5f)) - 0.06f, maxW = 0.78f;
                if (Mathf.Abs(l) > maxL) p -= longA * (Mathf.Abs(l) - maxL) * Mathf.Sign(l) * longE;
                if (Mathf.Abs(w) > maxW) p -= wideA * (Mathf.Abs(w) - maxW) * Mathf.Sign(w) * wideE;
                if (h < 0.06f) p += up * (0.06f - h) * 2f * upE;
                return p;
            }
            var rnd = new System.Random(3350);
            float[] along = { -0.64f, -0.22f, 0.2f, 0.63f };
            for (int i = 0; i < along.Length; i++)
            {
                var pieces = new List<CombineInstance>();
                for (int s2 = 0; s2 < 2; s2++)
                {
                    float side = s2 == 0 ? -1f : 1f;
                    float big = 0.85f + (float)rnd.NextDouble() * 0.3f;
                    float hc = 0.30f + (float)rnd.NextDouble() * 0.12f;
                    Vector3 centre = c0 + longA * (along[i] + (float)(rnd.NextDouble() - 0.5) * 0.12f) * longE
                        + wideA * side * (0.40f + (float)(rnd.NextDouble() - 0.5) * 0.1f) * wideE
                        + up * (hc * 2f - 1f) * upE;
                    Vector3 radii = new Vector3(0.46f * wideE * big, hc * upE * 0.95f, 0.26f * longE * big);
                    var lump = BagLump(centre, wideA, up, longA, radii, 3350 + i * 17 + s2 * 5, Inside);
                    pieces.Add(new CombineInstance { mesh = lump, transform = Matrix4x4.identity });
                }
                var m = new Mesh { name = "SM_Dumpster_Bags" + (i + 1) };
                m.CombineMeshes(pieces.ToArray(), true, false);
                foreach (var pc in pieces) Object.DestroyImmediate(pc.mesh);
                m.RecalculateBounds();
                m = SaveMesh(m);
                var go = AddPart(root.transform, "Bags" + (i + 1), LR2DumpsterPart.Kind.Bag, m, bagMat);
                ConfigurePart(go, LR2DumpsterPart.Kind.Bag, m.bounds);
            }

            string objDir = null;
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-lr2DumpsterObj") objDir = args[i + 1];
            if (objDir != null)
            {
                Directory.CreateDirectory(objDir);
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>()) WriteObj(mf.sharedMesh, Path.Combine(objDir, mf.name + ".obj"));
            }
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabOut);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] Dumpster: wrote {PrefabOut} with {parts.Count + 4} parts ({(prefab != null ? "ok" : "FAILED")})");
            return prefab != null;
        }

        /// <summary>For picture checks outside Unity (Blender): positions and triangles only.</summary>
        private static void WriteObj(Mesh m, string path)
        {
            var sb = new System.Text.StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var v in m.vertices) sb.Append("v ").Append((-v.x).ToString(inv)).Append(' ').Append(v.y.ToString(inv)).Append(' ').Append(v.z.ToString(inv)).Append('\n');
            var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3) sb.Append("f ").Append(t[i] + 1).Append(' ').Append(t[i + 2] + 1).Append(' ').Append(t[i + 1] + 1).Append('\n');
            File.WriteAllText(path, sb.ToString());
        }

        private static Vector3 Snap(Vector3 v)
        {
            Vector3 a = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
            if (a.x >= a.y && a.x >= a.z) return new Vector3(Mathf.Sign(v.x), 0, 0);
            if (a.y >= a.z) return new Vector3(0, Mathf.Sign(v.y), 0);
            return new Vector3(0, 0, Mathf.Sign(v.z));
        }

        /// <summary>Puts a triangle into the half of the side it lies in; one that crosses the middle is cut in two there.</summary>
        private static void SplitByLong(in V a, in V b, in V c, System.Func<Vector3, float> L, PartMesh neg, PartMesh posPart)
        {
            V[] v = { a, b, c };
            float[] d = { L(a.p), L(b.p), L(c.p) };
            if (d[0] <= 0f && d[1] <= 0f && d[2] <= 0f) { neg.Tri(a, b, c); return; }
            if (d[0] >= 0f && d[1] >= 0f && d[2] >= 0f) { posPart.Tri(a, b, c); return; }
            Clip(v, d, true, posPart);
            Clip(v, d, false, neg);
        }

        private static void Clip(V[] v, float[] d, bool keepPositive, PartMesh into)
        {
            var poly = new List<V>(4);
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3;
                float di = keepPositive ? d[i] : -d[i], dj = keepPositive ? d[j] : -d[j];
                if (di >= 0f) poly.Add(v[i]);
                if ((di >= 0f) != (dj >= 0f)) poly.Add(V.Lerp(v[i], v[j], di / (di - dj)));
            }
            for (int i = 1; i + 1 < poly.Count; i++) into.Tri(poly[0], poly[i], poly[i + 1]);
        }

        private static Mesh ToMesh(PartMesh pm, string name)
        {
            var m = new Mesh { name = name };
            int n = pm.verts.Count;
            var p = new Vector3[n]; var nr = new Vector3[n]; var t = new Vector4[n]; var c = new Color[n];
            var u0 = new List<Vector4>(n); var u1 = new List<Vector4>(n); var u2 = new List<Vector4>(n);
            for (int i = 0; i < n; i++)
            {
                var v = pm.verts[i];
                p[i] = v.p; nr[i] = v.n; t[i] = v.t; c[i] = v.c; u0.Add(v.uv0); u1.Add(v.uv1); u2.Add(v.uv2);
            }
            m.vertices = p; m.normals = nr; m.tangents = t; m.colors = c;
            m.SetUVs(0, u0); m.SetUVs(1, u1); m.SetUVs(2, u2);
            m.SetTriangles(pm.tris, 0);
            m.RecalculateBounds();
            m.Optimize();
            return SaveMesh(m);
        }

        private static Mesh SaveMesh(Mesh m)
        {
            string path = $"{OutDir}/{m.name}.asset";
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) { EditorUtility.CopySerialized(m, old); EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>A lumpy clump of bags: an ellipsoid of a subdivided octahedron pushed in and out by a few waves.</summary>
        private static Mesh BagLump(Vector3 centre, Vector3 ax, Vector3 ay, Vector3 az, Vector3 radii, int seed, System.Func<Vector3, Vector3> inside)
        {
            var rnd = new System.Random(seed);
            float[] ph = new float[9];
            for (int i = 0; i < ph.Length; i++) ph[i] = (float)rnd.NextDouble() * 6.283f;
            // unit sphere from a subdivided octahedron
            var verts = new List<Vector3> { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            var tris = new List<int> { 0, 2, 4, 4, 2, 1, 1, 2, 5, 5, 2, 0, 4, 3, 0, 1, 3, 4, 5, 3, 1, 0, 3, 5 };
            var mid = new Dictionary<long, int>();
            for (int s = 0; s < 3; s++)
            {
                var nt = new List<int>(tris.Count * 4);
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = nt;
            }
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (mid.TryGetValue(key, out int i)) return i;
                verts.Add((verts[a] + verts[b]).normalized);
                return mid[key] = verts.Count - 1;
            }
            var pos = new Vector3[verts.Count];
            var uv = new Vector2[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 s = verts[i];
                // bags: several round lumps (low waves) and creases (sharper, smaller)
                float lump = 0.16f * Mathf.Sin(s.x * 3.1f + ph[0]) * Mathf.Sin(s.z * 2.7f + ph[1])
                           + 0.11f * Mathf.Sin(s.y * 3.7f + s.x * 1.3f + ph[2])
                           + 0.07f * Mathf.Sin(s.z * 6.3f + s.y * 2.1f + ph[3])
                           - 0.05f * Mathf.Abs(Mathf.Sin(s.x * 9.1f + s.z * 4.3f + ph[4]));
                float flat = s.y < -0.2f ? Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(-0.2f, -1f, s.y)) : 1f;   // sits flat on the floor
                Vector3 e = s * (1f + lump);
                e.y *= flat;
                pos[i] = inside(centre + ax * (e.x * radii.x) + ay * (e.y * radii.y) + az * (e.z * radii.z));
                uv[i] = new Vector2(Mathf.Atan2(s.z, s.x) / 6.283f + 0.5f, s.y * 0.5f + 0.5f);
            }
            // every triangle faces away from the middle of the clump
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = pos[tris[i]], b = pos[tris[i + 1]], c = pos[tris[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - centre) < 0f) (tris[i + 1], tris[i + 2]) = (tris[i + 2], tris[i + 1]);
            }
            var m = new Mesh { name = "lump", vertices = pos, uv = uv };
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        private static Material BagMaterial()
        {
            string path = $"{OutDir}/M_LR2_TrashBags.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = m == null;
            if (fresh) m = new Material(Shader.Find("HDRP/Lit")) { name = "M_LR2_TrashBags" };
            m.SetColor("_BaseColor", new Color(0.035f, 0.037f, 0.04f, 1f));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.62f);
            HDMaterial.ValidateMaterial(m);
            if (fresh) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return m;
        }

        private static GameObject AddPart(Transform root, string name, LR2DumpsterPart.Kind kind, Mesh m, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            if (mat != null) r.sharedMaterial = mat;
            return go;
        }

        private static void ConfigurePart(GameObject go, LR2DumpsterPart.Kind kind, Bounds b)
        {
            var part = go.AddComponent<LR2DumpsterPart>();
            part.kind = kind;
            (part.maxHealth, part.surface) = kind switch
            {
                LR2DumpsterPart.Kind.Side => (150f, SurfaceType.Metal),
                LR2DumpsterPart.Kind.End => (190f, SurfaceType.Metal),
                LR2DumpsterPart.Kind.Floor => (260f, SurfaceType.Metal),
                LR2DumpsterPart.Kind.Rim => (220f, SurfaceType.Metal),
                _ => (60f, SurfaceType.Plastic),
            };
            go.AddComponent<SurfaceIdentifier>().surface = part.surface;
            if (kind == LR2DumpsterPart.Kind.Rim)
            {
                var mc = go.AddComponent<MeshCollider>();     // a box would close the open top like a lid
                mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            }
            else
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.center = b.center;
                bc.size = kind == LR2DumpsterPart.Kind.Bag ? b.size * 0.9f : b.size;
            }
            if (kind == LR2DumpsterPart.Kind.Side || kind == LR2DumpsterPart.Kind.End || kind == LR2DumpsterPart.Kind.Floor)
            {
                var obs = go.AddComponent<NavMeshObstacle>();
                obs.shape = NavMeshObstacleShape.Box;
                obs.center = b.center;
                obs.size = new Vector3(Mathf.Max(b.size.x, 0.2f), Mathf.Max(b.size.y, 0.2f), Mathf.Max(b.size.z, 0.2f));
                obs.carving = true;
                obs.carveOnlyStationary = true;
            }
        }
    }
}
