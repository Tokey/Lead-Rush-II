#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using LR2.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.EditorTools
{
    /// <summary>
    /// User 12-24: "the raisers need grooves and textures like rails.. they look too damn flat". Swaps the flat blocks under
    /// the sights for the machined rails of <see cref="LR2RailGeo"/>, levels the cover under them where it would show in the
    /// slots, and puts the red dot's riser (switched off; LR2Firearm raises the sight and switches it on) into the SVD and
    /// the MK18. Only these pieces of the prefabs change, and running it again gives the same. LR2ScopeBuilder calls
    /// <see cref="Apply"/>, so a full rebuild makes the same. LR2GunSurface.BakeAll has to run after it: until then the gun
    /// body wears its baked textures on a mesh without their coordinates. -lr2NoRailMesh leaves the old blocks.
    /// </summary>
    public static class LR2RailRebuild
    {
        private const string MeshDir = "Assets/LR2/Data/Weapons/Meshes", MatDir = "Assets/LR2/Materials/Weapons";
        private const float Mk18RailTop = 0.040f;   // its own rail (LR2ScopeBuilder railTopY)
        private static readonly string[] Guns = { "AK74N", "FAL", "SVD", "Mk18" };

        [MenuItem("LR2/Weapons/Rebuild sight rails")]
        public static void RebuildMenu() => Rebuild();

        public static void RebuildBatch()
        {
            int code = 0;
            try
            {
                Rebuild();
                Debug.Log("[LR2] Batch: sight rails done");
            }
            catch (Exception e)
            {
                Debug.LogError("[LR2] Batch: sight rails FAILED: " + e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        /// <summary>The MK18's front end and the rails of all guns, without a bake between them. LR2GunSurface.BakeBatch has to follow.</summary>
        public static void FrontEndAndRailsBatch()
        {
            int code = 0;
            try
            {
                Debug.Log("[LR2Mk18BarrelBuilder] " + LR2Mk18BarrelBuilder.Apply(false));
                Rebuild();
                Debug.Log("[LR2] Batch: MK18 front end and sight rails done");
            }
            catch (Exception e)
            {
                Debug.LogError("[LR2] Batch: MK18 front end and sight rails FAILED: " + e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        public static void Rebuild()
        {
            foreach (string id in Guns)
            {
                string path = $"Assets/LR2/Prefabs/Weapons/LR2_{id}.prefab";
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    Apply(root, id);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>One gun, its root at the origin.</summary>
        public static void Apply(GameObject gun, string id)
        {
            if (Environment.GetCommandLineArgs().Contains("-lr2NoRailMesh")) return;
            bool bridge = LR2RailGeo.TryRail(id, out LR2RailGeo.Rail rail);
            float height = LR2RailGeo.RiserHeight(id);
            if (!bridge && height <= 0f) return;
            Material alu = Material_("M_LR2_RailAlu", null);
            Material paint = Material_("M_LR2_RailMark", new Color(0.62f, 0.62f, 0.58f, 1f));

            if (bridge)
            {
                Mesh mesh = Save(LR2RailGeo.ToMesh(LR2RailGeo.BuildRail(rail), $"Mesh_Rail_{id}"));
                var mats = mesh.subMeshCount > 1 ? new[] { alu, paint } : new[] { alu };
                // Every optic gets the rail, the 1P29 too: the cover under it is pressed flat below and must not show bare.
                var optics = gun.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "LR2_UnifiedScopes");
                if (optics == null) throw new InvalidOperationException(id + " has no LR2_UnifiedScopes: build its scopes first.");
                foreach (Transform optic in optics)
                {
                    if (optic.Find("LR2_ScopeRailBridge") != null) continue;
                    var made = new GameObject("LR2_ScopeRailBridge", typeof(MeshFilter), typeof(MeshRenderer));
                    made.layer = optic.gameObject.layer;
                    made.transform.SetParent(optic, false);
                }
                int swapped = 0;
                foreach (var t in gun.GetComponentsInChildren<Transform>(true))
                {
                    if (t == null || t.name != "LR2_ScopeRailBridge") continue;
                    t.GetComponent<MeshFilter>().sharedMesh = mesh;
                    Place(t, new Vector3(0f, rail.top, (rail.z0 + rail.z1) * 0.5f));
                    t.GetComponent<MeshRenderer>().sharedMaterials = mats;
                    swapped++;
                }
                if (swapped == 0) throw new InvalidOperationException(id + " has no optic to carry a rail: build its scopes first.");
                Debug.Log($"[LR2] sight rail {id}: {mesh.triangles.Length / 3} triangles on {swapped} sights");
                Open(gun, id, rail);
            }

            if (height <= 0f) return;
            var dot = gun.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "LR2_Scope_RedDot");
            if (dot == null) throw new InvalidOperationException(id + " has no red dot: build its scopes first.");
            var riser = dot.Find("LR2_RedDotRiser");
            if (riser == null)
            {
                riser = new GameObject("LR2_RedDotRiser", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                riser.SetParent(dot, false);
                riser.gameObject.layer = dot.gameObject.layer;
            }
            riser.GetComponent<MeshFilter>().sharedMesh = Save(LR2RailGeo.ToMesh(LR2RailGeo.BuildRiser(height), $"Mesh_RedDotRiser_{id}"));
            var mr = riser.GetComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { alu };
            mr.shadowCastingMode = ShadowCastingMode.Off;
            // the sight is not raised in the prefab: the riser waits that much below the rail, and goes up with the sight
            float top = bridge ? rail.top : Mk18RailTop;
            Place(riser, new Vector3(dot.position.x, top - height, dot.position.z));
            riser.gameObject.SetActive(false);
        }

        private static void Place(Transform t, Vector3 at)
        {
            t.SetPositionAndRotation(at, Quaternion.identity);
            Vector3 s = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
        }

        private static Mesh Save(Mesh mesh)
        {
            LR2EditorUtil.EnsureFolder(MeshDir);
            string path = $"{MeshDir}/{mesh.name}.asset";
            LR2ScopeBuilder.SaveOrReplaceMeshAsset(mesh, path);
            return AssetDatabase.LoadAssetAtPath<Mesh>(path);
        }

        /// <summary>What the pieces wear until the bake; the bake knows them by these names (LR2GunSurface.FinishOf).</summary>
        private static Material Material_(string name, Color? tint)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            var like = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_AK12_Steel.mat");
            m = like != null ? new Material(like) : new Material(Shader.Find("HDRP/Lit"));
            if (tint.HasValue) m.SetColor("_BaseColor", tint.Value);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ------------------------------------------------------------------ the cover under the rail

        private struct Corner { public Vector3 p, w; }   // place in the root, share of each corner of the old triangle

        /// <summary>
        /// The top of the receiver cover is within millimetres of the lands, so it would fill the slots. Under the rail, what
        /// stands higher than just below the slot floors is pressed flat there, on the scoped mesh only; the iron sight mesh
        /// keeps its cover. Triangles are first cut at the box's sides, so nothing outside it moves, and where the cover goes on
        /// past a side higher than that, a wall closes the step, so there is no slit into the gun behind the rail. Running it on a cover already pressed changes nothing.
        /// </summary>
        private static void Open(GameObject gun, string id, in LR2RailGeo.Rail rail)
        {
            var firearm = gun.GetComponentInChildren<LR2Firearm>(true);
            var so = new SerializedObject(firearm);
            var body = so.FindProperty("primaryBodyRenderer").objectReferenceValue as SkinnedMeshRenderer;
            var source = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/Mesh_{id}_ScopedNoIrons.asset");
            if (body == null || source == null) throw new InvalidOperationException(id + ": no scoped body mesh.");

            var toRoot = LR2SurfGeo.SkinToGun(gun.transform, body, source);
            var pos = new List<Vector3>(source.vertices);
            var nrm = new List<Vector3>(source.normals);
            var tan = new List<Vector4>(source.tangents);
            var uv = new List<Vector2>(source.uv);
            var col = new List<Color32>(source.colors32);
            var bw = new List<BoneWeight>(source.boneWeights);
            int n = pos.Count, cuts = 0;
            var at = new Vector3[n];
            for (int i = 0; i < n; i++) at[i] = toRoot(i).MultiplyPoint3x4(pos[i]);

            float cut = rail.top - LR2RailGeo.CoverBelowTop;
            const float half = 0.0100f;
            float za = rail.z0 + 0.001f, zb = rail.z1 - 0.001f;
            var subs = new int[source.subMeshCount][];
            for (int s = 0; s < subs.Length; s++)
            {
                var t = source.GetTriangles(s);
                var made = new List<int>(t.Length);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2];
                    Vector3 lo = Vector3.Min(at[a], Vector3.Min(at[b], at[c])), hi = Vector3.Max(at[a], Vector3.Max(at[b], at[c]));
                    // the margins leave alone what already lies on a side of the box (the walls of an earlier run)
                    const float on = 1e-5f;
                    if (!(hi.y > cut + on && lo.y < rail.top + 0.002f && hi.z > za + on && lo.z < zb - on && hi.x > -half + on && lo.x < half - on))
                    {
                        made.Add(a); made.Add(b); made.Add(c);
                        continue;
                    }
                    cuts++;
                    var rest = new List<Corner>
                    {
                        new Corner { p = at[a], w = new Vector3(1f, 0f, 0f) }, new Corner { p = at[b], w = new Vector3(0f, 1f, 0f) },
                        new Corner { p = at[c], w = new Vector3(0f, 0f, 1f) }
                    };
                    var keep = new List<List<Corner>>();
                    void Off(int axis, float value, bool below)
                    {
                        if (rest.Count < 3) return;
                        Split(rest, axis, value, out var under, out var over);
                        var outside = below ? under : over;
                        if (outside.Count > 2) keep.Add(outside);
                        rest = below ? over : under;
                    }
                    Off(0, -half, true); Off(0, half, false); Off(2, za, true); Off(2, zb, false);
                    Off(1, cut, true);   // what is left stands above the cut: it is pressed down onto it
                    foreach (var piece in keep) Fan(piece, false);
                    if (rest.Count > 2)
                    {
                        Fan(rest, true);
                        for (int e = 0; e < rest.Count; e++)
                        {
                            Corner p = rest[e], q = rest[(e + 1) % rest.Count];
                            Wall(p, q, 0, -half, Vector3.right); Wall(p, q, 0, half, Vector3.left);
                            Wall(p, q, 2, za, Vector3.forward); Wall(p, q, 2, zb, Vector3.back);
                        }
                    }

                    // an edge of the pressed piece on a side of the box: the step from the cover beyond it down to the floor
                    void Wall(Corner p, Corner q, int axis, float value, Vector3 into)
                    {
                        if (Mathf.Abs(p.p[axis] - value) > 2e-6f || Mathf.Abs(q.p[axis] - value) > 2e-6f) return;
                        if (p.p.y <= cut + 1e-5f && q.p.y <= cut + 1e-5f) return;
                        Vector3 pl = new Vector3(p.p.x, cut, p.p.z), ql = new Vector3(q.p.x, cut, q.p.z);
                        Face(p.w, p.p, q.w, q.p, q.w, ql);
                        Face(p.w, p.p, q.w, ql, p.w, pl);

                        void Face(Vector3 w0, Vector3 p0, Vector3 w1, Vector3 p1, Vector3 w2, Vector3 p2)
                        {
                            Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                            if (cross.sqrMagnitude <= 1e-18f) return;
                            // front side into the channel (a mirrored bone turns the winding round)
                            bool turn = Vector3.Dot(cross, into) < 0f ^ toRoot(a).determinant < 0f;
                            int v0 = Made(w0, p0, into, a, b, c), v1 = Made(w1, p1, into, a, b, c), v2 = Made(w2, p2, into, a, b, c);
                            made.Add(v0); made.Add(turn ? v2 : v1); made.Add(turn ? v1 : v2);
                        }
                    }

                    void Fan(List<Corner> piece, bool flat)
                    {
                        int first = -1, last = -1;
                        Vector3 start = default, before = default;
                        foreach (var corner in piece)
                        {
                            Vector3 p = corner.p;
                            if (flat) p.y = cut;
                            int v = flat ? Made(corner.w, p, Vector3.up, a, b, c) : Vertex(corner.w, a, b, c);
                            if (first < 0) { first = v; start = p; continue; }
                            // an upright face pressed flat has no area left
                            if (last >= 0 && Vector3.Cross(before - start, p - start).sqrMagnitude > 1e-18f) { made.Add(first); made.Add(last); made.Add(v); }
                            last = v;
                            before = p;
                        }
                    }
                }
                subs[s] = made.ToArray();
            }

            int Vertex(Vector3 w, int a, int b, int c)
            {
                if (w.x > 0.9999f) return a;
                if (w.y > 0.9999f) return b;
                if (w.z > 0.9999f) return c;
                int main = w.x >= w.y && w.x >= w.z ? a : w.y >= w.z ? b : c;
                int v = pos.Count;
                pos.Add(pos[a] * w.x + pos[b] * w.y + pos[c] * w.z);
                if (nrm.Count == v) nrm.Add((nrm[a] * w.x + nrm[b] * w.y + nrm[c] * w.z).normalized);
                if (tan.Count == v)
                {
                    Vector3 d = ((Vector3)tan[a] * w.x + (Vector3)tan[b] * w.y + (Vector3)tan[c] * w.z).normalized;
                    tan.Add(new Vector4(d.x, d.y, d.z, tan[main].w));
                }
                if (uv.Count == v) uv.Add(uv[a] * w.x + uv[b] * w.y + uv[c] * w.z);
                if (col.Count == v) col.Add(col[main]);
                if (bw.Count == v) bw.Add(bw[main]);
                return v;
            }

            // a vertex of its own at a given place in the root, looking a given way
            int Made(Vector3 w, Vector3 p, Vector3 face, int a, int b, int c)
            {
                int main = w.x >= w.y && w.x >= w.z ? a : w.y >= w.z ? b : c;
                Matrix4x4 back = toRoot(main).inverse;
                int v = pos.Count;
                pos.Add(back.MultiplyPoint3x4(p));
                if (nrm.Count == v) nrm.Add(back.MultiplyVector(face).normalized);
                if (tan.Count == v)
                {
                    Vector3 d = back.MultiplyVector(Mathf.Abs(face.z) > 0.5f ? Vector3.right : Vector3.forward).normalized;
                    tan.Add(new Vector4(d.x, d.y, d.z, tan[main].w));
                }
                if (uv.Count == v) uv.Add(uv[a] * w.x + uv[b] * w.y + uv[c] * w.z);
                if (col.Count == v) col.Add(col[main]);
                if (bw.Count == v) bw.Add(bw[main]);
                return v;
            }

            Mesh result = source;
            if (cuts > 0)
            {
                // only the vertices still in use: what measures the top of the gun by its vertices must not see the old cover
                var map = new int[pos.Count];
                for (int i = 0; i < map.Length; i++) map[i] = -1;
                var order = new List<int>(pos.Count);
                foreach (var t in subs)
                    for (int i = 0; i < t.Length; i++)
                    {
                        if (map[t[i]] < 0) { map[t[i]] = order.Count; order.Add(t[i]); }
                        t[i] = map[t[i]];
                    }
                List<T> Pick<T>(List<T> from) => order.Select(i => from[i]).ToList();
                var mesh = new Mesh { name = source.name, indexFormat = order.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(Pick(pos));
                if (nrm.Count == pos.Count) mesh.SetNormals(Pick(nrm));
                if (tan.Count == pos.Count) mesh.SetTangents(Pick(tan));
                if (uv.Count == pos.Count) mesh.SetUVs(0, Pick(uv));
                if (col.Count == pos.Count) mesh.SetColors(Pick(col));
                if (bw.Count == pos.Count) { mesh.boneWeights = Pick(bw).ToArray(); mesh.bindposes = source.bindposes; }
                mesh.subMeshCount = subs.Length;
                for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(subs[s], s, false);
                mesh.RecalculateBounds();
                result = Save(mesh);
            }
            Debug.Log($"[LR2] sight rail {id}: cover levelled under the rail, {cuts} triangles cut");

            // the prefab may wear the baked copy of the old mesh: back to the source, and BakeAll makes a new copy
            so.FindProperty("scopedNoIronsMesh").objectReferenceValue = result;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (body.sharedMesh != null && body.sharedMesh.name == result.name) body.sharedMesh = result;
        }

        private static void Split(List<Corner> poly, int axis, float value, out List<Corner> under, out List<Corner> over)
        {
            under = new List<Corner>(5);
            over = new List<Corner>(5);
            for (int i = 0; i < poly.Count; i++)
            {
                Corner p = poly[i], q = poly[(i + 1) % poly.Count];
                float dp = p.p[axis] - value, dq = q.p[axis] - value;
                if (dp <= 1e-6f) under.Add(p);
                if (dp >= -1e-6f) over.Add(p);
                if (!((dp < -1e-6f && dq > 1e-6f) || (dp > 1e-6f && dq < -1e-6f))) continue;
                float t = dp / (dp - dq);
                var x = new Corner { p = Vector3.Lerp(p.p, q.p, t), w = Vector3.Lerp(p.w, q.w, t) };
                under.Add(x);
                over.Add(x);
            }
        }
    }
}
#endif
