using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// B424 research, changes nothing: <c>-lr2TinDump dir</c> (with <c>-lr2Look</c>) loads the four maps one after another and writes every
    /// solid collider with its size, surface and material, the spawn, cover and tactical points and the lights, and for every wall-like box
    /// who can see each side and whether it shields a spawn point; then quits.
    /// </summary>
    internal sealed class LR2TinDump : MonoBehaviour
    {
        private static bool s_started;

        internal static void Ensure()
        {
            if (s_started || !LR2RunFlags.HasFlag("-lr2TinDump")) return;
            s_started = true;
            var go = new GameObject("[LR2 Tin Dump]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2TinDump>();
        }

        private static string F(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);
        private static string V(Vector3 v) => F(v.x) + "\t" + F(v.y) + "\t" + F(v.z);

        private IEnumerator Start()
        {
            string dir = LR2RunFlags.Text("-lr2TinDump", ".");
            Directory.CreateDirectory(dir);
            yield return new WaitForSecondsRealtime(3f);
            foreach (string map in new[] { "LR2_Saltworks", "LR2_Foundry", "LR2_Deadsector", "LR2_TestRange" })
            {
                SceneManager.LoadScene(map);
                yield return new WaitForSecondsRealtime(9f);
                Physics.SyncTransforms();
                try { Dump(dir, map); }
                catch (System.Exception e) { Debug.LogWarning("[LR2] TIN dump failed on " + map + ": " + e); }
                Debug.Log("[LR2] TIN dumped " + map);
            }
            Application.Quit();
        }

        private static void Dump(string dir, string map)
        {
            var scene = SceneManager.GetActiveScene();
            var cols = new List<Collider>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var c in root.GetComponentsInChildren<Collider>(false))
                {
                    if (c.isTrigger || (LR2Layers.EnvironmentMask & (1 << c.gameObject.layer)) == 0 || c is TerrainCollider) continue;
                    if (!c.enabled && c.GetComponent<CellWall>() == null) continue;
                    cols.Add(c);
                }

            // places a soldier can stand: a 2.5 m grid over the navigation mesh
            var stand = new List<Vector3>();
            var tri = NavMesh.CalculateTriangulation();
            var seen = new HashSet<Vector3Int>();
            for (int i = 0; i + 2 < tri.indices.Length; i += 3)
            {
                Vector3 a = tri.vertices[tri.indices[i]], b = tri.vertices[tri.indices[i + 1]], c = tri.vertices[tri.indices[i + 2]];
                int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max((b - a).magnitude, (c - a).magnitude) / 1.2f));
                for (int u = 0; u <= n; u++)
                    for (int w = 0; u + w <= n; w++)
                    {
                        Vector3 p = a + (b - a) * (u / (float)n) + (c - a) * (w / (float)n);
                        var key = new Vector3Int(Mathf.FloorToInt(p.x / 2.5f), Mathf.FloorToInt(p.y / 2f), Mathf.FloorToInt(p.z / 2.5f));
                        if (seen.Add(key)) stand.Add(p);
                    }
            }

            var spawns = new List<SpawnPoint>();
            foreach (var root in scene.GetRootGameObjects()) spawns.AddRange(root.GetComponentsInChildren<SpawnPoint>(false));

            Light sun = null;
            var lights = new List<Light>();
            var sb = new StringBuilder("kind\tname\tx\ty\tz\ta\tb\tc\n");
            foreach (var l in Object.FindObjectsByType<Light>())
            {
                if (l.type == LightType.Directional) { if (l.enabled && (sun == null || l.intensity > sun.intensity)) sun = l; continue; }
                lights.Add(l);
                sb.Append("light\t").Append(l.name).Append('\t').Append(V(l.transform.position)).Append('\t').Append(F(l.intensity)).Append('\t').Append(F(l.range)).Append('\t').Append(l.enabled ? l.type.ToString() : "off").Append('\n');
            }
            Vector3 toSun = sun != null ? -sun.transform.forward : Vector3.up;
            sb.Append("sun\t-\t").Append(V(toSun)).Append('\t').Append(sun != null ? F(sun.intensity) : "0").Append("\t0\t0\n");
            foreach (var s in spawns) sb.Append("spawn\t").Append(s.name).Append('\t').Append(V(s.transform.position)).Append('\t').Append(s.team).Append("\t0\t0\n");
            foreach (var s in Object.FindObjectsByType<LR2.AI.CoverPoint>()) sb.Append("cover\t").Append(s.name).Append('\t').Append(V(s.transform.position)).Append("\t0\t0\t0\n");
            foreach (var s in Object.FindObjectsByType<LR2.AI.TacticalPoint>()) sb.Append("tactical\t").Append(s.name).Append('\t').Append(V(s.transform.position)).Append("\t0\t0\t0\n");
            foreach (var s in stand) sb.Append("stand\t-\t").Append(V(s)).Append("\t0\t0\t0\n");
            foreach (var w in Resources.FindObjectsOfTypeAll<WeaponDefinition>()) sb.Append("weapon\t").Append(w.name).Append("\t0\t0\t0\t").Append(F(w.penetrationDepth)).Append('\t').Append(F(w.penetrationDamageScale)).Append("\t0\n");
            File.WriteAllText(Path.Combine(dir, "points_" + map + ".tsv"), sb.ToString());

            var wb = new StringBuilder("id\tpath\tshape\tcx\tcy\tcz\tsx\tsy\tsz\tyaw\tlayer\tsurface\tmaterial\tshader\touter\tdrawn\twall\tcell\tstandA\tstandB\tsunA\tsunB\tlampA\tlampB\tspawnShield\tspawnNear\n");
            for (int id = 0; id < cols.Count; id++)
            {
                var col = cols[id];
                var t = col.transform;
                var box = col as BoxCollider;
                Vector3 centre, size;
                float yaw = t.eulerAngles.y;
                if (box != null)
                {
                    centre = t.TransformPoint(box.center);
                    size = Vector3.Scale(box.size, t.lossyScale);
                    size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                }
                else { centre = col.bounds.center; size = col.bounds.size; yaw = 0f; }
                var mr = col.GetComponent<MeshRenderer>();
                var drawn = mr != null ? mr : col.GetComponentInChildren<MeshRenderer>();
                if (drawn == null) drawn = col.GetComponentInParent<MeshRenderer>();
                var mat = drawn != null ? drawn.sharedMaterial : null;
                bool outer = box != null && CellWall.IsOuterWall(t);
                bool wall = box != null && CellWall.IsWallShape(t, box, out _);
                wb.Append(id).Append('\t').Append(WallBreach.PathOf(t, true)).Append('\t').Append(col.GetType().Name).Append('\t').Append(V(centre)).Append('\t').Append(V(size)).Append('\t').Append(F(yaw))
                    .Append('\t').Append(LayerMask.LayerToName(col.gameObject.layer)).Append('\t').Append(SurfaceDetector.Detect(col)).Append('\t').Append(mat != null ? mat.name : "-").Append('\t')
                    .Append(mat != null && mat.shader != null ? mat.shader.name : "-").Append('\t').Append(outer ? 1 : 0).Append('\t').Append(mr != null ? "own" : drawn != null ? "other" : "-").Append('\t')
                    .Append(wall ? 1 : 0).Append('\t').Append(col.GetComponent<CellWall>() != null ? 1 : 0);

                int standA = 0, standB = 0, shield = 0;
                int sunA = 0, sunB = 0, lampA = 0, lampB = 0;
                float spawnNear = 999f;
                if (box != null && Mathf.Min(size.x, size.z) <= 0.65f && size.y >= 0.7f && Mathf.Max(size.x, size.z) >= 0.7f)
                {
                    bool thinX = size.x < size.z;
                    Vector3 normal = Vector3.ProjectOnPlane(thinX ? t.right : t.forward, Vector3.up).normalized;
                    Vector3 along = Vector3.Cross(Vector3.up, normal);
                    float len = thinX ? size.z : size.x, half = (thinX ? size.x : size.z) * 0.5f;
                    var samples = new List<Vector3>();
                    for (int i = 0; i < 5; i++)
                        for (int j = 0; j < 3; j++) samples.Add(centre + along * ((i + 0.5f) / 5f - 0.5f) * len + Vector3.up * ((j + 0.5f) / 3f - 0.5f) * size.y);

                    foreach (var p in stand)
                    {
                        Vector3 eye = p + Vector3.up * 1.6f;
                        if ((eye - centre).sqrMagnitude > 25f * 25f) continue;
                        float side = Vector3.Dot(eye - centre, normal);
                        if (Mathf.Abs(side) < half + 0.2f) continue;
                        for (int k = 1; k < samples.Count; k += 3)     // the middle row
                        {
                            Vector3 face = samples[k] + normal * Mathf.Sign(side) * (half + 0.02f);
                            if (Physics.Linecast(eye, face, out var h, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) && h.collider != col) continue;
                            if (side > 0f) standA++; else standB++;
                            break;
                        }
                    }
                    foreach (var s in spawns)
                    {
                        Vector3 sp = s.transform.position;
                        float d = Vector3.Distance(sp, centre);
                        spawnNear = Mathf.Min(spawnNear, d);
                        if (d > 45f) continue;
                        bool hit = false;
                        foreach (float h in new[] { 0.5f, 1.1f, 1.65f })
                        {
                            Vector3 from = sp + Vector3.up * h;
                            foreach (var target in samples)
                            {
                                Vector3 way = target - from;
                                float dist = way.magnitude;
                                way /= dist;
                                if (!Physics.Raycast(from, way, out var first, dist + 1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || first.collider != col) continue;
                                Vector3 far = first.point + way * 2f;
                                if (!col.Raycast(new Ray(far, -way), out var exit, 2f)) continue;
                                float free = Physics.Raycast(exit.point + way * 0.02f, way, out var next, 40f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? next.distance : 40f;
                                if (free >= 3f) { hit = true; break; }
                            }
                            if (hit) break;
                        }
                        if (hit) shield++;
                    }
                    for (int side = 0; side < 2; side++)
                    {
                        Vector3 n = side == 0 ? normal : -normal;
                        int lit = 0, lamps = 0;
                        if (Vector3.Dot(n, toSun) > 0.15f)
                            foreach (var sm in samples)
                                if (!Physics.Raycast(sm + n * (half + 0.03f), toSun, 120f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) lit++;
                        foreach (var l in lights)
                        {
                            Vector3 d = l.transform.position - centre;
                            float ahead = Vector3.Dot(d, n);
                            if (!l.enabled || ahead < half + 0.1f || d.magnitude > Mathf.Min(l.range, 12f)) continue;
                            if (!Physics.Linecast(centre + n * (half + 0.05f), l.transform.position, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) lamps++;
                        }
                        if (side == 0) { sunA = lit; lampA = lamps; } else { sunB = lit; lampB = lamps; }
                    }
                }
                wb.Append('\t').Append(standA).Append('\t').Append(standB).Append('\t').Append(sunA).Append('\t').Append(sunB).Append('\t').Append(lampA).Append('\t').Append(lampB)
                    .Append('\t').Append(shield).Append('\t').Append(F(spawnNear)).Append('\n');
            }
            File.WriteAllText(Path.Combine(dir, "walls_" + map + ".tsv"), wb.ToString());
        }
    }
}
