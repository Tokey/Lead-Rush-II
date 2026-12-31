using System;
using System.Collections.Generic;
using LR2.Characters;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// Mesh cutting, caching (done at load per sharedMesh), and procedural ragged stump cap generation
    /// (torn uniform cloth collar + wet marbled flesh + splintered pale bone) for <see cref="LR2Dismember"/>.
    /// Supports both readable and non-readable meshes via BakeMesh fallback.
    /// </summary>
    public static partial class LR2Dismember
    {
        private enum CapKind { Wrist, Elbow, Shoulder, Knee, Hip, Neck, Waist, HeadBurst }

        private struct CutSpec
        {
            public HumanBodyBones segA;
            public HumanBodyBones segB;
            public HumanBodyBones parent;
            public CapKind cap;
            public float massA;
            public float massB;
            public float radius;
            public float capLen;
            public float boneLen;
            public int boneCount;
            public bool major;
        }

        private static readonly CutSpec[] Specs =
        {
            /* LeftWrist     */ new CutSpec { segA = HumanBodyBones.LeftHand, parent = HumanBodyBones.LeftLowerArm, segB = HumanBodyBones.LastBone, cap = CapKind.Wrist, massA = 0.9f, massB = 0f, radius = 0.040f, capLen = 0.022f, boneLen = 0.015f, boneCount = 2, major = false },
            /* LeftElbow     */ new CutSpec { segA = HumanBodyBones.LeftLowerArm, segB = HumanBodyBones.LeftHand, parent = HumanBodyBones.LeftUpperArm, cap = CapKind.Elbow, massA = 1.9f, massB = 0.8f, radius = 0.052f, capLen = 0.030f, boneLen = 0.020f, boneCount = 2, major = true },
            /* LeftShoulder  */ new CutSpec { segA = HumanBodyBones.LeftUpperArm, segB = HumanBodyBones.LeftLowerArm, parent = HumanBodyBones.UpperChest, cap = CapKind.Shoulder, massA = 2.6f, massB = 2.1f, radius = 0.068f, capLen = 0.036f, boneLen = 0.024f, boneCount = 1, major = true },
            /* RightWrist    */ new CutSpec { segA = HumanBodyBones.RightHand, parent = HumanBodyBones.RightLowerArm, segB = HumanBodyBones.LastBone, cap = CapKind.Wrist, massA = 0.9f, massB = 0f, radius = 0.040f, capLen = 0.022f, boneLen = 0.015f, boneCount = 2, major = false },
            /* RightElbow    */ new CutSpec { segA = HumanBodyBones.RightLowerArm, segB = HumanBodyBones.RightHand, parent = HumanBodyBones.RightUpperArm, cap = CapKind.Elbow, massA = 1.9f, massB = 0.8f, radius = 0.052f, capLen = 0.030f, boneLen = 0.020f, boneCount = 2, major = true },
            /* RightShoulder */ new CutSpec { segA = HumanBodyBones.RightUpperArm, segB = HumanBodyBones.RightLowerArm, parent = HumanBodyBones.UpperChest, cap = CapKind.Shoulder, massA = 2.6f, massB = 2.1f, radius = 0.068f, capLen = 0.036f, boneLen = 0.024f, boneCount = 1, major = true },
            /* LeftKnee      */ new CutSpec { segA = HumanBodyBones.LeftLowerLeg, segB = HumanBodyBones.LeftFoot, parent = HumanBodyBones.LeftUpperLeg, cap = CapKind.Knee, massA = 3.2f, massB = 1.3f, radius = 0.065f, capLen = 0.034f, boneLen = 0.024f, boneCount = 2, major = true },
            /* LeftHip       */ new CutSpec { segA = HumanBodyBones.LeftUpperLeg, segB = HumanBodyBones.LeftLowerLeg, parent = HumanBodyBones.Hips, cap = CapKind.Hip, massA = 4.6f, massB = 3.4f, radius = 0.090f, capLen = 0.042f, boneLen = 0.028f, boneCount = 1, major = true },
            /* RightKnee     */ new CutSpec { segA = HumanBodyBones.RightLowerLeg, segB = HumanBodyBones.RightFoot, parent = HumanBodyBones.RightUpperLeg, cap = CapKind.Knee, massA = 3.2f, massB = 1.3f, radius = 0.065f, capLen = 0.034f, boneLen = 0.024f, boneCount = 2, major = true },
            /* RightHip      */ new CutSpec { segA = HumanBodyBones.RightUpperLeg, segB = HumanBodyBones.RightLowerLeg, parent = HumanBodyBones.Hips, cap = CapKind.Hip, massA = 4.6f, massB = 3.4f, radius = 0.090f, capLen = 0.042f, boneLen = 0.028f, boneCount = 1, major = true },
            /* Neck          */ new CutSpec { segA = HumanBodyBones.Head, segB = HumanBodyBones.LastBone, parent = HumanBodyBones.Neck, cap = CapKind.Neck, massA = 3.6f, massB = 0f, radius = 0.068f, capLen = 0.032f, boneLen = 0.022f, boneCount = 1, major = true },
            /* Waist         */ new CutSpec { segA = HumanBodyBones.Spine, segB = HumanBodyBones.UpperChest, parent = HumanBodyBones.Hips, cap = CapKind.Waist, massA = 7.0f, massB = 8.5f, radius = 0.145f, capLen = 0.048f, boneLen = 0.028f, boneCount = 1, major = true }
        };

        private sealed class BoneRig
        {
            public Transform hips, spine, chest, upperChest, neck, head, headAlt;
            public Transform lShoulder, lUpperArm, lLowerArm, lHand;
            public Transform rShoulder, rUpperArm, rLowerArm, rHand;
            public Transform lUpperLeg, lLowerLeg, lFoot;
            public Transform rUpperLeg, rLowerLeg, rFoot;

            public Transform Get(HumanBodyBones b)
            {
                switch (b)
                {
                    case HumanBodyBones.Hips: return hips;
                    case HumanBodyBones.Spine: return spine;
                    case HumanBodyBones.Chest: return chest;
                    case HumanBodyBones.UpperChest: return upperChest != null ? upperChest : (chest != null ? chest : spine);
                    case HumanBodyBones.Neck: return neck != null ? neck : upperChest;
                    case HumanBodyBones.Head: return head;
                    case HumanBodyBones.LeftShoulder: return lShoulder;
                    case HumanBodyBones.LeftUpperArm: return lUpperArm;
                    case HumanBodyBones.LeftLowerArm: return lLowerArm;
                    case HumanBodyBones.LeftHand: return lHand;
                    case HumanBodyBones.RightShoulder: return rShoulder;
                    case HumanBodyBones.RightUpperArm: return rUpperArm;
                    case HumanBodyBones.RightLowerArm: return rLowerArm;
                    case HumanBodyBones.RightHand: return rHand;
                    case HumanBodyBones.LeftUpperLeg: return lUpperLeg;
                    case HumanBodyBones.LeftLowerLeg: return lLowerLeg;
                    case HumanBodyBones.LeftFoot: return lFoot;
                    case HumanBodyBones.RightUpperLeg: return rUpperLeg;
                    case HumanBodyBones.RightLowerLeg: return rLowerLeg;
                    case HumanBodyBones.RightFoot: return rFoot;
                    default: return null;
                }
            }
        }

        private sealed class SegmentMesh
        {
            public Mesh mesh;
            public int[] subs;
            public Bounds bounds;
        }

        private sealed class CachedCut
        {
            public SegmentMesh segA;
            public SegmentMesh segB;
        }

        private struct CutCacheKey : IEquatable<CutCacheKey>
        {
            public Mesh mesh;
            public int site;
            public bool Equals(CutCacheKey other) => mesh == other.mesh && site == other.site;
            public override bool Equals(object obj) => obj is CutCacheKey o && Equals(o);
            public override int GetHashCode() => (mesh != null ? mesh.GetHashCode() : 0) * 397 ^ site;
        }

        private static readonly Dictionary<CutCacheKey, CachedCut> s_cutCache = new Dictionary<CutCacheKey, CachedCut>(128);
        private static readonly Dictionary<Mesh, SegmentMesh> s_helmetCache = new Dictionary<Mesh, SegmentMesh>(16);
        private static readonly Dictionary<Mesh, SegmentMesh[]> s_headChunkCache = new Dictionary<Mesh, SegmentMesh[]>(8);
        private static readonly Dictionary<CapKind, Mesh> s_capMeshes = new Dictionary<CapKind, Mesh>(12);
        private static readonly HashSet<Mesh> s_prewarmedMeshes = new HashSet<Mesh>();
        private static readonly List<SkinnedMeshRenderer> s_smrScratch = new List<SkinnedMeshRenderer>(16);
        private static readonly List<Transform> s_tfScratch = new List<Transform>(160);
        private static readonly List<int> s_triScratch = new List<int>(4096);
        private static Mesh s_bakeScratch;
        private static Material s_fleshMat, s_boneMat;
        private static Texture2D s_fleshTex, s_boneTex;

        private static void ResetMeshStatics()
        {
            s_soaks.Clear();
            s_soakTried = false;
            s_soakMat = null;
            s_cutCache.Clear();
            s_helmetCache.Clear();
            s_headChunkCache.Clear();
            s_capMeshes.Clear();
            s_prewarmedMeshes.Clear();
            s_bakeScratch = null;
            s_fleshMat = null;
            s_boneMat = null;
            s_fleshTex = null;
            s_boneTex = null;
        }

        private static Transform VisualRootOf(SoldierController soldier)
        {
            if (soldier == null) return null;
            var mirror = soldier.GetComponent<GenericBoneMirror>();
            if (mirror != null && mirror.VisualRoot != null) return mirror.VisualRoot.transform;
            var proxy = soldier.GetComponent<RetargetProxy>();
            if (proxy != null && proxy.Visual != null) return proxy.Visual.transform;
            return soldier.transform;
        }

        private static BoneRig BuildRig(Transform root)
        {
            var rig = new BoneRig();
            if (root == null) return rig;
            s_tfScratch.Clear();
            root.GetComponentsInChildren(true, s_tfScratch);
            for (int i = 0; i < s_tfScratch.Count; i++)
            {
                var t = s_tfScratch[i];
                if (t == null || t.GetComponent<Renderer>() != null) continue;
                string raw = t.name;
                int colon = raw.LastIndexOf(':');
                string n = colon >= 0 ? raw.Substring(colon + 1) : raw;
                switch (n)
                {
                    case "Hips": if (rig.hips == null) rig.hips = t; break;
                    case "Spine": if (rig.spine == null) rig.spine = t; break;
                    case "Spine1": case "Chest": if (rig.chest == null) rig.chest = t; break;
                    case "Spine2": case "UpperChest": if (rig.upperChest == null) rig.upperChest = t; break;
                    case "Neck": if (rig.neck == null) rig.neck = t; break;
                    case "Head":
                        if (rig.head == null) rig.head = t;
                        else if (rig.headAlt == null && t != rig.head && colon >= 0) rig.headAlt = t;
                        break;
                    case "LeftShoulder": case "Left_Shoulder": if (rig.lShoulder == null) rig.lShoulder = t; break;
                    case "LeftArm": case "Left_UpperArm": case "LeftUpperArm": if (rig.lUpperArm == null) rig.lUpperArm = t; break;
                    case "LeftForeArm": case "Left_LowerArm": case "LeftLowerArm": if (rig.lLowerArm == null) rig.lLowerArm = t; break;
                    case "LeftHand": case "Left_Hand": if (rig.lHand == null) rig.lHand = t; break;
                    case "RightShoulder": case "Right_Shoulder": if (rig.rShoulder == null) rig.rShoulder = t; break;
                    case "RightArm": case "Right_UpperArm": case "RightUpperArm": if (rig.rUpperArm == null) rig.rUpperArm = t; break;
                    case "RightForeArm": case "Right_LowerArm": case "RightLowerArm": if (rig.rLowerArm == null) rig.rLowerArm = t; break;
                    case "RightHand": case "Right_Hand": if (rig.rHand == null) rig.rHand = t; break;
                    case "LeftUpLeg": case "Left_UpperLeg": case "LeftUpperLeg": if (rig.lUpperLeg == null) rig.lUpperLeg = t; break;
                    case "LeftLeg": case "Left_LowerLeg": case "LeftLowerLeg": if (rig.lLowerLeg == null) rig.lLowerLeg = t; break;
                    case "LeftFoot": case "Left_Foot": if (rig.lFoot == null) rig.lFoot = t; break;
                    case "RightUpLeg": case "Right_UpperLeg": case "RightUpperLeg": if (rig.rUpperLeg == null) rig.rUpperLeg = t; break;
                    case "RightLeg": case "Right_LowerLeg": case "RightLowerLeg": if (rig.rLowerLeg == null) rig.rLowerLeg = t; break;
                    case "RightFoot": case "Right_Foot": if (rig.rFoot == null) rig.rFoot = t; break;
                }
            }
            s_tfScratch.Clear();
            return rig;
        }

        private static bool IsSoldierBodySkin(SkinnedMeshRenderer smr)
        {
            if (smr == null || smr.sharedMesh == null) return false;
            if (smr.name.StartsWith("Mark ", StringComparison.Ordinal)) return false;
            if (smr.GetComponentInParent<LR2.Weapons.LR2Item>(true) != null) return false;
            return true;
        }

        /// <summary>Builds and caches all cut meshes, helmet crown mesh, and stump materials at spawn/load time.</summary>
        public static void Prewarm(SoldierController soldier)
        {
            if (!Enabled || soldier == null) return;
            var root = VisualRootOf(soldier);
            if (root == null) return;
            var rig = BuildRig(root);
            if (rig.hips == null) return;

            s_smrScratch.Clear();
            root.GetComponentsInChildren(true, s_smrScratch);
            for (int i = 0; i < s_smrScratch.Count; i++)
            {
                var smr = s_smrScratch[i];
                if (!IsSoldierBodySkin(smr)) continue;
                EnsureCapMaterials(smr);
                var mesh = smr.sharedMesh;
                if (!s_prewarmedMeshes.Add(mesh)) continue;

                for (int s = 0; s < CutSiteCount; s++)
                    GetOrCut(smr, rig, (CutSite)s);
                GetOrCutHelmet(smr, rig);
                GetOrCutHeadChunks(smr, rig);
            }
            s_smrScratch.Clear();
            for (int c = 0; c <= (int)CapKind.HeadBurst; c++)
                GetCapMesh((CapKind)c);
        }

        private static CachedCut GetOrCut(SkinnedMeshRenderer smr, BoneRig rig, CutSite site)
        {
            var mesh = smr.sharedMesh;
            if (mesh == null) return null;
            var key = new CutCacheKey { mesh = mesh, site = (int)site };
            if (s_cutCache.TryGetValue(key, out var cached)) return cached;

            var spec = Specs[(int)site];
            Transform boneA = rig.Get(spec.segA);
            Transform boneB = spec.segB != HumanBodyBones.LastBone ? rig.Get(spec.segB) : null;
            if (boneA == null) return null;

            var bones = smr.bones;
            if (bones == null || bones.Length == 0) return null;

            var inA = new bool[bones.Length];
            var inB = boneB != null ? new bool[bones.Length] : null;
            bool anyA = false, anyB = false;

            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i];
                if (b == null) continue;
                bool underA = b == boneA || b.IsChildOf(boneA) || (site == CutSite.Neck && rig.headAlt != null && (b == rig.headAlt || b.IsChildOf(rig.headAlt)));
                if (boneB != null && (b == boneB || b.IsChildOf(boneB)))
                {
                    inB[i] = true;
                    anyB = true;
                }
                else if (underA)
                {
                    inA[i] = true;
                    anyA = true;
                }
            }

            if (!anyA && !anyB) return null; // another rig may share this mesh with different bones
            s_cutCache[key] = null;

            var result = new CachedCut();
            Matrix4x4 invMetricA = Matrix4x4.TRS(boneA.position, boneA.rotation, Vector3.one).inverse;
            Matrix4x4 invMetricB = boneB != null ? Matrix4x4.TRS(boneB.position, boneB.rotation, Vector3.one).inverse : Matrix4x4.identity;

            if (mesh.isReadable)
            {
                var weights = mesh.boneWeights;
                var binds = mesh.bindposes;
                if (weights == null || weights.Length == 0 || binds == null || binds.Length != bones.Length) return null;

                var v = mesh.vertices;
                var n = mesh.normals;
                var t = mesh.tangents;
                var uv = mesh.uv;
                var uv2 = mesh.uv2;
                var col = mesh.colors32;

                if (anyA)
                {
                    var matsA = new Matrix4x4[bones.Length];
                    for (int i = 0; i < bones.Length; i++)
                        if (bones[i] != null) matsA[i] = invMetricA * bones[i].localToWorldMatrix * binds[i];
                    result.segA = ExtractReadable(mesh, weights, inA, matsA, v, n, t, uv, uv2, col, mesh.name + "_" + site + "_A");
                }
                if (anyB)
                {
                    var matsB = new Matrix4x4[bones.Length];
                    for (int i = 0; i < bones.Length; i++)
                        if (bones[i] != null) matsB[i] = invMetricB * bones[i].localToWorldMatrix * binds[i];
                    result.segB = ExtractReadable(mesh, weights, inB, matsB, v, n, t, uv, uv2, col, mesh.name + "_" + site + "_B");
                }
            }
            else
            {
                var weights = mesh.boneWeights;
                if (s_bakeScratch == null) s_bakeScratch = new Mesh { name = "LR2DismemberBake", hideFlags = HideFlags.HideAndDontSave };
                smr.BakeMesh(s_bakeScratch, false);
                var v = s_bakeScratch.vertices;
                var n = s_bakeScratch.normals;
                var t = s_bakeScratch.tangents;
                var uv = s_bakeScratch.uv;
                if (v == null || v.Length == 0) return null;

                bool haveWeights = weights != null && weights.Length == v.Length;
                Matrix4x4 smrWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);

                if (anyA)
                    result.segA = ExtractBaked(s_bakeScratch, weights, haveWeights, inA, invMetricA * smrWorld, v, n, t, uv, mesh.name + "_" + site + "_A");
                if (anyB)
                    result.segB = ExtractBaked(s_bakeScratch, weights, haveWeights, inB, invMetricB * smrWorld, v, n, t, uv, mesh.name + "_" + site + "_B");
            }

            if (result.segA == null && result.segB == null) return null;
            return s_cutCache[key] = result;
        }

        private static bool TriMatches(BoneWeight[] weights, bool[] belong, int a, int b, int c)
        {
            int hits = 0;
            int ia = weights[a].boneIndex0; if (ia >= 0 && ia < belong.Length && belong[ia]) hits++;
            int ib = weights[b].boneIndex0; if (ib >= 0 && ib < belong.Length && belong[ib]) hits++;
            int ic = weights[c].boneIndex0; if (ic >= 0 && ic < belong.Length && belong[ic]) hits++;
            return hits >= 2;
        }

        private static SegmentMesh ExtractReadable(
            Mesh src, BoneWeight[] weights, bool[] belong, Matrix4x4[] toMetric,
            Vector3[] v, Vector3[] n, Vector4[] t, Vector2[] uv, Vector2[] uv2, Color32[] col, string name)
        {
            var place = new Dictionary<int, int>(256);
            var nv = new List<Vector3>(256);
            var nn = new List<Vector3>(256);
            var nt = new List<Vector4>(256);
            var nu = new List<Vector2>(256);
            var nu2 = new List<Vector2>(256);
            var nc = new List<Color32>(256);
            var subs = new List<int>(4);
            var tris = new List<List<int>>(4);

            for (int s = 0; s < src.subMeshCount; s++)
            {
                if (src.GetTopology(s) != MeshTopology.Triangles) continue;
                s_triScratch.Clear();
                src.GetTriangles(s_triScratch, s);
                List<int> list = null;
                for (int i = 0; i + 2 < s_triScratch.Count; i += 3)
                {
                    int i0 = s_triScratch[i], i1 = s_triScratch[i + 1], i2 = s_triScratch[i + 2];
                    if (!TriMatches(weights, belong, i0, i1, i2)) continue;
                    list ??= new List<int>(128);
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = s_triScratch[i + k];
                        if (!place.TryGetValue(vi, out int ni))
                        {
                            ni = nv.Count;
                            place[vi] = ni;
                            int bi = weights[vi].boneIndex0;
                            Matrix4x4 m = bi >= 0 && bi < toMetric.Length ? toMetric[bi] : Matrix4x4.identity;
                            nv.Add(m.MultiplyPoint3x4(v[vi]));
                            if (n.Length == v.Length) nn.Add(m.MultiplyVector(n[vi]).normalized);
                            if (t.Length == v.Length) { Vector3 td = m.MultiplyVector(t[vi]).normalized; nt.Add(new Vector4(td.x, td.y, td.z, t[vi].w)); }
                            if (uv.Length == v.Length) nu.Add(uv[vi]);
                            if (uv2.Length == v.Length) nu2.Add(uv2[vi]);
                            if (col.Length == v.Length) nc.Add(col[vi]);
                        }
                        list.Add(ni);
                    }
                }
                if (list != null) { subs.Add(s); tris.Add(list); }
            }
            s_triScratch.Clear();
            if (subs.Count == 0) return null;

            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (nv.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(nv);
            if (nn.Count == nv.Count) mesh.SetNormals(nn); else mesh.RecalculateNormals();
            if (nt.Count == nv.Count) mesh.SetTangents(nt);
            if (nu.Count == nv.Count) mesh.SetUVs(0, nu);
            if (nu2.Count == nv.Count) mesh.SetUVs(1, nu2);
            if (nc.Count == nv.Count) mesh.SetColors(nc);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateBounds();
            return new SegmentMesh { mesh = mesh, subs = subs.ToArray(), bounds = mesh.bounds };
        }

        private static SegmentMesh ExtractBaked(
            Mesh baked, BoneWeight[] weights, bool haveWeights, bool[] belong, Matrix4x4 toMetric,
            Vector3[] v, Vector3[] n, Vector4[] t, Vector2[] uv, string name)
        {
            if (!haveWeights) return null;
            var place = new Dictionary<int, int>(256);
            var nv = new List<Vector3>(256);
            var nn = new List<Vector3>(256);
            var nt = new List<Vector4>(256);
            var nu = new List<Vector2>(256);
            var subs = new List<int>(4);
            var tris = new List<List<int>>(4);

            for (int s = 0; s < baked.subMeshCount; s++)
            {
                if (baked.GetTopology(s) != MeshTopology.Triangles) continue;
                s_triScratch.Clear();
                baked.GetTriangles(s_triScratch, s);
                List<int> list = null;
                for (int i = 0; i + 2 < s_triScratch.Count; i += 3)
                {
                    int i0 = s_triScratch[i], i1 = s_triScratch[i + 1], i2 = s_triScratch[i + 2];
                    if (!TriMatches(weights, belong, i0, i1, i2)) continue;
                    list ??= new List<int>(128);
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = s_triScratch[i + k];
                        if (!place.TryGetValue(vi, out int ni))
                        {
                            ni = nv.Count;
                            place[vi] = ni;
                            nv.Add(toMetric.MultiplyPoint3x4(v[vi]));
                            if (n.Length == v.Length) nn.Add(toMetric.MultiplyVector(n[vi]).normalized);
                            if (t.Length == v.Length) { Vector3 td = toMetric.MultiplyVector(t[vi]).normalized; nt.Add(new Vector4(td.x, td.y, td.z, t[vi].w)); }
                            if (uv.Length == v.Length) nu.Add(uv[vi]);
                        }
                        list.Add(ni);
                    }
                }
                if (list != null) { subs.Add(s); tris.Add(list); }
            }
            s_triScratch.Clear();
            if (subs.Count == 0) return null;

            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (nv.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(nv);
            if (nn.Count == nv.Count) mesh.SetNormals(nn); else mesh.RecalculateNormals();
            if (nt.Count == nv.Count) mesh.SetTangents(nt);
            if (nu.Count == nv.Count) mesh.SetUVs(0, nu);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(tris[i], i);
            mesh.RecalculateBounds();
            return new SegmentMesh { mesh = mesh, subs = subs.ToArray(), bounds = mesh.bounds };
        }

        private static SegmentMesh GetOrCutHelmet(SkinnedMeshRenderer smr, BoneRig rig)
        {
            var mesh = smr.sharedMesh;
            if (mesh == null) return null;
            if (s_helmetCache.TryGetValue(mesh, out var cached)) return cached;

            Transform head = rig.headAlt != null ? rig.headAlt : rig.head;
            if (head == null) return null;
            var bones = smr.bones;
            if (bones == null || bones.Length == 0) return null;

            var inHead = new bool[bones.Length];
            bool any = false;
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && (bones[i] == head || bones[i].IsChildOf(head) || (rig.head != null && bones[i].IsChildOf(rig.head))))
                    any |= inHead[i] = true;
            if (!any) return null;
            s_helmetCache[mesh] = null;

            var weights = mesh.boneWeights;
            if (weights == null || weights.Length == 0) return null;
            if (s_bakeScratch == null) s_bakeScratch = new Mesh { name = "LR2DismemberBake", hideFlags = HideFlags.HideAndDontSave };
            smr.BakeMesh(s_bakeScratch, false);
            var v = s_bakeScratch.vertices;
            var n = s_bakeScratch.normals;
            var uv = s_bakeScratch.uv;
            if (v == null || v.Length != weights.Length) return null;

            Matrix4x4 smrWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
            Matrix4x4 invHead = Matrix4x4.TRS(head.position, head.rotation, Vector3.one).inverse;
            Matrix4x4 toHead = invHead * smrWorld;

            // Keep crown vertices above the brow line (y > 0.065 m in head metric space).
            var above = new bool[v.Length];
            int aboveCount = 0;
            for (int i = 0; i < v.Length; i++)
            {
                int bi = weights[i].boneIndex0;
                if (bi < 0 || bi >= inHead.Length || !inHead[bi]) continue;
                Vector3 hp = toHead.MultiplyPoint3x4(v[i]);
                if (hp.y > 0.065f) { above[i] = true; aboveCount++; }
            }
            if (aboveCount < 12) return null;

            var place = new Dictionary<int, int>(aboveCount);
            var nv = new List<Vector3>(aboveCount);
            var nn = new List<Vector3>(aboveCount);
            var nu = new List<Vector2>(aboveCount);
            var subs = new List<int>(2);
            var tris = new List<List<int>>(2);

            for (int s = 0; s < s_bakeScratch.subMeshCount; s++)
            {
                if (s_bakeScratch.GetTopology(s) != MeshTopology.Triangles) continue;
                s_triScratch.Clear();
                s_bakeScratch.GetTriangles(s_triScratch, s);
                List<int> list = null;
                for (int i = 0; i + 2 < s_triScratch.Count; i += 3)
                {
                    int i0 = s_triScratch[i], i1 = s_triScratch[i + 1], i2 = s_triScratch[i + 2];
                    int hits = (above[i0] ? 1 : 0) + (above[i1] ? 1 : 0) + (above[i2] ? 1 : 0);
                    if (hits < 2) continue;
                    list ??= new List<int>(128);
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = s_triScratch[i + k];
                        if (!place.TryGetValue(vi, out int ni))
                        {
                            ni = nv.Count;
                            place[vi] = ni;
                            nv.Add(toHead.MultiplyPoint3x4(v[vi]));
                            if (n.Length == v.Length) nn.Add(toHead.MultiplyVector(n[vi]).normalized);
                            if (uv.Length == v.Length) nu.Add(uv[vi]);
                        }
                        list.Add(ni);
                    }
                }
                if (list != null) { subs.Add(s); tris.Add(list); }
            }
            s_triScratch.Clear();
            if (subs.Count == 0) return null;

            var outMesh = new Mesh { name = mesh.name + "_HelmetCrown", hideFlags = HideFlags.HideAndDontSave };
            outMesh.SetVertices(nv);
            if (nn.Count == nv.Count) outMesh.SetNormals(nn); else outMesh.RecalculateNormals();
            if (nu.Count == nv.Count) outMesh.SetUVs(0, nu);
            outMesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) outMesh.SetTriangles(tris[i], i);
            outMesh.RecalculateBounds();
            return s_helmetCache[mesh] = new SegmentMesh { mesh = outMesh, subs = subs.ToArray(), bounds = outMesh.bounds };
        }

        private static SegmentMesh[] GetOrCutHeadChunks(SkinnedMeshRenderer smr, BoneRig rig)
        {
            var mesh = smr.sharedMesh;
            if (mesh == null) return null;
            if (s_headChunkCache.TryGetValue(mesh, out var cached)) return cached;

            Transform head = rig.headAlt != null ? rig.headAlt : rig.head;
            if (head == null) return null;
            var bones = smr.bones;
            if (bones == null || bones.Length == 0) return null;

            var inHead = new bool[bones.Length];
            bool any = false;
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && (bones[i] == head || bones[i].IsChildOf(head) || (rig.head != null && bones[i].IsChildOf(rig.head))))
                    any |= inHead[i] = true;
            if (!any) return null;
            s_headChunkCache[mesh] = null;

            // Build 3 small irregular skull/flesh burst chunks procedurally using the cached flesh/bone look.
            var chunks = new SegmentMesh[3];
            for (int k = 0; k < 3; k++)
            {
                var d = new Dice(0xB44100u + (uint)k * 97u);
                chunks[k] = new SegmentMesh
                {
                    mesh = BuildBurstChunkMesh(ref d, Mathf.Lerp(0.032f, 0.052f, (float)k / 2f), "LR2HeadChunk_" + k),
                    subs = new[] { 0 },
                    bounds = new Bounds(Vector3.zero, Vector3.one * 0.08f)
                };
            }
            return s_headChunkCache[mesh] = chunks;
        }

        private static Mesh BuildBurstChunkMesh(ref Dice d, float radius, string name)
        {
            const int Rings = 4;
            const int Segs = 8;
            var verts = new List<Vector3>((Rings + 1) * Segs);
            var uvs = new List<Vector2>((Rings + 1) * Segs);
            var tris = new List<int>(Rings * Segs * 6);
            for (int r = 0; r <= Rings; r++)
            {
                float phi = Mathf.PI * r / Rings;
                float sp = Mathf.Sin(phi), cp = Mathf.Cos(phi);
                for (int s = 0; s < Segs; s++)
                {
                    float theta = 6.2831853f * s / Segs;
                    float jag = d.Range(0.62f, 1.32f);
                    verts.Add(new Vector3(sp * Mathf.Cos(theta), cp * 0.72f, sp * Mathf.Sin(theta)) * (radius * jag));
                    uvs.Add(new Vector2(s / (float)Segs, r / (float)Rings));
                }
            }
            for (int r = 0; r < Rings; r++)
            {
                for (int s = 0; s < Segs; s++)
                {
                    int sn = (s + 1) % Segs;
                    int a = r * Segs + s, b = r * Segs + sn;
                    int c = (r + 1) * Segs + s, e = (r + 1) * Segs + sn;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(e);
                }
            }
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ procedural ragged stump caps (3 submeshes: cloth, flesh, bone)
        private static Mesh GetCapMesh(CapKind kind)
        {
            if (s_capMeshes.TryGetValue(kind, out var m) && m != null) return m;

            float radius = 0.06f, skirtLen = 0.032f, boneLen = 0.020f;
            int bones = 1;
            switch (kind)
            {
                case CapKind.Wrist: radius = 0.040f; skirtLen = 0.024f; boneLen = 0.015f; bones = 2; break;
                case CapKind.Elbow: radius = 0.052f; skirtLen = 0.032f; boneLen = 0.021f; bones = 2; break;
                case CapKind.Shoulder: radius = 0.068f; skirtLen = 0.038f; boneLen = 0.025f; bones = 1; break;
                case CapKind.Knee: radius = 0.065f; skirtLen = 0.036f; boneLen = 0.024f; bones = 2; break;
                case CapKind.Hip: radius = 0.090f; skirtLen = 0.044f; boneLen = 0.028f; bones = 1; break;
                case CapKind.Neck: radius = 0.068f; skirtLen = 0.032f; boneLen = 0.022f; bones = 1; break;
                case CapKind.Waist: radius = 0.145f; skirtLen = 0.050f; boneLen = 0.030f; bones = 1; break;
                case CapKind.HeadBurst: radius = 0.088f; skirtLen = 0.030f; boneLen = 0.018f; bones = 0; break;
            }

            var d = new Dice(0xC49000u + (uint)kind * 131u);
            const int Segs = 18;
            var verts = new List<Vector3>(256);
            var uvs = new List<Vector2>(256);
            var clothTris = new List<int>(Segs * 12);
            var fleshTris = new List<int>(Segs * 18);
            var boneTris = new List<int>(128);

            // Submesh 0: double-sided jagged cloth collar skirt extending slightly past the cut plane (+Y outward).
            var baseRing = new Vector3[Segs];
            var rimRing = new Vector3[Segs];
            for (int i = 0; i < Segs; i++)
            {
                float a = 6.2831853f * i / Segs;
                float wobble = 0.90f + 0.16f * Mathf.Sin(a * 3f + 0.7f) + 0.09f * Mathf.Cos(a * 5f - 0.4f);
                float jag = d.Range(0.45f, 1.38f);
                float flare = d.Range(1.02f, 1.18f);
                float rx = Mathf.Cos(a) * radius * wobble;
                float rz = Mathf.Sin(a) * radius * wobble;
                baseRing[i] = new Vector3(rx, -0.014f, rz);
                rimRing[i] = new Vector3(rx * flare, skirtLen * jag, rz * flare);
            }

            int skirtStart = verts.Count;
            for (int i = 0; i < Segs; i++)
            {
                verts.Add(baseRing[i]); uvs.Add(new Vector2(i / (float)Segs, 0f));
                verts.Add(rimRing[i]); uvs.Add(new Vector2(i / (float)Segs, 1f));
            }
            for (int i = 0; i < Segs; i++)
            {
                int inx = (i + 1) % Segs;
                int b0 = skirtStart + i * 2, t0 = b0 + 1;
                int b1 = skirtStart + inx * 2, t1 = b1 + 1;
                // Outer face
                clothTris.Add(b0); clothTris.Add(t0); clothTris.Add(b1);
                clothTris.Add(b1); clothTris.Add(t0); clothTris.Add(t1);
                // Inner face so oblique views never see through the collar
                clothTris.Add(b0); clothTris.Add(b1); clothTris.Add(t0);
                clothTris.Add(b1); clothTris.Add(t1); clothTris.Add(t0);
            }

            // Submesh 1: recessed uneven wet flesh cap with 3 concentric rings (no flat disc).
            int fleshCenter = verts.Count;
            verts.Add(new Vector3(0f, -0.004f + d.Range(-0.004f, 0.005f), 0f));
            uvs.Add(new Vector2(0.5f, 0.5f));
            int[] fleshRings = new int[3];
            float[] ringFrac = { 0.36f, 0.70f, 1.0f };
            for (int r = 0; r < 3; r++)
            {
                fleshRings[r] = verts.Count;
                for (int i = 0; i < Segs; i++)
                {
                    float a = 6.2831853f * i / Segs;
                    float radial = radius * ringFrac[r] * d.Range(0.86f, 1.08f);
                    float y = r == 2 ? d.Range(-0.003f, 0.008f) : d.Range(-0.008f, 0.015f);
                    verts.Add(new Vector3(Mathf.Cos(a) * radial, y, Mathf.Sin(a) * radial));
                    uvs.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.48f * ringFrac[r], 0.5f + Mathf.Sin(a) * 0.48f * ringFrac[r]));
                }
            }
            for (int i = 0; i < Segs; i++)
            {
                int inx = (i + 1) % Segs;
                fleshTris.Add(fleshCenter); fleshTris.Add(fleshRings[0] + inx); fleshTris.Add(fleshRings[0] + i);
            }
            for (int r = 0; r < 2; r++)
            {
                for (int i = 0; i < Segs; i++)
                {
                    int inx = (i + 1) % Segs;
                    int a = fleshRings[r] + i, b = fleshRings[r] + inx;
                    int c = fleshRings[r + 1] + i, e = fleshRings[r + 1] + inx;
                    fleshTris.Add(a); fleshTris.Add(b); fleshTris.Add(c);
                    fleshTris.Add(b); fleshTris.Add(e); fleshTris.Add(c);
                }
            }

            // Submesh 2: splintered pale bone shaft(s) protruding out of the torn flesh center.
            if (bones == 1)
            {
                AddSplinteredBone(verts, uvs, boneTris, Vector3.zero, radius * (kind == CapKind.Waist ? 0.14f : 0.23f), boneLen, ref d);
            }
            else if (bones == 2)
            {
                float off = radius * 0.26f;
                AddSplinteredBone(verts, uvs, boneTris, new Vector3(-off, 0f, 0f), radius * 0.16f, boneLen * 1.05f, ref d);
                AddSplinteredBone(verts, uvs, boneTris, new Vector3(off, 0f, 0f), radius * 0.14f, boneLen * 0.85f, ref d);
            }
            else
            {
                // HeadBurst: jagged partial skull rim fragments around the perimeter.
                for (int k = 0; k < 5; k++)
                {
                    float a = 6.2831853f * k / 5f + d.Range(-0.2f, 0.2f);
                    AddSplinteredBone(verts, uvs, boneTris, new Vector3(Mathf.Cos(a) * radius * 0.55f, 0f, Mathf.Sin(a) * radius * 0.55f),
                        radius * 0.14f, boneLen * d.Range(0.7f, 1.35f), ref d);
                }
            }

            var mesh = new Mesh { name = "LR2StumpCap_" + kind, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = 3;
            mesh.SetTriangles(clothTris, 0);
            mesh.SetTriangles(fleshTris, 1);
            mesh.SetTriangles(boneTris, 2);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return s_capMeshes[kind] = mesh;
        }

        private static void AddSplinteredBone(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 center, float br, float len, ref Dice d)
        {
            const int Sides = 7;
            int start = verts.Count;
            for (int i = 0; i < Sides; i++)
            {
                float a = 6.2831853f * i / Sides;
                float cr = br * d.Range(0.85f, 1.15f);
                verts.Add(center + new Vector3(Mathf.Cos(a) * cr, -0.005f, Mathf.Sin(a) * cr));
                uvs.Add(new Vector2(i / (float)Sides, 0f));
                verts.Add(center + new Vector3(Mathf.Cos(a) * cr * d.Range(0.72f, 1.05f), len * d.Range(0.65f, 1.30f), Mathf.Sin(a) * cr * d.Range(0.72f, 1.05f)));
                uvs.Add(new Vector2(i / (float)Sides, 1f));
            }
            int tip = verts.Count;
            verts.Add(center + new Vector3(d.Range(-br * 0.2f, br * 0.2f), len * 0.78f, d.Range(-br * 0.2f, br * 0.2f)));
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < Sides; i++)
            {
                int inx = (i + 1) % Sides;
                int b0 = start + i * 2, t0 = b0 + 1;
                int b1 = start + inx * 2, t1 = b1 + 1;
                tris.Add(b0); tris.Add(t0); tris.Add(b1);
                tris.Add(b1); tris.Add(t0); tris.Add(t1);
                tris.Add(tip); tris.Add(t1); tris.Add(t0);
            }
        }

        // ------------------------------------------------------------------ runtime HDRP/Lit flesh & bone materials (cloned from live soldier)
        private static void EnsureCapMaterials(Renderer sample)
        {
            if (s_fleshMat != null && s_boneMat != null) return;
            Material src = null;
            var mats = sample != null ? sample.sharedMaterials : null;
            if (mats != null)
            {
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null && mats[i].shader != null && mats[i].shader.name.EndsWith("/Lit", StringComparison.Ordinal))
                    {
                        src = mats[i];
                        break;
                    }
                }
            }
            if (src == null) return;

            if (s_fleshTex == null) s_fleshTex = BuildFleshTexture(128);
            if (s_boneTex == null) s_boneTex = BuildBoneTexture(64);

            if (s_fleshMat == null)
            {
                s_fleshMat = CloneLitClean(src, "LR2 Flesh Stump (runtime)", s_fleshTex, new Color(0.62f, 0.040f, 0.030f, 1f), 0.88f);
            }
            if (s_boneMat == null)
            {
                s_boneMat = CloneLitClean(src, "LR2 Bone Stump (runtime)", s_boneTex, new Color(0.76f, 0.71f, 0.60f, 1f), 0.48f);
            }
        }

        private static Material CloneLitClean(Material src, string name, Texture2D tex, Color tint, float smoothness)
        {
            var m = new Material(src) { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.DisableKeyword("_NORMALMAP");
            m.DisableKeyword("_NORMALMAP_TANGENT_SPACE");
            m.DisableKeyword("_MASKMAP");
            m.DisableKeyword("_DETAIL_MAP");
            if (m.HasProperty("_NormalMap")) m.SetTexture("_NormalMap", null);
            if (m.HasProperty("_MaskMap")) m.SetTexture("_MaskMap", null);
            if (m.HasProperty("_DetailMap")) m.SetTexture("_DetailMap", null);
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.black);
            return m;
        }

        private static Texture2D BuildFleshTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float n1 = Mathf.PerlinNoise(u * 8f + 3.1f, v * 8f + 1.7f);
                    float n2 = Mathf.PerlinNoise(u * 22f + 11.4f, v * 22f + 7.9f);
                    float clot = Mathf.Clamp01(n1 * 0.7f + n2 * 0.3f);
                    byte r = (byte)Mathf.Lerp(48f, 185f, clot);
                    byte g = (byte)Mathf.Lerp(6f, 34f, clot * clot);
                    byte b = (byte)Mathf.Lerp(5f, 28f, clot * clot);
                    px[y * size + x] = new Color32(r, g, b, 255);
                }
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = "LR2 Flesh", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        private static Texture2D BuildBoneTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size, v = y / (float)size;
                    float grain = Mathf.PerlinNoise(u * 6f + 5.2f, v * 20f + 9.4f);
                    float stain = Mathf.Clamp01((v - 0.55f) * 1.4f) * 0.35f;
                    byte r = (byte)Mathf.Lerp(175f, 232f, grain * (1f - stain));
                    byte g = (byte)Mathf.Lerp(158f, 220f, grain * (1f - stain * 1.4f));
                    byte b = (byte)Mathf.Lerp(128f, 186f, grain * (1f - stain * 1.6f));
                    px[y * size + x] = new Color32(r, g, b, 255);
                }
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false) { name = "LR2 Bone", wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
