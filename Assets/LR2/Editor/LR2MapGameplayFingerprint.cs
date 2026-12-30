using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.EditorTools
{
    /// <summary>
    /// Map overhaul guard (12-13, user: "complete overhaul of the maps ... regen all maps"). The maps are also the HLI
    /// research bench, so a visual overhaul must not move anything bots or players collide with, stand on or use.
    /// Dumps, per map scene: every enabled collider (type, layer, trigger, world bounds, shape, rotation, scale, resolved
    /// surface, path), every spawn / tactical / cover / flag point, the serialized values of gameplay components
    /// (destructible props, fire hazards, kill zones, ammo crates, flags, spawns, nav links), every nav mesh obstacle and
    /// rigidbody, a nav mesh triangulation checksum and the nav mesh asset hashes.
    /// Lines are sorted, so two dumps compare with Tools/map_fingerprint_diff.py.
    /// Batch: Unity -batchmode -projectPath . -executeMethod LR2.EditorTools.LR2MapGameplayFingerprint.DumpBatch
    ///        -lr2FingerprintLabel &lt;label&gt; -quit   (writes Logs/LR2_MapFingerprint/&lt;label&gt;/)
    /// </summary>
    public static class LR2MapGameplayFingerprint
    {
        private static readonly string[] Scenes =
        {
            LR2MapBuilder.ScenePath, LR2MapBuilder.DeadsectorScenePath, LR2MapBuilder.FoundryScenePath,
            LR2MapBuilder.TestRangeScenePath, LR2MapBuilder.AimLabScenePath, LR2MapBuilder.ManhattanScenePath
        };

        [MenuItem("LR2/QA/Gameplay Fingerprint (all maps)", priority = 61)]
        public static void DumpMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Dump(Label());
        }

        public static void DumpBatch()
        {
            int code = 0;
            try { Dump(Label()); }
            catch (Exception e) { Debug.LogError("[LR2Fingerprint] FAILED: " + e); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static string Label()
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-lr2FingerprintLabel");
            return i >= 0 && i + 1 < a.Length && !string.IsNullOrWhiteSpace(a[i + 1]) ? a[i + 1] : DateTime.Now.ToString("MMdd_HHmm");
        }

        private static string F(float v) => v.ToString("F3", CultureInfo.InvariantCulture);
        private static string V(Vector3 v) => F(v.x) + "," + F(v.y) + "," + F(v.z);

        public static void Dump(string label)
        {
            string dir = Path.Combine("Logs", "LR2_MapFingerprint", label);
            Directory.CreateDirectory(dir);
            var summary = new StringBuilder();
            foreach (var path in Scenes)
            {
                if (!File.Exists(path)) { summary.AppendLine(path + ": missing"); continue; }
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                Physics.SyncTransforms();
                string map = Path.GetFileNameWithoutExtension(path);
                var lines = SceneLines();
                string nav = lines[lines.Count - 1];
                File.WriteAllLines(Path.Combine(dir, map + ".txt"), lines);
                summary.AppendLine(map + ": colliders " + lines.Count(x => x.StartsWith("C|")) + ", points " + lines.Count(x => x.StartsWith("P|"))
                                   + ", components " + lines.Count(x => x.StartsWith("J|")) + ", obstacles " + lines.Count(x => x.StartsWith("O|"))
                                   + ", bodies " + lines.Count(x => x.StartsWith("R|")) + ", " + nav);
            }
            foreach (var f in Directory.GetFiles("Assets/LR2/Scenes", "*_NavMesh.asset").OrderBy(x => x, StringComparer.Ordinal))
                summary.AppendLine(Path.GetFileName(f) + " sha1 " + Sha1(f));
            File.WriteAllText(Path.Combine(dir, "summary.txt"), summary.ToString());
            Debug.Log("[LR2Fingerprint] wrote " + dir + "\n" + summary);
        }

        /// <summary>The lines of the scene that is open now, sorted, the nav mesh last. 12-23: also used by LR2MapSite, which compares a map before
        /// and after it has got its closed blast site.</summary>
        internal static List<string> SceneLines()
        {
            var lines = new List<string>();

            foreach (var c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
            {
                if (!c.enabled) continue;
                var t = c.transform;
                string shape;
                switch (c)
                {
                    case BoxCollider bc: shape = "box " + V(bc.center) + " " + V(bc.size); break;
                    case SphereCollider sc: shape = "sphere " + V(sc.center) + " r" + F(sc.radius); break;
                    case CapsuleCollider cc: shape = "capsule " + V(cc.center) + " r" + F(cc.radius) + " h" + F(cc.height) + " d" + cc.direction; break;
                    case MeshCollider mc: shape = "mesh v" + (mc.sharedMesh != null ? mc.sharedMesh.vertexCount : 0) + " convex" + (mc.convex ? 1 : 0)
                                                  + (mc.sharedMesh != null ? " mb" + V(mc.sharedMesh.bounds.center) + "/" + V(mc.sharedMesh.bounds.size) : ""); break;
                    case TerrainCollider tc: shape = "terrain " + TerrainChecksum(tc.terrainData); break;
                    default: shape = c.GetType().Name; break;
                }
                var b = c.bounds;
                // S = the surface bullets and footsteps resolve to (SurfaceIdentifier, else material / object-name keywords),
                // so a material swap that would change impact sounds shows up as a difference.
                lines.Add("C|" + c.GetType().Name + "|L" + c.gameObject.layer + "|T" + (c.isTrigger ? 1 : 0) + "|" + V(b.center) + "|" + V(b.size)
                          + "|" + shape + "|rot " + V(t.rotation.eulerAngles) + "|scl " + V(t.lossyScale)
                          + "|S" + LR2.Combat.SurfaceDetector.Detect(c) + "|" + PathOf(t));
            }

            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
            {
                if (mb == null) continue;
                string n = mb.GetType().Name;
                if (n == "SpawnPoint" || n == "TacticalPoint" || n.Contains("Cover") || n.Contains("Flag") || n.Contains("AmmoCrate") || n.Contains("NavMeshLink") || n.Contains("OffMeshLink"))
                    lines.Add("P|" + n + "|" + V(mb.transform.position) + "|yaw " + F(mb.transform.eulerAngles.y));
                // Gameplay components: every serialized value (object references reduced to "#": instance ids change per load).
                if (n == "DestructibleProp" || n == "FireHazard" || n == "KillZone" || n == "AmmoCrate" || n == "FlagAnchor" || n == "FlagZoneController"
                    || n == "SpawnPoint" || n.Contains("NavMeshLink"))   // SurfaceIdentifier: its effect is the S field of each C line
                    lines.Add("J|" + n + "|" + PathOf(mb.transform) + "|" + V(mb.transform.position) + "|"
                              + System.Text.RegularExpressions.Regex.Replace(EditorJsonUtility.ToJson(mb), "\"instanceID\":-?\\d+", "\"instanceID\":#"));
            }
            foreach (var o in UnityEngine.Object.FindObjectsByType<NavMeshObstacle>(FindObjectsInactive.Exclude))
            {
                if (!o.enabled) continue;
                lines.Add("O|" + PathOf(o.transform) + "|" + o.shape + "|c " + V(o.center) + "|s " + V(o.size) + "|r " + F(o.radius) + " h " + F(o.height)
                          + "|carve " + (o.carving ? 1 : 0) + "|pos " + V(o.transform.position) + "|rot " + V(o.transform.rotation.eulerAngles) + "|scl " + V(o.transform.lossyScale));
            }
            foreach (var rb in UnityEngine.Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude))
                lines.Add("R|" + PathOf(rb.transform) + "|kin " + (rb.isKinematic ? 1 : 0) + "|m " + F(rb.mass) + "|pos " + V(rb.transform.position));
            lines.Sort(StringComparer.Ordinal);
            var tri = NavMesh.CalculateTriangulation();
            double sum = 0;
            foreach (var v in tri.vertices) sum += Math.Round(v.x * 100) * 3 + Math.Round(v.y * 100) * 5 + Math.Round(v.z * 100) * 7;
            string nav = "N|nav verts " + tri.vertices.Length + "|idx " + tri.indices.Length + "|sum " + sum.ToString("F0", CultureInfo.InvariantCulture);
            lines.Add(nav);
            return lines;
        }

        private static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (var p = t.parent; p != null; p = p.parent) sb.Insert(0, p.name + "/");
            return sb.ToString();
        }

        private static string TerrainChecksum(TerrainData td)
        {
            if (td == null) return "none";
            int r = td.heightmapResolution;
            var h = td.GetHeights(0, 0, r, r);
            double s = 0;
            for (int y = 0; y < r; y++)
                for (int x = 0; x < r; x++)
                    s += Math.Round(h[y, x] * 100000.0) * (1 + ((x * 31 + y * 17) % 13));
            return "res" + r + " size " + V(td.size) + " sum " + s.ToString("F0", CultureInfo.InvariantCulture);
        }

        private static string Sha1(string file)
        {
            using (var sha = SHA1.Create())
            using (var fs = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").Substring(0, 16);
        }
    }
}
