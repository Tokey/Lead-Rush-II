using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.Core
{
    /// <summary>
    /// 12-26 (B415): fewer parts in the ray traced scene. The engine writes one record for every part (object x material) six times a
    /// frame, and that is the render thread's largest work. Here still things that stand near each other are baked into one mesh per
    /// <see cref="Cell"/> with one part per material. That twin is on a layer no camera draws; only rays meet it, and its originals are
    /// drawn as before but leave the ray traced scene. As soon as one of them breaks, moves, hides or changes its looks, the twin goes
    /// and the originals are back. Picture only: no collider, nothing play reads. <c>-lr2NoRtMerge</c> switches it off.
    /// </summary>
    internal sealed class LR2RtMerge : MonoBehaviour
    {
        public const int HiddenLayer = 29;          // without a name in the project, like the plants' 27 and 28
        private const float Cell = 25f;
        private const int MostCorners = 8000;       // of one part of one thing; more would be much memory for one record

        private sealed class Member
        {
            public MeshRenderer r; public MeshFilter filter; public Mesh mesh; public Material[] mats; public Matrix4x4 at;
            public int first; public short lod; public RayTracingMode was; public Vector3 centre; public float reach; public bool watched;
            public readonly List<(int slot, int[] corners)> parts = new List<(int, int[])>(4);      // its triangles in the twin
        }
        private sealed class Group
        {
            public readonly List<Member> members = new List<Member>();
            public readonly List<Material> mats = new List<Material>();
            public MeshRenderer twin; public MeshFilter filter; public Mesh mesh; public bool on; public long bytes;
            public VertexAttributeDescriptor[] layout; public int count; public Bounds box; public bool waiting;
        }
        private struct Read { public byte[][] streams; public byte[] indices; }

        // large arrays are borrowed and given back: made new for every mesh they set off a full memory clean-up, 70 to 130 ms in one frame
        private static readonly System.Buffers.ArrayPool<byte> s_pool = System.Buffers.ArrayPool<byte>.Create(1 << 26, 8);
        private sealed class Bytes
        {
            public byte[] a = System.Array.Empty<byte>(); public int n;
            public void Add(byte[] from, int count)
            {
                if (n + count > a.Length)
                {
                    var more = s_pool.Rent(Mathf.Max(n + count, a.Length * 2, 1 << 16));
                    System.Buffer.BlockCopy(a, 0, more, 0, n);
                    Free(); a = more;
                }
                System.Buffer.BlockCopy(from, 0, a, n, count);
                n += count;
            }
            public void Free() { if (a.Length > 0) s_pool.Return(a); a = System.Array.Empty<byte>(); }
        }
        private static byte[] Copy(AsyncGPUReadbackRequest q)
        {
            var d = q.GetData<byte>();
            var a = s_pool.Rent(Mathf.Max(1, d.Length));
            NativeArray<byte>.Copy(d, 0, a, 0, d.Length);
            return a;
        }

        private static LR2RtMerge s_instance;
        private readonly List<Group> _groups = new List<Group>();
        private readonly List<Material> _mats = new List<Material>(16);
        private int _turn;
        private static bool FinestToo => s_finest ??= !LR2RunFlags.HasFlag("-lr2RtMergeNoLods");
        private static bool? s_finest;
        // for a check (-lr2RtMergeShow): the cameras draw the twins instead of the originals, so that the baked shapes can be seen
        private static bool Show => s_show ??= LR2RunFlags.HasFlag("-lr2RtMergeShow");
        private static bool? s_show;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_instance = null; }

        /// <summary>After a map has loaded; the work itself waits until the map has been dressed and made wet.</summary>
        public static void Sort(Scene scene)
        {
            // no merged twins for a study that is drawn without ray tracing: they are built from 6 s after the load on, which on Saltworks
            // was the first picture of the clip
            if (LR2RayTracingController.HeldBySideBySide) return;
            if (LR2RunFlags.HasFlag("-lr2NoRtMerge") || Application.isBatchMode || !scene.IsValid() || !scene.isLoaded || !LR2RayTracingController.CanUseRayTracing()) return;
            if (s_instance == null)
            {
                var go = new GameObject("[LR2 RtMerge]");
                DontDestroyOnLoad(go);
                s_instance = go.AddComponent<LR2RtMerge>();
                RenderPipelineManager.beginCameraRendering += s_instance.Hide;
                SceneManager.sceneUnloaded += s_instance.Unloaded;
            }
            s_instance.StartCoroutine(s_instance.Make(scene));
        }

        private void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= Hide;
            SceneManager.sceneUnloaded -= Unloaded;
            Clear();
        }

        private void Hide(ScriptableRenderContext context, Camera cam)
        {
            if (!Show && (cam.cullingMask & (1 << HiddenLayer)) != 0) cam.cullingMask &= ~(1 << HiddenLayer);
        }

        private void Unloaded(Scene scene)
        {
            StopAllCoroutines();
            Return();
            Clear();
        }

        private void Clear()
        {
            foreach (var g in _groups)
            {
                if (g.twin != null) Destroy(g.twin.gameObject);
                if (g.mesh != null) Destroy(g.mesh);
            }
            _groups.Clear();
        }

        // ------------------------------------------------------------------ building, a little in each frame
        private readonly List<GraphicsBuffer> _held = new List<GraphicsBuffer>();
        private void Return() { foreach (var b in _held) b?.Dispose(); _held.Clear(); }

        private IEnumerator Make(Scene scene)
        {
            float wait = LR2RunFlags.Number("-lr2RtMergeAt", 6f);
            while (Time.timeSinceLevelLoad < wait || Time.timeSinceLevelLoad < LR2RtNear.SortedAt + 2f) yield return null;
            if (!scene.isLoaded) yield break;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double busy = 0, longest = 0;
            string slowest = "";
            void Lap(string step) { double ms = clock.Elapsed.TotalMilliseconds; busy += ms; if (ms > longest) { longest = ms; slowest = step; } }

            var watched = LR2RtNear.Watched();       // some of them are out just now because they are far
            var cells = new Dictionary<(int, int, int, uint, bool, long), List<Member>>();
            var all = FindObjectsByType<MeshRenderer>();
            yield return null;
            clock.Restart();
            foreach (var r in all)
            {
                if (clock.Elapsed.TotalMilliseconds > 2.0) { Lap("sorting"); yield return null; clock.Restart(); }
                if (r == null || r.gameObject.scene != scene || !Fits(r, watched.ContainsKey(r), out var m, out bool twoSided, out long layout)) continue;
                var c = r.bounds.center;
                var key = (Mathf.FloorToInt(c.x / Cell), Mathf.FloorToInt(c.z / Cell), (int)r.shadowCastingMode, (uint)r.renderingLayerMask, twoSided, layout);
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<Member>();
                list.Add(m);
            }
            Lap("sorting");

            // only cells in which merging saves records
            var make = new List<List<Member>>();
            var kinds = new HashSet<Material>();
            foreach (var list in cells.Values)
            {
                kinds.Clear();
                int parts = 0;
                foreach (var m in list) { parts += m.mats.Length; foreach (var x in m.mats) kinds.Add(x); }
                if (parts - kinds.Count >= 3) make.Add(list);
            }

            // corners and triangles of their meshes, asked back from the card a few at a time (the data of an answer lasts one frame)
            var meshes = new List<Mesh>();
            var seen = new HashSet<Mesh>();
            foreach (var list in make)
                foreach (var m in list)
                    if (m.mesh != null && seen.Add(m.mesh)) meshes.Add(m.mesh);
            var read = new Dictionary<Mesh, Read>();
            for (int next = 0; next < meshes.Count;)
            {
                var asked = new List<(Mesh mesh, AsyncGPUReadbackRequest[] v, AsyncGPUReadbackRequest i)>();
                var mine = new List<GraphicsBuffer>();
                long waiting = 0;
                while (next < meshes.Count && waiting < 4 << 20)
                {
                    var mesh = meshes[next++];
                    if (mesh == null) continue;
                    var v = new AsyncGPUReadbackRequest[mesh.vertexBufferCount];
                    for (int s = 0; s < v.Length; s++) { var vb = mesh.GetVertexBuffer(s); mine.Add(vb); _held.Add(vb); v[s] = AsyncGPUReadback.Request(vb); waiting += (long)vb.count * vb.stride; }
                    var ib = mesh.GetIndexBuffer();
                    _held.Add(ib); mine.Add(ib);
                    asked.Add((mesh, v, AsyncGPUReadback.Request(ib)));
                }
                for (int tries = 0; asked.Count > 0 && tries < 300; tries++)
                {
                    yield return null;
                    clock.Restart();
                    for (int k = asked.Count - 1; k >= 0; k--)
                    {
                        var a = asked[k];
                        bool done = a.i.done, error = done && a.i.hasError;
                        foreach (var q in a.v) { done &= q.done; error |= q.done && q.hasError; }
                        if (!done) continue;
                        if (!error)
                        {
                            var got = new Read { streams = new byte[a.v.Length][], indices = Copy(a.i) };
                            for (int s = 0; s < a.v.Length; s++) got.streams[s] = Copy(a.v[s]);
                            read[a.mesh] = got;
                        }
                        asked.RemoveAt(k);
                    }
                    Lap("fetching");
                }
                foreach (var b in mine) { b.Dispose(); _held.Remove(b); }
            }

            int things = 0, before = 0, after = 0;
            long bytes = 0;
            foreach (var list in make)
            {
                yield return null;
                if (!scene.isLoaded) yield break;
                clock.Restart();
                list.RemoveAll(m => !Same(m) || !SameLooks(m) || !read.ContainsKey(m.mesh));      // a wall may have been rebuilt meanwhile, its old mesh is gone
                if (list.Count < 2) continue;
                var layout = list[0].mesh.GetVertexAttributes();
                int streams = list[0].mesh.vertexBufferCount;
                var stride = new int[streams];
                for (int s = 0; s < streams; s++) stride[s] = list[0].mesh.GetVertexBufferStride(s);
                var data = new Bytes[streams];
                for (int s = 0; s < streams; s++) data[s] = new Bytes();
                var g = new Group { layout = layout };
                foreach (var m in list)
                {
                    if (clock.Elapsed.TotalMilliseconds > 2.0) { Lap("baking"); yield return null; clock.Restart(); }
                    if (!scene.isLoaded) yield break;
                    if (!Same(m) || !SameLooks(m)) continue;
                    try { Add(g, m, read, stride, data); }
                    catch (System.Exception e) { Debug.LogWarning("[LR2] Ray tracing merge: " + e); }
                }
                Lap("baking");
                yield return null;
                if (!scene.isLoaded) yield break;
                clock.Restart();
                g.members.RemoveAll(m => !Same(m) || !SameLooks(m));
                if (g.members.Count < 2 || g.count == 0) { foreach (var d in data) d.Free(); continue; }
                var corners = new NativeArray<byte>[streams];
                for (int s = 0; s < streams; s++)
                {
                    corners[s] = new NativeArray<byte>(data[s].n, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                    NativeArray<byte>.Copy(data[s].a, 0, corners[s], 0, data[s].n);
                    data[s].Free();
                }
                Stand(g, scene);
                Fill(g, corners);
                foreach (var m in g.members)
                {
                    m.watched = watched.TryGetValue(m.r, out var h);
                    m.reach = m.watched ? h.reach : float.MaxValue;
                    m.was = m.watched ? h.was : m.r.rayTracingMode;
                    things++; before += m.mats.Length;
                }
                Take(g);
                after += g.mesh.subMeshCount;
                bytes += g.bytes;
                _groups.Add(g);
                Lap("standing up");
            }
            foreach (var x in read.Values) { s_pool.Return(x.indices); foreach (var a in x.streams) s_pool.Return(a); }
            read.Clear();
            Debug.Log(System.FormattableString.Invariant($"[LR2] Ray tracing merge, {scene.name}: {things} still things, {before} parts in {_groups.Count} twins of {after} parts, {bytes / 1048576.0:F1} MB; {busy:F0} ms in all, longest frame {longest:F1} ms ({slowest}), done {Time.timeSinceLevelLoad:F1} s into the map"));
            if (LR2RunFlags.HasFlag("-lr2RtMergeLog")) { yield return new WaitForSeconds(8f); Report(scene); }
        }

        // for a check (-lr2RtMergeLog): what is still in the ray traced scene one part each, and why it was not merged
        private void Report(Scene scene)
        {
            var away = new HashSet<Renderer>();
            var cam = LR2Math.CachedMainCamera();
            foreach (var g in FindObjectsByType<LODGroup>())
            {
                if (!g.enabled || cam == null) continue;
                var lods = g.GetLODs();
                float high = g.size * Mathf.Abs(g.transform.lossyScale.y) * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * QualitySettings.lodBias
                    / Mathf.Max(0.5f, Vector3.Distance(cam.transform.position, g.transform.TransformPoint(g.localReferencePoint)));
                int now = 0;
                while (now < lods.Length && high < lods[now].screenRelativeTransitionHeight) now++;
                for (int i = 0; i < lods.Length; i++) if (i != now) foreach (var r in lods[i].renderers) if (r != null) away.Add(r);
                if (now < lods.Length) foreach (var r in lods[now].renderers) if (r != null) away.Remove(r);
            }
            var whys = new SortedDictionary<string, Dictionary<string, int>>();
            var mats = new List<Material>();
            foreach (var r in FindObjectsByType<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff || r.rayTracingMode == RayTracingMode.Off || away.Contains(r) || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                r.GetSharedMaterials(mats);
                string why = r is MeshRenderer mr ? (Fits(mr, false, out _, out _, out _) ? "fits" : _why) : "skinned";
                var t = r.transform;
                string name = System.Text.RegularExpressions.Regex.Replace((t.parent != null ? t.parent.name + "/" : "") + t.name + (mats.Count > 0 && mats[0] != null ? " | " + mats[0].name : ""), "[-0-9_()]+", "#");
                if (!whys.TryGetValue(why, out var names)) whys[why] = names = new Dictionary<string, int>();
                names.TryGetValue(name, out int n);
                names[name] = n + mats.Count;
            }
            var sb = new System.Text.StringBuilder($"[LR2] RTMERGE LEFT {scene.name}");
            var seenLods = new HashSet<Mesh>();
            foreach (var f in FindObjectsByType<MeshFilter>())
                if (f.sharedMesh != null && f.sharedMesh.lodCount > 1 && seenLods.Count < 6 && seenLods.Add(f.sharedMesh) && f.TryGetComponent(out MeshRenderer lr))
                {
                    int at = lr.isPartOfStaticBatch ? lr.subMeshStartIndex : 0;
                    var d = f.sharedMesh.GetSubMesh(at);
                    var a = f.sharedMesh.GetLod(at, 0);
                    var b = f.sharedMesh.GetLod(at, 1);
                    sb.Append($"\n lod: {f.sharedMesh.name} static {lr.isPartOfStaticBatch} part {at} from {d.indexStart} count {d.indexCount}; lod0 {a.indexStart}+{a.indexCount}, lod1 {b.indexStart}+{b.indexCount} of {f.sharedMesh.lodCount}");
                }
            var trees = new HashSet<Mesh>();
            foreach (var r in FindObjectsByType<MeshRenderer>())
                if (!away.Contains(r) && r.rayTracingMode != RayTracingMode.Off && r.sharedMaterials.Length > 2 && r.TryGetComponent(out MeshFilter f) && f.sharedMesh != null && trees.Add(f.sharedMesh))
                {
                    var names = new List<string>();
                    foreach (var x in r.sharedMaterials) names.Add(x != null ? x.name.Replace(" (WetRuntime", "") : "-");
                    sb.Append($"\n many: {f.sharedMesh.name} {f.sharedMesh.vertexCount}: {string.Join(", ", names)}");
                }
            foreach (var w in whys)
            {
                var order = new List<KeyValuePair<string, int>>(w.Value);
                order.Sort((a, b) => b.Value.CompareTo(a.Value));
                int all = 0;
                foreach (var x in order) all += x.Value;
                sb.Append($"\n {w.Key}: {all} parts");
                for (int i = 0; i < order.Count && i < 14; i++) sb.Append($"\n      {order[i].Value,4} {order[i].Key}");
            }
            Debug.Log(sb.ToString());
        }

        private static string Layout(Mesh mesh)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var a in mesh.GetVertexAttributes()) sb.Append($"{a.attribute}:{a.format}x{a.dimension}@{a.stream} ");
            return sb.ToString();
        }

        private string _why;
        private bool No(string why) { _why = why; return false; }

        private bool Fits(MeshRenderer r, bool far, out Member m, out bool twoSided, out long layout)
        {
            m = null; twoSided = false; layout = 0;
            if (!r.enabled || r.forceRenderingOff || !far && r.rayTracingMode == RayTracingMode.Off) return No("off");
            if (r.HasPropertyBlock()) return No("property block");
            if (r.name.StartsWith("B424 sheet", System.StringComparison.Ordinal)) return No("changes in play");      // holes are cut into its mesh
            if (r.lightmapIndex >= 0 && r.lightmapIndex < 65534) return No("lightmap");
            int layer = r.gameObject.layer;
            if (layer == LR2RtPlants.GroundLayer || layer == LR2RtPlants.LeafLayer || layer == HiddenLayer) return No("plants");
            if (!r.TryGetComponent(out MeshFilter f) || f.sharedMesh == null) return No("no mesh");
            if (r.GetComponentInParent<LR2.Combat.Combatant>(true) != null || r.GetComponentInParent<Rigidbody>(true) != null || r.GetComponentInParent<Animator>(true) != null) return No("can move");
            var lod = r.GetComponentInParent<LODGroup>();
            if (lod != null && lod.enabled && lod.lodCount > 1) return No("lod group");
            var size = r.bounds.size;
            if (Mathf.Max(size.x, size.z) > Cell * 1.5f) return No("large");
            r.GetSharedMaterials(_mats);
            var mesh = f.sharedMesh;
            int first = r.isPartOfStaticBatch ? r.subMeshStartIndex : 0;
            if (_mats.Count == 0 || first + _mats.Count > mesh.subMeshCount) return No("materials and parts differ");
            bool one = false, two = false;
            foreach (var x in _mats)
            {
                if (x == null || x.shader == null || x.renderQueue > 2700) return No("see-through");
                // mapping by the world's axes is the same for a twin; mapping by the thing's own would not be
                if ((x.IsKeywordEnabled("_MAPPING_PLANAR") || x.IsKeywordEnabled("_MAPPING_TRIPLANAR")) && x.HasProperty("_ObjectSpaceUVMapping") && x.GetFloat("_ObjectSpaceUVMapping") > 0.5f) return No("mapped by its own axes");
                if (x.IsKeywordEnabled("_DOUBLESIDED_ON")) two = true; else one = true;
            }
            if (one && two) return No("one and two sided");
            for (int i = 0; i < _mats.Count; i++)
            {
                var d = mesh.GetSubMesh(first + i);
                if (d.topology != MeshTopology.Triangles || d.vertexCount > MostCorners) return No("heavy mesh");
            }
            // a mesh with levels of detail of its own is drawn by the level the camera picks; the twin holds the finest one, which lies in
            // front of a coarser one in places and shadows it. So while it is in a twin it is drawn at its finest too
            if (mesh.lodCount > 1 && !FinestToo) return No("mesh levels of detail");
            twoSided = two;
            // only meshes whose corners are laid out alike go together: their bytes are copied as they are
            foreach (var a in mesh.GetVertexAttributes())
            {
                if (a.attribute == VertexAttribute.Position && (a.format != VertexAttributeFormat.Float32 || a.dimension != 3)) return No("vertex layout " + Layout(mesh));
                if ((a.attribute == VertexAttribute.Normal || a.attribute == VertexAttribute.Tangent)
                    && !(a.format == VertexAttributeFormat.Float32 || a.format == VertexAttributeFormat.Float16 || a.format == VertexAttributeFormat.SNorm16 || a.format == VertexAttributeFormat.SNorm8))
                    return No("vertex layout " + Layout(mesh));
                if (a.attribute == VertexAttribute.BlendIndices || a.attribute == VertexAttribute.BlendWeight) return No("vertex layout " + Layout(mesh));
                layout = layout * 1000003 + ((int)a.attribute << 16 | (int)a.format << 8 | a.dimension << 4 | a.stream);
            }
            m = new Member { r = r, filter = f, mesh = mesh, mats = _mats.ToArray(), at = r.localToWorldMatrix, first = first, centre = r.bounds.center, reach = float.MaxValue };
            return true;
        }

        private static void Add(Group g, Member m, Dictionary<Mesh, Read> read, int[] stride, Bytes[] data)
        {
            var mesh = m.mesh;
            var src = read[mesh];
            int streams = stride.Length;
            if (mesh.vertexBufferCount != streams) return;
            for (int s = 0; s < streams; s++) if (mesh.GetVertexBufferStride(s) != stride[s]) return;
            // a static batch holds its corners in the world already
            Matrix4x4 to = m.r.isPartOfStaticBatch ? Matrix4x4.identity : m.at;
            var normals = to.inverse.transpose;
            bool mirrored = to.determinant < 0f;
            bool wide = mesh.indexFormat == IndexFormat.UInt32;
            int corners = g.count, kept = m.parts.Count;
            var room = m.r.bounds;
            room.Expand(0.1f);
            var baked = new Bounds();
            bool any = false;
            var before = new int[streams];
            for (int s = 0; s < streams; s++) before[s] = data[s].n;
            for (int part = 0; part < m.mats.Length; part++)
            {
                var d = mesh.GetSubMesh(m.first + part);
                int low = int.MaxValue, high = -1;
                // with levels of detail the part's range holds all of them one after the other, the finest first: only that one is baked
                var own = new int[mesh.lodCount > 1 ? (int)mesh.GetLod(m.first + part, 0).indexCount : d.indexCount];
                for (int i = 0; i < own.Length; i++)
                {
                    int at = d.indexStart + i;
                    int v = d.baseVertex + (wide ? System.BitConverter.ToInt32(src.indices, at * 4) : System.BitConverter.ToUInt16(src.indices, at * 2));
                    own[i] = v;
                    if (v < low) low = v;
                    if (v > high) high = v;
                }
                if (high < 0) continue;
                int slot = g.mats.IndexOf(m.mats[part]);
                if (slot < 0) { slot = g.mats.Count; g.mats.Add(m.mats[part]); }
                for (int i = 0; i < own.Length; i += 3)
                {
                    int b = own[i + 1], c = own[i + 2];
                    own[i] += corners - low;
                    own[i + 1] = (mirrored ? c : b) - low + corners;
                    own[i + 2] = (mirrored ? b : c) - low + corners;
                }
                m.parts.Add((slot, own));
                int count = high - low + 1;
                for (int s = 0; s < streams; s++)
                {
                    int size = count * stride[s];
                    var chunk = s_pool.Rent(size);
                    System.Buffer.BlockCopy(src.streams[s], low * stride[s], chunk, 0, size);
                    foreach (var a in g.layout)
                    {
                        if (a.stream != s) continue;
                        int off = mesh.GetVertexAttributeOffset(a.attribute);
                        if (a.attribute == VertexAttribute.Position)
                            for (int v = 0; v < count; v++)
                            {
                                int p = v * stride[s] + off;
                                var w = to.MultiplyPoint3x4(Get(chunk, p, a.format));
                                Put(chunk, p, a.format, w);
                                if (!any) { baked = new Bounds(w, Vector3.zero); any = true; } else baked.Encapsulate(w);
                            }
                        else if (a.attribute == VertexAttribute.Normal)
                            for (int v = 0; v < count; v++) { int p = v * stride[s] + off; Put(chunk, p, a.format, normals.MultiplyVector(Get(chunk, p, a.format)).normalized); }
                        else if (a.attribute == VertexAttribute.Tangent)
                            for (int v = 0; v < count; v++)
                            {
                                int p = v * stride[s] + off;
                                Put(chunk, p, a.format, to.MultiplyVector(Get(chunk, p, a.format)).normalized);
                                if (mirrored && a.dimension == 4) Turn(chunk, p, a.format);
                            }
                    }
                    data[s].Add(chunk, size);
                    s_pool.Return(chunk);
                }
                corners += count;
            }
            if (!any) return;
            if (!room.Contains(baked.min) || !room.Contains(baked.max))
            {
                for (int s = 0; s < streams; s++) data[s].n = before[s];
                m.parts.RemoveRange(kept, m.parts.Count - kept);
                Debug.LogWarning($"[LR2] Ray tracing merge: {m.r.name} left out, its corners {baked} are not where it stands {m.r.bounds}");
                return;
            }
            if (g.count == 0) g.box = baked; else g.box.Encapsulate(baked);
            g.count = corners;
            g.members.Add(m);
        }

        /// <summary>The object that stands for a group among the rays.</summary>
        private static void Stand(Group g, Scene scene)
        {
            var from = g.members[0].r;
            var go = new GameObject("[LR2 RtTwin]") { layer = HiddenLayer };
            SceneManager.MoveGameObjectToScene(go, scene);
            g.filter = go.AddComponent<MeshFilter>();
            var twin = go.AddComponent<MeshRenderer>();
            twin.shadowCastingMode = from.shadowCastingMode;
            twin.renderingLayerMask = from.renderingLayerMask;
            twin.lightProbeUsage = from.lightProbeUsage;
            twin.reflectionProbeUsage = from.reflectionProbeUsage;
            twin.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            g.twin = twin;
        }

        /// <summary>The members leave the ray traced scene and the twin enters it.</summary>
        private static void Take(Group g)
        {
            var these = new HashSet<Renderer>();
            foreach (var m in g.members) these.Add(m.r);
            LR2RtNear.Drop(these);
            foreach (var m in g.members)
            {
                m.r.rayTracingMode = RayTracingMode.Off;
                if (m.mesh.lodCount > 1) { m.lod = m.r.forceMeshLod; m.r.forceMeshLod = 0; }
                if (Show) m.r.forceRenderingOff = true;
            }
            g.twin.rayTracingMode = RayTracingMode.Static;
            g.on = true;
        }

        private static readonly List<int> s_flat = new List<int>(1 << 16);

        /// <summary>The twin's mesh from the triangles of those still in it, one part for each material that is left.</summary>
        private static void Fill(Group g, NativeArray<byte>[] corners)
        {
            var mats = new List<Material>();
            var flat = s_flat;
            flat.Clear();
            var parts = new List<SubMeshDescriptor>();
            for (int i = 0; i < g.mats.Count; i++)
            {
                int from = flat.Count;
                foreach (var m in g.members)
                    foreach (var p in m.parts) if (p.slot == i) flat.AddRange(p.corners);
                if (flat.Count == from) continue;
                parts.Add(new SubMeshDescriptor(from, flat.Count - from));
                mats.Add(g.mats[i]);
            }
            var made = new Mesh { name = "LR2 rt twin", hideFlags = HideFlags.DontSave };
            made.SetVertexBufferParams(g.count, g.layout);
            long bytes = flat.Count * 4L;
            for (int s = 0; s < corners.Length; s++)
            {
                made.SetVertexBufferData(corners[s], 0, 0, corners[s].Length, s);
                bytes += corners[s].Length;
            }
            made.SetIndexBufferParams(flat.Count, IndexFormat.UInt32);
            made.SetIndexBufferData(flat, 0, 0, flat.Count);
            made.subMeshCount = parts.Count;
            for (int i = 0; i < parts.Count; i++) made.SetSubMesh(i, parts[i]);     // the engine finds each part's range of corners itself
            made.bounds = g.box;
            made.UploadMeshData(true);
            g.twin.sharedMaterials = mats.ToArray();
            g.filter.sharedMesh = made;
            if (g.mesh != null) Destroy(g.mesh);
            g.mesh = made;
            g.bytes = bytes;
        }

        // normals and tangents come in several number forms; they are written back in the same one
        private static float One(byte[] b, int at, VertexAttributeFormat f, int i)
        {
            switch (f)
            {
                case VertexAttributeFormat.Float32: return System.BitConverter.ToSingle(b, at + i * 4);
                case VertexAttributeFormat.Float16: return Mathf.HalfToFloat(System.BitConverter.ToUInt16(b, at + i * 2));
                case VertexAttributeFormat.SNorm16: return Mathf.Max(-1f, System.BitConverter.ToInt16(b, at + i * 2) / 32767f);
                default: return Mathf.Max(-1f, (sbyte)b[at + i] / 127f);
            }
        }

        private static void One(byte[] b, int at, VertexAttributeFormat f, int i, float v)
        {
            switch (f)
            {
                case VertexAttributeFormat.Float32:
                    int whole = System.BitConverter.SingleToInt32Bits(v);
                    for (int k = 0; k < 4; k++) b[at + i * 4 + k] = (byte)(whole >> (8 * k));
                    break;
                case VertexAttributeFormat.Float16:
                case VertexAttributeFormat.SNorm16:
                    int two = f == VertexAttributeFormat.Float16 ? Mathf.FloatToHalf(v) : Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 32767f);
                    b[at + i * 2] = (byte)two; b[at + i * 2 + 1] = (byte)(two >> 8);
                    break;
                default: b[at + i] = (byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 127f); break;
            }
        }

        private static Vector3 Get(byte[] b, int at, VertexAttributeFormat f) => new Vector3(One(b, at, f, 0), One(b, at, f, 1), One(b, at, f, 2));
        private static void Put(byte[] b, int at, VertexAttributeFormat f, Vector3 v) { One(b, at, f, 0, v.x); One(b, at, f, 1, v.y); One(b, at, f, 2, v.z); }
        private static void Turn(byte[] b, int at, VertexAttributeFormat f) => One(b, at, f, 3, -One(b, at, f, 3));     // the sign of the fourth number

        // ------------------------------------------------------------------ watching
        /// <summary>Cheap enough for every member in every frame: nothing is made, nothing is searched.</summary>
        private static bool Same(Member m) =>
            m.r != null && m.r.enabled && m.r.gameObject.activeInHierarchy && (!m.r.forceRenderingOff || Show) && !m.r.HasPropertyBlock() && m.r.localToWorldMatrix == m.at;

        private bool SameLooks(Member m)
        {
            if (m.mesh == null || m.filter == null || m.filter.sharedMesh != m.mesh) return false;
            m.r.GetSharedMaterials(_mats);
            if (_mats.Count != m.mats.Length) return false;
            for (int i = 0; i < m.mats.Length; i++) if ((object)_mats[i] != m.mats[i]) return false;
            return true;
        }

        private readonly List<Member> _broke = new List<Member>();

        private void LateUpdate()
        {
            if (_groups.Count == 0) return;
            _turn++;
            var cam = LR2Math.CachedMainCamera();
            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
            for (int i = _groups.Count - 1; i >= 0; i--)
            {
                var g = _groups[i];
                if (g.waiting) continue;
                bool looks = ((i + _turn) & 3) == 0, on = false;
                _broke.Clear();
                foreach (var m in g.members)
                {
                    if (!Same(m) || looks && !SameLooks(m)) { _broke.Add(m); continue; }
                    if (looks && !on) on = !m.watched || cam == null || (m.centre - eye).sqrMagnitude < m.reach * m.reach * (g.on ? 1.17f : 1f);
                }
                if (_broke.Count > 0) Release(g);
                else if (looks && on != g.on)
                {
                    g.on = on;
                    g.twin.rayTracingMode = on ? RayTracingMode.Static : RayTracingMode.Off;
                }
            }
        }

        private static void Free(Member m)
        {
            if (m.r == null) return;
            m.r.rayTracingMode = m.was;
            if (m.mesh != null && m.mesh.lodCount > 1) m.r.forceMeshLod = m.lod;
            if (m.watched) LR2RtNear.Back(m.r, m.centre, m.reach, m.was);
        }

        /// <summary>
        /// Something in the group is no longer what was baked. In the same frame all of it stands for itself again and the twin is
        /// out, so nothing stale is ever traced; a little later the twin is baked once more without that one.
        /// </summary>
        private void Release(Group g)
        {
            var first = _broke[0];
            var r = first.r;
            string how = r == null ? "destroyed" : !r.enabled || !r.gameObject.activeInHierarchy ? "hidden" : r.HasPropertyBlock() ? "property block" : r.localToWorldMatrix != first.at ? "moved" : "other looks";
            Debug.Log($"[LR2] Ray tracing merge: {_broke.Count} out of a twin of {g.members.Count}, {(r != null ? r.name : "a thing")} {how}");
            foreach (var m in g.members) Free(m);
            foreach (var m in _broke) g.members.Remove(m);
            g.twin.rayTracingMode = RayTracingMode.Off;
            g.on = false;
            g.waiting = true;
            StartCoroutine(Again(g));
        }

        private IEnumerator Again(Group g)
        {
            yield return new WaitForSeconds(1.5f);      // in a fight several go one after the other
            // the corners stay where they are on the card; they are only fetched and given to a new mesh with fewer triangles
            var asked = new AsyncGPUReadbackRequest[g.mesh.vertexBufferCount];
            var buffers = new GraphicsBuffer[asked.Length];
            for (int s = 0; s < asked.Length; s++) { buffers[s] = g.mesh.GetVertexBuffer(s); _held.Add(buffers[s]); asked[s] = AsyncGPUReadback.Request(buffers[s]); }
            bool done = false, error = false;
            for (int tries = 0; !done && tries < 120; tries++)
            {
                yield return null;
                done = true;
                foreach (var q in asked) { done &= q.done; error |= q.done && q.hasError; }
            }
            g.members.RemoveAll(m => m.r == null || !Same(m) || !SameLooks(m) || m.r.rayTracingMode == RayTracingMode.Off && !m.watched);
            if (done && !error && g.members.Count >= 2 && g.twin != null)
            {
                var corners = new NativeArray<byte>[asked.Length];
                for (int s = 0; s < asked.Length; s++) corners[s] = asked[s].GetData<byte>();
                Fill(g, corners);
                Take(g);
                g.waiting = false;
                Debug.Log($"[LR2] Ray tracing merge: baked again, {g.members.Count} in it, {g.mesh.subMeshCount} parts");
            }
            else
            {
                _groups.Remove(g);
                if (g.twin != null) Destroy(g.twin.gameObject);
                Destroy(g.mesh);
            }
            foreach (var b in buffers) { b.Dispose(); _held.Remove(b); }
        }
    }
}
