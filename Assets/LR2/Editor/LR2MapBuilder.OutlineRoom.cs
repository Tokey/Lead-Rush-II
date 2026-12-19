using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.Core;
using LR2.Game;
using LR2.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LR2.EditorTools
{
    /// <summary>
    /// B341 (B335 follow-up: the organic outlines still read roundish): measures, for every outline point of a built map, how far
    /// the line could move INTO the map before it meets a building, prop or spawn (room for a bay), and how far OUT there is still
    /// walkable ground under it (room for a lobe). Also lists solid things whose centre lies outside the outline (cut off by the
    /// clip strip) and stretches of the line with no ground just inside it. Writes Logs/LR2_OutlineRoom/&lt;map&gt;.json.
    /// Batch: -executeMethod LR2.EditorTools.LR2MapBuilder.OutlineRoomBatch [-lr2Maps a,b].
    /// </summary>
    public static partial class LR2MapBuilder
    {
        public static void OutlineRoomBatch()
        {
            bool ok = true;
            try
            {
                var a = System.Environment.GetCommandLineArgs();
                int i = System.Array.IndexOf(a, "-lr2Maps");
                string maps = "," + (i >= 0 && i + 1 < a.Length ? a[i + 1].ToLowerInvariant() : "saltworks,deadsector,foundry,testrange") + ",";
                if (maps.Contains(",saltworks,")) ok &= OutlineRoom("Saltworks", SaltworksOutline);
                if (maps.Contains(",deadsector,")) ok &= OutlineRoom("Deadsector", B335DeadsectorOutline);
                if (maps.Contains(",foundry,")) ok &= OutlineRoom("Foundry", B335FoundryOutline);
                if (maps.Contains(",testrange,")) ok &= OutlineRoom("TestRange", B335TestRangeOutline);
            }
            catch (System.Exception ex) { Debug.LogError("[LR2] Outline room failed: " + ex); ok = false; }
            Debug.Log($"[LR2] Outline room: {(ok ? "SUCCESS" : "FAILED")}");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Parts of the edge itself (they move with the line), never obstacles or ground.</summary>
        private static bool IsEdgePart(Transform t) =>
            IsUnderName(t, "Boundary") || IsUnderName(t, "EdgeCover") || IsUnderName(t, "PlayerClip") || t.gameObject.layer == LR2Layers.PlayerClip;

        internal static bool OutlineRoom(string map, Vector2[] outline)
        {
            var scene = EditorSceneManager.OpenScene($"Assets/LR2/Scenes/LR2_{map}.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            OutlineBoundsOf(outline, out var min, out var max);

            // obstacles: solid things inside the near area that stand up from the ground (not floors, roofs or far skyline)
            var obstacles = new List<Bounds>();
            var outside = new List<string>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var c in root.GetComponentsInChildren<Collider>(false))
                {
                    if (c == null || !c.enabled || c.isTrigger || c is TerrainCollider || IsEdgePart(c.transform)) continue;
                    var b = c.bounds;
                    if (b.size.y < 0.3f || b.min.y > 2.5f || b.max.y < -0.5f) continue;
                    if (b.size.x > 40f || b.size.z > 40f) continue;                           // ground slabs
                    if (b.center.x < min.x - 6f || b.center.x > max.x + 6f || b.center.z < min.y - 6f || b.center.z > max.y + 6f) continue;
                    obstacles.Add(b);
                    var p = new Vector2(b.center.x, b.center.z);
                    if (!PointInPolygon(outline, p)) outside.Add($"{NamePath(c.transform)} at ({p.x:F1}, {p.y:F1}), {DistanceToOutline(outline, p):F1} m out");
                }
            foreach (var root in scene.GetRootGameObjects())
                foreach (var sp in root.GetComponentsInChildren<SpawnPoint>(true))
                    obstacles.Add(new Bounds(sp.transform.position, new Vector3(4f, 2f, 4f)));   // keep 2 m more around spawns

            bool Blocked(Vector2 q)
            {
                foreach (var b in obstacles)
                    if (q.x > b.min.x - 1f && q.x < b.max.x + 1f && q.y > b.min.z - 1f && q.y < b.max.z + 1f) return true;
                return false;
            }

            bool Ground(Vector2 q)
            {
                var hits = Physics.RaycastAll(new Vector3(q.x, 40f, q.y), Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MinValue; bool edgeOnTop = false;
                foreach (var h in hits)
                {
                    if (h.normal.y < 0.7f || h.point.y > 1.6f) continue;
                    if (h.point.y > best) { best = h.point.y; edgeOnTop = IsEdgePart(h.collider.transform); }
                }
                if (best > float.MinValue && !edgeOnTop) return best > -1.2f;
                foreach (var h in hits)
                    if (!IsEdgePart(h.collider.transform) && h.normal.y >= 0.7f && h.point.y > -1.2f && h.point.y <= 1.6f) return true;
                return false;
            }

            float area = SignedArea(outline);
            int n = outline.Length;
            var sb = new StringBuilder();
            sb.Append("{\n  \"map\": \"").Append(map).Append("\", \"points\": [\n");
            for (int i = 0; i < n; i++)
            {
                Vector2 prev = outline[(i + n - 1) % n], v = outline[i], next = outline[(i + 1) % n];
                Vector2 outN = (OutwardNormal(prev, v, area) + OutwardNormal(v, next, area)).normalized;
                float inFree = 0f;
                for (float d = 0.5f; d <= 10f; d += 0.5f) { if (Blocked(v - outN * d)) break; inFree = d; }
                float outGround = 0f;
                for (float d = 0.5f; d <= 10f; d += 0.5f) { if (!Ground(v + outN * d)) break; outGround = d; }
                sb.Append($"    {{\"i\": {i}, \"x\": {v.x:F1}, \"z\": {v.y:F1}, \"inFree\": {inFree:F1}, \"outGround\": {outGround:F1}}}{(i < n - 1 ? "," : "")}\n");
            }
            // ground just inside the line, every 2 m
            int holes = 0;
            var holeList = new List<string>();
            for (int i = 0; i < n; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % n];
                Vector2 outN = OutwardNormal(a, b, area);
                float len = (b - a).magnitude;
                for (float s = 0.5f; s < len; s += 2f)
                {
                    var q = a + (b - a) * (s / len) - outN * 1.0f;
                    if (!Ground(q)) { holes++; if (holeList.Count < 20) holeList.Add($"({q.x:F1}, {q.y:F1})"); }
                }
            }
            sb.Append("  ],\n  \"outsideSolids\": [").Append(string.Join(", ", outside.ConvertAll(s => "\"" + s.Replace("\"", "'") + "\""))).Append("],\n");
            sb.Append($"  \"groundHolesInside\": {holes}, \"holeSamples\": [\"{string.Join("\", \"", holeList)}\"]\n}}\n");
            Directory.CreateDirectory("Logs/LR2_OutlineRoom");
            File.WriteAllText($"Logs/LR2_OutlineRoom/{map}.json", sb.ToString());
            Debug.Log($"[LR2] B341 outline room {map}: {n} points, {outside.Count} solids outside the line, {holes} ground holes just inside");
            return true;
        }

        private static void OutlineBoundsOf(Vector2[] poly, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in poly) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        }

        private static string NamePath(Transform t)
        {
            var parts = new List<string>();
            for (var p = t; p != null && parts.Count < 4; p = p.parent) parts.Insert(0, p.name);
            return string.Join("/", parts);
        }
    }
}
