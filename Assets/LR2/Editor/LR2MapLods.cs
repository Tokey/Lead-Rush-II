using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LR2.EditorTools
{
    /// <summary>
    /// Levels for what a map already has (12-23, "Do proper LOD ... Have quite a few"). It changes a scene that is loaded, never the scene file:
    /// the build calls it (<see cref="LR2BuildLods"/>), and the report does.
    /// - Our own meshes over 256 triangles: up to 5 levels in one mesh. Each level stays within one pixel of the old mesh, measured, and the first
    ///   level leaves out only what lies in one plane anyway (0.7 mm). Such an object leaves static batching, which always draws the first level.
    /// - Layers that lie over the whole map in one mesh (drifts of sand, debris of the test range) become squares of 12 m, each with levels.
    /// - Debris that ends at a distance has a LODGroup: it gets its levels in there.
    /// - Props of the packs keep their levels; the distances come from the measured difference between those levels.
    /// - Small things that never move cast no shadow.
    /// Colliders, materials, names and the order of the objects stay. New children are last in the list and their names start with LR2D_.
    /// </summary>
    internal static partial class LR2MapLods
    {
        private const int Enough = 256;                 // triangles under which levels save nothing
        private const float Flat = 0.0007f;             // metres: what the first level may leave out
        private const float Nearest = 5f, PerSize = 1.3f; // the first change: never nearer than this, or than this times the diagonal
        private const int Most = 5;
        private const float Cell = 12f, Wide = 25f;     // metres: size of a square, and from which size a layer is cut
        private const float SmallCaster = 0.15f;        // metres
        private const float Tan30 = 0.57735f;
        private const float Fade = 0.1f;                // share of the distance over which two levels of a pack prop are mixed

        internal sealed class Row
        {
            public string Name, Note = "";
            public int Objects, Before, Bytes, BytesAfter;
            public List<int> Triangles = new List<int>();
            public List<float> Error = new List<float>(), At = new List<float>();   // metres
            public float Misses, MissesAfter;
        }

        internal sealed class Report
        {
            public string Map;
            public readonly List<Row> Own = new List<Row>(), Props = new List<Row>(), Left = new List<Row>();
            public int ShadowsOff, Unbatched, Children;
            public double Seconds;
            public readonly List<string> Problems = new List<string>();
        }

        private sealed class Job
        {
            public LR2LodMesh From;
            public Mesh Old;
            public Vector3 Scale;
            public bool World, Must;        // Must: a square of a layer, it needs its mesh even when it has one level
            public string Name;
            public readonly List<MeshRenderer> Objects = new List<MeshRenderer>();
            public LODGroup Group;          // not null: levels as objects in this group
            public float First, Diameter, End;
            public float[] Allowed;
            public LR2MeshReduce.Result Result;
            public string Failed;
        }

        private sealed class PropJob
        {
            public string Name;
            public readonly List<LODGroup> Groups = new List<LODGroup>();
            public readonly List<(Vector3[] p, int[] t)> Levels = new List<(Vector3[], int[])>();
            public float Size;
            public float[] Error;
        }

        /// <param name="uses">is told every asset that was read, so that the build knows when to do it again</param>
        internal static Report Apply(Scene scene, Action<string> uses = null)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var report = new Report { Map = scene.name };
            var renderers = new List<MeshRenderer>();
            var groups = new List<LODGroup>();
            foreach (var root in scene.GetRootGameObjects())
            {
                renderers.AddRange(root.GetComponentsInChildren<MeshRenderer>(true));
                groups.AddRange(root.GetComponentsInChildren<LODGroup>(true));
            }
            var used = new HashSet<string>();
            void Uses(UnityEngine.Object o)
            {
                string path = o != null ? AssetDatabase.GetAssetPath(o) : null;
                if (!string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) && path != scene.path && used.Add(path)) uses?.Invoke(path);
            }

            // by the lists of the groups, not by who stands under whom: a new look often hangs under a prop whose old levels are off
            var held = new Dictionary<Renderer, LODGroup>();
            foreach (var g in groups) foreach (var l in g.GetLODs()) foreach (var r in l.renderers) if (r != null) held[r] = g;

            var jobs = new List<Job>();
            var byKey = new Dictionary<(Mesh, Vector3Int, bool, bool), Job>();
            var read = new Dictionary<Mesh, LR2LodMesh>();
            LR2LodMesh Numbers(Mesh m)
            {
                if (!read.TryGetValue(m, out var n)) read[m] = n = LR2LodMesh.Read(m);
                return n;
            }

            foreach (var r in renderers)
            {
                if (!r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                var mesh = filter.sharedMesh;
                if (IsSmallCaster(r)) { r.shadowCastingMode = ShadowCastingMode.Off; report.ShadowsOff++; }
                if (!r.enabled || !Ours(mesh) || Triangles(mesh) < Enough || mesh.lodCount > 1) continue;
                held.TryGetValue(r, out var group);
                if (group != null && (group.lodCount > 1 || group.GetLODs()[0].renderers.Length > 1)) continue;
                string why = WhyNot(r, mesh, out bool world);
                if (why != null) { Leave(report, r, mesh, why); continue; }
                foreach (var m in r.sharedMaterials) Uses(m);
                Uses(mesh);
                var numbers = Numbers(mesh);
                if (numbers == null) { Leave(report, r, mesh, "not triangles, or no normals"); continue; }
                Vector3 scale = Scale(r.transform);

                if (group == null && IsLayer(r) && r.bounds.size.magnitude > Wide)
                {
                    foreach (var (part, on) in Squares(numbers, r, report)) Add(new Job { From = part, Old = mesh, Scale = scale, World = world, Must = true, Name = part.Name }, on);
                    continue;
                }
                if (group != null)
                {
                    Add(new Job { From = numbers, Old = mesh, Scale = scale, World = world, Group = group, Name = r.name }, r);
                    continue;
                }
                // a wall mesh is a unit box that every object scales: levels in millimetres hold for one size only
                bool batched = Batched(r);
                var key = (mesh, Vector3Int.RoundToInt(scale * 100f), world, batched);
                if (byKey.TryGetValue(key, out var same)) same.Objects.Add(r);
                else { byKey[key] = same = new Job { From = numbers, Old = mesh, Scale = scale, World = world, Name = Label(r) }; Add(same, r); }
            }
            void Add(Job j, MeshRenderer r)
            {
                j.Objects.Add(r);
                j.Diameter = Vector3.Scale(j.From.Bounds.size, j.Scale).magnitude;
                j.First = Mathf.Max(Nearest, PerSize * j.Diameter);
                int levels = Most;
                if (j.Group != null)
                {
                    j.End = Far(j.Group, j.Group.GetLODs()[0].screenRelativeTransitionHeight);
                    levels = 1;
                    while (levels < Most && j.First * (1 << (levels - 1)) < j.End * 0.8f) levels++;
                }
                // a drift runs out flat: a small step in height moves its edge on the ground by many times that
                j.Allowed = Limits(j.First, j.Diameter, levels, Flat, j.Name.Contains("DirtDrifts") ? 0.4f : 1f);
                jobs.Add(j);
            }

            var props = Props(groups);

            // numbers only from here on, so more than one processor can work; the results do not depend on the order
            int hands = Mathf.Clamp(Environment.ProcessorCount / 2, 1, 8);
            Parallel.For(0, jobs.Count + props.Count, new ParallelOptions { MaxDegreeOfParallelism = hands }, i =>
            {
                if (i < jobs.Count)
                {
                    var j = jobs[i];
                    try { j.Result = LR2MeshReduce.Run(j.From.Metres(j.Scale, j.World), j.Allowed); }
                    catch (Exception e) { j.Failed = e.GetType().Name + " " + e.Message; }
                }
                else Differences(props[i - jobs.Count]);
            });

            foreach (var j in jobs) Finish(j, report);
            foreach (var p in props) Distances(p, report);
            report.Seconds = clock.Elapsed.TotalSeconds;
            return report;
        }

        /// <summary>One pixel for the nearest point of a thing whose middle is where the level begins.</summary>
        internal static float[] Limits(float first, float diameter, int levels, float flat, float pixels)
        {
            var a = new float[levels];
            a[0] = flat;
            for (int l = 1; l < levels; l++) a[l] = Mathf.Max(flat, pixels * (first * (1 << (l - 1)) - diameter * 0.5f) / LR2LodMesh.PixelsPerMetre);
            return a;
        }

        // ------------------------------------------------------------------ which things

        /// <summary>Made by us: it lies in the scene file or in our folder. Packs and Kinemation keep what they have, and so does what was cut out of a pack.</summary>
        private static bool Ours(Mesh m)
        {
            string path = AssetDatabase.GetAssetPath(m);
            if (string.IsNullOrEmpty(path) || path.EndsWith(".unity", StringComparison.Ordinal)) return true;
            // Generated holds what was cut out of packs, but for the city: those meshes are the generator's own (B426)
            return path.StartsWith("Assets/LR2/", StringComparison.Ordinal)
                && (!path.StartsWith("Assets/LR2/Generated/", StringComparison.Ordinal) || path.StartsWith("Assets/LR2/Generated/City/", StringComparison.Ordinal));
        }

        private static bool IsLayer(MeshRenderer r) => r.name.StartsWith("RS_DirtDrifts", StringComparison.Ordinal) || r.name.StartsWith("RS_WarDebris", StringComparison.Ordinal);

        private static bool Batched(Component c) => GameObjectUtility.AnyStaticEditorFlagsSet(c.gameObject, StaticEditorFlags.BatchingStatic);

        private static bool IsSmallCaster(MeshRenderer r)
        {
            if (!r.enabled || r.shadowCastingMode != ShadowCastingMode.On || !Batched(r)) return false;
            Vector3 s = r.bounds.size;
            return Mathf.Max(s.x, Mathf.Max(s.y, s.z)) < SmallCaster;
        }

        private static string WhyNot(MeshRenderer r, Mesh mesh, out bool world)
        {
            world = true;
            var mats = r.sharedMaterials;
            if (mats.Length != mesh.subMeshCount) return "materials do not match the parts of the mesh";
            foreach (var m in mats)
            {
                if (m == null || m.shader == null) return "no material";
                // other shaders can read anything out of a mesh
                if (m.shader.name != "HDRP/Lit" && m.shader.name != "HDRP/Unlit") return "shader " + m.shader.name;
                bool lit = m.shader.name == "HDRP/Lit";
                bool glows = m.HasProperty("_EmissiveColorMap") && m.GetTexture("_EmissiveColorMap") != null;
                float map = lit ? m.GetFloat("_UVBase") : 0f, glow = lit && glows ? m.GetFloat("_UVEmissive") : 4f, fine = lit ? m.GetFloat("_UVDetail") : 0f;
                bool byWorld = map >= 4f && glow >= 4f;      // 6 is "same as the base"
                if (!byWorld)
                {
                    world = false;
                    if (map > 0f && map < 4f || glow > 0f && glow < 4f || fine > 0f && fine < 4f && m.GetTexture("_DetailMap") != null) return "second set of coordinates";
                }
            }
            // turned and then scaled by a parent: no scale describes it
            var w = r.transform.localToWorldMatrix;
            Vector3 x = ((Vector3)w.GetColumn(0)).normalized, y = ((Vector3)w.GetColumn(1)).normalized, z = ((Vector3)w.GetColumn(2)).normalized;
            if (Mathf.Abs(Vector3.Dot(x, y)) + Mathf.Abs(Vector3.Dot(x, z)) + Mathf.Abs(Vector3.Dot(y, z)) > 0.01f) return "skewed";
            Vector3 s = Scale(r.transform);
            return Mathf.Min(s.x, Mathf.Min(s.y, s.z)) < 1e-4f ? "flat" : null;
        }

        private static Vector3 Scale(Transform t)
        {
            var w = t.localToWorldMatrix;
            return new Vector3(((Vector3)w.GetColumn(0)).magnitude, ((Vector3)w.GetColumn(1)).magnitude, ((Vector3)w.GetColumn(2)).magnitude);
        }

        internal static int Triangles(Mesh m)
        {
            long n = 0;
            for (int s = 0; s < m.subMeshCount; s++) n += m.GetIndexCount(s);
            return (int)(n / 3);
        }

        private static string Label(MeshRenderer r) => r.name == "RS_Visual" && r.transform.parent != null ? r.transform.parent.name + "/" + r.name : r.name;

        private static void Leave(Report report, MeshRenderer r, Mesh mesh, string why)
        {
            var row = report.Left.Find(x => x.Note == why && x.Name == Label(r));
            if (row == null) report.Left.Add(row = new Row { Name = Label(r), Note = why, Before = Triangles(mesh) });
            row.Objects++;
        }

        // ------------------------------------------------------------------ layers

        /// <summary>A layer over the whole map, cut into squares. The first square stays on the old object, the others are new children at the end.</summary>
        private static List<(LR2LodMesh, MeshRenderer)> Squares(LR2LodMesh m, MeshRenderer r, Report report)
        {
            var squares = new SortedDictionary<(int, int), List<int>[]>();
            var w = r.transform.localToWorldMatrix;
            for (int s = 0; s < m.Tris.Length; s++)
                for (int t = 0; t + 2 < m.Tris[s].Length; t += 3)
                {
                    Vector3 c = w.MultiplyPoint3x4((m.P[m.Tris[s][t]] + m.P[m.Tris[s][t + 1]] + m.P[m.Tris[s][t + 2]]) / 3f);
                    var key = (Mathf.FloorToInt(c.x / Cell), Mathf.FloorToInt(c.z / Cell));
                    if (!squares.TryGetValue(key, out var lists)) squares[key] = lists = m.Tris.Select(_ => new List<int>()).ToArray();
                    lists[s].Add(t / 3);
                }
            var result = new List<(LR2LodMesh, MeshRenderer)>();
            var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
            foreach (var (key, lists) in squares)
            {
                var on = r;
                if (result.Count > 0) on = Child(r, $"LR2D_{r.name}_{key.Item1}_{key.Item2}", r.transform, flags, report);
                result.Add((m.Part($"{m.Name}_{key.Item1}_{key.Item2}", lists), on));
            }
            return result;
        }

        private static MeshRenderer Child(MeshRenderer like, string name, Transform under, StaticEditorFlags flags, Report report)
        {
            var go = new GameObject(name) { layer = like.gameObject.layer };
            go.transform.SetParent(under, false);
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = like.sharedMaterials;
            r.shadowCastingMode = like.shadowCastingMode;
            r.receiveShadows = like.receiveShadows;
            r.lightProbeUsage = like.lightProbeUsage;
            r.reflectionProbeUsage = like.reflectionProbeUsage;
            r.renderingLayerMask = like.renderingLayerMask;
            r.motionVectorGenerationMode = like.motionVectorGenerationMode;
            r.rayTracingMode = like.rayTracingMode;
            GameObjectUtility.SetStaticEditorFlags(go, flags);
            report.Children++;
            return r;
        }

        // ------------------------------------------------------------------ writing

        private static void Finish(Job j, Report report)
        {
            var row = new Row { Name = j.Name, Objects = j.Objects.Count, Before = j.From.Count, Bytes = j.From.Bytes };
            if (j.Failed != null || j.Result == null)
            {
                report.Problems.Add($"{j.Name}: {j.Failed}");
                if (!j.Must) return;
                j.Result = new LR2MeshReduce.Result();
                j.Result.Levels.Add(new LR2MeshReduce.Level { Tris = j.From.Tris, Count = j.From.Count });
            }
            var levels = Enumerable.Range(0, LR2MeshReduce.Useful(j.Result)).ToList();
            int last = j.Result.Levels[levels[^1]].Count;
            if (!j.Must && last > 0.7f * j.From.Count) { row.Note = "nothing to win"; report.Left.Add(row); return; }

            foreach (int l in levels)
            {
                row.Triangles.Add(j.Result.Levels[l].Count);
                row.Error.Add(j.Result.Levels[l].Error);
                row.At.Add(l == 0 ? 0f : j.First * (1 << (l - 1)));
            }
            row.Misses = LR2MeshOrder.Misses(j.From.Tris[0]);
            row.MissesAfter = LR2MeshOrder.Misses(LR2MeshOrder.Triangles(j.Result.Levels[0].Tris[0]));
            report.Own.Add(row);

            // the still things of a map were one big mesh that no script can read; what could be read before can be read after
            bool batched = Batched(j.Objects[0]);
            bool readable = j.From.Readable && !batched;
            if (j.Group != null) { InGroup(j, row, levels, readable, report); return; }

            var mesh = j.From.Write(j.Result, j.Scale, j.World, levels, j.First, j.Diameter, readable, out row.BytesAfter);
            Check(mesh, j, levels, report);
            foreach (var r in j.Objects)
            {
                r.GetComponent<MeshFilter>().sharedMesh = mesh;       // the collider beside it keeps the old mesh
                if (levels.Count < 2 || !Batched(r)) continue;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, GameObjectUtility.GetStaticEditorFlags(r.gameObject) & ~StaticEditorFlags.BatchingStatic);
                report.Unbatched++;
            }
        }

        private static void Check(Mesh mesh, Job j, List<int> levels, Report report)
        {
            if (mesh.lodCount != levels.Count) { report.Problems.Add($"{j.Name}: {mesh.lodCount} levels instead of {levels.Count}"); return; }
            for (int s = 0; s < mesh.subMeshCount; s++)
                for (int l = 0; l < levels.Count; l++)
                {
                    uint has = levels.Count > 1 ? mesh.GetLod(s, l).indexCount : mesh.GetIndexCount(s);
                    if (has != j.Result.Levels[levels[l]].Tris[s].Length) report.Problems.Add($"{j.Name}: part {s} level {l} has {has} indices");
                }
        }

        /// <summary>Debris that ends at a distance: the group stays, more levels go in as children. All of them may be batched, each is a plain mesh.</summary>
        private static void InGroup(Job j, Row row, List<int> levels, bool readable, Report report)
        {
            var r = j.Objects[0];
            float end = j.Group.GetLODs()[0].screenRelativeTransitionHeight;
            var lods = new LOD[levels.Count];
            for (int i = 0; i < levels.Count; i++)
            {
                var mesh = j.From.Write(j.Result, j.Scale, j.World, new[] { levels[i] }, 0f, 0f, readable, out int bytes);
                mesh.name = i == 0 ? j.From.Name : j.From.Name + "_L" + i;
                row.BytesAfter += bytes;
                var on = i == 0 ? r : Child(r, "LR2D_L" + i, r.transform, GameObjectUtility.GetStaticEditorFlags(r.gameObject), report);
                on.GetComponent<MeshFilter>().sharedMesh = mesh;
                float until = i + 1 < levels.Count ? Share(j.Group, j.First * (1 << (levels[i + 1] - 1))) : end;
                lods[i] = new LOD(until, new Renderer[] { on }) { fadeTransitionWidth = Fade };
            }
            for (int i = lods.Length - 2; i >= 0; i--) lods[i].screenRelativeTransitionHeight = Mathf.Max(lods[i].screenRelativeTransitionHeight, lods[i + 1].screenRelativeTransitionHeight * 1.02f);
            j.Group.fadeMode = LODFadeMode.CrossFade;     // the end was a hard cut
            j.Group.animateCrossFading = false;
            j.Group.SetLODs(lods);                        // its size and middle stay as they are
        }

        // ------------------------------------------------------------------ report

        internal static string Table(Report r)
        {
            var t = new StringBuilder();
            string F(double v, string f = "0.#") => v.ToString(f, CultureInfo.InvariantCulture);
            string Levels(Row x) => string.Join(" / ", x.Triangles);
            long[] sum = new long[Most + 1];
            long bytes = 0, after = 0;
            foreach (var x in r.Own)
            {
                sum[0] += (long)x.Before * x.Objects;
                for (int l = 0; l < Most; l++) sum[l + 1] += (long)x.Triangles[Mathf.Min(l, x.Triangles.Count - 1)] * x.Objects;
                bytes += x.Bytes; after += x.BytesAfter;
            }
            t.AppendLine($"== {r.Map}: own meshes with levels {r.Own.Count}, objects {r.Own.Sum(x => x.Objects)}, out of static batching {r.Unbatched}, new children {r.Children}, small casters off {r.ShadowsOff}, {F(r.Seconds)} s, problems {r.Problems.Count}");
            t.AppendLine($"   triangles before {sum[0]}, at one level all {string.Join(" / ", sum.Skip(1))}; memory of these meshes {F(bytes / 1048576.0, "0.00")} MB before, {F(after / 1048576.0, "0.00")} MB after");
            t.AppendLine("objects\ttriangles\tlevels\terror mm\tfrom m\tvertices per triangle\tKB\tname");
            foreach (var x in r.Own.OrderByDescending(x => (long)x.Before * x.Objects))
                t.AppendLine($"{x.Objects}\t{x.Before}\t{Levels(x)}\t{string.Join(" / ", x.Error.Select(e => F(e * 1000)))}\t{string.Join(" / ", x.At.Select(a => F(a)))}\t{F(x.Misses, "0.00")} to {F(x.MissesAfter, "0.00")}\t{x.Bytes / 1024} to {x.BytesAfter / 1024}\t{x.Name}{(x.Note.Length > 0 ? "  (" + x.Note + ")" : "")}");
            t.AppendLine("-- props of the packs: error of each level against the first, distances before and after");
            foreach (var x in r.Props.OrderByDescending(x => (long)x.Before * x.Objects))
                t.AppendLine($"{x.Objects}\t{Levels(x)}\t{string.Join(" / ", x.Error.Select(e => F(e * 1000)))}\t{x.Note}\t{x.Name}");
            t.AppendLine("-- over " + Enough + " triangles and left as they are");
            foreach (var x in r.Left.OrderByDescending(x => (long)x.Before * x.Objects)) t.AppendLine($"{x.Objects}\t{x.Before}\t{x.Name}\t{x.Note}");
            foreach (string p in r.Problems) t.AppendLine("PROBLEM " + p);
            return t.ToString();
        }
    }
}
