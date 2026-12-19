using System.Collections.Generic;
using System.IO;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.EditorTools
{
    /// <summary>
    /// B339 (user 12-19: "Test range feels too empty, add stuff. Make sure there are stuffs to get under cover in each map,
    /// destroyable ofc"): how far a player standing anywhere on a map is from cover. On a 1 m grid of walkable ground inside the
    /// map's outline it measures the distance to the nearest solid thing at least 0.8 m tall (crouch cover), and to the nearest
    /// BREAKABLE one (DestructibleProp, or a building wall that WallBreach turns into a breakable CellWall). Writes per map
    /// Logs/LR2_CoverAudit/&lt;map&gt;.json (share of ground more than 5 and 8 m from cover, the biggest empty patches) and a
    /// heat picture over the minimap. Batch: -executeMethod LR2.EditorTools.LR2MapBuilder.CoverAuditBatch [-lr2Maps a,b].
    /// </summary>
    public static partial class LR2MapBuilder
    {
        private struct CoverItem { public Collider col; public Bounds b; public bool breakable; public bool convexOk; }

        public static void CoverAuditBatch()
        {
            bool ok = true;
            try
            {
                var a = System.Environment.GetCommandLineArgs();
                int i = System.Array.IndexOf(a, "-lr2Maps");
                string maps = "," + (i >= 0 && i + 1 < a.Length ? a[i + 1].ToLowerInvariant() : "saltworks,deadsector,foundry,testrange") + ",";
                if (maps.Contains(",saltworks,")) ok &= CoverAudit("Saltworks", SaltworksOutline);
                if (maps.Contains(",deadsector,")) ok &= CoverAudit("Deadsector", B335DeadsectorOutline);
                if (maps.Contains(",foundry,")) ok &= CoverAudit("Foundry", B335FoundryOutline);
                if (maps.Contains(",testrange,")) ok &= CoverAudit("TestRange", B335TestRangeOutline);
            }
            catch (System.Exception ex) { Debug.LogError("[LR2] Cover audit failed: " + ex); ok = false; }
            Debug.Log($"[LR2] Cover audit: {(ok ? "SUCCESS" : "FAILED")}");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool IsUnderName(Transform t, string name)
        {
            for (var p = t; p != null; p = p.parent) if (p.name == name) return true;
            return false;
        }

        internal static bool CoverAudit(string map, Vector2[] outline)
        {
            string path = $"Assets/LR2/Scenes/LR2_{map}.unity";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var navData = AssetDatabase.LoadAssetAtPath<NavMeshData>($"Assets/LR2/Scenes/LR2_{map}_NavMesh.asset");
            NavMeshDataInstance navInst = default;
            bool navAdded = false;
            if (navData != null && NavMesh.CalculateTriangulation().vertices.Length == 0) { navInst = NavMesh.AddNavMeshData(navData); navAdded = true; }

            // cover candidates: solid environment colliders that are not floors, roofs, clip or triggers
            var items = new List<CoverItem>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var c in root.GetComponentsInChildren<Collider>(false))
                {
                    if (c == null || !c.enabled || c.isTrigger || c is TerrainCollider) continue;
                    int layer = c.gameObject.layer;
                    if (layer == LR2Layers.PlayerClip || ((1 << layer) & LR2Layers.EnvironmentMask) == 0) continue;
                    var b = c.bounds;
                    if (b.size.y < 0.75f) continue;                                  // floors, slabs, curbs, decals
                    if (b.min.y > 1.2f) continue;                                    // roofs and overhead beams
                    bool breakable = c.GetComponentInParent<DestructibleProp>() != null || c.GetComponentInParent<LR2DumpsterPart>() != null;
                    if (!breakable && c is BoxCollider box && CellWall.IsWallShape(box.transform, box, out _) && !CellWall.IsOuterWall(box.transform)) breakable = true;
                    bool convexOk = !(c is MeshCollider mc) || mc.convex;
                    items.Add(new CoverItem { col = c, b = b, breakable = breakable, convexOk = convexOk });
                }

            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (var p in outline) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.y); maxZ = Mathf.Max(maxZ, p.y); }
            int W = Mathf.CeilToInt(maxX - minX) + 1, H = Mathf.CeilToInt(maxZ - minZ) + 1;
            var dAny = new float[W * H];
            var dBrk = new float[W * H];
            var walk = new bool[W * H];
            int walkable = 0, over5 = 0, over8 = 0, brkOver5 = 0, brkOver8 = 0;
            for (int gz = 0; gz < H; gz++)
                for (int gx = 0; gx < W; gx++)
                {
                    int k = gz * W + gx;
                    float x = minX + gx, z = minZ + gz;
                    dAny[k] = dBrk[k] = -1f;
                    if (!PointInPolygon(outline, new Vector2(x, z)) || DistanceToOutline(outline, new Vector2(x, z)) < 1.2f) continue;
                    if (!NavMesh.SamplePosition(new Vector3(x, 0.5f, z), out var hit, 0.8f, NavMesh.AllAreas)) continue;
                    if (hit.position.y > 1.6f) continue;                              // ground level only (not roofs and decks)
                    Vector3 q = new Vector3(x, hit.position.y + 0.6f, z);
                    float best = 99f, bestB = 99f;
                    foreach (var it in items)
                    {
                        if (it.b.max.y < hit.position.y + 0.8f || it.b.min.y > hit.position.y + 0.6f) continue;   // not crouch high here
                        float coarse = Mathf.Max(0f, Mathf.Max(it.b.min.x - x, x - it.b.max.x)) + Mathf.Max(0f, Mathf.Max(it.b.min.z - z, z - it.b.max.z));
                        if (coarse * 0.7071f > Mathf.Max(best, bestB)) continue;
                        float d;
                        if (it.convexOk)
                        {
                            Vector3 cp = it.col.ClosestPoint(q);
                            d = new Vector2(cp.x - x, cp.z - z).magnitude;
                        }
                        else
                        {
                            Vector3 cp = it.b.ClosestPoint(q);
                            d = new Vector2(cp.x - x, cp.z - z).magnitude;
                        }
                        if (d < best) best = d;
                        if (it.breakable && d < bestB) bestB = d;
                    }
                    walk[k] = true; walkable++;
                    dAny[k] = best; dBrk[k] = bestB;
                    if (best > 5f) over5++;
                    if (best > 8f) over8++;
                    if (bestB > 5f) brkOver5++;
                    if (bestB > 8f) brkOver8++;
                }

            // the biggest empty patches: greedy, the farthest-from-cover point, then suppress 6 m around it
            var patches = new List<(float x, float z, float d)>();
            var taken = new bool[W * H];
            for (int n = 0; n < 16; n++)
            {
                int bi = -1; float bd = 4f;
                for (int k = 0; k < W * H; k++) if (walk[k] && !taken[k] && dAny[k] > bd) { bd = dAny[k]; bi = k; }
                if (bi < 0) break;
                float px = minX + bi % W, pz = minZ + bi / W;
                patches.Add((px, pz, bd));
                for (int k = 0; k < W * H; k++)
                {
                    float qx = minX + k % W, qz = minZ + k / W;
                    if ((qx - px) * (qx - px) + (qz - pz) * (qz - pz) < 36f) taken[k] = true;
                }
            }
            var brkPatches = new List<(float x, float z, float d)>();
            taken = new bool[W * H];
            for (int n = 0; n < 12; n++)
            {
                int bi = -1; float bd = 6f;
                for (int k = 0; k < W * H; k++) if (walk[k] && !taken[k] && dBrk[k] > bd) { bd = dBrk[k]; bi = k; }
                if (bi < 0) break;
                float px = minX + bi % W, pz = minZ + bi / W;
                brkPatches.Add((px, pz, bd));
                for (int k = 0; k < W * H; k++)
                {
                    float qx = minX + k % W, qz = minZ + k / W;
                    if ((qx - px) * (qx - px) + (qz - pz) * (qz - pz) < 49f) taken[k] = true;
                }
            }

            int brkCount = 0; foreach (var it in items) if (it.breakable) brkCount++;
            float Pct(int v) => walkable > 0 ? 100f * v / walkable : 0f;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append($"  \"map\": \"{map}\", \"walkableCells\": {walkable}, \"coverColliders\": {items.Count}, \"breakableColliders\": {brkCount},\n");
            sb.Append($"  \"pctOver5mFromCover\": {Pct(over5):F1}, \"pctOver8mFromCover\": {Pct(over8):F1},\n");
            sb.Append($"  \"pctOver5mFromBreakable\": {Pct(brkOver5):F1}, \"pctOver8mFromBreakable\": {Pct(brkOver8):F1},\n");
            sb.Append("  \"emptyPatches\": [");
            for (int n = 0; n < patches.Count; n++) sb.Append($"{(n > 0 ? ", " : "")}{{\"x\": {patches[n].x:F0}, \"z\": {patches[n].z:F0}, \"toCover\": {patches[n].d:F1}}}");
            sb.Append("],\n  \"farFromBreakable\": [");
            for (int n = 0; n < brkPatches.Count; n++) sb.Append($"{(n > 0 ? ", " : "")}{{\"x\": {brkPatches[n].x:F0}, \"z\": {brkPatches[n].z:F0}, \"toBreakable\": {brkPatches[n].d:F1}}}");
            sb.Append("]\n}\n");
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "LR2_CoverAudit"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, map + ".json"), sb.ToString());

            // heat picture: 8 px per metre, green near cover, red past 8 m, outline in white, patches ringed
            const int S = 8;
            var tex = new Texture2D(W * S, H * S, TextureFormat.RGB24, false);
            var px2 = new Color[W * S * H * S];
            for (int y = 0; y < H * S; y++)
                for (int x = 0; x < W * S; x++)
                {
                    int k = (y / S) * W + x / S;
                    Color c;
                    if (!walk[k]) c = new Color(0.12f, 0.12f, 0.13f);
                    else
                    {
                        float t = Mathf.Clamp01((dAny[k] - 1.5f) / 7f);
                        c = Color.Lerp(new Color(0.2f, 0.6f, 0.25f), new Color(0.85f, 0.15f, 0.1f), t);
                        if (dBrk[k] > 6f) c = Color.Lerp(c, new Color(0.25f, 0.35f, 0.9f), 0.35f);   // far from anything breakable: blue tint
                    }
                    px2[y * W * S + x] = c;
                }
            tex.SetPixels(px2);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, map + "_cover.png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            if (navAdded) NavMesh.RemoveNavMeshData(navInst);
            Debug.Log($"[LR2] B339 cover {map}: walkable {walkable} m2, >5 m from cover {Pct(over5):F1} %, >8 m {Pct(over8):F1} %, " +
                      $">5 m from breakable {Pct(brkOver5):F1} %, >8 m {Pct(brkOver8):F1} %, {items.Count} cover colliders ({brkCount} breakable), {patches.Count} empty patches");
            return walkable > 0;
        }
    }
}
