using System;
using System.Collections.Generic;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.World.Detail
{
    /// <summary>From numbers to renderers: the meshes with their levels, the cells and the children of breakable things.</summary>
    public sealed partial class LR2Detail
    {
        private static readonly VertexAttributeDescriptor[] s_layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2)
        };
        private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontResetBoneBounds;
        private readonly List<float> _bytes = new List<float>();
        private readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        private readonly HashSet<string> _missing = new HashSet<string>();

        /// <summary>The materials by name, before the rain swaps them: those of the shared list, then those of the map (weathered boards among them).</summary>
        private void NoteMaterials(Scene scene)
        {
            var set = LR2DetailSet.Load();
            if (set != null) foreach (var m in set.materials) if (m != null) _materials[m.name] = m;
            if (set == null) Debug.LogWarning("[LR2] Detail: Resources/LR2/LR2DetailSet is missing, shared materials come from the map");
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.GetSharedMaterials(s_mats);
                    foreach (var m in s_mats) if (m != null && !_materials.ContainsKey(m.name)) _materials[m.name] = m;
                }
        }
        private static readonly List<Material> s_mats = new List<Material>();

        private Material MaterialNamed(string name)
        {
            if (_materials.TryGetValue(name, out var m)) return m;
            if (_missing.Add(name)) Debug.LogWarning("[LR2] Detail: no material " + name + " on this map");
            return _materials.TryGetValue("M_LR2_DarkMetal", out m) ? m : null;
        }

        /// <summary>Makes the mesh. Levels are ranges of one index buffer; how far each goes follows from the size (<see cref="DetailMesh.Curve"/>).
        /// False: this Unity did not take the levels.</summary>
        private bool ToMesh(DetailMesh d, bool changes, out Mesh mesh)
        {
            mesh = new Mesh { name = "LR2D " + d.Name, hideFlags = HideFlags.DontSave };
            _made.Add(mesh);
            // the index format first: a change of it sets the levels back to one
            mesh.SetVertexBufferParams(d.V.Length, s_layout);
            mesh.SetVertexBufferData(d.V, 0, 0, d.V.Length, 0, Quiet);
            mesh.SetIndexBufferParams(d.Index.Length, d.Short ? IndexFormat.UInt16 : IndexFormat.UInt32);
            if (d.Short)
            {
                if (s_short == null || s_short.Length < d.Index.Length) s_short = new ushort[Mathf.NextPowerOfTwo(d.Index.Length)];
                for (int i = 0; i < d.Index.Length; i++) s_short[i] = (ushort)d.Index[i];
                mesh.SetIndexBufferData(s_short, 0, 0, d.Index.Length, Quiet);
            }
            else mesh.SetIndexBufferData(d.Index, 0, 0, d.Index.Length, Quiet);
            var bounds = new Bounds((d.Min + d.Max) * 0.5f, d.Max - d.Min);
            mesh.subMeshCount = d.Subs.Length;
            for (int s = 0; s < d.Subs.Length; s++)
                mesh.SetSubMesh(s, new SubMeshDescriptor(d.Subs[s].Start, d.Subs[s].Count) { bounds = bounds, firstVertex = 0, vertexCount = d.V.Length }, Quiet);
            int levels = d.Levels;
            bool good = true;
            if (levels > 1)
            {
                mesh.lodCount = levels;
                for (int s = 0; s < d.Subs.Length; s++)
                {
                    var ranges = new MeshLodRange[levels];
                    for (int l = 0; l < levels; l++) ranges[l] = new MeshLodRange((uint)d.Subs[s].Levels[l].start, (uint)d.Subs[s].Levels[l].count);
                    mesh.SetLods(ranges, s, Quiet);
                }
                var (slope, bias) = d.Curve();
                mesh.lodSelectionCurve = new Mesh.LodSelectionCurve(slope, bias);
                good = mesh.lodCount == levels && mesh.GetIndexCount(0, 0) == (uint)d.Subs[0].Levels[0].count;
            }
            mesh.bounds = bounds;
            mesh.UploadMeshData(!changes);
            _bytes.Add(d.Bytes);
            return good;
        }
        private static ushort[] s_short;

        /// <summary>The mesh of a cell keeps a copy of its own, which is read when something breaks (<see cref="Keep"/>).</summary>
        private static void LetGo(DetailMesh d) { d.V = null; d.Index = null; }

        private static bool KeepReadable(DetailMesh d) =>
            d.Shown == null || (LR2PropParts.Enabled && d.Shown.Count > 0 && d.Shown[0].Destructible);

        /// <summary>Puts a mesh on the map, not yet seen.</summary>
        private void Put(DetailMesh d)
        {
            if (d.Index.Length == 0) return;
            bool keepReadable = KeepReadable(d);
            if (!_groups)
            {
                if (ToMesh(d, keepReadable, out var mesh)) { LetGo(d); Place(d, mesh); return; }
                Debug.LogWarning("[LR2] Detail: this Unity does not take levels in a mesh made at run time; LODGroups instead");
                _groups = true;
            }
            var alone = new DetailMesh[d.Lod.Levels];
            for (int l = 0; l < alone.Length; l++) alone[l] = DetailPack.OneLevel(d, l);
            var meshes = new Mesh[alone.Length];
            LetGo(d);
            for (int l = 0; l < alone.Length; l++) if (alone[l].Entries > 0) { ToMesh(alone[l], keepReadable, out meshes[l]); LetGo(alone[l]); }
            Place(d, null, alone, meshes);
        }

        private void Place(DetailMesh d, Mesh mesh, DetailMesh[] numbers = null, Mesh[] meshes = null)
        {
            int shown = d.Shown != null ? d.Shown.Count : 1;
            for (int i = 0; i < shown; i++)
            {
                DetailHost host = d.Shown?[i];
                var like = LikeOf(host ?? d.Parts[0].Host);
                var go = new GameObject("LR2D_" + d.Name) { layer = like != null ? like.gameObject.layer : LR2Layers.Default };
                if (host == null) go.transform.SetParent(transform, false);
                else
                {
                    var on = host.Source as Transform;
                    if (on == null) { Destroy(go); continue; }
                    go.transform.SetParent(on, false);       // last child: no path of the match log changes
                }
                go.transform.SetPositionAndRotation(host != null ? host.Centre : d.Origin, host != null ? host.ToWorld.rotation : Quaternion.identity);
                if (host != null)
                {
                    Vector3 s = go.transform.parent.lossyScale;
                    go.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
                }
                if (numbers == null) { Watched(Add(go, d, mesh, host, like), mesh); continue; }
                // one renderer per level under a LODGroup
                var group = go.AddComponent<LODGroup>();
                group.fadeMode = LODFadeMode.None;
                group.localReferencePoint = (d.Min + d.Max) * 0.5f;
                group.size = Mathf.Max(d.Max.x - d.Min.x, Mathf.Max(d.Max.y - d.Min.y, d.Max.z - d.Min.z));
                var lods = new LOD[numbers.Length];
                float first = d.FirstStep, last = 1f;
                for (int l = 0; l < numbers.Length; l++)
                {
                    float until = l + 1 < numbers.Length ? first * (d.Lod.From[l + 1] / d.Lod.From[1]) : 2000f;
                    var rs = System.Array.Empty<Renderer>();
                    if (meshes[l] != null)
                    {
                        var level = new GameObject("LR2D_L" + l) { layer = go.layer };
                        level.transform.SetParent(go.transform, false);
                        var v = Add(level, numbers[l], meshes[l], host, like);
                        Watched(v, meshes[l]);
                        rs = new Renderer[] { v.renderer };
                    }
                    last = Mathf.Min(last * 0.99f, group.size / (until * 2f * Mathf.Tan(30f * Mathf.Deg2Rad)));
                    lods[l] = new LOD(last, rs);
                }
                group.SetLODs(lods);
            }
        }

        private readonly Dictionary<DetailMesh, Mesh> _meshOf = new Dictionary<DetailMesh, Mesh>();
        private void Watched(View v, Mesh mesh)
        {
            if (v.host != null) return;
            _meshOf[v.mesh] = mesh;
            _holds.Add(v.mesh);
        }

        private View Add(GameObject go, DetailMesh d, Mesh mesh, DetailHost host, MeshRenderer like)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.enabled = false;            // all of it appears in one frame
            r.shadowCastingMode = d.Shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.motionVectorGenerationMode = host != null && host.Destructible ? MotionVectorGenerationMode.Object : MotionVectorGenerationMode.Camera;
            if (like != null) { r.renderingLayerMask = like.renderingLayerMask; r.lightProbeUsage = like.lightProbeUsage; r.reflectionProbeUsage = like.reflectionProbeUsage; }
            var mats = new Material[d.Subs.Length];
            Bounds where = r.bounds;
            for (int s = 0; s < mats.Length; s++) mats[s] = WeatherSystem.WetVersionOf(MaterialNamed(host != null ? DetailPack.MaterialOf(d.Subs[s].Mat, host) : d.Subs[s].Material), where);
            r.sharedMaterials = mats;
            var v = new View { renderer = r, mesh = d, host = host };
            _views.Add(v);
            if (d.Family != null)
            {
                var c = CountOf(d.Family);
                c.renderers++; c.draws += mats.Length;
                if (d.Shadow) c.casters++;
                if (d.Shown == null || d.Shown[0] == host) c.megabytes += d.Bytes / 1048576.0;
            }
            return v;
        }

        /// <summary>The renderer of the host itself, for layer and light.</summary>
        private MeshRenderer LikeOf(DetailHost h)
        {
            if (_drawnBy.TryGetValue(h.Id, out var l)) foreach (var r in l) if (r is MeshRenderer m && m != null) return m;
            return null;
        }
    }
}
