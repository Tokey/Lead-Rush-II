using System.Collections.Generic;
using System.Text;
using LR2.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace LR2.World
{
    public static partial class LR2Places
    {
        /// <summary>
        /// B420: the things of a war that has gone on for weeks, a set and a story for each map: sandbags and razor wire on the
        /// outer walls, torn nets and tarps that move in the wind, leaning poles with torn lines, wrecks behind the walls, litter at
        /// their feet, smoke on the skyline, birds. For the eye only: no collider. Every thing is measured after it is made
        /// (<see cref="War.Offends"/>) and dropped if a part of it stands where a soldier walks and no collider is.
        /// <c>-lr2NoWarThings</c> turns all of it off.
        /// </summary>
        private static void BuildWar(Scene_ map)
        {
            var war = new War(map);
            war.Plan();
            map.later.Add(war.Pump);
            if (LR2RunFlags.HasFlag("-lr2WarPerf")) map.home.gameObject.AddComponent<WarCost>().Init(map.name);
        }

        /// <summary>The materials of the war things. Few, so that the draws stay few.</summary>
        private enum M { Burlap, Rust, Burnt, Army, Wood, Concrete, Rubber, Paints, Canvas, Net, Wash, Count }

        /// <summary>Colours of the one matte material, as places along its picture.</summary>
        private enum Swatch { White, Red, Olive, Brass, Black, Khaki, Blue, Yellow, Tan, Grey }

        /// <summary>One thing as it is put down: triangles by material, in world metres. It stays or goes as a whole.</summary>
        private sealed partial class Item
        {
            public sealed class Buf
            {
                public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
                public readonly List<Vector2> uv = new List<Vector2>();
                public readonly List<float> loose = new List<float>();      // cloth: how far the wind takes this point
                public readonly List<int> t = new List<int>();
            }

            public readonly Buf[] parts = new Buf[(int)M.Count];
            public string what;
            public bool shadow = true;
            public Matrix4x4 at = Matrix4x4.identity;

            public Buf Of(M m) => parts[(int)m] ?? (parts[(int)m] = new Buf());
        }

        private sealed partial class War
        {
            private readonly bool s_warLog = LR2RunFlags.HasFlag("-lr2WarLog");
            private readonly Scene_ map;
            private readonly System.Random rng;
            private readonly Queue<System.Action> jobs = new Queue<System.Action>();
            private readonly Dictionary<int, Item.Buf> merged = new Dictionary<int, Item.Buf>();
            private readonly Reach reach;
            private int kept, dropped, tris;
            private readonly Dictionary<string, int> gone = new Dictionary<string, int>();
            private readonly Dictionary<string, int> stayed = new Dictionary<string, int>();
            private double total, longest;

            public War(Scene_ map)
            {
                this.map = map;
                rng = new System.Random(WallBreach.StableHash(map.name + " war"));
                Survey();
                reach = new Reach(middle);
            }

            private float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            private bool Chance(float p) => rng.NextDouble() < p;

            private void Job(System.Action a) => jobs.Enqueue(a);

            /// <summary>Jobs of one frame: as many as fit in a few milliseconds.</summary>
            public void Pump()
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                waiting = false;
                while (jobs.Count > 0 && !waiting && sw.Elapsed.TotalMilliseconds < 9.0)
                {
                    var job = jobs.Dequeue();
                    double from = sw.Elapsed.TotalMilliseconds;
                    try { job(); }
                    catch (System.Exception e) { Debug.LogWarning("[LR2] War things: " + e); }
                    if (s_warLog && sw.Elapsed.TotalMilliseconds - from > 20.0) Debug.Log($"[LR2] WARSLOW|{map.name}|{job.Method.Name}|{sw.Elapsed.TotalMilliseconds - from:F0} ms");
                }
                total += sw.Elapsed.TotalMilliseconds;
                longest = System.Math.Max(longest, sw.Elapsed.TotalMilliseconds);
                if (jobs.Count > 0) { map.later.Add(Pump); return; }
                var text = new StringBuilder($"[LR2] War things ({map.name}): {kept} things, {tris} triangles, {total:F0} ms, longest frame {longest:F0} ms. Kept:");
                foreach (var p in stayed) text.Append($" {p.Key} {p.Value},");
                text.Append($" Removed by the check of walkable space: {dropped}");
                foreach (var p in gone) text.Append($", {p.Key} {p.Value}");
                Debug.Log(text.ToString());
            }

            private int unmeasured;

            /// <summary>Measures a thing and, if it may stay, adds it to the merged meshes: a job of its own.</summary>
            private void Put(Item it)
            {
                unmeasured++;
                Job(() => { unmeasured--; Measure(it); });
            }

            private void Measure(Item it)
            {
                if (Offends(it))
                {
                    dropped++;
                    gone.TryGetValue(it.what, out int g);
                    gone[it.what] = g + 1;
                    return;
                }
                kept++;
                if (s_warLog) LogAt(it);
                stayed.TryGetValue(it.what, out int s);
                stayed[it.what] = s + 1;
                for (int m = 0; m < (int)M.Count; m++)
                {
                    var b = it.parts[m];
                    if (b == null || b.v.Count == 0) continue;
                    bool moves = m == (int)M.Canvas || m == (int)M.Net || m == (int)M.Wash;
                    bool shadow = it.shadow && !moves;
                    int key = m * 4 + (shadow ? 1 : 0);      // one mesh across the map: fewer draws is worth more than culling half
                    if (!merged.TryGetValue(key, out var into)) merged[key] = into = new Item.Buf();
                    int from = into.v.Count;
                    into.v.AddRange(b.v);
                    into.n.AddRange(b.n);
                    into.uv.AddRange(b.uv);
                    into.loose.AddRange(b.loose);
                    foreach (int i in b.t) into.t.Add(from + i);
                    tris += b.t.Count / 3;
                }
            }

            private bool waiting;      // a picture is still being painted on the other threads

            /// <summary>For the pictures: where a thing is and a place from which it is seen.</summary>
            private void LogAt(Item it)
            {
                Bounds? all = null;
                foreach (var b in it.parts)
                    if (b != null)
                        foreach (var v in b.v) { if (all == null) all = new Bounds(v, Vector3.zero); else { var x = all.Value; x.Encapsulate(v); all = x; } }
                if (all == null) return;
                Vector3 c = all.Value.center;
                bool low = all.Value.max.y < 0.5f, big = all.Value.size.magnitude > 4f;
                float dist = low ? 1.5f : it.what.StartsWith("armoured") || it.what.StartsWith("burnt") || it.what == "field kitchen" ? 8f : big ? 4.5f : 2.8f;
                float up = low ? 1.4f - c.y : c.y > 4f ? -0.6f : 0.8f;
                float home = Mathf.Atan2(middle.z - c.z, middle.x - c.x);
                for (int k = 0; k < 16; k++)
                {
                    float a = home + (k + 1) / 2 * 0.39f * (k % 2 == 0 ? 1f : -1f);
                    Vector3 eye = c + new Vector3(Mathf.Cos(a) * dist, up, Mathf.Sin(a) * dist);
                    eye.y = Mathf.Max(eye.y, 0.6f);
                    Vector3 to = c + (eye - c).normalized * 0.5f;
                    if (Physics.CheckSphere(eye, 0.25f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || Physics.Linecast(eye, to, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    Debug.Log(string.Format(inv, "[LR2] WARAT|{0}|{1}|{2:F2}|{3:F2}|{4:F2}|{5:F2}|{6:F2}|{7:F2}", map.name, it.what, c.x, c.y, c.z, eye.x, eye.y, eye.z));
                    return;
                }
            }

            private void Finish()
            {
                if (unmeasured > 0) { Job(Finish); return; }
                foreach (var pair in merged)
                {
                    var p = pair;
                    Job(() =>
                    {
                        int m = p.Key / 4;
                        var b = p.Value;
                        var mesh = new Mesh { name = "LR2 war " + (M)m, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
                        mesh.SetVertices(b.v);
                        mesh.SetNormals(b.n);
                        mesh.SetUVs(0, b.uv);
                        mesh.SetTriangles(b.t, 0);
                        mesh.RecalculateTangents();
                        mesh.RecalculateBounds();
                        map.owned.Add(mesh);
                        bool moves = m == (int)M.Canvas || m == (int)M.Net || m == (int)M.Wash;
                        var go = Draw(map.home, "war " + (M)m, mesh, new[] { Skin((M)m) }, (p.Key & 1) == 1);
                        // only what is large and near stands in mirrors and ray-traced light
                        if (m != (int)M.Army && m != (int)M.Burnt && m != (int)M.Concrete && m != (int)M.Burlap)
                            go.GetComponent<MeshRenderer>().rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                        if (moves) go.AddComponent<WarCloth>().Init(mesh, b.v, b.loose);
                        else mesh.UploadMeshData(true);
                    });
                }
            }

            // ------------------------------------------------------------------------------- the check of walkable space

            private readonly Dictionary<(int, int, int), bool> walkedCell = new Dictionary<(int, int, int), bool>();

            /// <summary>Whether a soldier can stand with his feet 0.15 to 2.2 m under this point.</summary>
            private bool OverWalked(Vector3 p)
            {
                var key = (Mathf.FloorToInt(p.x * 5f), Mathf.FloorToInt(p.y * 5f), Mathf.FloorToInt(p.z * 5f));
                if (walkedCell.TryGetValue(key, out bool yes)) return yes;
                yes = false;
                for (float down = 0.2f; down < 2.4f && !yes; down += 0.6f)
                {
                    if (!NavMesh.SamplePosition(new Vector3(p.x, p.y - down, p.z), out var hit, 0.7f, NavMesh.AllAreas)) continue;
                    float over = p.y - hit.position.y, dx = hit.position.x - p.x, dz = hit.position.z - p.z;
                    // the walking mesh ends a soldier's radius short of the walls
                    if (over < 0.17f || over > 2.2f || dx * dx + dz * dz > 0.5f * 0.5f) continue;
                    yes = reach.Walked(hit.position);
                }
                walkedCell[key] = yes;
                return yes;
            }

            private readonly HashSet<(int, int, int)> measured = new HashSet<(int, int, int)>();

            /// <summary>One point of every 8 cm cell of a thing is measured; more would say the same.</summary>
            private bool Offends(Vector3 p) => measured.Add((Mathf.FloorToInt(p.x * 12f), Mathf.FloorToInt(p.y * 12f), Mathf.FloorToInt(p.z * 12f)))
                && !Physics.CheckSphere(p, 0.12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && OverWalked(p);

            /// <summary>Every triangle is sampled at its corners and, where it is long, in between.</summary>
            private bool Offends(Item it)
            {
                measured.Clear();
                foreach (var b in it.parts)
                {
                    if (b == null) continue;
                    for (int i = 0; i + 2 < b.t.Count; i += 3)
                    {
                        Vector3 a = b.v[b.t[i]], c = b.v[b.t[i + 1]], d = b.v[b.t[i + 2]];
                        float longSide = Mathf.Max((a - c).magnitude, (c - d).magnitude, (d - a).magnitude);
                        int n = Mathf.Min(24, Mathf.CeilToInt(longSide / 0.25f));
                        if (n <= 1) { if (Offends(a)) return true; continue; }
                        for (int u = 0; u <= n; u++)
                            for (int v = 0; v <= n - u; v++)
                                if (Offends(a + (c - a) * (u / (float)n) + (d - a) * (v / (float)n))) return true;
                    }
                }
                return false;
            }
        }
    }
}
