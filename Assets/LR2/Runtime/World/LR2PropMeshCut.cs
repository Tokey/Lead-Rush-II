using System.Collections.Generic;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.World
{
    /// <summary>
    /// B439: Runtime mesh cutting and caching for modular small props (<see cref="LR2PropParts"/>), modeled on
    /// <c>LR2MagDrop.Cut</c> and <c>Editor/LR2MeshCut</c>. Slices readable meshes by axis-aligned boxes or tilted planes,
    /// closes every open cut edge with planar capped faces, keeps original UVs/materials, and supports Mesh LOD 0 extraction.
    /// Falls back cleanly to sized box/cylinder meshes if a source mesh cannot be read.
    /// </summary>
    public static class LR2PropMeshCut
    {
        public struct PartSpec
        {
            public string name;
            public Vector3 min01;
            public Vector3 max01;
            public float hpShare;
            public float mass;
            public bool structural;
            public byte role; // 0=normal, 1=lid, 2=doorL, 3=doorR, 4=leg, 5=rebarCore, 6=valve, 7=tableTop, 8=slat, 9=sack, 10=glassShard

            public PartSpec(string name, Vector3 min01, Vector3 max01, float hpShare, float mass, bool structural, byte role = 0)
            {
                this.name = name;
                this.min01 = min01;
                this.max01 = max01;
                this.hpShare = hpShare;
                this.mass = mass;
                this.structural = structural;
                this.role = role;
            }
        }

        public sealed class CutPart
        {
            public Mesh mesh;
            public Material[] materials;
            public Vector3 localCenter;
            public Vector3 localSize;
            public bool ownedMesh;
        }

        private sealed class SourceItem
        {
            public Mesh mesh;
            public Material[] materials;
            public Matrix4x4 toRoot;
        }

        private sealed class WorkMesh
        {
            public readonly List<Vector3> pos = new List<Vector3>();
            public readonly List<Vector3> nrm = new List<Vector3>();
            public readonly List<Vector4> tan = new List<Vector4>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color32> col = new List<Color32>();
            public readonly List<List<int>> tris = new List<List<int>>();
            public readonly List<Material> mats = new List<Material>();
            public bool hasNrm, hasTan, hasUv, hasCol;

            public void Clear()
            {
                pos.Clear();
                nrm.Clear();
                tan.Clear();
                uv.Clear();
                col.Clear();
                tris.Clear();
                mats.Clear();
                hasNrm = hasTan = hasUv = hasCol = false;
            }
        }

        private struct CutSeg
        {
            public Vector3 a;
            public Vector3 b;
        }

        private struct PlaneDef
        {
            public Vector3 normal; // points inward (kept half-space: Dot(n, p) - d >= 0)
            public float d;
        }

        private struct CacheKey : System.IEquatable<CacheKey>
        {
            public Mesh mesh;
            public int kind;
            public int sub;

            public bool Equals(CacheKey other) => mesh == other.mesh && kind == other.kind && sub == other.sub;
            public override bool Equals(object obj) => obj is CacheKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = mesh != null ? mesh.GetHashCode() : 0;
                    h = (h * 397) ^ kind;
                    h = (h * 397) ^ sub;
                    return h;
                }
            }
        }

        private const float WeldSize = 2e-4f;
        private const float PlaneEps = 1e-5f;

        private static readonly Dictionary<CacheKey, CutPart[]> s_cache = new Dictionary<CacheKey, CutPart[]>();
        /// <summary>What the prop wore when its template was cut. The rain gives the props of every map its own wet copies and
        /// destroys them when the map is left, so a template's materials may be dead (pink) on the next map.</summary>
        private static readonly Dictionary<CacheKey, Material[]> s_cacheWore = new Dictionary<CacheKey, Material[]>();
        private static readonly List<SourceItem> s_sources = new List<SourceItem>(8);
        private static readonly List<MeshRenderer> s_renderers = new List<MeshRenderer>(16);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetStatics()
        {
            foreach (var kv in s_cache)
            {
                var arr = kv.Value;
                if (arr == null) continue;
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i] != null && arr[i].mesh != null) Object.Destroy(arr[i].mesh);
            }
            s_cache.Clear();
            s_cacheWore.Clear();
            s_sources.Clear();
            s_renderers.Clear();
        }

        /// <summary>
        /// Collects the visible source renderers on <paramref name="propRoot"/> (preferring LOD0 when a LODGroup is used
        /// without an active LR2D_* replacement) and computes their combined bounds in <paramref name="propRoot"/> local space.
        /// </summary>
        public static Bounds ComputeLocalBounds(Transform propRoot, out Material primaryMaterial, out Mesh primaryMesh, out int sourceCount)
        {
            CollectSources(propRoot, s_sources);
            sourceCount = s_sources.Count;
            primaryMaterial = null;
            primaryMesh = null;
            Bounds bounds = default;
            bool hasBounds = false;
            for (int i = 0; i < s_sources.Count; i++)
            {
                var src = s_sources[i];
                if (primaryMesh == null && src.mesh != null) primaryMesh = src.mesh;
                if (primaryMaterial == null && src.materials != null && src.materials.Length > 0) primaryMaterial = src.materials[0];
                Bounds mb = src.mesh.bounds;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 corner = src.toRoot.MultiplyPoint3x4(c + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z));
                    if (!hasBounds) { bounds = new Bounds(corner, Vector3.zero); hasBounds = true; }
                    else bounds.Encapsulate(corner);
                }
            }
            if (!hasBounds) bounds = new Bounds(Vector3.zero, Vector3.one * 0.5f);
            return bounds;
        }

        /// <summary>The cached parts with the materials this prop wears now (its wet copies of this map, or the dry ones).
        /// Cap materials are assets and stay.</summary>
        private static CutPart[] Dressed(CutPart[] cached, Material[] wore, Material[] wears)
        {
            if (wore == null || wears == null || wears.Length == 0) return cached;
            bool same = wore.Length == wears.Length;
            for (int i = 0; same && i < wore.Length; i++) same = ReferenceEquals(wore[i], wears[i]);
            if (same) return cached;
            var dressed = new CutPart[cached.Length];
            for (int i = 0; i < cached.Length; i++)
            {
                var c = cached[i];
                if (c == null) continue;
                var mats = c.materials;
                if (mats != null)
                {
                    mats = (Material[])mats.Clone();
                    for (int m = 0; m < mats.Length; m++)
                        for (int w = 0; w < wore.Length; w++)
                            if (ReferenceEquals(mats[m], wore[w])) { mats[m] = wears[Mathf.Min(w, wears.Length - 1)]; break; }
                }
                dressed[i] = new CutPart { mesh = c.mesh, materials = mats, localCenter = c.localCenter, localSize = c.localSize, ownedMesh = c.ownedMesh };
            }
            return dressed;
        }

        /// <summary>
        /// Cuts the prop's live mesh into parts matching <paramref name="specs"/>. Caches reusable single-mesh templates
        /// when <paramref name="allowCache"/> is true.
        /// </summary>
        public static CutPart[] CutProp(Transform propRoot, Bounds localBounds, PartSpec[] specs, int kindId, int subVariant,
            bool allowCache, bool useConcreteCap, bool fallbackCylinder, uint seed)
        {
            CollectSources(propRoot, s_sources);
            Material fallbackMat = null;
            Mesh primaryMesh = null;
            for (int i = 0; i < s_sources.Count; i++)
            {
                if (primaryMesh == null) primaryMesh = s_sources[i].mesh;
                if (fallbackMat == null && s_sources[i].materials != null && s_sources[i].materials.Length > 0)
                    fallbackMat = s_sources[i].materials[0];
            }

            // Cache only single-mesh props so per-instance scales/multi-mesh combos stay exact.
            bool canCache = allowCache && s_sources.Count == 1 && primaryMesh != null && primaryMesh.isReadable
                            && NearIdentity(s_sources[0].toRoot);
            if (canCache)
            {
                var key = new CacheKey { mesh = primaryMesh, kind = kindId, sub = subVariant };
                if (s_cache.TryGetValue(key, out var cached) && cached != null && cached.Length == specs.Length)
                    return Dressed(cached, s_cacheWore.TryGetValue(key, out var wore) ? wore : null, s_sources[0].materials);
            }

            WorkMesh combined = new WorkMesh();
            bool readable = BuildCombinedWork(s_sources, combined);
            Material capMat = useConcreteCap && LR2FxLibrary.Instance != null && LR2FxLibrary.Instance.wallCoreGrey != null
                ? LR2FxLibrary.Instance.wallCoreGrey
                : null;

            var result = new CutPart[specs.Length];
            Vector3 bMin = localBounds.min;
            Vector3 bSize = localBounds.size;
            bSize = new Vector3(Mathf.Max(bSize.x, 0.02f), Mathf.Max(bSize.y, 0.02f), Mathf.Max(bSize.z, 0.02f));

            for (int i = 0; i < specs.Length; i++)
            {
                var spec = specs[i];
                Vector3 pMin = bMin + Vector3.Scale(bSize, spec.min01);
                Vector3 pMax = bMin + Vector3.Scale(bSize, spec.max01);
                Vector3 boxCenter = (pMin + pMax) * 0.5f;
                Vector3 boxSize = Vector3.Max(pMax - pMin, Vector3.one * 0.015f);

                Mesh partMesh = null;
                Material[] partMats = null;
                Vector3 outCenter = boxCenter;
                Vector3 outSize = boxSize;

                if (readable && combined.pos.Count > 0 && spec.role != 12)     // 12: a plain box (the shell of a locker, whose mesh has no back to close)
                {
                    PlaneDef[] planes = MakeBoxPlanes(pMin, pMax, seed, i, spec.role == 10);
                    partMesh = ClipToPlanes(combined, planes, capMat, out partMats, out outCenter, out outSize, propRoot.name + "_" + spec.name);
                }

                if (partMesh == null)
                {
                    partMesh = fallbackCylinder
                        ? BuildFallbackCylinder(boxSize, propRoot.name + "_" + spec.name)
                        : BuildFallbackBox(boxSize, propRoot.name + "_" + spec.name);
                    partMats = fallbackMat != null ? new Material[] { fallbackMat } : new Material[0];
                    outCenter = boxCenter;
                    outSize = boxSize;
                }

                result[i] = new CutPart
                {
                    mesh = partMesh,
                    materials = partMats,
                    localCenter = outCenter,
                    localSize = Vector3.Max(outSize, Vector3.one * 0.015f),
                    ownedMesh = !canCache
                };
            }

            if (canCache)
            {
                var key = new CacheKey { mesh = primaryMesh, kind = kindId, sub = subVariant };
                s_cache[key] = result;
                s_cacheWore[key] = s_sources[0].materials;
            }
            return result;
        }

        /// <summary>
        /// Splits a glass pane into 6 jagged shards (2 rows x 3 columns) with slightly tilted interior cut planes.
        /// </summary>
        public static CutPart[] CutGlassShards(Transform propRoot, Bounds localBounds, uint seed, out PartSpec[] specs)
        {
            Vector3 size = localBounds.size;
            bool thinX = size.x <= size.z;
            specs = new PartSpec[6];
            for (int row = 0; row < 2; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    int idx = row * 3 + col;
                    float u0 = col / 3f;
                    float u1 = (col + 1) / 3f;
                    float v0 = row * 0.5f;
                    float v1 = (row + 1) * 0.5f;
                    Vector3 min01 = thinX ? new Vector3(0f, v0, u0) : new Vector3(u0, v0, 0f);
                    Vector3 max01 = thinX ? new Vector3(1f, v1, u1) : new Vector3(u1, v1, 1f);
                    specs[idx] = new PartSpec("Shard_" + row + "_" + col, min01, max01, 0.16f, 0.35f, false, 10);
                }
            }

            CollectSources(propRoot, s_sources);
            Material fallbackMat = null;
            for (int i = 0; i < s_sources.Count; i++)
                if (fallbackMat == null && s_sources[i].materials != null && s_sources[i].materials.Length > 0)
                    fallbackMat = s_sources[i].materials[0];

            WorkMesh combined = new WorkMesh();
            bool readable = BuildCombinedWork(s_sources, combined);
            Vector3 bMin = localBounds.min;
            Vector3 bSize = Vector3.Max(localBounds.size, Vector3.one * 0.01f);

            // Interior cut lines with deterministic slight slant for jagged shard edges.
            float c1 = 1f / 3f + (Hash01(seed, 1u) - 0.5f) * 0.06f;
            float c2 = 2f / 3f + (Hash01(seed, 2u) - 0.5f) * 0.06f;
            float r1 = 0.5f + (Hash01(seed, 3u) - 0.5f) * 0.10f;
            float[] cols = { 0f, c1, c2, 1f };
            float[] rows = { 0f, r1, 1f };

            var parts = new CutPart[6];
            for (int row = 0; row < 2; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    int idx = row * 3 + col;
                    Vector3 uAxis = thinX ? Vector3.forward : Vector3.right;
                    Vector3 nAxis = thinX ? Vector3.right : Vector3.forward;
                    Vector3 mid = localBounds.center;
                    float uLen = thinX ? bSize.z : bSize.x;
                    float uMin = (thinX ? bMin.z : bMin.x) + cols[col] * uLen;
                    float uMax = (thinX ? bMin.z : bMin.x) + cols[col + 1] * uLen;
                    float vMin = bMin.y + rows[row] * bSize.y;
                    float vMax = bMin.y + rows[row + 1] * bSize.y;
                    float nMin = (thinX ? bMin.x : bMin.z) - 0.005f;
                    float nMax = (thinX ? localBounds.max.x : localBounds.max.z) + 0.005f;

                    var pList = new List<PlaneDef>(6);
                    float tiltL = col > 0 ? (Hash01(seed, (uint)(10 + col)) - 0.5f) * 0.22f : 0f;
                    float tiltR = col < 2 ? (Hash01(seed, (uint)(10 + col + 1)) - 0.5f) * 0.22f : 0f;
                    float tiltB = row > 0 ? (Hash01(seed, 20u) - 0.5f) * 0.16f : 0f;
                    float tiltT = row < 1 ? (Hash01(seed, 20u) - 0.5f) * 0.16f : 0f;

                    Vector3 nL = (uAxis + Vector3.up * tiltL).normalized;
                    Vector3 nR = (-uAxis - Vector3.up * tiltR).normalized;
                    Vector3 nB = (Vector3.up + uAxis * tiltB).normalized;
                    Vector3 nT = (-Vector3.up - uAxis * tiltT).normalized;

                    Vector3 pL = mid + uAxis * (uMin - (thinX ? mid.z : mid.x));
                    Vector3 pR = mid + uAxis * (uMax - (thinX ? mid.z : mid.x));
                    Vector3 pB = mid + Vector3.up * (vMin - mid.y);
                    Vector3 pT = mid + Vector3.up * (vMax - mid.y);

                    pList.Add(new PlaneDef { normal = nL, d = Vector3.Dot(nL, pL) });
                    pList.Add(new PlaneDef { normal = nR, d = Vector3.Dot(nR, pR) });
                    pList.Add(new PlaneDef { normal = nB, d = Vector3.Dot(nB, pB) });
                    pList.Add(new PlaneDef { normal = nT, d = Vector3.Dot(nT, pT) });
                    pList.Add(new PlaneDef { normal = nAxis, d = nMin });
                    pList.Add(new PlaneDef { normal = -nAxis, d = -nMax });

                    Vector3 estMin = thinX ? new Vector3(nMin, vMin, uMin) : new Vector3(uMin, vMin, nMin);
                    Vector3 estMax = thinX ? new Vector3(nMax, vMax, uMax) : new Vector3(uMax, vMax, nMax);
                    Vector3 estCenter = (estMin + estMax) * 0.5f;
                    Vector3 estSize = Vector3.Max(estMax - estMin, Vector3.one * 0.015f);

                    Mesh mesh = null;
                    Material[] mats = null;
                    Vector3 outCenter = estCenter;
                    Vector3 outSize = estSize;

                    if (readable && combined.pos.Count > 0)
                        mesh = ClipToPlanes(combined, pList.ToArray(), null, out mats, out outCenter, out outSize, propRoot.name + "_" + specs[idx].name);

                    if (mesh == null)
                    {
                        mesh = BuildFallbackBox(estSize, propRoot.name + "_" + specs[idx].name);
                        mats = fallbackMat != null ? new Material[] { fallbackMat } : new Material[0];
                    }

                    parts[idx] = new CutPart
                    {
                        mesh = mesh,
                        materials = mats,
                        localCenter = outCenter,
                        localSize = Vector3.Max(outSize, Vector3.one * 0.015f),
                        ownedMesh = true
                    };
                }
            }
            return parts;
        }

        /// <summary>Clones the prop's primary visual into a single owned readable mesh (for barrel denting/rolling).</summary>
        public static CutPart CloneWhole(Transform propRoot, Bounds localBounds, bool fallbackCylinder)
        {
            CollectSources(propRoot, s_sources);
            Material fallbackMat = null;
            for (int i = 0; i < s_sources.Count; i++)
                if (fallbackMat == null && s_sources[i].materials != null && s_sources[i].materials.Length > 0)
                    fallbackMat = s_sources[i].materials[0];

            WorkMesh combined = new WorkMesh();
            if (BuildCombinedWork(s_sources, combined) && combined.pos.Count > 0)
            {
                Vector3 center = localBounds.center;
                for (int i = 0; i < combined.pos.Count; i++) combined.pos[i] -= center;
                var m = BuildUnityMesh(combined, propRoot.name + "_body", out var mats);
                return new CutPart
                {
                    mesh = m,
                    materials = mats,
                    localCenter = center,
                    localSize = Vector3.Max(localBounds.size, Vector3.one * 0.05f),
                    ownedMesh = true
                };
            }

            return new CutPart
            {
                mesh = fallbackCylinder
                    ? BuildFallbackCylinder(localBounds.size, propRoot.name + "_body")
                    : BuildFallbackBox(localBounds.size, propRoot.name + "_body"),
                materials = fallbackMat != null ? new Material[] { fallbackMat } : new Material[0],
                localCenter = localBounds.center,
                localSize = Vector3.Max(localBounds.size, Vector3.one * 0.05f),
                ownedMesh = true
            };
        }

        /// <summary>Pushes vertices inside <paramref name="radius"/> inward along <paramref name="localDir"/> with a smooth cosine dent.</summary>
        public static void DentMesh(Mesh mesh, Vector3 localPoint, Vector3 localDir, float radius, float depth)
        {
            if (mesh == null || !mesh.isReadable || radius <= 1e-4f || depth <= 1e-4f) return;
            var verts = mesh.vertices;
            if (verts == null || verts.Length == 0) return;
            Vector3 push = localDir.sqrMagnitude > 1e-5f ? localDir.normalized : Vector3.down;
            float r2 = radius * radius;
            bool changed = false;
            for (int i = 0; i < verts.Length; i++)
            {
                float d2 = (verts[i] - localPoint).sqrMagnitude;
                if (d2 >= r2) continue;
                float d = Mathf.Sqrt(d2);
                float falloff = 0.5f * (1f + Mathf.Cos(Mathf.PI * d / radius));
                verts[i] += push * (depth * falloff);
                changed = true;
            }
            if (!changed) return;
            mesh.SetVertices(verts);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------------------------------------ source gathering

        private static void CollectSources(Transform propRoot, List<SourceItem> outList)
        {
            outList.Clear();
            s_renderers.Clear();
            propRoot.GetComponentsInChildren(false, s_renderers);

            // Check if an LR2D_* detail replacement mesh is actively drawn (originals become ShadowsOnly).
            bool hasDetailVisible = false;
            for (int i = 0; i < s_renderers.Count; i++)
            {
                var r = s_renderers[i];
                if (r != null && r.enabled && !r.forceRenderingOff && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly
                    && r.name.StartsWith("LR2D_", System.StringComparison.Ordinal))
                {
                    hasDetailVisible = true;
                    break;
                }
            }

            // If no LR2D replacement is visible and there's a LODGroup, collect only LOD0 renderers.
            HashSet<Renderer> lod0 = null;
            if (!hasDetailVisible)
            {
                var lg = propRoot.GetComponentInChildren<LODGroup>(false);
                if (lg != null && lg.enabled)
                {
                    var lods = lg.GetLODs();
                    if (lods.Length > 0 && lods[0].renderers != null && lods[0].renderers.Length > 0)
                    {
                        lod0 = new HashSet<Renderer>();
                        for (int i = 0; i < lods[0].renderers.Length; i++)
                            if (lods[0].renderers[i] != null) lod0.Add(lods[0].renderers[i]);
                    }
                }
            }

            Matrix4x4 worldToRoot = propRoot.worldToLocalMatrix;
            // a second pass takes what is there when nothing is drawn right now (hidden behind a detail mesh of another object)
            for (int pass = 0; pass < 2 && outList.Count == 0; pass++)
            for (int i = 0; i < s_renderers.Count; i++)
            {
                var r = s_renderers[i];
                if (r == null || (pass == 0 && (!r.enabled || r.forceRenderingOff || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly))) continue;
                if (r.name.StartsWith("LR2Part_", System.StringComparison.Ordinal)) continue;
                if (r.name.StartsWith("LR2PropFx_", System.StringComparison.Ordinal)) continue;
                if (lod0 != null && !lod0.Contains(r)) continue;
                if (!r.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
                outList.Add(new SourceItem
                {
                    mesh = mf.sharedMesh,
                    materials = r.sharedMaterials,
                    toRoot = worldToRoot * r.transform.localToWorldMatrix
                });
            }
        }

        private static bool BuildCombinedWork(List<SourceItem> sources, WorkMesh dst)
        {
            dst.Clear();
            bool anyReadable = false;
            for (int i = 0; i < sources.Count; i++)
            {
                var src = sources[i];
                var m = src.mesh;
                if (m == null || !m.isReadable) continue;
                anyReadable = true;

                int baseVert = dst.pos.Count;
                var v = m.vertices;
                var n = m.normals;
                var t = m.tangents;
                var uv = m.uv;
                var c = m.colors32;
                bool hasN = n != null && n.Length == v.Length;
                bool hasT = t != null && t.Length == v.Length;
                bool hasU = uv != null && uv.Length == v.Length;
                bool hasC = c != null && c.Length == v.Length;

                if (baseVert == 0)
                {
                    dst.hasNrm = hasN;
                    dst.hasTan = hasT;
                    dst.hasUv = hasU;
                    dst.hasCol = hasC;
                }
                else
                {
                    dst.hasNrm &= hasN;
                    dst.hasTan &= hasT;
                    dst.hasUv &= hasU;
                    dst.hasCol &= hasC;
                }

                Matrix4x4 mat = src.toRoot;
                for (int k = 0; k < v.Length; k++)
                {
                    dst.pos.Add(mat.MultiplyPoint3x4(v[k]));
                    if (hasN) dst.nrm.Add(mat.MultiplyVector(n[k]).normalized);
                    if (hasT)
                    {
                        Vector3 td = mat.MultiplyVector(new Vector3(t[k].x, t[k].y, t[k].z)).normalized;
                        dst.tan.Add(new Vector4(td.x, td.y, td.z, t[k].w));
                    }
                    if (hasU) dst.uv.Add(uv[k]);
                    if (hasC) dst.col.Add(c[k]);
                }

                int subCount = m.subMeshCount;
                bool hasMeshLod = m.lodCount > 1;
                for (int s = 0; s < subCount; s++)
                {
                    if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                    var tri = m.GetTriangles(s);
                    int useLen = tri.Length;
                    if (hasMeshLod)
                    {
                        uint lod0Count = m.GetIndexCount(s, 0);
                        useLen = Mathf.Min(useLen, (int)lod0Count);
                    }
                    useLen -= useLen % 3;
                    if (useLen <= 0) continue;

                    Material subMat = (src.materials != null && src.materials.Length > 0)
                        ? src.materials[Mathf.Min(s, src.materials.Length - 1)]
                        : null;
                    int dstSub = FindOrAddSub(dst, subMat);
                    var list = dst.tris[dstSub];
                    for (int k = 0; k < useLen; k++) list.Add(baseVert + tri[k]);
                }
            }
            // Keep attribute arrays aligned if a later source lacked an attribute.
            if (!dst.hasNrm) dst.nrm.Clear();
            if (!dst.hasTan) dst.tan.Clear();
            if (!dst.hasUv) dst.uv.Clear();
            if (!dst.hasCol) dst.col.Clear();
            return anyReadable;
        }

        private static int FindOrAddSub(WorkMesh dst, Material mat)
        {
            for (int i = 0; i < dst.mats.Count; i++)
                if (dst.mats[i] == mat) return i;
            dst.mats.Add(mat);
            dst.tris.Add(new List<int>());
            return dst.mats.Count - 1;
        }

        // ------------------------------------------------------------------------------------------------ plane clipper & capping

        private static PlaneDef[] MakeBoxPlanes(Vector3 pMin, Vector3 pMax, uint seed, int partIdx, bool jitter)
        {
            float j = jitter ? 0.015f : 0f;
            float ox = j > 0f ? (Hash01(seed, (uint)(partIdx * 7 + 1)) - 0.5f) * j : 0f;
            float oy = j > 0f ? (Hash01(seed, (uint)(partIdx * 7 + 2)) - 0.5f) * j : 0f;
            return new PlaneDef[]
            {
                new PlaneDef { normal = Vector3.right, d = pMin.x + ox },
                new PlaneDef { normal = Vector3.left, d = -(pMax.x + ox) },
                new PlaneDef { normal = Vector3.up, d = pMin.y + oy },
                new PlaneDef { normal = Vector3.down, d = -(pMax.y + oy) },
                new PlaneDef { normal = Vector3.forward, d = pMin.z },
                new PlaneDef { normal = Vector3.back, d = -pMax.z }
            };
        }

        private static Mesh ClipToPlanes(WorkMesh src, PlaneDef[] planes, Material capMat, out Material[] outMats,
            out Vector3 outCenter, out Vector3 outSize, string meshName)
        {
            var w = new WorkMesh
            {
                hasNrm = src.hasNrm,
                hasTan = src.hasTan,
                hasUv = src.hasUv,
                hasCol = src.hasCol
            };
            w.pos.AddRange(src.pos);
            if (src.hasNrm) w.nrm.AddRange(src.nrm);
            if (src.hasTan) w.tan.AddRange(src.tan);
            if (src.hasUv) w.uv.AddRange(src.uv);
            if (src.hasCol) w.col.AddRange(src.col);
            for (int s = 0; s < src.tris.Count; s++)
            {
                w.mats.Add(src.mats[s]);
                w.tris.Add(new List<int>(src.tris[s]));
            }

            int capSub = 0;
            if (capMat != null) capSub = FindOrAddSub(w, capMat);

            var made = new Dictionary<long, int>();
            var segs = new List<CutSeg>(32);
            var keep = new List<int>(4);
            var keepDist = new float[3];
            var poly = new int[3];

            for (int p = 0; p < planes.Length; p++)
            {
                var pl = planes[p];
                made.Clear();
                segs.Clear();
                for (int s = 0; s < w.tris.Count; s++)
                {
                    var tris = w.tris[s];
                    if (tris.Count == 0) continue;
                    var dst = new List<int>(tris.Count);
                    for (int i = 0; i + 2 < tris.Count; i += 3)
                    {
                        int ia = tris[i], ib = tris[i + 1], ic = tris[i + 2];
                        float da = Vector3.Dot(pl.normal, w.pos[ia]) - pl.d;
                        float db = Vector3.Dot(pl.normal, w.pos[ib]) - pl.d;
                        float dc = Vector3.Dot(pl.normal, w.pos[ic]) - pl.d;

                        if (da >= -PlaneEps && db >= -PlaneEps && dc >= -PlaneEps)
                        {
                            dst.Add(ia); dst.Add(ib); dst.Add(ic);
                            continue;
                        }
                        if (da < -PlaneEps && db < -PlaneEps && dc < -PlaneEps) continue;

                        poly[0] = ia; poly[1] = ib; poly[2] = ic;
                        keepDist[0] = da; keepDist[1] = db; keepDist[2] = dc;
                        keep.Clear();
                        int cutIn = -1, cutOut = -1;

                        for (int k = 0; k < 3; k++)
                        {
                            int ea = poly[k];
                            int eb = poly[(k + 1) % 3];
                            float qa = keepDist[k];
                            float qb = keepDist[(k + 1) % 3];
                            bool inA = qa >= 0f;
                            bool inB = qb >= 0f;
                            if (inA) keep.Add(ea);
                            if (inA == inB) continue;
                            float denom = qa - qb;
                            float t = Mathf.Abs(denom) > 1e-8f ? Mathf.Clamp01(qa / denom) : 0.5f;
                            int x = InterpEdge(w, made, ea, eb, t);
                            keep.Add(x);
                            if (inA) cutOut = x; else cutIn = x;
                        }

                        for (int k = 1; k + 1 < keep.Count; k++)
                        {
                            dst.Add(keep[0]);
                            dst.Add(keep[k]);
                            dst.Add(keep[k + 1]);
                        }
                        if (cutOut >= 0 && cutIn >= 0)
                            segs.Add(new CutSeg { a = w.pos[cutOut], b = w.pos[cutIn] });
                    }
                    w.tris[s] = dst;
                }
                if (segs.Count >= 3) CapPlane(w, capSub, pl.normal, segs);
            }

            // Compact used vertices and compute tight bounds center.
            var compact = new WorkMesh
            {
                hasNrm = w.hasNrm,
                hasTan = w.hasTan,
                hasUv = w.hasUv,
                hasCol = w.hasCol
            };
            var remap = new int[w.pos.Count];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            int totalTris = 0;
            for (int s = 0; s < w.tris.Count; s++)
            {
                var srcT = w.tris[s];
                if (srcT.Count < 3) continue;
                var dstT = new List<int>(srcT.Count);
                for (int i = 0; i < srcT.Count; i++)
                {
                    int v = srcT[i];
                    if (remap[v] < 0)
                    {
                        remap[v] = compact.pos.Count;
                        compact.pos.Add(w.pos[v]);
                        if (w.hasNrm) compact.nrm.Add(w.nrm[v]);
                        if (w.hasTan) compact.tan.Add(w.tan[v]);
                        if (w.hasUv) compact.uv.Add(w.uv[v]);
                        if (w.hasCol) compact.col.Add(w.col[v]);
                    }
                    dstT.Add(remap[v]);
                }
                compact.mats.Add(w.mats[s]);
                compact.tris.Add(dstT);
                totalTris += dstT.Count / 3;
            }

            if (totalTris == 0 || compact.pos.Count < 3)
            {
                outMats = null;
                outCenter = Vector3.zero;
                outSize = Vector3.zero;
                return null;
            }

            Bounds b = new Bounds(compact.pos[0], Vector3.zero);
            for (int i = 1; i < compact.pos.Count; i++) b.Encapsulate(compact.pos[i]);
            outCenter = b.center;
            outSize = b.size;
            for (int i = 0; i < compact.pos.Count; i++) compact.pos[i] -= outCenter;

            return BuildUnityMesh(compact, meshName, out outMats);
        }

        private static bool NearIdentity(Matrix4x4 m)
        {
            float d = 0f;
            for (int i = 0; i < 16; i++) { float e = m[i] - Matrix4x4.identity[i]; d += e * e; }
            return d < 1e-4f;
        }

        private static int InterpEdge(WorkMesh w, Dictionary<long, int> made, int a, int b, float t)
        {
            int lo = a < b ? a : b;
            int hi = a < b ? b : a;
            long key = ((long)lo << 32) | (uint)hi;
            if (made.TryGetValue(key, out int idx)) return idx;
            idx = w.pos.Count;
            w.pos.Add(Vector3.Lerp(w.pos[a], w.pos[b], t));
            if (w.hasNrm) w.nrm.Add(Vector3.Lerp(w.nrm[a], w.nrm[b], t).normalized);
            if (w.hasTan)
            {
                Vector4 ta = w.tan[a];
                Vector4 tb = w.tan[b];
                Vector3 td = Vector3.Lerp(new Vector3(ta.x, ta.y, ta.z), new Vector3(tb.x, tb.y, tb.z), t).normalized;
                w.tan.Add(new Vector4(td.x, td.y, td.z, ta.w));
            }
            if (w.hasUv) w.uv.Add(Vector2.Lerp(w.uv[a], w.uv[b], t));
            if (w.hasCol) w.col.Add(Color32.Lerp(w.col[a], w.col[b], t));
            made[key] = idx;
            return idx;
        }

        private static void CapPlane(WorkMesh w, int capSub, Vector3 inwardNormal, List<CutSeg> segs)
        {
            Vector3 outNormal = -inwardNormal.normalized;
            Vector3 refUp = Mathf.Abs(outNormal.y) < 0.9f ? Vector3.up : Vector3.forward;
            Vector3 uAxis = Vector3.Cross(refUp, outNormal).normalized;
            Vector3 vAxis = Vector3.Cross(outNormal, uAxis).normalized; // Cross(u, v) == outNormal

            // Weld cut segment endpoints into adjacency map to form closed loops.
            var adj = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < segs.Count; i++)
            {
                AddAdj(adj, KeyOf(segs[i].a), i);
                AddAdj(adj, KeyOf(segs[i].b), i);
            }
            var used = new bool[segs.Count];
            var dst = w.tris[capSub];

            for (int i = 0; i < segs.Count; i++)
            {
                if (used[i]) continue;
                used[i] = true;
                var loop = new List<Vector3>(8);
                loop.Add(segs[i].a);
                Vector3Int startKey = KeyOf(segs[i].a);
                Vector3 cur = segs[i].b;
                bool closed = KeyOf(cur) == startKey;
                int guard = segs.Count + 4;
                while (!closed && guard-- > 0)
                {
                    loop.Add(cur);
                    Vector3Int curKey = KeyOf(cur);
                    if (!adj.TryGetValue(curKey, out var list)) break;
                    int nextSeg = -1;
                    Vector3 nextPt = cur;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int sIdx = list[k];
                        if (used[sIdx]) continue;
                        nextSeg = sIdx;
                        nextPt = KeyOf(segs[sIdx].a) == curKey ? segs[sIdx].b : segs[sIdx].a;
                        break;
                    }
                    if (nextSeg < 0) break;
                    used[nextSeg] = true;
                    cur = nextPt;
                    closed = KeyOf(cur) == startKey;
                }
                if (loop.Count < 3) continue;
                FillCapLoop(w, dst, loop, outNormal, uAxis, vAxis, closed);
            }
        }

        private static void FillCapLoop(WorkMesh w, List<int> dst, List<Vector3> loop, Vector3 outNormal,
            Vector3 uAxis, Vector3 vAxis, bool closed)
        {
            var pts2 = new List<Vector2>(loop.Count);
            var verts = new List<int>(loop.Count);
            Vector3 centroid = Vector3.zero;
            for (int i = 0; i < loop.Count; i++)
            {
                Vector3 p = loop[i];
                if (verts.Count > 0 && (p - w.pos[verts[verts.Count - 1]]).sqrMagnitude < WeldSize * WeldSize) continue;
                int vIdx = AddCapVert(w, p, outNormal, uAxis, vAxis);
                verts.Add(vIdx);
                pts2.Add(new Vector2(Vector3.Dot(p, uAxis), Vector3.Dot(p, vAxis)));
                centroid += p;
            }
            if (verts.Count < 3) return;
            centroid /= verts.Count;

            float area = 0f;
            for (int i = 0; i < pts2.Count; i++)
            {
                Vector2 a = pts2[i];
                Vector2 b = pts2[(i + 1) % pts2.Count];
                area += a.x * b.y - b.x * a.y;
            }
            if (area < 0f)
            {
                verts.Reverse();
                pts2.Reverse();
            }

            if (!closed || verts.Count <= 4)
            {
                int cIdx = AddCapVert(w, centroid, outNormal, uAxis, vAxis);
                for (int i = 0; i < verts.Count; i++)
                {
                    dst.Add(cIdx);
                    dst.Add(verts[i]);
                    dst.Add(verts[(i + 1) % verts.Count]);
                }
                return;
            }

            // Ear clipping in (uAxis, vAxis) plane. Cross(u, v) == outNormal so CCW winds outward.
            int guard = verts.Count * verts.Count + 8;
            while (verts.Count > 3 && guard-- > 0)
            {
                bool cut = false;
                int n = verts.Count;
                for (int i = 0; i < n; i++)
                {
                    int i0 = (i + n - 1) % n;
                    int i2 = (i + 1) % n;
                    Vector2 a = pts2[i0], b = pts2[i], c = pts2[i2];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (cross <= 1e-10f) continue;
                    bool free = true;
                    for (int j = 0; j < n; j++)
                    {
                        if (j == i0 || j == i || j == i2) continue;
                        if (PointInTri2(pts2[j], a, b, c)) { free = false; break; }
                    }
                    if (!free) continue;
                    dst.Add(verts[i0]);
                    dst.Add(verts[i]);
                    dst.Add(verts[i2]);
                    verts.RemoveAt(i);
                    pts2.RemoveAt(i);
                    cut = true;
                    break;
                }
                if (!cut) break;
            }
            if (verts.Count == 3)
            {
                dst.Add(verts[0]);
                dst.Add(verts[1]);
                dst.Add(verts[2]);
            }
            else if (verts.Count > 3)
            {
                int cIdx = AddCapVert(w, centroid, outNormal, uAxis, vAxis);
                for (int i = 0; i < verts.Count; i++)
                {
                    dst.Add(cIdx);
                    dst.Add(verts[i]);
                    dst.Add(verts[(i + 1) % verts.Count]);
                }
            }
        }

        private static int AddCapVert(WorkMesh w, Vector3 p, Vector3 outNormal, Vector3 uAxis, Vector3 vAxis)
        {
            int idx = w.pos.Count;
            w.pos.Add(p);
            if (w.hasNrm) w.nrm.Add(outNormal);
            if (w.hasTan) w.tan.Add(new Vector4(uAxis.x, uAxis.y, uAxis.z, 1f));
            if (w.hasUv) w.uv.Add(new Vector2(Vector3.Dot(p, uAxis) * 1.5f, Vector3.Dot(p, vAxis) * 1.5f));
            if (w.hasCol) w.col.Add(new Color32(255, 255, 255, 255));
            return idx;
        }

        private static Mesh BuildUnityMesh(WorkMesh w, string name, out Material[] mats)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (w.pos.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(w.pos);
            if (w.hasNrm && w.nrm.Count == w.pos.Count) mesh.SetNormals(w.nrm);
            if (w.hasTan && w.tan.Count == w.pos.Count) mesh.SetTangents(w.tan);
            if (w.hasUv && w.uv.Count == w.pos.Count) mesh.SetUVs(0, w.uv);
            if (w.hasCol && w.col.Count == w.pos.Count) mesh.SetColors(w.col);
            mesh.subMeshCount = w.tris.Count;
            for (int s = 0; s < w.tris.Count; s++) mesh.SetTriangles(w.tris[s], s, false);
            if (!w.hasNrm) mesh.RecalculateNormals();
            if (!w.hasTan) mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mats = w.mats.ToArray();
            return mesh;
        }

        // ------------------------------------------------------------------------------------------------ fallbacks

        private static Mesh BuildFallbackBox(Vector3 size, string name)
        {
            Vector3 h = size * 0.5f;
            Vector3[] v =
            {
                new Vector3(-h.x, -h.y,  h.z), new Vector3( h.x, -h.y,  h.z), new Vector3( h.x,  h.y,  h.z), new Vector3(-h.x,  h.y,  h.z),
                new Vector3( h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x,  h.y, -h.z), new Vector3( h.x,  h.y, -h.z),
                new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, -h.y,  h.z), new Vector3(-h.x,  h.y,  h.z), new Vector3(-h.x,  h.y, -h.z),
                new Vector3( h.x, -h.y,  h.z), new Vector3( h.x, -h.y, -h.z), new Vector3( h.x,  h.y, -h.z), new Vector3( h.x,  h.y,  h.z),
                new Vector3(-h.x,  h.y,  h.z), new Vector3( h.x,  h.y,  h.z), new Vector3( h.x,  h.y, -h.z), new Vector3(-h.x,  h.y, -h.z),
                new Vector3(-h.x, -h.y, -h.z), new Vector3( h.x, -h.y, -h.z), new Vector3( h.x, -h.y,  h.z), new Vector3(-h.x, -h.y,  h.z)
            };
            Vector3[] n =
            {
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
                Vector3.left, Vector3.left, Vector3.left, Vector3.left,
                Vector3.right, Vector3.right, Vector3.right, Vector3.right,
                Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                Vector3.down, Vector3.down, Vector3.down, Vector3.down
            };
            var uv = new Vector2[24];
            var tris = new int[36];
            for (int f = 0; f < 6; f++)
            {
                int b = f * 4;
                uv[b] = new Vector2(0f, 0f);
                uv[b + 1] = new Vector2(1f, 0f);
                uv[b + 2] = new Vector2(1f, 1f);
                uv[b + 3] = new Vector2(0f, 1f);
                int t = f * 6;
                tris[t] = b; tris[t + 1] = b + 1; tris[t + 2] = b + 2;
                tris[t + 3] = b; tris[t + 4] = b + 2; tris[t + 5] = b + 3;
            }
            var m = new Mesh { name = name + "_box", hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(tris, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildFallbackCylinder(Vector3 size, string name)
        {
            const int segs = 12;
            float rx = Mathf.Max(0.02f, size.x * 0.5f);
            float rz = Mathf.Max(0.02f, size.z * 0.5f);
            float hy = Mathf.Max(0.02f, size.y * 0.5f);

            var v = new List<Vector3>(segs * 4 + 2);
            var uv = new List<Vector2>(segs * 4 + 2);
            var tris = new List<int>(segs * 12);

            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                Vector3 b0 = new Vector3(Mathf.Cos(a0) * rx, -hy, Mathf.Sin(a0) * rz);
                Vector3 b1 = new Vector3(Mathf.Cos(a1) * rx, -hy, Mathf.Sin(a1) * rz);
                Vector3 t0 = new Vector3(b0.x, hy, b0.z);
                Vector3 t1 = new Vector3(b1.x, hy, b1.z);
                int k = v.Count;
                v.Add(b0); v.Add(b1); v.Add(t1); v.Add(t0);
                float u0 = i / (float)segs;
                float u1 = (i + 1) / (float)segs;
                uv.Add(new Vector2(u0, 0f)); uv.Add(new Vector2(u1, 0f)); uv.Add(new Vector2(u1, 1f)); uv.Add(new Vector2(u0, 1f));
                tris.Add(k); tris.Add(k + 2); tris.Add(k + 1);
                tris.Add(k); tris.Add(k + 3); tris.Add(k + 2);
            }
            int topC = v.Count;
            v.Add(new Vector3(0f, hy, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            int botC = v.Count;
            v.Add(new Vector3(0f, -hy, 0f)); uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                int vt0 = v.Count; v.Add(new Vector3(Mathf.Cos(a0) * rx, hy, Mathf.Sin(a0) * rz)); uv.Add(new Vector2(0.5f + 0.5f * Mathf.Cos(a0), 0.5f + 0.5f * Mathf.Sin(a0)));
                int vt1 = v.Count; v.Add(new Vector3(Mathf.Cos(a1) * rx, hy, Mathf.Sin(a1) * rz)); uv.Add(new Vector2(0.5f + 0.5f * Mathf.Cos(a1), 0.5f + 0.5f * Mathf.Sin(a1)));
                tris.Add(topC); tris.Add(vt1); tris.Add(vt0);

                int vb0 = v.Count; v.Add(new Vector3(Mathf.Cos(a0) * rx, -hy, Mathf.Sin(a0) * rz)); uv.Add(new Vector2(0.5f + 0.5f * Mathf.Cos(a0), 0.5f + 0.5f * Mathf.Sin(a0)));
                int vb1 = v.Count; v.Add(new Vector3(Mathf.Cos(a1) * rx, -hy, Mathf.Sin(a1) * rz)); uv.Add(new Vector2(0.5f + 0.5f * Mathf.Cos(a1), 0.5f + 0.5f * Mathf.Sin(a1)));
                tris.Add(botC); tris.Add(vb0); tris.Add(vb1);
            }

            var m = new Mesh { name = name + "_cyl", hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------------------------------------ helpers

        private static Vector3Int KeyOf(Vector3 p) =>
            new Vector3Int(Mathf.RoundToInt(p.x / WeldSize), Mathf.RoundToInt(p.y / WeldSize), Mathf.RoundToInt(p.z / WeldSize));

        private static void AddAdj(Dictionary<Vector3Int, List<int>> map, Vector3Int key, int segIdx)
        {
            if (!map.TryGetValue(key, out var list)) map[key] = list = new List<int>(2);
            list.Add(segIdx);
        }

        private static bool PointInTri2(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d0 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
            float d1 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
            float d2 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
            return d0 > 1e-10f && d1 > 1e-10f && d2 > 1e-10f;
        }

        private static float Hash01(uint seed, uint salt)
        {
            unchecked
            {
                uint h = seed ^ (salt * 0x9E3779B9u);
                h ^= h >> 16;
                h *= 0x85EBCA6Bu;
                h ^= h >> 13;
                h *= 0xC2B2AE35u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777216f;
            }
        }
    }
}
